using Caldril.Hil;
using Caldril.Shapes;
using Op = Caldril.Hil.Op;
using Operand = Caldril.Hil.Operand;
using Variable = Caldril.Hil.Variable;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-COLLECTION-002(3). A readonly parameter saved as a
    // map value escapes the call. Its caller and the map must share
    // slots, even when a second method forwards the argument.
    private readonly Dictionary<Variable, List<Operand>> listInputs = [];

    private readonly HashSet<Variable> listReaders = [];

    // spec: VM-LAYOUT-011(5). A generic result field can hold an
    // array of erased items. A reader using only length and join
    // needs a view of the items, never the writable layout.
    private void PlanListReader(Function scope, Op call, Variable parameter, Operand argument)
    {
        if (call.Target is not Target.One || argument is not Operand.Temp temp || parameter.IsCaptured ||
            parameter.Changes || parameter.Owner.Class != null || parameter.Owner.IsGenerator ||
            parameter.Type.Shape?.Value.Arms.ToArray() is not [Sequence { Readonly: true }] ||
            Defaults(parameter) || DefaultInput(parameter) ||
            !StepsOf(scope).Any(op => op.Kind == OpKind.Read && op.Result == temp)) return;
        var name = new Operand.Named(parameter);
        var reads = StepsOf(parameter.Owner).Where(step => step.Variable == parameter || step.Uses.Contains(name)).ToArray();
        if (reads.Length == 0 || reads.Any(step => step.Operands is not [var receiver] || receiver != name ||
            step is not ({ Kind: OpKind.Read, Name: "length" } or
                { Target: Target.Library { Name: "ReadonlyArray.join" or "Array.join" } }))) return;
        listReaders.Add(parameter);
        checkedInputs.Add(parameter);
    }

    private void PlanListInput(Variable parameter, Operand argument)
    {
        if (!argument.TypeOf.May(Kinds.Array) || parameter.Type.Shape?.Value.Arms.ToArray() is not
            [Sequence { Readonly: true, Item: var item }] || item != Ty.Unknown) return;
        if (!listInputs.TryGetValue(parameter, out var values)) listInputs.Add(parameter, values = []);
        values.Add(argument);
    }

    private void StoredLists()
    {
        if (listInputs.Count == 0) return;
        Queue<Variable> pending = new();
        foreach (var (_, op) in AllOps)
            if (op.Target is Target.Library { Name: "Map.set" } &&
                op.Parts is [_, { Value: Operand.Named saved }])
                pending.Enqueue(saved.Variable);
        while (pending.TryDequeue(out var parameter))
            if (listInputs.Remove(parameter, out var values))
                foreach (var value in values)
                {
                    Box(value.TypeOf.Shape?.Value);
                    if (value is Operand.Named name) pending.Enqueue(name.Variable);
                }
        listInputs.Clear();
    }
}
