using Caldril.Backend.Ir;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // A compiler-made closure for the VM or a library callback.
        private IrExpression.Closure Worker(string name, IrType[] parameters, IrType result, IrExpression[] captured,
            Func<FunctionLowering, IrExpression[], IrExpression[], IrExpression> make)
        {
            var code = new FunctionLowering(owner, function) { here = here };
            var index = owner.Reserve();
            var env = owner.classes.Count;
            owner.classes.Add(new(name + index, null, [.. captured.Select((value, i) => new IrField("held" + i, value.Type))],
                [], ClosureBody: index));
            var receiver = Get(code.Local("this", IrType.Of(env)));
            IrExpression[] held = [.. captured.Select((x, i) => new IrExpression.GetField(receiver, i, x.Type))];
            IrExpression[] args = [.. parameters.Select(t => Get(code.Local("argument", t)))];
            var final = make(code, held, args);
            if (result == IrType.Void) code.body.AddRange([Do(final), new IrStatement.Return(null)]);
            else code.body.Add(Return(final));
            // spec: CMP-HIL-026(2). This closure adapts one source operation.
            owner.functions[index] = new IrFunction(name + index, IrFunctionKind.Closure, env, args.Length,
                [.. code.locals], result, [.. code.body]) { Span = owner.project?.Span(here) };
            return new IrExpression.Closure(env, [.. captured], owner.Signature([.. parameters], result).Index);
        }
    }
}
