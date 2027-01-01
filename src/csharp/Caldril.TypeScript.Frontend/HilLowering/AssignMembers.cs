using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.TypeScript.Runtime;
using View = Caldril.Shapes.View;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: CMP-HIL-015(6). The first literal contributes keys just
        // like the other sources. The call's result supplies the layout.
        private IrExpression AssignMembers(Op op)
        {
            var spread = op.Parts.Any(p => p.Kind == PartKind.Spread);
            if (op.Detail == "fresh assignment")
            {
                var copy = new Op(OpKind.Object)
                {
                    Result = op.Result, At = op.At,
                    Parts = [.. op.Parts.Select(p => new Part(PartKind.Spread, null, p.Value))],
                };
                if (spread)
                    return CopyKeys(copy, CopyLayout(copy), Gather(op, IrType.ArrayOf(Any)));
                // An intersection with a class can name the class itself.
                // Its prototype and private slots do not belong to a copy.
                if (op.Result!.Type.Shape?.Value.Arms.ToArray() is [View { ClassName: not null } view])
                {
                    localValues.Add(op.Result);
                    var fields = view.Ordered.Where(m => m.Kind == Caldril.Shapes.MemberKind.Data &&
                        m.Key.Kind == Caldril.Shapes.KeyKind.Text);
                    return CopyKeys(copy, owner.Literal(new View(fields)));
                }
                return CopyObject(copy);
            }

            // A setter can change a binding used by a later argument.
            // Keep the values of all the arguments before the first write.
            if (op.Parts is not [{ Kind: PartKind.Item } first, ..])
                throw new NotYetException("Object.assign needs a known target layout");
            IrExpression[] args = spread ? [Value(first.Value)] : Arguments(op);
            if (args[0].Type.NonNull().Kind is not
                (IrTypeKind.Class or IrTypeKind.Shape or IrTypeKind.Object) && owner.TableOf(args[0].Type.NonNull()) == null)
                throw new NotYetException("Object.assign needs a known target layout");
            for (var i = 0; i < args.Length; ++i)
            {
                if (args[i] is IrExpression.Null) continue;
                var held = Local(i == 0 ? "target" : "source", args[i].Type);
                body.Add(Set(held, args[i]));
                args[i] = Get(held);
            }
            var target = Fit(args[0], args[0].Type.NonNull());
            if (spread)
            {
                var tail = new Op(OpKind.Array) { Parts = [.. op.Parts.Skip(1)], At = op.At };
                EachSource(Gather(tail, IrType.ArrayOf(Any)), source => AssignKeys(target, source, op));
            }
            foreach (var arg in args.Skip(1))
            {
                if (arg is IrExpression.Null) continue;
                var source = Fit(arg, arg.Type.NonNull());
                var outer = body;
                body = [];
                AssignKeys(target, source, op);
                outer.Add(new IrStatement.If(arg.Type.IsNullable ? Not(new IrExpression.IsNull(arg)) : True, [.. body], []));
                body = outer;
            }
            return target;
        }

        // spec: CMP-HIL-012(6). The list holds the evaluated arguments.
        // Read each source's keys only when its turn comes.
        private void EachSource(IrExpression list, Action<IrExpression> visit)
        {
            var i = Local("sourceIndex", IrType.Number);
            var current = Local("source", Any);
            var outer = body;
            body = [];
            visit(Fit(Get(current), IrType.Object));
            outer.Add(Set(i, Num(0)));
            outer.Add(While(Lt(Get(i), Length(list)), Set(current, At(list, Get(i))),
                new IrStatement.If(Not(new IrExpression.IsNull(Get(current))), [.. body], []),
                Set(i, Add(Get(i), Num(1)))));
            body = outer;
        }

        // spec: CMP-HIL-015(7). Snapshot the names, then read each
        // value immediately before writing it. A setter can change the
        // next value. The actual receiver checks keys hidden by a view.
        private void AssignKeys(IrExpression target, IrExpression source, Op op)
        {
            var keys = Local("keys", IrType.ArrayOf(IrType.String));
            body.Add(Set(keys, OwnKeys(source)));
            if (!owner.CopiesSymbols) { Write(Get(keys)); return; }
            var symbols = Local("symbols", IrType.ArrayOf(owner.SymbolType()));
            body.Add(Set(symbols, SymbolKeys(source)));
            Write(Get(keys));
            Write(Get(symbols));

            void Write(IrExpression list)
            {
                var i = Local("i", IrType.Number);
                var key = At(list, Get(i));
                var text = key.Type == IrType.String;
                var item = Local("value", Any);
                var read = !text ? KeyCall(KeyAction.Read, source, key) :
                    source.Type.IsArray || source.Type == IrType.String ? OpenProperty(KeyAction.Read, source, key) :
                    OwnValue(source, key);
                IrExpression written;
                if (text && owner.TableOf(target.Type) is { IsMap: true, IsWeak: false } table && table.Key == IrType.String)
                    written = And(RuntimeLibrary.IsDictionary(target), new IrExpression.Sequence(
                        [Do(owner.library.MapSet(table, target, key, Fit(Get(item), table.Value)))], True));
                else
                {
                    written = KeyCall(KeyAction.Write, target, key, Get(item));
                    if (!text)
                        written = WithCopiedSymbols(target, written, map => And(owner.library.CollectionHas(
                            owner.library.MapOf(owner.SymbolType(), Any), map, key), written));
                }
                var checks = text ? AssignmentChecks(op, key) : [];
                body.Add(Set(i, Num(0)));
                body.Add(While(Lt(Get(i), Length(list)), [
                    Set(item, Fit(read, Any)), .. checks,
                    IrCode.If(Not(written), new IrStatement.Trap(TrapCode.TypeMismatch,
                        $"{here}: Object.assign cannot add an undeclared field to this object")),
                    Set(i, Add(Get(i), Num(1)))]));
            }
        }

        // spec: CMP-HIL-015(7). A hidden key must still obey the
        // target's readonly fields and the domain of its index signature.
        private IEnumerable<IrStatement> AssignmentChecks(Op op, IrExpression key)
        {
            foreach (var view in op.Parts[0].Value.TypeOf.Shape?.Value.Arms.OfType<View>() ?? [])
            {
                IrExpression named = False;
                foreach (var member in view.Ordered)
                {
                    if (member.Key.Kind != Caldril.Shapes.KeyKind.Text) continue;
                    var match = Eq(key, Text(member.Key.Name));
                    if (member.Readonly)
                        yield return IrCode.If(match, new IrStatement.Trap(TrapCode.TypeMismatch,
                            $"{here}: Object.assign cannot write readonly field {member.Key.Name}"));
                    named = Or(named, match);
                }
                if (view.Tail is { Kind: Caldril.Shapes.TailKind.Dictionary, Writable: false })
                    yield return IrCode.If(Not(named), new IrStatement.Trap(TrapCode.TypeMismatch,
                        $"{here}: Object.assign cannot write a readonly index"));
                if (op.Detail == "numeric assignment")
                    yield return IrCode.If(Not(Or(named, Eq(key, NumberText(owner.library.ParseFloat(key, true))))),
                        new IrStatement.Trap(TrapCode.TypeMismatch, $"{here}: Object.assign requires a numeric key"));
            }
        }
    }
}
