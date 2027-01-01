using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: VM-FIBER-006(3)
        // Snapshot before returning. A plain value participates as an already settled task.
        private IrExpression PromiseGroup(Op op, string name)
        {
            var result = TypeOf(op.Result!.Type);
            if (result.Kind != IrTypeKind.Task || Arguments(op) is not [var items])
                throw new NotYetException(name + " with these arguments");
            var like = op.Parts is [var input] && input.Value.TypeOf.Shape?.Value.Arms.Any(t => t switch
            {
                Caldril.Shapes.Sequence seq => seq.Item.Arms.Any(Hil.HilShapes.IsPromiseLike),
                Hil.HilShapes.Builtin { Arguments: [var item, ..] } => item.Arms.Any(Hil.HilShapes.IsPromiseLike),
                _ => Hil.HilShapes.IsIterable(t) && owner.HasPromiseLikes,
            }) == true;
            return PromiseGroup(name, result, items, like);
        }

        private IrExpression PromiseGroup(string name, IrType result, IrExpression items, bool like)
        {
            if (items.Type == IrType.String) items = Collect(items, IrType.ArrayOf(IrType.String));
            if (owner.TableOf(items.Type) is { IsMap: false, IsWeak: false } set)
            {
                var keys = Local("keys", IrType.ArrayOf(set.Key));
                body.Add(Set(keys, owner.library.CollectionKeys(set, items)));
                items = Get(keys);
            }
            if (items.Type.IsNullable) throw new NotYetException(name + " of another iterable");
            var all = name == "Promise.all";
            var settled = name == "Promise.allSettled";
            var output = result.TaskResult();
            if (all && !output.IsArray) throw new NotYetException("Promise.all without an array result");
            var task = settled ? owner.Promise(Any) : all ? owner.Promise(output.ElementType()) : result;
            var lib = owner.library;
            if (like || !all || !items.Type.IsArray)
            {
                if (!items.Type.IsArray && items.Type.Kind is not (IrTypeKind.Shape or IrTypeKind.Class or IrTypeKind.Object))
                    throw new NotYetException(name + " of another iterable");
                return Combine(name, items, result, task, like);
            }
            if (items.Type.ElementType() == task)
                return lib.PromiseAllSnapshot(lib.ArrayCopy(items));
            var list = Local("inputs", IrType.ArrayOf(task));
            var i = Local("index", IrType.Number);
            var input = Local("input", items.Type.ElementType());
            var next = GroupInput(Get(input), task);
            body.Add(Set(list, ArrayOf(task)));
            body.Add(Set(i, Num(0)));
            body.Add(While(Lt(Get(i), Length(items)), Set(input, At(items, Get(i))),
                Do(new IrExpression.ArrayAppend(Get(list), ArrayOf(task, next))), Set(i, Add(Get(i), Num(1)))));
            return lib.PromiseAllSnapshot(Get(list));
        }

        private IrExpression GroupInput(IrExpression x, IrType task) =>
            ResolvePromise("Promise.resolve", task, [x]);

        // spec: TS-ASYNC-005(21), TS-ASYNC-008(12)
        // Register each reaction before requesting the next value. If the
        // iterator throws, previous inputs are still observed.
        // spec: CMP-HIL-021(7)
        private IrExpression Combine(string name, IrExpression inputs, IrType task, IrType itemTask, bool like)
        {
            var result = Local("result", task);
            var claim = Local("settlement", IrType.Settlement);
            body.Add(Set(result, new IrExpression.PendingTask(task, claim)));
            IrLocal? buffer = null, count = null;
            if (name != "Promise.race")
            {
                if (name == "Promise.allSettled" && (!task.TaskResult().IsArray ||
                    task.TaskResult().ElementType().Kind != IrTypeKind.Object))
                    throw new NotYetException("a settled record without a shared carrier");
                buffer = Local("outcomes", IrType.ArrayOf(Any));
                count = Local("count", IrType.ArrayOf(IrType.Number));
                body.Add(Set(buffer, ArrayOf(Any)));
                body.Add(Set(count, ArrayOf(IrType.Number, Num(0))));
            }
            var outer = body;
            body = [];
            VisitInput(inputs, (x, i) =>
            {
                var source = ResolvePromise("Promise.resolve", itemTask, [x], like);
                var call = Observe(name, source, result, claim, i, buffer, count);
                return buffer is null ? call : new IrExpression.Sequence(
                    [Do(new IrExpression.ArrayAppend(Get(buffer), ArrayOf(Any, new IrExpression.Null(Any))))], call);
            });
            if (count != null)
            {
                var length = Length(Get(buffer!));
                body.Add(Store(Get(count), Num(0), length));
                body.Add(IrCode.If(Eq(length, Num(0)), IrCode.If(new IrExpression.ClaimTask(Get(result), Get(claim)),
                    name == "Promise.any" ? RejectAll(Get(result), Get(claim), Get(buffer!)) :
                    Do(new IrExpression.SettleTask(Get(result), Get(claim), ArrayOf(task.TaskResult().ElementType()), false)))));
            }
            outer.Add(new IrStatement.Try([.. body], new IrCatch(null,
                [IrCode.If(new IrExpression.ClaimTask(Get(result), Get(claim)),
                    Do(new IrExpression.SettleTask(Get(result), Get(claim), null, true)))]), null));
            body = outer;
            return Get(result);
        }

        // Keep results by input index. Only the winning reaction can claim the result.
        private IrExpression Observe(string name, IrExpression input, IrLocal result, IrLocal claim,
            IrExpression i, IrLocal? buffer, IrLocal? count)
        {
            var task = result.Type;
            var worker = new FunctionLowering(owner, function) { here = here };
            var source = Get(worker.Local("source", input.Type));
            var target = Get(worker.Local("target", task));
            var seal = Get(worker.Local("seal", IrType.Settlement));
            List<IrExpression> args = [input, Get(result), Get(claim)];
            var any = name == "Promise.any";
            var settled = name == "Promise.allSettled";
            IrExpression? index = null, values = null, remaining = null;
            if (buffer != null && count != null)
            {
                args.AddRange([i, Get(buffer), Get(count)]);
                index = Get(worker.Local("index", i.Type));
                values = Get(worker.Local("outcomes", buffer.Type));
                remaining = Get(worker.Local("count", count.Type));
            }
            var join = new IrExpression.Await(source);
            var value = join.Type == IrType.Void ? null : worker.Local("value", join.Type);
            worker.caught = worker.Local("caught", IrType.Of(owner.ErrorClass("Error")));
            IrStatement Win(IrExpression? item, bool failed = false) => IrCode.If(new IrExpression.ClaimTask(target, seal),
                Do(new IrExpression.SettleTask(target, seal, item, failed)));
            ImmutableArray<IrStatement> Record(IrExpression item)
            {
                var left = At(remaining!, Num(0));
                IrStatement last = any ? IrCode.If(new IrExpression.ClaimTask(target, seal), worker.RejectAll(target, seal, values!))
                    : Win(worker.OutcomeArray(values!, task.TaskResult()));
                return [Store(values!, index!, item), Store(remaining!, Num(0), Sub(left, Num(1))), IrCode.If(Eq(left, Num(0)), last)];
            }
            var end = new IrStatement.Return(null);
            ImmutableArray<IrStatement> failure = any ? Record(worker.Caught()) :
                settled ? Record(worker.Outcome(false, worker.Caught())) : [Win(null, true)];
            worker.body.Add(IrCode.If(new IrExpression.ForwardFault(target, seal, Claimed: false), end));
            worker.body.Add(new IrStatement.Try([value == null ? Do(join) : Set(value, join)],
                new IrCatch(null, worker.caught, [.. failure, end]), null));
            if (settled) worker.body.AddRange(Record(worker.Outcome(true, Get(value!))));
            else if (name == "Promise.all")
                worker.body.AddRange(Record(value == null ? new IrExpression.Null(Any) : worker.Fit(Get(value), Any)));
            else worker.body.Add(Win(value == null ? null : Get(value)));
            worker.body.Add(end);
            return worker.Helper(name, owner.Promise(IrType.Void), [.. args], true);
        }

        private IrStatement.Try RejectAll(IrExpression target, IrExpression seal, IrExpression reasons)
        {
            var message = Text("All promises were rejected");
            var error = new IrExpression.New(owner.ErrorClass("AggregateError"), null,
                [message, Text("AggregateError"), new IrExpression.Null(Any), False, reasons]);
            return new IrStatement.Try([new IrStatement.Throw(message, error)],
                new IrCatch(null, [Do(new IrExpression.SettleTask(target, seal, null, true))]), null);
        }

        private IrExpression Outcome(bool fulfilled, IrExpression item)
        {
            var slot = owner.classes.Count;
            owner.literals.Add(slot);
            owner.classes.Add(new IrClass("<>outcome" + slot, null, [new("status", IrType.String),
                new(fulfilled ? "value" : "reason", Any)], []) { IsLiteral = true });
            return Fit(new IrExpression.New(slot, null, [Text(fulfilled ? "fulfilled" : "rejected"), Fit(item, Any)]), Any);
        }

        private IrExpression OutcomeArray(IrExpression values, IrType array)
        {
            if (values.Type == array) return values;
            var result = Local("filled", array);
            var i = Local("i", IrType.Number);
            var element = array.ElementType();
            return new IrExpression.Sequence([Set(result, ArrayOf(element)), Set(i, Num(0)),
                While(Lt(Get(i), Length(values)), Do(new IrExpression.ArrayAppend(Get(result),
                    ArrayOf(element, Fit(At(values, Get(i)), element)))), Set(i, Add(Get(i), Num(1))))], Get(result));
        }
    }
}
