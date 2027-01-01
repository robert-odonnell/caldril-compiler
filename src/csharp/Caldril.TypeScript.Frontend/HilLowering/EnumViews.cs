using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using View = Caldril.Shapes.View;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        private readonly Dictionary<Variable, Space> enumViews = [];

        // spec: TS-ENUM-005(6,8). A structural name still denotes
        // the same enum. Its numeric reverse keys are not members.
        private bool StoreEnumView(Variable binding, Operand value, IrExpression source)
        {
            if (binding.Kind != VariableKind.Const || binding.IsCaptured || IsKept(binding) ||
                Resolve(value) is not Operand.Whole { Space: { Kind: SpaceKind.Enum } space } ||
                owner.TableOf(source.Type) == null ||
                binding.Type.Shape?.Value.Arms.ToArray() is not [View { ClassName: null } view] ||
                !view.Ordered.All(m => m.Kind == Caldril.Shapes.MemberKind.Data && m.Key.Kind == Caldril.Shapes.KeyKind.Text))
                return false;
            enumViews.Add(binding, space);
            variables[binding] = Local(binding.Name, source.Type);
            entryViews.Add(new Operand.Named(binding));
            Write(binding, source);
            return true;
        }

        // spec: TS-PATTERN-013(6). Listing names follows the
        // declaration. A copy may not silently lose a member.
        private IrExpression? EnumKeys(Operand? input, bool copying)
        {
            if (input is not Operand.Named { Variable: var name } || !enumViews.TryGetValue(name, out var space) ||
                name.Type.Shape?.Value.Arms.ToArray() is not [View view]) return null;
            var fields = view.Ordered.Select(m => m.Key.Name).ToHashSet(StringComparer.Ordinal);
            var names = owner.AllOps.Where(pair => pair.Op.Kind is OpKind.Enum or OpKind.Object && pair.Op.Space == space)
                .SelectMany(pair => pair.Op.Parts.Select(p => p.Name!)).Distinct(StringComparer.Ordinal);
            List<IrExpression> keys = [];
            foreach (var member in names)
                // spec: CMP-HIL-015(1). Only copying checks the closed
                // view. Enumeration observes the original object.
                if (!copying || fields.Contains(member)) keys.Add(Text(member));
                else return new IrExpression.Trap(IrType.ArrayOf(IrType.String), TrapCode.TypeMismatch,
                    $"This object also has a '{member}', which its type here does not name.");
            return ArrayOf(IrType.String, [.. keys]);
        }
    }
}
