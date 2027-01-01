using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.Rmod;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;
using Table = Caldril.TypeScript.Runtime.RuntimeLibrary.Collection;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // A Map and a dictionary share storage. Only the former is iterable.
        private void CheckMap(IrExpression input)
        {
            body.Add(IrCode.If(RuntimeLibrary.IsDictionary(input),
                new IrStatement.Trap(TrapCode.TypeMismatch, $"{here}: expected an iterable Map")));
        }

        // spec: TS-PATTERN-005(2). Match the mixed tuple storage in ArraySlot.
        private static IrType Pair(Table table) => IrType.ArrayOf(table.Key == table.Value ? table.Key : Any);

        // spec: TS-ARRAY-012(5)
        // The runtime advances the live collection after each callback.
        private IrExpression MapCollection(IrExpression input, Table table, IrExpression mapper, IrType result, IrExpression? thisArg)
        {
            if (table.IsMap) CheckMap(input);
            var item = table.IsMap ? Pair(table) : table.Key;
            var callback = ArrayCallback(mapper, [item, IrType.Number], result, thisArg: thisArg);
            return owner.library.CollectionProject(table, input, callback, table.IsMap ? "entries" : "keys", item);
        }

        private bool LengthOnly(IrExpression input) =>
            input.Type is { Kind: IrTypeKind.Class, IsNullable: false } &&
            owner.classes[input.Type.Index] is { IsLiteral: true, Fields: [{ Name: "length", Type: var lengthType }] } &&
            lengthType == IrType.Number;

        private IrExpression MapCursor(IrExpression source, IrExpression? mapper, IrType element, IrExpression? thisArg = null, bool arrayLike = false)
        {
            var items = Local("mapped", IrType.ArrayOf(element));
            var fn = mapper == null ? null : ArrayCallback(mapper, [Any, IrType.Number], element, thisArg: thisArg).Function;
            body.Add(Set(items, ArrayOf(element)));
            VisitInput(source, (item, i) => new IrExpression.ArrayAppend(Get(items),
                ArrayOf(element, fn == null ? Fit(item, element) : Apply(fn, [item, i]))), arrayLike);
            return Get(items);
        }

        // Read one item at a time. A callback can change the next item.
        private void VisitInput(IrExpression source, Func<IrExpression, IrExpression, IrExpression> visit, bool arrayLike = false)
        {
            var held = Local("source", source.Type);
            var i = Local("index", IrType.Number);
            body.Add(Set(held, source));
            body.Add(Set(i, Num(0)));
            var advance = Set(i, Add(Get(i), Num(1)));
            if (source.Type.IsArray && !source.Type.IsNullable)
            {
                body.Add(While(Lt(Get(i), Length(Get(held))), Do(visit(At(Get(held), Get(i)), Get(i))), advance));
                return;
            }
            // spec: TS-ARRAY-012(7), TS-ASYNC-005(21)
            // A failed step leaves the iterator alone. A failed visit closes
            // it, and the original exception wins even when return throws.
            var asynchronous = false;
            var opened = arrayLike ? ReadIterator(Get(held), IteratorUse.ArrayFrom) :
                OpenIteration(Get(held), false, out asynchronous);
            if (asynchronous) throw new NotYetException("synchronous consumption of an async generator");
            var cursor = Local("iterator", opened.Type);
            body.Add(Set(cursor, opened));
            var outer = body;
            if (arrayLike) body = [];
            var next = NextItem(Get(cursor), false);
            var step = Local("step", next.Type);
            var end = nextLabel++;
            var flag = StepMember(Get(step), "done");
            var done = Local("done", flag.Type);
            var value = StepMember(Get(step), "value");
            var item = Local("item", value.Type);
            IrStatement take = Do(visit(Get(item), Get(i)));
            if (EndIteration(Get(cursor), false) is { } close)
            {
                var failed = Local("closing", IrType.Boolean);
                var cleanup = new IrStatement.Try([Do(close)], new IrCatch(null, []), null);
                take = Protected([Set(failed, True), take, Set(failed, False)], null,
                    [IrCode.If(Get(failed), cleanup)]);
            }
            body.Add(new IrStatement.Labelled(end, [While(True,
                Set(step, next), Set(done, flag), IrCode.If(Truth(Get(done)), new IrStatement.BreakTo(end)),
                Set(item, value), take, advance)]));
            if (arrayLike)
            {
                // spec: TS-ARRAY-012(7). Read length only on a protocol
                // miss. Later entries can change during each callback.
                var iterate = body;
                body = [];
                var input = Fit(Get(held), Any);
                var length = NumberedLength(input);
                var read = OpenProperty(KeyAction.Read, input, NumberText(Get(i)));
                body.Add(While(Lt(Get(i), length), Do(visit(read, Get(i))), advance));
                outer.Add(IfElse(new IrExpression.IsNull(Get(cursor)), [.. body], [.. iterate]));
                body = outer;
            }
        }

        // spec: TS-RECORD-003(3)
        // A fresh dictionary keeps a key's first position through overwrites.
        private IrExpression FromEntries(Op op, IrExpression source)
        {
            if (owner.TableOf(source.Type) is { IsMap: true, IsWeak: false } map)
            {
                CheckMap(source);
                source = owner.library.MapEntries(map, source, Pair(map));
            }
            var result = EntryStorage(op.Result!);
            var table = result.Kind == IrTypeKind.Object ? owner.library.MapOf(IrType.String, Any) : owner.TableOf(result);
            if (table is not { IsMap: true, IsWeak: false } || table.Key != IrType.String)
                throw new NotYetException("Object.fromEntries without a dictionary result");
            var made = Local("dictionary", table.Type);
            body.Add(Set(made, owner.library.CollectionNew(table, true)));
            VisitInput(source, (item, _) =>
            {
                var row = Local("row", IrType.Object);
                IrExpression Slot(int index) => Cond(Gt(Length(Get(row)), Num(index)),
                    new IrExpression.ArrayGetObject(Get(row), Num(index)), new IrExpression.Null(Any));
                var key = TextOf(Slot(0));
                var value = Fit(Slot(1), table.Value);
                return new IrExpression.Let(row, Fit(item, IrType.Object),
                    Cond(Intrinsic(IntrinsicId.IsArray, IrType.Boolean, Fit(Get(row), Any)),
                        owner.library.MapSet(table, Get(made), key, value),
                        new IrExpression.Trap(table.Type, TrapCode.TypeMismatch, $"{here}: expected an entry pair")));
            });
            return Get(made);
        }
    }
}
