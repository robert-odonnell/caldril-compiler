using Caldril.Backend.Ir;
using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: CMP-IR-018(3). Keep the intermediate 32 bits when
        // adjacent operations use the temporary exactly once.
        private IrExpression Bits(Operand input, IrExpression value)
        {
            if (input is not Operand.Temp temp || value is not IrExpression.Local local ||
                body.LastOrDefault() is not IrStatement.Assign { Target: var target,
                    Value: IrExpression.Binary { Operator: >= IrBinaryOperator.BitwiseAnd and
                        <= IrBinaryOperator.UnsignedShiftRight } bits } || target != local.Source ||
                !results.TryGetValue(temp.Id, out var stored) || stored != value ||
                owner.StepsOf(function).Sum(s => s.Uses.Count(v => v == input) +
                    s.Regions.Count(r => r.Test == input)) != 1) return value;
            body.RemoveAt(body.Count - 1);
            return bits;
        }
    }
}
