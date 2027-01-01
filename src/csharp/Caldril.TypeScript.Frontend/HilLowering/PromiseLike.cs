using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private const string BindThen = "<>bindThen";
    private int? bindThen;
    private readonly Dictionary<(IrType Task, bool View), int> resolutions = [];

    private static bool PromiseLike(TypeRef type) => type.Shape?.Value.Arms.Any(HilShapes.IsPromiseLike) == true;

    // A resolver can escape the executor and receive its argument much
    // later. Keep the old code when no user thenable can reach it.
    private readonly HashSet<int> thenables = [];
    private bool? hasPromiseLikes;
    private bool HasPromiseLikes => hasPromiseLikes ??= AllOps.Any(pair =>
        pair.Op is { Kind: OpKind.New or OpKind.Object, Result: { } made } && PromiseLike(made.Type));

    // spec: CMP-HIL-020(9). Capture the member and its receiver together.
    private IrType ThenReader()
    {
        if (bindThen == null)
        {
            bindThen = views.Count;
            views.Add(new(BindThen, [IrShapeMember.Method(BindThen, [], Any)]));
        }
        return IrType.ShapeOf(bindThen.Value);
    }

    private sealed partial class FunctionLowering
    {
        // spec: CMP-HIL-020(7). A read that throws rejects the new task
        // before control returns to the caller.
        private IrExpression.Sequence ResolveLike(IrType task, IrExpression value)
        {
            var item = Local("value", Any);
            var pending = Local("promise", task);
            var seal = Local("settlement", IrType.Settlement);
            return new IrExpression.Sequence([Set(item, Fit(value, Any)),
                Set(pending, new IrExpression.PendingTask(task, seal)),
                IrCode.If(new IrExpression.ClaimTask(Get(pending), Get(seal)),
                    Follow(Get(pending), Get(seal), Get(item)))], Get(pending));
        }

        // spec: CMP-HIL-020(10). Resolving another thenable reuses the
        // original task and its claim, however long the chain.
        private IrStatement Follow(IrExpression target, IrExpression seal, IrExpression value)
        {
            if (!owner.resolutions.TryGetValue((target.Type, resolvesView), out var id))
            {
                owner.resolutions.Add((target.Type, resolvesView), id = owner.Reserve());
                var code = new FunctionLowering(owner, function) { here = here, resolvesView = resolvesView };
                owner.functions[id] = code.Resolution(id, target.Type);
            }
            return Do(IrCode.Call(id, IrType.Void, target, seal, Fit(value, Any)));
        }

        private IrFunction Resolution(int id, IrType task)
        {
            owner.ErrorClass("Error");
            var target = Get(Local("promise", task));
            var seal = Get(Local("settlement", IrType.Settlement));
            var value = Get(Local("value", Any));
            var reader = owner.ThenReader();
            var method = Local("then", Any);
            var bind = new IrExpression.ShapeCall(new IrExpression.Narrow(value, reader), BindThen, [], Any);
            // A hidden hook on an unrelated object keeps its old check.
            // Only the selected branch may read a getter.
            body.Add(IfElse(new IrExpression.HasType(value, reader),
                [Set(method, bind), IrCode.If(Not(new IrExpression.IsNull(Get(method))),
                    Do(ThenJob(target, seal, Get(method))), new IrStatement.Return(null))],
                [Do(WithoutThen(value))]));
            ResolvePending(target, seal, value, checkedThen: true);
            var failed = new IrCatch(null, [Do(new IrExpression.SettleTask(target, seal, null, true))]);
            return new("<>follow" + id, IrFunctionKind.Free, null, 3, [.. locals], IrType.Void,
                [new IrStatement.Try([.. body], failed, null), new IrStatement.Return(null)]);
        }

        // spec: CMP-HIL-021(8). Each invocation gets a fresh pair of
        // resolving functions. The pair can outlive the call.
        private IrExpression ThenJob(params IrExpression[] args)
        {
            var job = new FunctionLowering(owner, function) { here = here, resolvesView = resolvesView };
            var target = job.Local("promise", args[0].Type);
            var seal = job.Local("settlement", IrType.Settlement);
            var method = Get(job.Local("then", Any));
            var used = job.Local("used", IrType.ArrayOf(IrType.Boolean));
            job.body.Add(Do(new IrExpression.Suspend(Num(0))));
            job.body.Add(Set(used, ArrayOf(IrType.Boolean, False)));
            IrExpression Callback(bool reject) =>
                new FunctionLowering(owner, function) { here = here, resolvesView = resolvesView }.ThenCallback(target, seal, used, reject);
            var call = job.Apply(new IrExpression.Narrow(method, BoundSignature(2)), [Callback(false), Callback(true)]);
            var failed = new IrCatch(null, [IrCode.If(Not(At(Get(used), Num(0))),
                Store(Get(used), Num(0), True), Do(new IrExpression.SettleTask(Get(target), Get(seal), null, true)))]);
            job.body.Add(new IrStatement.Try([Do(call)], failed, null));
            job.body.Add(new IrStatement.Return(null));
            return job.Helper("thenJob", owner.Promise(IrType.Void), args, false);
        }

        // spec: CMP-HIL-020(9)
        private IrExpression.Closure ThenCallback(IrLocal task, IrLocal seal, IrLocal used, bool reject)
        {
            var index = owner.Reserve();
            var env = owner.classes.Count;
            var name = (reject ? "<>thenReject" : "<>thenResolve") + index;
            owner.classes.Add(new(name, null, [new("task", task.Type), new("seal", seal.Type),
                new("used", used.Type)], [], ClosureBody: index));
            var self = Get(Local("this", IrType.Of(env)));
            var value = Get(Local("value", Any));
            var target = new IrExpression.GetField(self, 0, task.Type);
            var authority = new IrExpression.GetField(self, 1, seal.Type);
            var taken = new IrExpression.GetField(self, 2, used.Type);
            var end = Return(new IrExpression.Null(Any));
            body.Add(IrCode.If(At(taken, Num(0)), end));
            body.Add(Store(taken, Num(0), True));
            if (reject)
            {
                var failed = new IrCatch(null, [Do(new IrExpression.SettleTask(target, authority, null, true))]);
                var outer = body;
                body = [];
                ThrowValue(value);
                outer.Add(new IrStatement.Try([.. body], failed, null));
                body = outer;
            }
            else body.Add(Follow(target, authority, value));
            body.Add(end);
            owner.functions[index] = new(name, IrFunctionKind.Closure, env, 1, [.. locals], Any, [.. body]);
            return new(env, [Get(task), Get(seal), Get(used)], owner.Signature([Any], Any).Index);
        }
    }
}
