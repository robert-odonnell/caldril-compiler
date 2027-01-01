using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: CMP-HIL-021(8). The resolving functions must settle the
        // public task themselves. Joining a proxy would add another job.
        private (IrLocal Task, IrLocal Seal)? destination;

        private void Destination(IrType task)
        {
            destination = (Local("result", task), Local("settlement", IrType.Settlement));
            owner.ErrorClass("Error");
        }

        private static bool ReturnsLike(Operand handler) => handler is Operand.Code code ?
            PromiseLike(code.Function.Result) : handler.TypeOf.Shape?.Value.Arms.OfType<HilShapes.Callable>()
                .Any(c => c.Result.Arms.Any(HilShapes.IsPromiseLike)) == true;

        private ImmutableArray<IrStatement> Deliver(IrExpression value)
        {
            var (task, seal) = destination!.Value;
            // Evaluate the handler before claiming, since it can throw.
            var held = Local("outcome", Any);
            return [Set(held, BoxResult(value)),
                IrCode.If(new IrExpression.ClaimTask(Get(task), Get(seal)), Follow(Get(task), Get(seal), Get(held))),
                new IrStatement.Return(null)];
        }

        private IrExpression StartResult(FunctionLowering worker, string name, IrExpression[] args, bool reaction)
        {
            var (target, seal) = worker.destination!.Value;
            var result = Local("result", target.Type);
            var claim = Local("claim", IrType.Settlement);
            body.Add(Set(result, new IrExpression.PendingTask(target.Type, claim)));
            var failure = new IrCatch(null, [IrCode.If(new IrExpression.ClaimTask(Get(target), Get(seal)),
                Do(new IrExpression.SettleTask(Get(target), Get(seal), null, true)))]);
            worker.body = [new IrStatement.Try([.. worker.body], failure, null), new IrStatement.Return(null)];
            if (reaction)
                worker.body.Insert(0, IrCode.If(new IrExpression.ForwardFault(Get(target), Get(seal), Claimed: false),
                    new IrStatement.Return(null)));
            var call = worker.Helper(name, owner.Promise(IrType.Void), [.. args, Get(result), Get(claim)], reaction);
            body.Add(Do(call));
            return Get(result);
        }

        private IrFunction ReturningLike(IrFunction source)
        {
            var wrapper = new FunctionLowering(owner, function);
            var args = source.Locals.Take(source.ArgumentCount).Select(p => Get(wrapper.Local(p.Name, p.Type))).ToArray();
            // spec: CMP-HIL-026(2). This worker runs the entire function.
            here = function.At;
            var result = wrapper.StartResult(this, source.Name, args, false);
            wrapper.body.Add(Return(result));
            return source with { IsAsync = false, Locals = [.. wrapper.locals], Body = [.. wrapper.body] };
        }
    }
}
