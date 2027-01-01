using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-SYNTAX-018(80), VM-TRAP-008
        // Acquire one at a time. A failure to get the next resource
        // unwinds the resources already acquired in this scope.
        // spec: CMP-HIL-019(1)
        private void Resources(IReadOnlyList<Op> steps)
        {
            var pending = Local("needsAwait", IrType.Boolean);
            var waited = Local("awaited", IrType.Boolean);
            var waits = steps.Any(s => s is { Kind: OpKind.Using, Detail: "await" });
            if (waits)
            {
                body.Add(Set(pending, False));
                body.Add(Set(waited, False));
            }
            // @caldril-difference TSD-103. A null async resource still requires a turn.
            IrStatement Flush() => IrCode.If(And(Get(pending), Not(Get(waited))), Do(Await(True)), Set(pending, False));

            var outer = body;
            if (waits) body = [];
            Rest(0);
            if (waits)
            {
                outer.Add(Protected([.. body], null, [Flush()]));
                body = outer;
            }

            void Rest(int start)
            {
                while (start < steps.Count && steps[start].Kind != OpKind.Using) Step(steps[start++]);
                if (start == steps.Count) return;
                var op = steps[start];
                // spec: CMP-HIL-026(2). Using bypasses Step.
                var first = body.Count;
                here = op.At;
                var async = op.Detail == "await";
                var value = Read(op.Variable!);
                var item = Local("resource", value.Type);
                body.Add(Set(item, value));
                var present = item.Type.IsNullable ? Not(new IrExpression.IsNull(Get(item))) : True;
                var around = body;
                body = [];
                var end = Disposer(Fit(Get(item), item.Type.NonNull()), async, waited);
                if (body.Count != 0) around.Add(new IrStatement.If(present, [.. body], []));
                var cleanup = new IrStatement.If(present, end, async ? [Set(pending, True)] : []);
                body = [];
                Rest(start + 1);
                var rest = body;
                body = around;
                WithDisposal(rest, waits && !async ? [Flush(), cleanup] : [cleanup]);
                Locate(op, first);
            }
        }

        private IrExpression DisposalMethod(IrExpression resource, string protocol) => BindSymbol(resource, "Symbol." + protocol);

        // spec: CMP-HIL-019(2)
        private ImmutableArray<IrStatement> Disposer(IrExpression resource, bool async, IrLocal waited)
        {
            var method = Local("dispose", Any);
            var fallback = Local("fallback", IrType.Boolean);
            var sync = Set(method, DisposalMethod(resource, "dispose"));
            if (async)
            {
                body.Add(Set(method, DisposalMethod(resource, "asyncDispose")));
                body.Add(Set(fallback, new IrExpression.IsNull(Get(method))));
                body.Add(IrCode.If(Get(fallback), sync));
            }
            else body.Add(sync);
            var message = Text("Resource is not disposable");
            body.Add(IrCode.If(new IrExpression.IsNull(Get(method)), owner.TypeError(message)));
            var call = CallBound(method);
            if (!async) return [Do(call)];
            // The synchronous fallback discards its result. A throw
            // still takes the turn of the rejected promise.
            return [IfElse(Get(fallback),
                [Protected([Do(call)], null, [Do(Await(True)), Set(waited, True)])],
                [Do(Await(call)), Set(waited, True)])];
        }

        // spec: CMP-HIL-019(3)
        private void WithDisposal(List<IrStatement> rest, ImmutableArray<IrStatement> cleanup)
        {
            var error = IrType.Of(owner.ErrorClass("Error"));
            var failed = Local("failed", IrType.Boolean);
            var original = Local("body", error);
            var disposer = Local("cleanup", error);
            body.Add(Set(failed, False));
            var rescue = new IrCatch(null, original, [Set(failed, True), Again(original)]);
            var suppressed = Error("SuppressedError", [ExceptionValue(disposer), ExceptionValue(original)]);
            var failure = new IrCatch(null, disposer,
                [IrCode.If(Get(failed), new IrStatement.Throw(Text("An error was suppressed during disposal."), Fit(suppressed, error))),
                    Again(disposer)]);
            body.Add(Protected([.. rest], rescue, [new IrStatement.Try(cleanup, failure, null)]));
        }
    }
}
