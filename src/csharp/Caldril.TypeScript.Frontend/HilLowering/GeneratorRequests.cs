using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-ITERATION-004(14), VM-FIBER-006(5)
    // Each request owns its result promise. Keep the head linked until
    // it settles, so a call from inside the generator queues behind it.
    private IrType requestType;
    private IrType queueType;
    private int? drainReaction;

    private IrType DrainType() => Signature([queueType], Promise(IrType.Void));

    private IrType AsyncIterator()
    {
        if (asyncIterator is { } known) return known;
        var reply = Promise(StepType());
        requestType = IrType.Of(classes.Count);
        classes.Add(new("<>request", null, [new("operation", IrType.Number), new("value", Any),
            new("result", reply), new("seal", IrType.Settlement), new("next", requestType.OrNull())], []));
        queueType = IrType.Of(classes.Count);
        classes.Add(new("<>queue", null, [new("head", requestType.OrNull()), new("tail", requestType.OrNull())], []));
        var result = IrType.Of(classes.Count);
        classes.Add(new("<>stream", null, [new("drain", DrainType()), new("queue", queueType)], []));
        asyncIterator = result;
        return result;
    }

    private sealed partial class FunctionLowering
    {
        // spec: CMP-HIL-018(6)
        private IrExpression.Sequence Request(IrExpression source, IrExpression operation, IrExpression argument)
        {
            var it = Local("stream", source.Type);
            var args = Local("input", Any);
            var task = Local("reply", owner.Promise(owner.StepType()));
            var seal = Local("seal", IrType.Settlement);
            var item = Local("request", owner.requestType);
            var link = owner.requestType.OrNull();
            var queue = new IrExpression.GetField(Get(it), 1, owner.queueType);
            var tail = new IrExpression.GetField(queue, 1, link);
            var slot = new IrExpression.GetField(Get(it), 0, owner.DrainType());
            var put = new IrStatement.SetField(queue, 1, Fit(Get(item), link));
            return new([
                Set(it, source), Set(args, Fit(argument, Any)),
                Set(task, new IrExpression.PendingTask(task.Type, seal)),
                Set(item, new IrExpression.New(item.Type.Index, null,
                    [operation, Get(args), Get(task), Get(seal), new IrExpression.Null(link)])),
                IfElse(new IrExpression.IsNull(tail),
                    [new IrStatement.SetField(queue, 0, Fit(Get(item), link)), put, StartDrain(slot, queue)],
                    [new IrStatement.SetField(new IrExpression.Narrow(tail, item.Type), 4, Fit(Get(item), link)), put])
            ], Get(task));
        }

        // spec: VM-FIBER-006(5). A private error bypasses every guest catch
        // and ends the worker. Forward its original report to the request
        // still at the head and resume any later requests on the same queue.
        private IrStatement StartDrain(IrExpression drain, IrExpression queue)
        {
            var task = owner.Promise(IrType.Void);
            IrStatement Start(int index, IrExpression job, IrExpression requests) =>
                Do(IrCode.Call(index, task, new IrExpression.CallValue(job, [requests], task), job, requests));

            if (owner.drainReaction is { } existing) return Start(existing, drain, queue);
            var reaction = owner.Reserve();
            owner.drainReaction = reaction;
            var forward = new IrFunctionBuilder("<>forwardDrain", task);
            _ = forward.Parameter("source", task);
            var job = Get(forward.Parameter("drain", drain.Type));
            var requests = Get(forward.Parameter("queue", queue.Type));
            var item = forward.Local("request", owner.requestType);
            var link = item.Type.OrNull();
            var head = new IrExpression.GetField(requests, 0, link);
            var next = new IrExpression.GetField(Get(item), 4, link);
            var reply = new IrExpression.GetField(Get(item), 2, owner.Promise(owner.StepType()));
            var authority = new IrExpression.GetField(Get(item), 3, IrType.Settlement);
            owner.functions[reaction] = forward.Build(
                IrCode.If(new IrExpression.IsNull(head), new IrStatement.Return(null)),
                Set(item, new IrExpression.Narrow(head, item.Type)),
                IrCode.If(new IrExpression.ForwardFault(reply, authority, Claimed: false),
                    new IrStatement.SetField(requests, 0, next),
                    IfElse(new IrExpression.IsNull(next), [new IrStatement.SetField(requests, 1, new IrExpression.Null(link))],
                        [Start(reaction, job, requests)])),
                new IrStatement.Return(null)) with { IsAsync = true, IsReaction = true };
            return Start(reaction, drain, queue);
        }

        // spec: CMP-HIL-018(6). Operation 3 carries a deferred return. A
        // rejection resumes at the suspended yield as a throw.
        private void PrepareReturn(List<IrStatement> dispatch, IrLocal operation, IrLocal input)
        {
            caught = Local("rejection", IrType.Of(owner.ErrorClass("Error")));
            var failure = new IrCatch(null, caught, [Set(operation, Num(2)), Set(input, Caught())]);
            caught = null;
            var deferred = Fit(Get(input), owner.Signature([], Any));
            dispatch.Insert(0, IrCode.If(Eq(Get(operation), Num(3)),
                new IrStatement.Try([Set(input, Apply(deferred, [])), Set(operation, Num(1))], failure, null)));
        }

        // A single async function drains the queue. Awaiting a separate
        // worker per request would let another reaction run in between.
        // spec: CMP-HIL-018(7)
        private List<IrStatement> Drain(IrLocal queue, IrLocal operation, IrLocal input, IrLocal reply,
            int finish, List<IrStatement> run)
        {
            var item = Local("request", owner.requestType);
            var head = new IrExpression.GetField(Get(queue), 0, item.Type.OrNull());
            var promise = new IrExpression.GetField(Get(item), 2, owner.Promise(owner.StepType()));
            var seal = new IrExpression.GetField(Get(item), 3, IrType.Settlement);
            var next = new IrExpression.GetField(Get(item), 4, item.Type.OrNull());
            // The reaction above can claim a failed request only if the
            // worker claims at settlement, never before entering guest code.
            IrStatement Settle(IrExpression? value) => IfElse(new IrExpression.ClaimTask(promise, seal),
                [Do(new IrExpression.SettleTask(promise, seal, value, value == null))],
                [new IrStatement.Trap(TrapCode.TypeMismatch, $"{function.At}: request already settled")]);
            var failure = new IrCatch(null, [Settle(null)]);
            // A rejected argument of return is thrown at the yield.
            caught = Local("rejection", IrType.Of(owner.ErrorClass("Error")));
            var reject = new IrCatch(null, caught, [Set(operation, Num(2)), Set(input, Caught())]);
            caught = null;
            return [
                While(Not(new IrExpression.IsNull(head)),
                    Set(item, new IrExpression.Narrow(head, item.Type)),
                    Set(operation, new IrExpression.GetField(Get(item), 0, IrType.Number)),
                    Set(input, new IrExpression.GetField(Get(item), 1, Any)),
                    IrCode.If(Eq(Get(operation), Num(1)), new IrStatement.Try([Set(input, CheckedAwait(Get(input)))], reject, null)),
                    new IrStatement.Try([new IrStatement.Labelled(finish, [.. run]), Settle(Get(reply))], failure, null),
                    new IrStatement.SetField(Get(queue), 0, next)),
                new IrStatement.SetField(Get(queue), 1, new IrExpression.Null(item.Type.OrNull())),
                new IrStatement.Return(null)
            ];
        }
    }
}
