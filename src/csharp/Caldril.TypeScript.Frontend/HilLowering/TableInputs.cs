using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Library;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;
using Table = Caldril.TypeScript.Runtime.RuntimeLibrary.Collection;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-ASSIGN-024(1), TS-ITERATION-001(1). If a fresh
        // table goes straight to one parameter, allocate its slots there.
        // A table with any other use keeps the original layout.
        private IrType TableDestination(Op create, IrType from)
        {
            var made = create.Result!;
            if (owner.StepsOf(function).Where(step => step.Uses.Contains(made)).ToArray() is not [var use] ||
                use.Uses.Count(value => value == made) != 1) return from;
            // spec: TS-ASSIGN-024(1). A default argument and an
            // assignment can both supply the first type of an empty map.
            if (create.Parts.Count == 0)
            {
                var slot = use switch
                {
                    { Kind: OpKind.View, Result: { } view } => TypeOf(view.Type),
                    { Kind: OpKind.Give } when given.TryPeek(out var join) => join?.Type,
                    _ => null
                };
                if (slot is { } type && owner.TableOf(type.NonNull()) is { IsWeak: false } table &&
                    owner.TableOf(from)?.Class == table.Class) return type.NonNull();
            }
            if (use is not { Kind: OpKind.Call, Target: Target.One { Function: var called } } ||
                use.Parts.Any(p => p.Kind != PartKind.Item)) return from;
            for (var i = 0; i < use.Parts.Count && i < called.Parameters.Count; i++)
            {
                if (called.Parameters[i].IsRest) break;
                if (use.Parts[i].Value != made) continue;
                var to = owner.Parameter(called.Parameters[i]).NonNull();
                if (owner.TableOf(to) is { IsWeak: false } target && owner.TableOf(from) is { } source &&
                    target.Class == source.Class && (target.Key == source.Key || target.Key == Any) &&
                    (target.Value == source.Value || target.Value == Any))
                    return to;
            }
            return from;
        }

        // spec: TS-ARRAY-012(6), INTRINSIC-013(2)
        // Constructors treat a missing source as empty. Otherwise add
        // each item before asking the iterator for the next one.
        private IrExpression TableNew(Op op)
        {
            var declared = owner.TableOf(TypeOf(op.Result!.Type)) ?? throw new NotYetException("a collection without type arguments");
            var table = owner.TableOf(StorageOf(op)) ?? declared;
            if (table.IsMap && !owner.runtimeFunctions.Contains(function)) owner.ordinaryMaps.Add(table.Type);
            if (Arguments(op).FirstOrDefault() is not { } source || source is IrExpression.Null)
                return owner.library.CollectionNew(table);
            if (op.Parts is [{ Value: var initial }] && MappedHandle(initial) is { } hostMap)
                source = NativeIteration(hostMap, source);
            var input = Local("source", source.Type);
            body.Add(Set(input, source));
            // spec: TS-ARRAY-012(5). A conditional can select arrays
            // with different slots, or a set with the same item type.
            // Test the selected value before opening it for reading.
            if (input.Type == IrType.Object && !table.IsMap && op.Parts is [{ Value: var argument }] &&
                argument.TypeOf.Shape?.Value is { } choice && choice.Arms.Any(t => t is Caldril.Shapes.Sequence) &&
                choice.Arms.All(t => t is Caldril.Shapes.Sequence || owner.TypeOf(t) == declared.Type))
            {
                var selected = Local("selected", table.Type);
                List<IrStatement> Fill(IrExpression items)
                {
                    var saved = body;
                    body = [];
                    var made = FilledTable(table, declared, items);
                    body.Add(Set(selected, made));
                    var steps = body;
                    body = saved;
                    return steps;
                }
                var array = Fill(Fit(Get(input), IrType.ArrayOf(Any), true));
                if (choice.Arms.All(t => t is Caldril.Shapes.Sequence)) body.AddRange(array);
                else body.Add(new IrStatement.If(new IrExpression.HasType(Get(input), declared.Type),
                    [.. Fill(Fit(Get(input), declared.Type))], [.. array]));
                return Get(selected);
            }
            if (!input.Type.IsNullable) return FilledTable(table, declared, Get(input));
            var target = Local("table", table.Type);
            var outer = body;
            body = [];
            var full = FilledTable(table, declared, Fit(Get(input), input.Type.NonNull()));
            outer.Add(IfElse(new IrExpression.IsNull(Get(input)), [Set(target, owner.library.CollectionNew(table))],
                [.. body, Set(target, full)]));
            body = outer;
            return Get(target);
        }

        private IrExpression FilledTable(Table table, Table declared, IrExpression source, IrLocal? destination = null)
        {
            if (owner.ByteKind(source.Type) is { } kind && kind.IsTypedArray()) source = ByteSnapshot(source, kind);
            if (source.Type == IrType.String) source = Collect(source, IrType.ArrayOf(IrType.String));
            if (destination == null && !table.IsMap && table.Type == declared.Type && source.Type == IrType.ArrayOf(table.Key)) return owner.library.SetFromArray(table, source);
            // spec: TS-ARRAY-012(6). Equal slots need no conversion.
            // With no user callback the live entries can be copied in order.
            if (destination == null && !table.IsWeak && table.Type == declared.Type && source.Type == table.Type)
                return owner.library.CollectionCopy(table, source, asCollection: true);
            var output = destination ?? Local("table", table.Type);
            if (destination == null) body.Add(Set(output, owner.library.CollectionNew(table)));
            if (owner.TableOf(source.Type) is { IsWeak: false } from && from.IsMap == table.IsMap)
            {
                var entry = Local("entry", IrType.Number);
                var last = Local("last", IrType.Number);
                var done = nextLabel++;
                var key = RuntimeLibrary.CollectionKeyAt(from, source, Get(entry));
                var add = from.IsMap ? Put(key, RuntimeLibrary.CollectionValueAt(from, source, Get(entry))) : Insert(key);
                body.Add(Set(entry, Num(0)));
                body.Add(Set(last, Num(-1)));
                body.Add(new IrStatement.Labelled(done, [While(True,
                    Set(entry, owner.library.CollectionAdvance(from, source, Get(entry), Get(last))),
                    IrCode.If(Lt(Get(entry), Num(0)), new IrStatement.BreakTo(done)),
                    Set(last, RuntimeLibrary.CollectionOrderAt(source, Get(entry))), Do(add),
                    Set(entry, Add(Get(entry), Num(1))))]));
            }
            else
            {
                if (owner.TableOf(source.Type) is { IsWeak: false } other)
                    source = Cursor(source, other.IsMap ? "entries" : "values", other.IsMap ? IrType.ArrayOf(Any) : other.Key);
                VisitInput(source, (item, _) => Insert(item));
            }
            return Get(output);

            IrExpression Put(IrExpression key, IrExpression value) =>
                owner.library.MapSet(table, Get(output), Fit(Fit(key, declared.Key), table.Key), Fit(Fit(value, declared.Value), table.Value));

            IrExpression Insert(IrExpression item)
            {
                if (!table.IsMap) return owner.library.CollectionAdd(table, Get(output), Fit(Fit(item, declared.Key), table.Key));
                var row = Local("row", item.Type);
                IrExpression Slot(int i) => row.Type.IsArray ?
                    Cond(Gt(Length(Get(row)), Num(i)), Fit(At(Get(row), Num(i)), Any), new IrExpression.Null(Any)) :
                    KeyCall(KeyAction.Read, Get(row), Text(i == 0 ? "0" : "1"));
                return new IrExpression.Let(row, item, Put(Slot(0), Slot(1)));
            }
        }
    }
}
