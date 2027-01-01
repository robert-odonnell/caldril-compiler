using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-PATTERN-013(11). Even an open copy must check
    // its declared fields before it escapes. The order table holds
    // only the values of keys outside that layout.
    private readonly HashSet<int> openCopies = [];

    private sealed partial class FunctionLowering
    {
        // spec: TS-PATTERN-025(8)
        internal static bool CopiesInherited(Op op)
        {
            static bool Inherited(Operand value) => value is Operand.Made ||
                value.TypeOf.Shape?.Value.Arms.Any(t => t == Caldril.Shapes.Ty.Function || t is Hil.HilShapes.Builtin) == true;
            return op.Kind == OpKind.Rest ? Inherited(op.Operands[0]) :
                op.Parts.Any(p => p.Kind == PartKind.Spread && Inherited(p.Value));
        }

        // spec: TS-PATTERN-013(9). A conditional spread can omit a
        // different set of fields on each arm. Retain their presence
        // bits on a literal so later structural reads see the object.
        private IrType CopyLayout(Op op)
        {
            if (owner.defaultLayouts.TryGetValue(op, out var partial)) return owner.Literal(partial);
            // spec: TS-PATTERN-013(9). A nullable source can
            // contribute no keys. The copy itself is always present.
            var type = TypeOf(op.Result!.Type).NonNull();
            // spec: TS-LINK-001(6). A spread ahead of another
            // expression snapshots the fields now. It must not
            // construct a second instance or copy prototype methods.
            if ((type.Kind == IrTypeKind.Foreign || type.Kind == IrTypeKind.Class && !owner.classes[type.Index].IsLiteral) &&
                op.Parts is [{ Kind: PartKind.Spread }] &&
                owner.StepsOf(function).Where(s => s.Uses.Contains(op.Result)).ToArray() is [{ Kind: OpKind.Object } copy] &&
                copy.Parts.Any(p => p.Kind == PartKind.Spread && p.Value == op.Result))
            {
                localValues.Add(op.Result);
                return IrType.Object;
            }
            // spec: TS-PATTERN-025(8). The type lists inherited
            // properties too. Their presence in this copy is dynamic.
            var inherited = CopiesInherited(op);
            if ((!inherited && type.Kind != IrTypeKind.Object) || op.Result.Type.Shape?.Value is not { } shape) return type;
            var arms = shape.Arms.ToArray();
            if (arms.Length == 0 || arms.Any(t => t is not Caldril.Shapes.View { ClassName: null } ||
                t is Caldril.Shapes.View { Tail.Kind: Caldril.Shapes.TailKind.Dictionary })) return type;
            var records = arms.Cast<Caldril.Shapes.View>().ToArray();
            var fields = records.SelectMany(r => r.Ordered).GroupBy(m => m.Key).Select(group =>
                group.First() with
                {
                    Type = Caldril.Shapes.Ty.Or(group.Select(m => m.Type)),
                    Optional = inherited || group.Count() != records.Length || group.Any(m => m.Optional),
                }).ToArray();
            if (fields.Length == 0) return type;
            // spec: TS-TOKEN-006(11). The symbol entries live beside
            // the ordinary fields. A local binding keeps that layout.
            if (fields.Any(m => m.Key.Kind == Caldril.Shapes.KeyKind.Symbol))
                localValues.Add(op.Result);
            fields = fields.Where(m => m.Key.Kind != Caldril.Shapes.KeyKind.Symbol).ToArray();
            // spec: TS-PATTERN-004(4). Different arms can insert the
            // same keys in opposite orders. These slots store values.
            // RememberOrder records the order for this particular copy.
            return owner.Literal(new Caldril.Shapes.View(fields));
        }

        // spec: TS-PATTERN-004(4). Copy what the receiver owns, including
        // keys its current view omits. A later write wins without changing
        // the key's position. Check the final values against the result.
        // spec: CMP-HIL-015(4)
        private IrExpression CopyObject(Op op)
        {
            var expected = CopyLayout(op);
            // spec: TS-ASSIGN-024(64). A computed name gives the
            // expression an index signature, even when the function
            // returns its input type. Build the record at this point.
            if (owner.TableOf(expected) is not null && OpenSpread(op) &&
                owner.TableOf(Returned.NonNull()) is null && ReturnsCopy(op.Result!))
            {
                localValues.Add(op.Result!);
                expected = IrType.Object;
            }
            if (PlainCopy(op, expected) is { } direct) return direct;
            return CopyFields(op, expected);
        }

        private bool ReturnsCopy(Operand value)
        {
            var uses = owner.StepsOf(function).Where(s => s.Uses.Contains(value)).ToArray();
            // A variable without a type is read as what was put there last,
            // and that is the dictionary.
            if (uses is [{ Kind: OpKind.Store, Variable: { Type.IsOpen: false } place }] &&
                TypeOf(place.Type).Kind == IrTypeKind.Object) return true;
            if (uses is [{ Kind: OpKind.Store, Variable: { Kind: VariableKind.Const, IsCaptured: false } binding }] &&
                !IsKept(binding))
                uses = [.. owner.StepsOf(function).Where(s => s.Uses.Contains(new Operand.Named(binding)))];
            return uses is [{ Kind: OpKind.Return }] or [{ Kind: OpKind.Write }] or [{ Kind: OpKind.Give }];
        }

        private IrExpression CopyKeys(Op op, IrType expected, IrExpression? sources = null)
        {
            var dictionary = owner.TableOf(expected);
            var table = dictionary ?? owner.library.MapOf(IrType.String, Any);
            if (table.Key != IrType.String || !table.IsMap) throw new NotYetException("an object spread with non-text keys");
            var copy = Local("copy", table.Type);
            var lib = owner.library;
            var symbols = owner.CopiesSymbols ? lib.MapOf(owner.SymbolType(), Any) : null;
            var properties = symbols == null ? null : Local("symbols", symbols.Type);
            if (properties != null) body.Add(Set(properties, lib.CollectionNew(symbols!)));
            body.Add(Set(copy, lib.CollectionNew(table, true)));

            IrStatement Put(IrExpression key, IrExpression item)
            {
                if (key.Type == IrType.String)
                    return Do(lib.MapSet(table, Get(copy), key, Fit(item, table.Value)));
                if (properties == null) throw new NotYetException("a computed copy without symbol storage");
                var put = Do(lib.MapSet(symbols!, Get(properties), Fit(key, owner.SymbolType()), Fit(item, Any)));
                if (key.Type == owner.symbol) return put;
                return new IrStatement.If(IsSymbol(key), [put],
                    [Do(lib.MapSet(table, Get(copy), Fit(key, IrType.String), Fit(item, table.Value)))]);
            }

            void Spread(Operand? operand, IrExpression[] omit, IrExpression? supplied = null)
            {
                var from = supplied ?? Value(operand!);
                if (from is IrExpression.Null) return;
                if (from.Type.Kind == IrTypeKind.Function || operand?.TypeOf.Shape?.Value.Arms.Contains(Caldril.Shapes.Ty.Function) == true)
                {
                    // spec: TS-PATTERN-025(8). A conditional can give
                    // a constructor or a false guard. Inspect it once.
                    var heldSource = Local("source", Any);
                    body.Add(Set(heldSource, Fit(from, Any)));
                    var input = Get(heldSource);
                    from = Cond(Is(input, IrTypeOfKind.Function), Dispatch(input, ClassAction.Data, "", [], Any), input);
                }
                if (from.Type.Kind is not (IrTypeKind.Class or IrTypeKind.Shape or IrTypeKind.Object or IrTypeKind.Foreign) &&
                    owner.TableOf(from.Type.NonNull()) is null)
                    throw new NotYetException("an object spread from another value");
                var held = Local("from", from.Type);
                var keys = Local("keys", IrType.ArrayOf(IrType.String));
                var i = Local("i", IrType.Number);
                var key = At(Get(keys), Get(i));
                var source = Fit(Get(held), from.Type.NonNull());
                var write = Put(key, OwnValue(source, key));
                IrExpression Include(IrExpression property) =>
                    omit.Select(name => Ne(Fit(property, Any), Fit(name, Any))).Aggregate((IrExpression)True, And);
                body.Add(Set(held, from));
                body.Add(new IrStatement.If(from.Type.IsNullable ? Not(new IrExpression.IsNull(Get(held))) : True,
                    [Set(keys, EnumKeys(operand, copying: true) ?? OwnKeys(source)), Set(i, Num(0)),
                     While(Lt(Get(i), Length(Get(keys))), IrCode.If(Include(key), write), Set(i, Add(Get(i), Num(1))))], []));
                if (properties == null) return;
                var own = Local("ownSymbols", IrType.ArrayOf(owner.SymbolType()));
                var symbol = At(Get(own), Get(i));
                var read = KeyCall(KeyAction.Read, source, symbol);
                body.Add(IrCode.If(from.Type.IsNullable ? Not(new IrExpression.IsNull(Get(held))) : True,
                    Set(own, SymbolKeys(source)), Set(i, Num(0)),
                    While(Lt(Get(i), Length(Get(own))),
                        IrCode.If(Include(symbol), Do(lib.MapSet(symbols!, Get(properties), symbol, read))),
                        Set(i, Add(Get(i), Num(1))))));
            }

            if (op.Kind == OpKind.Rest)
                Spread(op.Operands[0], [.. op.Operands.Skip(1).Select(key => PropertyKey(Value(key)))]);
            if (sources != null) EachSource(sources, from => Spread(null, [], from));
            foreach (var part in sources == null ? op.Parts : [])
            {
                if (part.Kind == PartKind.Spread) { Spread(part.Value, []); continue; }
                if (part.Kind is not (PartKind.Member or PartKind.Computed or PartKind.Method))
                    throw new NotYetException("an object copy with " + part.Kind);
                var key = part.Key is null ? KeyName(part.Name!) : PropertyKey(Value(part.Key));
                if (part is { Kind: PartKind.Method, Value: Operand.Code method })
                {
                    Make(method.Function);
                    body.Add(Put(key, Closure(method.Function)));
                }
                else body.Add(Put(key, Value(part.Value)));
            }
            IrExpression Complete(IrExpression target)
            {
                if (properties != null)
                    body.Add(Do(RuntimeLibrary.WeakEntrySet(owner.SymbolCopies(), Fit(target, IrType.Object), Fit(Get(properties), Any))));
                return target;
            }

            if (dictionary is not null) return Complete(Get(copy));
            if (expected.Kind == IrTypeKind.Object)
                expected = owner.Literal(new Caldril.Shapes.View([]), open: true);
            else if (expected.IsShape && op.Result!.Type.Shape?.Value.Arms.OfType<Caldril.Shapes.View>().ToArray() is [var view])
                expected = owner.Literal(view, open: OpenSpread(op) && !CopiesInherited(op));
            if (expected.Kind != IrTypeKind.Class || !owner.classes[expected.Index].IsLiteral)
                throw new NotYetException("an object copy without a literal layout");

            var obj = Local("result", expected);
            body.Add(Set(obj, new IrExpression.InitializeObject(expected.Index, [])));
            foreach (var (field, index) in owner.DataFields(expected.Index))
            {
                var name = Text(field.Name);
                var value = lib.MapGet(table, Get(copy), name, Presence.OrAbsent);
                // spec: CMP-HIL-005(5), CMP-HIL-015(4). Only the last
                // write to a field must fit the destination of the copy.
                if (owner.requiredCopyFields.Contains((op, field.Name))) value = Fit(value, IrType.Object);
                var writes = FieldWrite(Get(obj), index, field, Fit(value, field.Type));
                body.Add(new IrStatement.If(lib.CollectionHas(table, Get(copy), name),
                    [.. writes, Put(name, new IrExpression.Null(Any))],
                    field.AssignedFlag is null ? [new IrStatement.Trap(TrapCode.TypeMismatch, $"{here}: KeyPresent for {field.Name}")] : []));
            }
            RememberOrder(Get(obj), Get(copy));
            return Complete(Get(obj));
        }
    }
}
