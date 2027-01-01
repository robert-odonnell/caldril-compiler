using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly Dictionary<Variable, Operand> early = [];

    // spec: CMP-HIL-013(4), TS-INIT-006(3). Keep the declaration
    // check inside module bodies. Other functions can only see this
    // prefix after it has run, even when two files import each other.
    private void EarlyBindings(List<Module> modules)
    {
        if (project?.Debug == true ||
            modules.Any(m => m.Start.IsAsync) || AllOps.Any(p => p.Op.Kind == OpKind.Isolate)) return;
        foreach (var module in modules)
        {
            HashSet<Operand> literals = [];
            bool Literal(Operand operand) => operand is Operand.Constant || literals.Contains(operand);
            foreach (var op in module.Start.Body)
            {
                if (op.Regions.Count != 0) return;
                switch (op.Kind)
                {
                    case OpKind.Declare or OpKind.Function:
                    case OpKind.Global when op.Name == "Error":
                    case OpKind.Class when op.Target == null && op.Class is { IsMadeAnew: false } c &&
                        op.Operands.Count == (c.Base == null ? 0 : 1):
                        break;
                    case OpKind.Array when op.Parts.All(p => p.Kind == PartKind.Item && Literal(p.Value)):
                        literals.Add(op.Result!);
                        break;
                    case OpKind.Store when op.Variable is { Kind: VariableKind.Const } variable &&
                        variable.Owner == module.Start && op.Operands is [var value] && Literal(value):
                        early.Add(variable, value);
                        break;
                    default:
                        return;
                }
            }
        }
    }
}
