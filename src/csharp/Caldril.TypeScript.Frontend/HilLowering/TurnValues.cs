using Caldril.Backend.Ir;
using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-ITERATION-001(11). A temporary whose last read is
        // before the next suspension can stay in the resume function.
        // End a run at any nested control flow, even if it never yields.
        private HashSet<IrLocal> TurnValues()
        {
            Dictionary<int, int> groups = [];
            var group = 0;
            void Use(Operand operand)
            {
                if (operand is Operand.Temp temp && groups.GetValueOrDefault(temp.Id, -1) != group)
                    groups[temp.Id] = -1;
            }
            void Visit(List<Op> ops)
            {
                ++group;
                foreach (var op in ops)
                {
                    if (op.Regions.Count > 0 || op.Kind == OpKind.YieldAll ||
                        op.Result is { } method && methods.Contains(method.Id)) ++group;
                    foreach (var input in op.Uses) Use(input);
                    foreach (var region in op.Regions)
                    {
                        Visit(region.Body);
                        if (region.Test is { } test) Use(test);
                        ++group;
                    }
                    if (op.Kind is OpKind.Yield or OpKind.YieldAll) ++group;
                    if (op.Result is { } result) groups.TryAdd(result.Id, group);
                }
            }
            Visit(function.Body);
            HashSet<IrLocal> transient = [];
            foreach (var (id, run) in groups)
                if (run >= 0 && results.GetValueOrDefault(id) is IrExpression.Local local &&
                    local.Source.Name == "%" + id) transient.Add(local.Source);
            return transient;
        }
    }
}
