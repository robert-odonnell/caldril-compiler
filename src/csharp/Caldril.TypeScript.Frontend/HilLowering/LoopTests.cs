using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        private ILookup<Operand.Temp, Op>? users;

        private ILookup<Operand.Temp, Op> Users => users ??= owner.StepsOf(function)
            .SelectMany(op => op.Uses.OfType<Operand.Temp>().Select(value => (value, op)))
            .ToLookup(use => use.value, use => use.op);

        private bool TestOnly(Region test) =>
            test.Body.All(s => s.Result == null || Users[s.Result].All(test.Body.Contains));

        // spec: TS-SYNTAX-012(40). A simple leading comparison can
        // be the loop condition itself. Keep the test at the bottom
        // of a do loop and leave checks and user writes in place.
        private static IrExpression? LeadingComparison(ImmutableArray<IrStatement> steps, IrLocal goes)
        {
            if (steps is not [.., IrStatement.Assign { Target: var test, Value: IrExpression.Binary binary },
                IrStatement.Assign { Target: var result, Value: IrExpression.Local last }] ||
                result != goes || last.Source != test || test.Index <= goes.Index ||
                !(binary.Left.Type == IrType.Number && binary.Right.Type == IrType.Number ||
                  binary.Operator is IrBinaryOperator.Equal or IrBinaryOperator.NotEqual &&
                  binary.Left is IrExpression.Local && binary.Right is IrExpression.Null))
                return null;
            var left = binary.Left;
            var right = binary.Right;
            for (int i = steps.Length - 3; i >= 0; --i)
            {
                if (steps[i] is not IrStatement.Assign { Target: var temp, Value: var value } ||
                    temp.Index <= goes.Index || value is not (IrExpression.Local or IrExpression.ArrayLength { Array: IrExpression.Local }))
                    return null;
                if (left is IrExpression.Local a && a.Source == temp) left = value;
                else if (right is IrExpression.Local b && b.Source == temp) right = value;
                else return null;
            }
            return Simple(left) && Simple(right) ? binary with { Left = left, Right = right } : null;

            bool Simple(IrExpression expression) => expression is IrExpression.Number or IrExpression.Null ||
                expression is IrExpression.Local local && local.Source.Index < goes.Index ||
                expression is IrExpression.ArrayLength { Array: IrExpression.Local list } && list.Source.Index < goes.Index;
        }
    }
}
