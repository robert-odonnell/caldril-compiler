using System.Collections.Immutable;
using Caldril.Backend.Ir;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: VM-LAYOUT-011(5). The promise is of a readonly list, so what resolves it can
        // be a list with narrower items: the reader gets a view of it, as at any other place.
        private bool resolvesView;

        // spec: VM-FIBER-006(5). Both functions and the catch share
        // one claim. A throw after either call cannot change the result.
        // spec: CMP-HIL-020(4)
        private IrExpression ExecutePromise(IrType task, IrExpression executor, bool view)
        {
            if (task.Kind != IrTypeKind.Task || task.IsNullable ||
                executor.Type is not { Kind: IrTypeKind.Function, IsNullable: false } type ||
                owner.rest.Contains(type.Index) || owner.signatures[type.Index].Parameters.Length > 2)
                throw new NotYetException("a promise executor without a fixed signature");
            owner.ErrorClass("Error");
            var target = Local("promise", task);
            var seal = Local("settlement", IrType.Settlement);
            var saved = Local("executor", executor.Type);
            body.Add(Set(saved, executor));
            body.Add(Set(target, new IrExpression.PendingTask(task, seal)));
            var args = owner.signatures[type.Index].Parameters.Select((p, i) =>
                new FunctionLowering(owner, function) { here = here, resolvesView = view }.Settler(target, seal, p, i == 1));
            var failure = new IrCatch(null, [IrCode.If(new IrExpression.ClaimTask(Get(target), Get(seal)),
                Do(new IrExpression.SettleTask(Get(target), Get(seal), null, true)))]);
            body.Add(new IrStatement.Try([Do(Apply(Get(saved), [.. args]))], failure, null));
            return Get(target);
        }

        private IrExpression.Closure Settler(IrLocal pendingTask, IrLocal seal, IrType type, bool reject)
        {
            if (type.Kind != IrTypeKind.Function || type.IsNullable || owner.rest.Contains(type.Index) ||
                owner.signatures[type.Index] is not { Parameters.Length: <= 1, Result.Kind: IrTypeKind.Void } signature)
                throw new NotYetException("an executor with an incompatible resolving function");
            var name = reject ? "<>reject" : "<>resolve";
            var env = owner.classes.Count;
            var index = owner.Reserve();
            owner.classes.Add(new(name + index, null, [new("task", pendingTask.Type), new("seal", seal.Type)], [], ClosureBody: index));
            var self = Get(Local("this", IrType.Of(env)));
            var target = new IrExpression.GetField(self, 0, pendingTask.Type);
            var authority = new IrExpression.GetField(self, 1, seal.Type);
            IrExpression value = signature.Parameters is [var parameter] ? Get(Local("value", parameter)) : new IrExpression.Null(Any);
            if (reject) ThrowValue(value);
            else if (owner.HasPromiseLikes) body.Add(Follow(target, authority, value));
            else ResolvePending(target, authority, value);
            var failed = new IrCatch(null, [Do(new IrExpression.SettleTask(target, authority, null, true))]);
            owner.functions[index] = new(name + index, IrFunctionKind.Closure, env, signature.Parameters.Length, [.. locals], IrType.Void,
                [IrCode.If(Not(new IrExpression.ClaimTask(target, authority)), new IrStatement.Return(null)),
                 new IrStatement.Try([.. body], failed, null), new IrStatement.Return(null)]);
            return new(env, [Get(pendingTask), Get(seal)], type.Index);
        }

        // spec: CMP-HIL-020(5)
        private void ResolvePending(IrExpression target, IrExpression authority, IrExpression value, bool checkedThen = false)
        {
            // The claim is already held. Check only the winning result.
            // PlanPromiseLists shares the slots of a list whose promise the executor itself resolves with.
            if (!checkedThen && MayHideThen(value)) body.Add(Do(WithoutThen(value)));
            var output = target.Type.TaskResult();
            var boxed = Fit(value, Any);
            var result = output == IrType.Void ? null : Fit(boxed, output, readsOnly: resolvesView);
            var settle = Do(new IrExpression.SettleTask(target, authority, result, false));
            // An adopted promise can have a narrower list as its result. Read it as it is and give the view of it.
            var adopted = resolvesView ? owner.Promise(Any) : target.Type;
            var source = Local("adopted", adopted);
            var message = Text("Promise cycle");
            var same = new IrExpression.ScalarBinary(IrScalarOperator.Equal, new IrExpression.TaskFiber(Get(source)),
                new IrExpression.TaskFiber(target), IrType.Boolean);
            body.Add(IfElse(new IrExpression.HasType(boxed, owner.Promise(Any)),
                [Set(source, Fit(boxed, adopted)), IrCode.If(same, new IrStatement.Throw(message, Error("TypeError", [message]))),
                 Do(AdoptPending(Get(source), target, authority))], [settle]));
        }

        // spec: VM-FIBER-006(3,5). The first job registers the reaction.
        // Only the reaction observes and forwards the original failure.
        // spec: CMP-HIL-021(3)
        private IrExpression AdoptPending(params IrExpression[] args)
        {
            var worker = new FunctionLowering(owner, function) { here = here, resolvesView = resolvesView };
            var input = Get(worker.Local("source", args[0].Type));
            var target = Get(worker.Local("destination", args[1].Type));
            var seal = Get(worker.Local("seal", args[2].Type));
            var joined = new IrExpression.Await(input);
            ImmutableArray<IrStatement> forward = joined.Type == IrType.Void ?
                [Do(joined), Do(new IrExpression.SettleTask(target, seal, null, false))] :
                [Do(new IrExpression.SettleTask(target, seal, resolvesView ? worker.Fit(joined, target.Type.TaskResult(), readsOnly: true) : joined, false))];
            var catchFault = new IrCatch(null, [Do(new IrExpression.SettleTask(target, seal, null, true))]);
            worker.body.Add(IrCode.If(new IrExpression.ForwardFault(target, seal, Claimed: true), new IrStatement.Return(null)));
            worker.body.Add(new IrStatement.Try(forward, catchFault, null));
            worker.body.Add(new IrStatement.Return(null));
            var job = new FunctionLowering(owner, function) { here = here };
            var task = owner.Promise(IrType.Void);
            job.body.Add(Do(new IrExpression.Suspend(Num(0))));
            job.body.Add(Do(worker.Helper("adopt", task, [.. args.Select(a => Get(job.Local("arg", a.Type)))], true)));
            job.body.Add(new IrStatement.Return(null));
            return job.Helper("adoptJob", task, args, false);
        }
    }
}
