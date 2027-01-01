using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-ITERATION-007(11). A point is never empty. If its
        // only use is codePointAt(0), the loop already has that number.
        private IrExpression? TakeCodePoint(Op loop, IrExpression text, IrExpression index, List<IrStatement> turn)
        {
            var region = Program.Walk(loop.Regions[0].Body).ToArray();
            if (region.Where(s => s.Uses.Contains(loop.Item!)).ToArray() is not
                [{ Kind: OpKind.Store, Variable: { Kind: VariableKind.Const, IsCaptured: false } binding } store] ||
                IsKept(binding) || owner.forward.Contains(binding) || region.Any(s => s.Kind == OpKind.Load && s.Variable == binding))
                return null;
            var letter = new Operand.Named(binding);
            if (region.Where(s => s.Uses.Contains(letter)).ToArray() is not
                [{ Kind: OpKind.Call, Target: Target.Library { Name: "String.codePointAt" }, Operands: [var receiver],
                   Parts: [] or [{ Kind: PartKind.Item, Value: Operand.Constant { Kinds: Kinds.Number, Text: "0" } }],
                   Result: { } result } call] || receiver != letter) return null;

            var point = Local("code", IrType.Number);
            turn.Add(Set(point, owner.library.IteratedCode(text, index)));
            pairReads[store] = null;
            var uses = region.Where(s => s.Uses.Contains(result)).ToArray();
            if (uses is [{ Kind: OpKind.Absent } test, { Kind: OpKind.Give }])
            {
                pairReads[call] = null;
                pairReads[test] = False;
                results[result.Id] = Get(point);
            }
            else pairReads[call] = Get(point);
            return Get(point);
        }
    }
}
