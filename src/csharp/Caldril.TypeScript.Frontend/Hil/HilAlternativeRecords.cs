using Caldril.Core;
using Caldril.Hil;
using Caldril.Shapes;
using Op = Caldril.Hil.Op;
using Operand = Caldril.Hil.Operand;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilAlternatives
{
    // spec: CMP-HIL-006(46,47). A private call can provide stronger
    // evidence than the declared parameter. Trace only unshared literals
    // passed directly, possibly through local constants. No assertion is
    // evidence, and nothing else may mutate the argument or its aliases.
    private List<View>? LiteralInputs(Operand value, Op use)
    {
        List<View> records = [];
        if (value is Operand.Named { Variable: { Kind: VariableKind.Parameter,
                IsCaptured: false, Changes: false } parameter })
        {
            var index = function.Parameters.IndexOf(parameter);
            if (index < 0 || function.ParameterSteps != 0 || uses.GetValueOrDefault(value) is not { } readers ||
                readers.Any(reader => reader != use && !(DataEnumeration(use) && DataEnumeration(reader) &&
                    reader.Parts[0].Value == value && Direct(reader))) || DirectCalls() is not { } calls) return null;
            foreach (var (plan, call) in calls)
                if (call.Parts.Count <= index || !Add(plan, call.Parts[index].Value, call)) return null;
        }
        else if (!Add(this, value, use)) return null;
        return records;

        bool Add(HilAlternatives plan, Operand current, Op consumer)
        {
            while (plan.uses.GetValueOrDefault(current) is [var site] && site == consumer &&
                plan.definitions.TryGetValue(current, out var source) && !plan.changes.ContainsKey(source))
            {
                CompilationBudget.Checkpoint();
                if (source.Kind == OpKind.Store && current is Operand.Named local && plan.Private(local.Variable))
                {
                    current = source.Operands[0];
                    consumer = source;
                    continue;
                }
                if (!Literal(source) || ShapeArms(current.TypeOf) is not
                        [View { Tail.Kind: TailKind.Exact, ClassName: null } shape] ||
                    !source.Parts.Select(p => p.Name).SequenceEqual(shape.Ordered.Select(m => m.Key.Name)) ||
                    shape.Ordered.Any(m => m.Optional || m.Key.Kind != KeyKind.Text)) return false;
                records.Add(shape);
                return true;
            }
            return false;
        }
    }

    private void RecordInputs()
    {
        foreach (var op in recordUses)
        {
            CompilationBudget.Checkpoint();
            if (changes.ContainsKey(op)) continue;
            // A shape query may also pause while opening a nested member.
            // Each plan is committed only after all its evidence is known.
            try
            {
                if (op.Kind == OpKind.Object) CopyFields(op);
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

    private readonly List<Op> recordUses = [];

    // Expand a proved spread into explicit reads at the original copy site.
    // Carry every own key through the fresh literal, including keys omitted
    // from a parameter's declared view. A later value keeps the first position.
    private void CopyFields(Op op)
    {
        // Reject a non-local source before forcing the type of the result.
        // An open input often has an arbitrarily large generic result.
        if (op.Result?.Type.Shape == null || op.Parts.Any(part => part.Kind != PartKind.Spread &&
            (part is not { Kind: PartKind.Member, Name: not null and not "__proto__" } ||
            !part.Value.TypeOf.Only(Kinds.Primitive)))) return;
        Dictionary<Operand, View> sources = [];
        foreach (var part in op.Parts)
        {
            if (part.Kind != PartKind.Spread) continue;
            if (LiteralInputs(part.Value, op) is not [var first, ..] inputs ||
                !inputs.All(v => v.Ordered.SequenceEqual(first.Ordered))) return;
            sources[part.Value] = first;
        }
        if (sources.Count == 0 || ShapeArms(op.Result.Type) is not
            [View { ClassName: null, Tail.Kind: not TailKind.Dictionary } expected]) return;
        List<Op> steps = [];
        Dictionary<string, (Part Part, Member Member)> fields = new(StringComparer.Ordinal);
        foreach (var part in op.Parts)
        {
            if (part.Kind == PartKind.Member && part.Name is { } name and not "__proto__" &&
                expected.Facts.Members.TryGetValue(new(name), out var member))
            {
                fields[name] = (part, member);
                continue;
            }
            if (part.Kind != PartKind.Spread) return;
            foreach (var field in sources[part.Value].Ordered)
            {
                var type = field.Type == Ty.Number ? Number : field.Type == Ty.String ? TypeRef.Textual :
                    field.Type == Ty.Boolean ? TypeRef.Boolean : null;
                if (type == null) return;
                var item = Temp(type);
                steps.Add(new(OpKind.ReadAt) { Operands = [part.Value, Key(field.Key.Name)], Result = item,
                    Relies = Relies.PlainMember, At = op.At });
                fields[field.Key.Name] = (new(PartKind.Member, field.Key.Name, item), field);
            }
        }
        var shape = new View(fields.Values.Select(entry => entry.Member), Tail.Exact);
        if (Safety.Assign(shape, new View(expected.Ordered), Ownership.Shared).Status != Status.Proven) return;
        var literal = new Op(OpKind.Object) { Parts = [.. fields.Values.Select(entry => entry.Part)], Result = op.Result, At = op.At };
        if (Literal(literal)) TryObject(literal, op, steps);
    }
}
