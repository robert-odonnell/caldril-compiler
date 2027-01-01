using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private bool? delegates;
    private IrType? delegatedResult;

    // spec: TS-ITERATION-001(11), TS-ITERATION-007(16)
    // Resume returns a runtime step. For a suspended synchronous yield*
    // its payload can be the original result object instead of a value.
    private IrType DelegatedResult() => delegatedResult ??= IteratorSubclass("<>delegated", StepType());

    private sealed partial class FunctionLowering
    {
        private IrExpression KeepResult(IrExpression step, IrExpression done, IrExpression completion)
        {
            var saved = new IrExpression.New(owner.DelegatedResult().Index, null, [False, Fit(step, Any)]);
            return Cond(done, completion, Fit(saved, owner.StepType()));
        }

        private IrExpression ReleaseResult(IrExpression step)
        {
            if (!owner.HasDelegates) return step;
            var result = Local("reply", step.Type);
            var boxed = Fit(Get(result), Any);
            var kept = new IrExpression.InstanceOf(boxed, owner.DelegatedResult().Index);
            return new IrExpression.Let(result, step, Cond(kept, new IrExpression.GetField(Get(result), 1, Any), boxed));
        }
    }
}
