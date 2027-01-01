using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-CLASS-005(1). A getter and a setter share one enumerable key.
    // A spread of the object reads that key once and creates a data property.
    private IrType? accessorType;
    private readonly HashSet<string> accessorNames = new(StringComparer.Ordinal);

    private IrType AccessorType()
    {
        if (accessorType is { } known) return known;
        var pair = IrType.Of(classes.Count);
        classes.Add(new("<>accessor", null, [new("get", Any), new("set", Any)], []));
        accessorType = pair;
        return pair;
    }

    private sealed partial class FunctionLowering
    {
        private IrExpression.New BuildAccessor(Part part, IrExpression? previous)
        {
            if (part.Value is not Operand.Code code || part.Key is not null)
                throw new NotYetException("a computed accessor");
            Make(code.Function);
            var current = Fit(Closure(code.Function), Any);
            var type = owner.AccessorType();
            var pair = previous as IrExpression.New;
            IrExpression Other(int i) => pair?.Type == type ? pair.Arguments[i] : new IrExpression.Null(Any);
            return new IrExpression.New(type.Index, null, part.Kind == PartKind.Getter ?
                [current, Other(1)] : [Other(0), current]);
        }

        private bool MayCall(IrExpression target, IrField field) =>
            field.Type == Any && field.AssignedFlag is null && owner.accessorNames.Contains(field.Name) &&
            target.Type.Kind == IrTypeKind.Class && owner.classes[target.Type.Index] is { IsLiteral: true };

        private IrExpression AccessorCall(IrExpression target, IrExpression pair, IrExpression? argument)
        {
            var read = argument is null;
            var entry = new IrExpression.GetField(new IrExpression.Narrow(pair, owner.AccessorType()), read ? 0 : 1, Any);
            var call = new IrExpression.ShapeCall(new IrExpression.Narrow(entry, owner.ReceiverCall()), "<>invoke",
                [Fit(target, Any), Fit(read ? ArrayOf(Any) : ArrayOf(Any, argument!), Any)], Any);
            return Cond(new IrExpression.IsNull(entry), read ? new IrExpression.Null(Any) :
                new IrExpression.Trap(Any, TrapCode.TypeMismatch, $"{here}: missing setter"), call);
        }

        private IrExpression FieldRead(IrExpression self, int slot, IrField field, string where)
        {
            if (owner.liveFields.TryGetValue((self.Type.Index, slot), out var export)) return ExportRead(export, field.Type);
            if (owner.autoFields.Contains((self.Type.Index, slot))) return AutoCall(self, field.Name, null);
            var read = RawRead(self, slot, field, where);
            // spec: TS-CLASS-008(5). An abstract declaration reserves
            // storage but does not hide an inherited prototype getter.
            if (field.AssignedFlag is { } flag && owner.definitionOrders.ContainsKey(self.Type.Index) &&
                owner.indices.Any(pair => pair.Key.Fields.Any(f => f.IsAbstract && f.Name == field.Name) &&
                    owner.Derives(self.Type.Index, pair.Value)))
            {
                foreach (var (id, methods) in owner.slots)
                {
                    if (!owner.Derives(id, self.Type.Index)) continue;
                    var getter = methods.FindIndex(m => m.Kind == FunctionKind.Getter && m.Member == field.Name);
                    if (getter < 0) continue;
                    var target = new IrExpression.Narrow(Fit(self, Any), IrType.Of(id));
                    var call = Invoke(methods[getter], target, [], owner.virtualSlots[id][getter]);
                    read = Cond(And(Not(new IrExpression.GetField(self, flag, IrType.Boolean)),
                        new IrExpression.InstanceOf(Fit(self, Any), id)), Fit(call, field.Type), read);
                }
            }
            return MayCall(self, field) ? Cond(new IrExpression.HasType(read, owner.AccessorType()), AccessorCall(self, read, null), read) : read;
        }

        private static IrExpression RawRead(IrExpression self, int slot, IrField field, string where)
        {
            var read = new IrExpression.GetField(self, slot, field.Type);
            // A private slot carries its owner's file for identity. The
            // source location already names the file in a diagnostic.
            var name = field.DisplayName?.StartsWith('#') == true
                ? field.Name[(field.Name.LastIndexOf('/') + 1)..] : field.Name;
            return field.AssignedFlag is not { } flag ? read :
                Cond(new IrExpression.GetField(self, flag, IrType.Boolean), read,
                    field.Type.IsNullable ? new IrExpression.Null(field.Type) :
                    new IrExpression.Trap(field.Type, TrapCode.NullDeref, $"{where}: FirstValue of {name}"));
        }

        private IEnumerable<IrStatement> FieldWrite(IrExpression self, int slot, IrField field, IrExpression value)
        {
            if (owner.liveFields.TryGetValue((self.Type.Index, slot), out var target))
            {
                if (target is Operand.Named name && name.Variable.Kind != VariableKind.Const &&
                    owner.opened.Keys.Any(op => op.Parts.Any(part => part.Value == target)))
                {
                    var outer = body;
                    body = [];
                    Write(name.Variable, Fit(value, TypeOf(name.Variable.Type)));
                    var writes = body;
                    body = outer;
                    foreach (var write in writes) yield return write;
                }
                else yield return new IrStatement.Trap(TrapCode.TypeMismatch, $"{here}: readonly export {field.Name}");
                yield break;
            }
            if (owner.autoFields.Contains((self.Type.Index, slot)))
            {
                yield return Do(AutoCall(self, field.Name, value));
                yield break;
            }
            if (MayCall(self, field))
            {
                var read = new IrExpression.GetField(self, slot, Any);
                yield return new IrStatement.If(new IrExpression.HasType(read, owner.AccessorType()),
                    [Do(AccessorCall(self, read, value))], [new IrStatement.SetField(self, slot, value)]);
                yield break;
            }
            foreach (var step in RawWrite(self, slot, field, value)) yield return step;
            if (field.AssignedFlag != null && owner.classes[self.Type.Index] is { IsLiteral: true })
                foreach (var step in InsertKey(self, field.Name)) yield return step;
        }

        private static IEnumerable<IrStatement> RawWrite(IrExpression self, int slot, IrField field, IrExpression value)
        {
            yield return new IrStatement.SetField(self, slot, value);
            if (field.AssignedFlag is { } flag) yield return new IrStatement.SetField(self, flag, True);
        }
    }
}
