using Caldril.Backend.Ir;
using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        private readonly Dictionary<int, IrType> branchSlots = [];

        // spec: TS-ASSIGN-024(1). Only a fresh empty table can
        // adopt a slot type. Every other arm must already agree.
        private IrType? TableJoin(Op branch, IrType inferred)
        {
            if (owner.TableOf(inferred) is not { IsWeak: false } table ||
                owner.Consumers(function, branch.Result!) is not
                    [var use]) return null;
            var destination = use switch
            {
                { Kind: OpKind.Store, Variable: { } local } => local.Type,
                { Kind: OpKind.Write, Operands: [Operand.Named { Variable.Kind: VariableKind.This }, var value] }
                    when value == branch.Result && !function.IsStatic =>
                    function.Class?.Fields.Find(f => !f.IsStatic && f.Name == use.Name)?.Type,
                _ => null
            };
            if (destination == null) return null;
            var target = TypeOf(destination);
            if (target == inferred || owner.TableOf(target) is not { IsWeak: false } other ||
                table.Class != other.Class) return null;
            foreach (var region in branch.Regions)
            {
                if (region.Body is not [.., { Kind: OpKind.Give, Operands: [var selected] }]) return null;
                if (TypeOf(selected.TypeOf) == target) continue;
                if (region.Body is not [.., { Kind: OpKind.New, Parts.Count: 0,
                        Target: Target.Library { Name: "Map" or "Set" }, Result: { } made }, _] ||
                    made != selected || owner.TableOf(TypeOf(made.Type))?.Class != table.Class) return null;
            }
            return target;
        }

        // spec: VM-LAYOUT-011(5). When both arms call generic methods,
        // let them share the same read view. Follow the constant into
        // its consumers before widening either arm.
        private IrType? ReadJoin(Op branch, IrType inferred)
        {
            if (!inferred.IsArray || inferred.IsNullable || !inferred.ElementType().IsShape && inferred.ElementType() != Any ||
                branch.Regions.Any(r => r.Body is not [.., { Kind: OpKind.Call, Target: Target.OneOf,
                    Result: { } source }, { Kind: OpKind.Give, Operands: [var selected] }] || source != selected) ||
                owner.Consumers(function, branch.Result!) is not
                    [{ Kind: OpKind.Store, Variable: { Kind: VariableKind.Const, IsCaptured: false } local }] ||
                IsKept(local) || owner.forward.Contains(local) || !ReadsOnly(local)) return null;
            var view = IrType.ArrayOf(Any);
            foreach (var region in branch.Regions)
                branchSlots[region.Body[^2].Result!.Id] = view;
            localValues.Add(branch.Result!);
            return view;
        }
    }
}
