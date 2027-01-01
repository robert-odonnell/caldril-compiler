using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private int? revivedArrays;
    private bool? mayRevive;
    private bool MayRevive => mayRevive ??= AllOps.Any(p =>
        p.Op is { Kind: OpKind.Global, Name: "JSON.parse" or "globalThis.JSON.parse" } or
            { Kind: OpKind.Read, Name: "parse" } or
            { Target: Target.Library { Name: "JSON.parse" or "globalThis.JSON.parse" }, Parts.Count: > 1 });

    private IrExpression.GetField RevivedArrays() => WeakTable(ref revivedArrays, "<>revived");

    private sealed partial class FunctionLowering
    {
        // spec: TS-JSON-001(46). A deleted index and an index holding
        // undefined read alike. Only the former is absent from own keys.
        private IrStatement[] MarkHole(IrExpression holder, IrExpression index)
        {
            var lib = owner.library;
            var holes = lib.SetOf(IrType.Number);
            var array = Fit(holder, IrType.Object);
            var saved = Local("holes", Any);
            return [
                Set(saved, RuntimeLibrary.WeakEntry(owner.RevivedArrays(), array)),
                IrCode.If(new IrExpression.IsNull(Get(saved)),
                    Set(saved, Fit(lib.CollectionNew(holes), Any)),
                    Do(RuntimeLibrary.WeakEntrySet(owner.RevivedArrays(), array, Get(saved)))),
                Do(lib.CollectionAdd(holes, new IrExpression.Narrow(Get(saved), holes.Type), index)),
            ];
        }

        private IrExpression JsonPresent(IrExpression holder, IrExpression index)
        {
            if (!owner.MayRevive) return True;
            var saved = Local("holes", Any);
            var holes = owner.library.SetOf(IrType.Number);
            var entry = RuntimeLibrary.WeakEntry(owner.RevivedArrays(), Fit(holder, IrType.Object));
            return new IrExpression.Let(saved, entry, Or(new IrExpression.IsNull(Get(saved)),
                Not(owner.library.CollectionHas(holes, new IrExpression.Narrow(Get(saved), holes.Type), index))));
        }

        private void JsonWritten(IrExpression holder, IrExpression index)
        {
            if (!owner.MayRevive || holder.Type.ElementType() != Any) return;
            var saved = Local("holes", Any);
            var holes = owner.library.SetOf(IrType.Number);
            body.Add(Set(saved, RuntimeLibrary.WeakEntry(owner.RevivedArrays(), Fit(holder, IrType.Object))));
            body.Add(IrCode.If(Not(new IrExpression.IsNull(Get(saved))),
                Do(owner.library.CollectionDelete(holes, new IrExpression.Narrow(Get(saved), holes.Type), index))));
        }

        // spec: TS-JSON-001(46), TS-ARRAY-001(8). Transform the old set
        // after a successful mutation. Reading a snapshot matters for
        // overlapping copies and for holes moved onto other holes.
        private IrExpression MoveHoles(string method, IrExpression array, IrExpression mutation,
            IrExpression? start = null, IrExpression? end = null, IrExpression? target = null)
        {
            if (!owner.MayRevive || array.Type.ElementType() != Any) return mutation;
            var lib = owner.library;
            var holes = lib.SetOf(IrType.Number);
            var table = owner.RevivedArrays();
            var key = Fit(array, IrType.Object);
            var saved = Local("holes", Any);
            var size = Local("length", IrType.Number);
            var result = Local("result", mutation.Type == IrType.Void ? Any : mutation.Type);
            var positions = Local("positions", IrType.ArrayOf(IrType.Number));
            var at = Local("index", IrType.Number);
            var index = At(Get(positions), Get(at));
            var old = new IrExpression.Narrow(Get(saved), holes.Type);
            var next = Local("moved", holes.Type);
            IrStatement Keep(IrExpression i) => Do(lib.CollectionAdd(holes, Get(next), i));
            List<IrStatement> update = [Set(next, lib.CollectionNew(holes)), Set(at, Num(0))];
            IrExpression Bound(IrExpression value)
            {
                var position = Local("bound", IrType.Number);
                update.Add(Set(position, value));
                update.AddRange(RuntimeLibrary.Clamp(position, size));
                return Get(position);
            }

            var delta = Sub(Length(array), Get(size));
            var last = Sub(Get(size), Num(1));
            IrStatement[] move;
            switch (method)
            {
                case "reverse": move = [Keep(Sub(last, index))]; break;
                case "length": move = [IrCode.If(Lt(index, Length(array)), Keep(index))]; break;
                case "pop": move = [IrCode.If(Lt(index, last), Keep(index))]; break;
                case "shift": move = [IrCode.If(Gt(index, Num(0)), Keep(Sub(index, Num(1))))]; break;
                case "unshift": move = [Keep(Add(index, delta))]; break;
                case "sort":
                    // Comparator sort already puts undefined last. Holes
                    // follow all explicit undefined entries.
                    move = [Keep(Sub(last, Get(at)))];
                    break;
                case "fill":
                    var first = Bound(start!);
                    var stop = Bound(end!);
                    move = [IrCode.If(Or(Lt(index, first), Ge(index, stop)), Keep(index))];
                    break;
                case "copyWithin":
                    var from = Bound(start!);
                    var until = Bound(end!);
                    var to = Bound(target!);
                    var destination = Add(to, Sub(index, from));
                    move = [
                        IrCode.If(Or(Lt(index, to), Ge(index, Add(to, Sub(until, from)))), Keep(index)),
                        IrCode.If(And(And(Ge(index, from), Lt(index, until)), Lt(destination, Get(size))), Keep(destination)),
                    ];
                    break;
                case "splice":
                    var begin = Bound(start!);
                    var offset = Sub(index, begin);
                    move = [IfElse(Lt(index, begin), [Keep(index)],
                        [IfElse(Lt(offset, Length(Get(result))), [.. MarkHole(Get(result), offset)], [Keep(Add(index, delta))])])];
                    break;
                default: throw new InvalidOperationException(method);
            }
            update.Add(While(Lt(Get(at), Length(Get(positions))), [.. move, Set(at, Add(Get(at), Num(1)))]));
            update.Add(Do(RuntimeLibrary.WeakEntrySet(table, key, Fit(Get(next), Any))));
            var tracked = Not(new IrExpression.IsNull(Get(saved)));
            return new IrExpression.Sequence([
                Set(saved, RuntimeLibrary.WeakEntry(table, key)), Set(size, Length(array)),
                IrCode.If(tracked, Set(positions, lib.CollectionKeys(holes, old))),
                Set(result, mutation.Type == IrType.Void ? BoxResult(mutation) : mutation), IrCode.If(tracked, [.. update]),
            ], Get(result));
        }
    }
}
