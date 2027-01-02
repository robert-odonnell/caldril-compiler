using Caldril.Core;
using Caldril.Hil;
using Caldril.Shapes;
using Op = Caldril.Hil.Op;
using Operand = Caldril.Hil.Operand;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilAlternatives
{
    // spec: CMP-HIL-006(46,47). Follow private constants to a literal,
    // or to the parameter of a function with a complete set of calls.
    // A read of a primitive member does not share the containing object.
    private List<View>? LiteralInputs(Operand value, Op use)
    {
        List<View> records = [];
        return Add(this, value, use, -1) ? records : null;

        bool Add(HilAlternatives plan, Operand current, Op consumer, int argument)
        {
            var remaining = plan.definitions.Count + 1;
            while (remaining-- > 0 && plan.uses.TryGetValue(current, out var readers))
            {
                CompilationBudget.Checkpoint();
                foreach (var reader in readers)
                {
                    if (reader == consumer || plan.ReadsData(reader, current)) continue;
                    // The same literal can be supplied repeatedly to a
                    // read-only parameter. No other call can see it.
                    if (argument < 0 || !ReadsData(use, value) ||
                        reader.Target is not Target.One target || target.Function != function ||
                        reader.Parts.Count <= argument || reader.Parts[argument].Value != current) return false;
                }
                if (argument < 0 && current is Operand.Named { Variable: { Kind: VariableKind.Parameter,
                        IsCaptured: false, Changes: false } parameter })
                {
                    var index = function.Parameters.IndexOf(parameter);
                    if (index < 0 || function.ParameterSteps != 0 || DirectCalls() is not { } calls) return false;
                    HashSet<(HilAlternatives, Operand)> seen = [];
                    foreach (var (caller, call) in calls)
                    {
                        if (call.Parts.Count <= index) return false;
                        var input = call.Parts[index].Value;
                        if (call.Parts.Count(p => p.Value == input) != 1) return false;
                        if (seen.Add((caller, input)) && !Add(caller, input, call, index)) return false;
                    }
                    return records.Count != 0;
                }
                if (!plan.definitions.TryGetValue(current, out var source) || plan.changes.ContainsKey(source)) return false;
                if (source is { Kind: OpKind.Store, Operands: [var inputValue], Relies: Relies.None, Detail: null } &&
                    current is Operand.Named local && plan.Private(local.Variable))
                {
                    current = inputValue;
                    consumer = source;
                    continue;
                }
                if (!Literal(source) || ShapeArms(current.TypeOf) is not
                        [View { Tail.Kind: TailKind.Exact, ClassName: null } shape] ||
                    !source.Parts.Select(p => p.Name).SequenceEqual(shape.Ordered.Select(m => m.Key.Name)) ||
                    shape.Ordered.Any(m => m.Optional || m.Kind != MemberKind.Data || m.Key.Kind != KeyKind.Text)) return false;
                records.Add(shape);
                return true;
            }
            return false;
        }
    }

    private bool ReadsData(Op op, Operand value) => op switch
    {
        { Kind: OpKind.Same, Relies: Relies.None, IsOpen: false } => true,
        { Kind: OpKind.Read, Class: null, Held: null, Name: { } name, Operands: [var receiver],
            Relies: Relies.None or Relies.PlainMember } => receiver == value && OwnName(name),
        { Kind: OpKind.Object, Detail: null, IsOpen: false } =>
            op.Parts.All(p => p.Key != value && (p.Value != value || p.Kind == PartKind.Spread)),
        { Kind: OpKind.Rest } => RestCopy(op) && op.Operands[0] == value,
        { Kind: OpKind.Call, Target: Target.Library { Name: "Object.hasOwn" }, Relies: Relies.FixedGlobal,
            Parts: [{ Kind: PartKind.Item } owner, { Kind: PartKind.Item } key] } =>
            owner.Value == value && key.Value.TypeOf.Only(Kinds.String) && Direct(op),
        { Kind: OpKind.Call, Parts: [{ Kind: PartKind.Item } source] } => source.Value == value && Direct(op) &&
            (DataEnumeration(op) || op is { Target: Target.Library { Name: "Object.keys" }, Relies: Relies.FixedGlobal }),
        _ => false,
    };

    private void RecordInputs()
    {
        if (deletes.Count != 0) recordUses.AddRange(copied.Where(copy => IsDeletedFrom(copy, deletes)));
        foreach (var op in recordUses)
        {
            CompilationBudget.Checkpoint();
            if (changes.ContainsKey(op)) continue;
            // A shape query may also pause while opening a nested member.
            // Each plan is committed only after all its evidence is known.
            try
            {
                if (op.Kind is OpKind.Object or OpKind.Rest || FreshDataCopy(op)) CopyFields(op);
                else if (DataEnumeration(op)) EnumerateInput(op);
                else if (op.Operands is [var source] && source.TypeOf.IsOpen &&
                    LiteralInputs(source, op) is { } inputs &&
                    ShapeArms(op.Result!.Type) is [View { ClassName: null } expected] &&
                    inputs.All(actual => Safety.Assign(actual, expected, Ownership.Shared).Status == Status.Proven))
                {
                    changes.Add(op, [new(OpKind.Narrow) { Operands = [source], From = source.TypeOf,
                        Result = op.Result, At = op.At }]);
                }
            }
            catch (Pause)
            {
                // An undecided shape supplies no proof. Retain this refusal.
            }
        }
    }

    // spec: CMP-HIL-006(21). Shape discovery is optional evidence. Do
    // not turn the shape algebra's work limit into a compilation failure.
    private static Ty[]? ShapeArms(TypeRef type)
    {
        try { return type.Shape?.Value.Arms.ToArray(); }
        catch (Pause) { return null; }
    }

    private readonly List<Op> recordUses = [], copied = [], deletes = [];
}
