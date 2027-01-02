using Caldril.Core;
using Caldril.Hil;
using Caldril.Shapes;
using Op = Caldril.Hil.Op;
using Operand = Caldril.Hil.Operand;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilAlternatives
{
    // spec: CMP-HIL-006(48,49). Each algebra question has its own
    // allowance. A deferred answer leaves this operation unchanged.
    private static readonly Evaluator Evidence = new(16_384);
    private static bool Proven(Evaluation<Answer> answer) => answer is Resolved<Answer> { Evidence.Status: Status.Proven };

    private Function Owner => function;

    // spec: CMP-HIL-006(46,48,49). Walk the incoming definitions once,
    // then check every outgoing use of the same values. A temporary has
    // meaning only in its own function. Two identical types or two calls
    // with equal arguments do not by themselves identify an allocation.
    private List<View>? LiteralInputs(Operand value, Op? use)
    {
        Dictionary<(HilAlternatives Plan, Operand Value), HashSet<Op>> edges = [];
        Queue<(HilAlternatives Plan, Operand Value)> pending = [];
        List<View> records = [];
        var readOnly = use != null && (ReadsData(use, value) || ReadOnlyAlias(use) ||
            FreshDataCopy(use) && use.Parts[0].Value != value);
        var copy = use != null && (use.Kind is OpKind.Object or OpKind.Rest || FreshDataCopy(use));
        Follow(this, value, use);
        while (pending.TryDequeue(out var node))
        {
            CompilationBudget.Checkpoint();
            var (plan, current) = node;
            if (current is Operand.Named { Variable: { Kind: VariableKind.Parameter,
                    IsCaptured: false, Changes: false, IsRest: false } parameter })
            {
                var index = plan.Owner.Parameters.IndexOf(parameter);
                if (index < 0 || plan.Owner.ParameterSteps != 0 || plan.DirectCalls() is not { } calls ||
                    plan.Owner.SharesArguments || plan.usesArguments ||
                    !readOnly && use != null && plan != this) return null;
                foreach (var (caller, call) in calls)
                {
                    // Moving an allocation into a callee requires a single
                    // handoff. A loop might reuse it on a later iteration.
                    if (call.Parts.Count <= index || caller.changes.ContainsKey(call) ||
                        use == null && !caller.Owner.Body.Contains(call)) return null;
                    var input = call.Parts[index].Value;
                    if (call.Parts.Count(p => p.Value == input) != 1 || !Follow(caller, input, call)) return null;
                }
                continue;
            }
            if (!plan.definitions.TryGetValue(current, out var source) || plan.changes.ContainsKey(source)) return null;
            if (source is { Kind: OpKind.Store, Operands: [var initial], Relies: Relies.None, Detail: null } &&
                current is Operand.Named local && plan.Private(local.Variable))
            {
                if (!Follow(plan, initial, source)) return null;
                continue;
            }
            if (!Literal(source, references: copy) || ShapeArms(current.TypeOf) is not
                    [View { Tail.Kind: TailKind.Exact, ClassName: null } shape] ||
                !source.Parts.Select(p => p.Name).SequenceEqual(shape.Ordered.Select(m => m.Key.Name)) ||
                shape.Ordered.Any(m => m.Optional || m.Kind != MemberKind.Data || m.Key.Kind != KeyKind.Text)) return null;
            records.Add(shape);
        }
        if (records.Count == 0) return null;

        foreach (var ((plan, current), consumers) in edges)
        {
            // The private map plan checks all uses inside the owning
            // function. Outside it no other use may keep the old object.
            if (use == null && plan == this && current == value) continue;
            if (!plan.uses.TryGetValue(current, out var readers)) return null;
            foreach (var reader in readers)
            {
                CompilationBudget.Checkpoint();
                if (consumers.Contains(reader)) continue;
                if (use == null) return null;
                if (plan.ReadsData(reader, current) || readOnly && plan.ReadOnlyAlias(reader)) continue;
                // A plain store can change the value, but cannot invalidate
                // the set of keys or the declared type of a required slot.
                if (readOnly && reader is { Kind: OpKind.Write, Name: { } key, Relies: Relies.PlainMember,
                        Detail: null, Class: null, IsOpen: false, Held: null, Operands: [var owner, var item] } &&
                    owner == current && OwnName(key) && item.TypeOf.Only(Kinds.Primitive) &&
                    records.All(row => Proven(Evidence.Writable(row, key, HilShapes.StoredType(item))))) continue;
                return null;
            }
        }
        return records;

        bool Follow(HilAlternatives plan, Operand input, Op? edge)
        {
            var node = (plan, input);
            if (!edges.TryGetValue(node, out var nextUses))
            {
                edges.Add(node, nextUses = []);
                pending.Enqueue(node);
            }
            else if (!readOnly && edge != null && !nextUses.Contains(edge)) return false;
            if (edge != null) nextUses.Add(edge);
            return true;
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
        recordUses.AddRange(copied);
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
                else if (TypedAlias(op)) TypedFields(op);
                else if (op.Operands is [var source] && source.TypeOf.IsOpen &&
                    LiteralInputs(source, op) is { } inputs &&
                    ShapeArms(op.Result!.Type) is [View { ClassName: null } expected] &&
                    inputs.All(actual => Proven(Evidence.Assignable(actual, expected))))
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

    private readonly List<Op> recordUses = [];
    private readonly HashSet<Op> copied = [];
}
