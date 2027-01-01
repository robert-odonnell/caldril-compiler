using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Library;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        private readonly Dictionary<int, (IrLocal Source, string Mode)> indexedLoops = [];

        // spec: TS-ITERATION-001(40). Only a cursor consumed directly by
        // one loop can keep its position in the loop's index variable.
        private bool IndexedLoop(Op op, string name)
        {
            if (name is not ("keys" or "values" or "entries" or "[iterator]") ||
                op.Parts.Count != 0 || op.Operands is not [var operand] || op.Result is not { } cursor ||
                owner.Consumers(function, cursor) is not
                    [{ Kind: OpKind.ForEach, Name: "of" or "await of", Operands: [var input] }] || input != cursor)
                return false;
            var source = Receiver(operand);
            if (!source.Type.IsArray && source.Type != IrType.String) return false;
            var saved = Local("source", source.Type);
            body.Add(Set(saved, source));
            indexedLoops.Add(cursor.Id, (saved, name == "[iterator]" ? "values" : name));
            return true;
        }

        // spec: TS-ITERATION-007(11). Read a string point once. Its
        // width survives a continue and an await in the loop body.
        private void WalkIndexed(Op op, IrExpression source, string mode, ByteViewKind? bytes = null)
        {
            var (leave, next) = (nextLabel++, nextLabel++);
            labels[op.Detail!] = (leave, next);
            var waits = op.Name == "await of";
            var index = Local("index", IrType.Number);
            var list = Local("iterated", source.Type);
            body.Add(Set(list, source));
            body.Add(Set(index, Num(0)));
            var i = Get(index);
            var data = Get(list);
            var length = mode == "providers" ? ProviderMethod(data, "Providers", "count") :
                bytes != null ? ByteSize(data) : source.Type.IsArray ? Length(data) : TextOperation("length", data);
            List<IrStatement> turn = [];
            IrExpression width = Num(1);
            IrExpression value;
            if (source.Type == IrType.String && !waits && mode == "values" && TakeCodePoint(op, data, i, turn) is { } code)
            {
                turn.Add(new IrStatement.Labelled(next, Apart(op.Regions[0].Body)));
                width = Cond(Gt(code, Num(0xffff)), Num(2), Num(1));
                FinishLoop(new IrStatement.Loop(Lt(i, length), [.. turn], [Set(index, Add(i, width))]), leave, false);
                return;
            }
            // spec: TS-TOKEN-010(7). Providers expose their items
            // by position. No iterator method exists on the list.
            if (mode == "providers") value = ProviderMethod(data, "Providers", "at", i);
            else if (bytes is { } kind) value = ByteRead(data, kind, i);
            else if (source.Type.IsArray) value = At(data, i);
            else
            {
                var point = Local("point", IrType.String);
                turn.Add(Set(point, TextOperation("point", data, i)));
                value = Get(point);
                width = TextOperation("length", value);
            }
            if (mode == "entries" && TakePair(op, i, value, turn))
            {
                if (waits) turn.Add(Do(SyncValue(True)));
            }
            else
            {
                var item = mode switch
                {
                    "keys" => i,
                    "entries" when TypeOf(op.Item!.Type) is { IsArray: true } pair => RuntimeLibrary.EntryPair(pair, i, value),
                    "values" or "providers" => value,
                    _ => throw new NotYetException("an array iteration without a pair type"),
                };
                if (waits) item = SyncValue(item);
                var held = Local("item", LoopItem(op, item.Type));
                results[op.Item!.Id] = Get(held);
                turn.Add(Set(held, Fit(item, held.Type)));
            }
            turn.Add(new IrStatement.Labelled(next, Apart(op.Regions[0].Body)));
            var loop = new IrStatement.Loop(Lt(i, length), [.. turn], [Set(index, Add(i, width))]);
            FinishLoop(loop, leave, waits);
        }
    }
}
