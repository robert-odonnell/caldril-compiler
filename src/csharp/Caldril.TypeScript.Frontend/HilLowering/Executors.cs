using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: VM-FIBER-006(4,5). The two closures share exactly the
        // same single-use settlement authority as a constructor executor.
        private IrExpression.InitializeObject WithResolvers(Op op)
        {
            if (op.Result!.Type.Shape?.Value.Arms.ToArray() is not [Caldril.Shapes.View view] ||
                view.Ordered.FirstOrDefault(m => m.Key.Name == "promise")?.Type.Arms.ToArray() is not
                    [Hil.HilShapes.Builtin { Name: "Promise", Arguments: [var item] } promise])
                throw new NotYetException("a promise without a resolver record");
            owner.ErrorClass("Error");
            var task = Local("promise", owner.TypeOf(promise));
            var seal = Local("settlement", IrType.Settlement);
            body.Add(Set(task, new IrExpression.PendingTask(task.Type, seal)));
            var layout = owner.Literal(view);
            List<IrFieldValue> values = [];
            foreach (var (field, index) in owner.DataFields(layout.Index))
            {
                var member = view.Ordered.First(m => m.Key.Name == field.Name);
                IrExpression value = field.Name switch
                {
                    "promise" => Get(task),
                    "resolve" or "reject" => new FunctionLowering(owner, function) { here = here, resolvesView = ReadonlyList(item) }
                        .Settler(task, seal, owner.TypeOf(member.Type), field.Name == "reject"),
                    _ => throw new NotYetException("an additional promise resolver field"),
                };
                values.Add(new(index, Fit(value, field.Type)));
            }
            return new IrExpression.InitializeObject(layout.Index, [.. values]);
        }

        // spec: TS-ASYNC-001(38), TS-ASYNC-001(41)
        // Keep the executor's actual signature. Each resolving function
        // uses the parameter type of the corresponding argument.
        private IrExpression NewPromise(Op op)
        {
            if (Arguments(op) is not [var executor])
                throw new NotYetException("a promise constructor without a single executor");
            return ExecutePromise(TypeOf(op.Result!.Type), executor,
                op.Result.Type.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Builtin { Name: "Promise", Arguments: [var item] }] && ReadonlyList(item));
        }
    }
}
