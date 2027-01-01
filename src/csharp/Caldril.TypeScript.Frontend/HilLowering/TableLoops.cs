using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;
using Table = Caldril.TypeScript.Runtime.RuntimeLibrary.Collection;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-ITERATION-001(40). The table stays live. A cursor
        // used by just the loop can keep its position in the loop itself.
        private readonly Dictionary<int, (IrLocal Source, Table Table, string Mode)> tableLoops = [];
        private readonly Dictionary<Op, IrExpression?> pairReads = [];

        private readonly Dictionary<Op, IrExpression> snapshots = [];
        private readonly Dictionary<int, IrExpression> spreadTables = [];

        private bool TableLoop(Op op)
        {
            if (op.Name is not ("keys" or "values" or "entries") || op.Result is not { } cursor ||
                owner.StepsOf(function).Where(s => s.Uses.Contains(cursor)).ToArray() is not [var use]) return false;
            var source = Value(op.Operands[0]);
            if (owner.TableOf(source.Type) is not { IsWeak: false } table) return false;
            // spec: TS-ITERATION-001(40). Only Array.from receives
            // the iterator and no mapper can mutate the table. Hold
            // the receiver now, take the snapshot at the consuming call.
            if (op.Name != "entries" && use is { Kind: OpKind.Call, Target: Target.Library { Name: "Array.from" },
                    Parts: [{ Kind: PartKind.Item, Value: var input }] } && input == cursor &&
                StorageOf(use) == IrType.ArrayOf(op.Name == "keys" || !table.IsMap ? table.Key : table.Value))
            {
                var saved = Local("collection", source.Type);
                body.Add(Set(saved, source));
                snapshots[use] = op.Name == "keys" || !table.IsMap
                    ? owner.library.CollectionKeys(table, Get(saved))
                    : owner.library.MapValues(table, Get(saved));
                return true;
            }
            // spec: TS-ITERATION-001(40). Spread observes the live
            // table at the items step, before the next argument.
            if (op.Name != "entries" && (use is { Kind: OpKind.Items, Result: not null, Operands: [var inputTable] } && inputTable == cursor ||
                use.Kind == OpKind.Array && use.Parts.Count(p => p.Value == cursor) == 1 &&
                use.Parts.Any(p => p.Value == cursor && p.Kind == PartKind.Spread)))
            {
                var saved = Local("table", source.Type);
                body.Add(Set(saved, source));
                spreadTables[cursor.Id] = op.Name == "keys" || !table.IsMap
                    ? owner.library.CollectionKeys(table, Get(saved))
                    : owner.library.MapValues(table, Get(saved));
                return true;
            }
            if (use is not { Kind: OpKind.ForEach, Name: "of" or "await of" }) return false;
            var held = Local("table", source.Type);
            body.Add(Set(held, source));
            tableLoops[cursor.Id] = (held, table, op.Name);
            return true;
        }

        // Destructuring can run a default that edits the map. Take
        // both fields at the same instant, before either binding runs.
        // spec: CMP-HIL-016(7)
        private bool TakePair(Op op, IrExpression key, IrExpression value, List<IrStatement> turn)
        {
            var region = Program.Walk(op.Regions[0].Body).ToArray();
            var use = region.Where(s => s.Uses.Contains(op.Item!)).ToArray();
            List<Op> removed = [];
            if (use is [{ Kind: OpKind.Items, Item: { } parts } pattern])
            {
                removed.Add(pattern);
                use = region.Where(s => s.Uses.Contains(parts)).ToArray();
            }
            else if (use is [{ Kind: OpKind.Store, Variable: { Kind: VariableKind.Const, IsCaptured: false } v } store])
            {
                if (IsKept(v) || owner.forward.Contains(v)) return false;
                removed.Add(store);
                var loads = region.Where(s => s.Kind == OpKind.Load && s.Variable == v).ToList();
                removed.AddRange(loads);
                HashSet<Operand> names = [new Operand.Named(v), .. loads.Select(load => load.Result!)];
                use = region.Where(s => s.Uses.Any(names.Contains)).ToArray();
                if (use.Any(s => s.Operands.Count == 0 || !names.Contains(s.Operands[0]))) return false;
            }
            // Any other observation needs the array, including identity,
            // a write, a rest binding or passing it to another function.
            if (use.Any(s => s is not ({ Kind: OpKind.ReadAt, Operands: [_, Operand.Constant { Text: "0" or "1" }] }
                or { Kind: OpKind.Read, Name: "0" or "1" or "length" }))) return false;
            var first = Local("key", key.Type);
            var second = Local("value", value.Type);
            turn.Add(Set(first, key));
            turn.Add(Set(second, value));
            foreach (var step in removed) pairReads[step] = null;
            foreach (var read in use)
            {
                var property = read.Kind == OpKind.Read ? read.Name : ((Operand.Constant)read.Operands[1]).Text;
                pairReads[read] = read.Result?.Type.Shape == null && !region.Any(s => s.Uses.Contains(read.Result!)) ? null :
                    property switch { "0" => Get(first), "1" => Get(second), _ => Num(2) };
            }
            return true;
        }

        // spec: CMP-HIL-016(6)
        private void WalkTable(Op op, IrExpression source, Table table, string mode)
        {
            var (leave, next) = (nextLabel++, nextLabel++);
            labels[op.Detail!] = (leave, next);
            var waits = op.Name == "await of";
            var held = Local("collection", source.Type);
            var entry = Local("entry", IrType.Number);
            var last = Local("last", IrType.Number);
            body.Add(Set(held, source));
            body.Add(Set(entry, Num(0)));
            body.Add(Set(last, Num(-1)));
            var key = RuntimeLibrary.CollectionKeyAt(table, Get(held), Get(entry));
            var value = table.IsMap ? RuntimeLibrary.CollectionValueAt(table, Get(held), Get(entry)) : key;
            var end = nextLabel++;
            List<IrStatement> turn = [
                Set(entry, owner.library.CollectionAdvance(table, Get(held), Get(entry), Get(last))),
                IrCode.If(Lt(Get(entry), Num(0)), new IrStatement.BreakTo(end)),
                Set(last, RuntimeLibrary.CollectionOrderAt(Get(held), Get(entry)))
            ];
            if (mode == "entries" && TakePair(op, key, value, turn))
            {
                if (waits) turn.Add(Do(SyncValue(True)));
            }
            else
            {
                // spec: TS-ASSIGN-017(3), TS-PATTERN-021(8).
                // An assignment pattern can describe only the fields
                // it takes. The entry it receives is still a pair.
                var type = TypeOf(op.Item!.Type);
                var item = Local("item", mode == "entries" && !type.IsArray ? IrType.ArrayOf(Any) : type);
                results[op.Item.Id] = Get(item);
                IrExpression current = mode switch
                {
                    "keys" => key,
                    "values" => value,
                    _ when item.Type.IsArray => RuntimeLibrary.EntryPair(item.Type, key, value),
                    _ => throw new NotYetException("a map iteration without a pair type"),
                };
                turn.Add(Set(item, Fit(waits ? SyncValue(current) : current, item.Type)));
            }
            turn.Add(new IrStatement.Labelled(next, Apart(op.Regions[0].Body)));
            var loop = new IrStatement.Labelled(end, [new IrStatement.Loop(True, [.. turn],
                [Set(entry, Add(Get(entry), Num(1)))])]);
            FinishLoop(loop, leave, waits);
        }
    }
}
