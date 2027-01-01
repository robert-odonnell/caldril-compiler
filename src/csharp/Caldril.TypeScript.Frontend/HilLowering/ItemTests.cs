using Caldril.Backend.Ir;
using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        private readonly HashSet<IrLocal> compareItems = [];

        // spec: TS-ARRAY-015(1). Join a read and its only comparison
        // to the following branch. Never move the read past other code.
        private IrExpression ItemTest(Op op, IrExpression condition)
        {
            if (compareItems.Count == 0 || condition is not IrExpression.Local test ||
                body is not [.., IrStatement.Assign(var candidate, IrExpression.Conditional choice),
                    IrStatement.Assign(var flag, IrExpression.Binary { Left: IrExpression.Local item,
                        Right: IrExpression.Number } comparison)] ||
                flag != test.Source || candidate != item.Source || !compareItems.Contains(candidate) ||
                op.Operands[0] is not Operand.Temp value ||
                owner.StepsOf(function).Sum(s => s.Uses.Count(v => v == value) +
                    s.Regions.Count(r => r.Test == value)) != 1) return condition;
            body.RemoveRange(body.Count - 2, 2);
            return comparison with { Left = choice };
        }
    }
}
