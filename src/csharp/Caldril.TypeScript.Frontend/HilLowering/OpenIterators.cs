using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.Rmod;
using Caldril.Shapes;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Frontend.Library;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private enum IteratorUse { Iterate, Await, ArrayFrom, Test }
    private readonly Dictionary<IteratorUse, int> iteratorReaders = [];

    private sealed partial class FunctionLowering
    {
        // spec: TS-ITERATION-006(18). An Iterable keeps its original
        // object. Open a fresh cursor only when iteration starts.
        private IrExpression OpenSource(IrExpression source, bool waits = false) =>
            ReadIterator(source, waits ? IteratorUse.Await : IteratorUse.Iterate);

        private IrExpression IsIterableSource(IrExpression source) => ReadIterator(source, IteratorUse.Test);

        private IrType ReaderResult(IteratorUse use) => use switch
        {
            IteratorUse.Await => owner.StreamSource(),
            IteratorUse.Test => IrType.Boolean,
            _ => Any,
        };

        private IrExpression ReadIterator(IrExpression source, IteratorUse use)
        {
            if (!owner.iteratorReaders.TryGetValue(use, out var id))
                owner.iteratorReaders[use] = id = owner.Reserve();
            owner.KeySlot(KeyAction.Bind, here, out _);
            owner.KeySlot(KeyAction.Read, here, out _);
            return IrCode.Call(id, ReaderResult(use), Fit(source, Any));
        }

        internal IrFunction OpenSourceReader(IteratorUse use)
        {
            var source = Get(Local("source", Any));
            var waits = use == IteratorUse.Await;
            var test = use == IteratorUse.Test;
            var result = ReaderResult(use);
            IrStatement Give(IrExpression value, bool async = false) => Return(test ? True : waits ?
                new IrExpression.New(result.Index, null, [Fit(value, Any), async ? True : False]) : Fit(value, Any));
            body.Add(IrCode.If(new IrExpression.HasType(source, owner.Iterator()), Give(source)));
            if (waits) body.Add(IrCode.If(new IrExpression.HasType(source, owner.AsyncIterator()), Give(source, true)));
            var text = Is(source, IrTypeOfKind.String);
            body.Add(IrCode.If(text, Give(Cursor(new IrExpression.Narrow(source, IrType.String), "values", IrType.String))));
            var array = new IrExpression.Narrow(source, IrType.Object);
            body.Add(IrCode.If(Intrinsic(IntrinsicId.IsArray, IrType.Boolean, source),
                Give(Cursor(array, "array", Any))));
            // spec: TS-REGEXP-010(2). A match keeps its metadata but
            // iterates over captures, including any missing groups.
            if (owner.patterns.TryGetValue(true, out var matchId))
            {
                var match = IrType.Of(matchId);
                body.Add(IrCode.If(new IrExpression.HasType(source, match),
                    Give(Cursor(new IrExpression.Narrow(source, match), "values", IrType.String.OrNull()))));
            }
            if (owner.indicesClass >= 0)
            {
                var pairs = IrType.Of(owner.indicesClass);
                var items = IndexPairs(new IrExpression.Narrow(source, pairs));
                body.Add(IrCode.If(new IrExpression.HasType(source, pairs), Give(Cursor(items, "values", items.Type.ElementType()))));
            }
            foreach (var (kind, type) in owner.byteTypes.Where(kv => kv.Key.IsTypedArray()).ToArray())
                body.Add(IrCode.If(new IrExpression.HasType(source, type),
                    Give(Cursor(new IrExpression.Narrow(source, type), "values", ByteItem(kind)))));
            for (int i = 0; i < owner.applications.Count; ++i)
            {
                var type = IrType.ConstructedOf(i);
                if (owner.ContainsParameter(type) || owner.TableOf(type) is not { IsWeak: false } table) continue;
                var collection = new IrExpression.Narrow(source, type);
                var cursor = Cursor(collection, table.IsMap ? "entries" : "values",
                    table.IsMap ? IrType.ArrayOf(Any) : table.Key);
                // A dictionary shares Map storage but has no iterator.
                if (table.IsMap && table.Key == IrType.String && use is IteratorUse.ArrayFrom or IteratorUse.Test)
                    body.Add(IrCode.If(And(new IrExpression.HasType(source, type), Caldril.TypeScript.Runtime.RuntimeLibrary.IsDictionary(collection)),
                        Return(test ? False : new IrExpression.Null(Any))));
                body.Add(IrCode.If(new IrExpression.HasType(source, type), Give(cursor)));
            }
            if (waits)
            {
                var later = BindMethod(BindSymbol(source, "Symbol.asyncIterator"));
                body.Add(IrCode.If(Not(new IrExpression.IsNull(Get(later))), Give(CallBound(later), true)));
            }
            // spec: TS-ARRAY-012(7). Only absence of the method selects
            // numbered items. Bind once so a getter cannot run twice.
            if (test || use == IteratorUse.ArrayFrom)
            {
                owner.KeySlot(KeyAction.Bind, here, out var shape);
                body.Add(IrCode.If(Not(new IrExpression.HasType(source, shape)),
                    Return(test ? False : new IrExpression.Null(Any))));
            }
            var open = BindMethod(BindSymbol(source, "Symbol.iterator"));
            var absent = new IrExpression.IsNull(Get(open));
            if (test) body.Add(Return(Not(absent)));
            else if (use == IteratorUse.ArrayFrom)
            {
                body.Add(IrCode.If(absent, Return(new IrExpression.Null(Any))));
                var cursor = Local("iterator", Any);
                body.Add(Set(cursor, CallBound(open)));
                body.Add(IrCode.If(new IrExpression.IsNull(Get(cursor)),
                    owner.TypeError(Text("Iterator method did not return an object"))));
                body.Add(Return(Get(cursor)));
            }
            else body.Add(Give(CallBound(open)));
            var name = use switch
            {
                IteratorUse.Await => "<>openAsync",
                IteratorUse.Test => "<>isIterable",
                IteratorUse.ArrayFrom => "<>openArrayFrom",
                _ => "<>open",
            };
            return new IrFunction(name, IrFunctionKind.Free, null, 1, [.. locals], result, [.. body]);
        }

        private IrLocal BindMethod(IrExpression bind)
        {
            var method = Local("method", Any);
            body.Add(Set(method, bind));
            return method;
        }

        private IrExpression OpenNext(IrExpression iterator)
        {
            var builtin = new IrExpression.HasType(iterator, owner.Iterator());
            var next = Local("next", Any);
            body.Add(IrCode.If(Not(builtin), Set(next, KeyCall(KeyAction.Bind, iterator, Text("next")))));
            var step = Resume(new IrExpression.Narrow(iterator, owner.Iterator()), 0, new IrExpression.Null(Any));
            return Cond(builtin, Fit(step, Any), CallBound(next));
        }

        private IrExpression OpenEnd(IrExpression iterator)
        {
            var builtin = new IrExpression.HasType(iterator, owner.Iterator());
            var method = Local("return", Any);
            var step = Resume(new IrExpression.Narrow(iterator, owner.Iterator()), 1, new IrExpression.Null(Any));
            return Cond(builtin, Fit(step, Any),
                new IrExpression.Let(method, KeyCall(KeyAction.Bind, iterator, Text("return")),
                    Cond(new IrExpression.IsNull(Get(method)), Fit(new IrExpression.New(owner.StepType().Index, null,
                        [True, new IrExpression.Null(Any)]), Any), CallBound(method))));
        }

        private IrExpression OpenStep(IrExpression step, string name)
        {
            var type = owner.StepType();
            var field = new IrExpression.GetField(new IrExpression.Narrow(step, type), name == "done" ? 0 : 1,
                name == "done" ? IrType.Boolean : Any);
            return Cond(new IrExpression.HasType(step, type), Fit(field, Any), KeyCall(KeyAction.Read, step, Text(name)));
        }
    }
}
