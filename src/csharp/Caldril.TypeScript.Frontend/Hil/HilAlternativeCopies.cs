using Caldril.Core;
using Caldril.Hil;
using Caldril.Shapes;
using Op = Caldril.Hil.Op;
using Operand = Caldril.Hil.Operand;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilAlternatives
{
    private static bool FreshDataCopy(Op op) => op is
        { Kind: OpKind.Call, Target: Target.Library { Name: "Object.assign" }, Detail: "fresh assignment",
            IsOpen: false, Result: not null, Relies: Relies.FixedGlobal | Relies.AllShown,
            Parts: [{ Value: Operand.Temp }, _, ..] } && op.Parts.All(p => p.Kind == PartKind.Item);

    // spec: CMP-HIL-006(43,47). An opaque intersection supplies no
    // evidence for typed reads. If only keys are requested, no caller
    // depends on such a read. Preserve the original alias bindings.
    private bool OnlyKeys(Operand value) => uses.ContainsKey(value) && AllUses(value, [], (alias, use) =>
        keyLoops.Contains(use) || use is { Target: Target.Library { Name: "Object.keys" },
            Relies: Relies.FixedGlobal, Parts: [{ Kind: PartKind.Item } item] } &&
            item.Value == alias && Direct(use));

    // spec: CMP-HIL-006(46,47). A fresh assignment has no other owner.
    // Treat its literal fields as the first writes. Rest has already
    // evaluated its selected bindings, including any default expressions.
    private void CopyFields(Op op)
    {
        if (op.Result?.Type.Shape == null) return;
        IReadOnlyList<Part> parts = op.Parts;
        Dictionary<Op, Op[]> proposed = [];
        HashSet<string> omitted = new(StringComparer.Ordinal);
        if (op.Kind == OpKind.Rest)
        {
            foreach (var key in op.Operands.Skip(1))
            {
                if (KnownKeys(key) is not [var name]) return;
                omitted.Add(name);
            }
            parts = [new(PartKind.Spread, null, op.Operands[0])];
        }
        else if (op.Kind == OpKind.Call)
        {
            if (level < 4 && (keyLoops.Count == 0 || !OnlyKeys(op.Result))) return;
            var target = parts[0].Value;
            if (!Direct(op) || uses.GetValueOrDefault(target) is not [var use] || use != op ||
                !definitions.TryGetValue(target, out var made) || !Literal(made)) return;
            parts = [.. made.Parts, .. parts.Skip(1).Select(p => new Part(PartKind.Spread, null, p.Value))];
            proposed.Add(made, []);
            if (op.Held != null) proposed.Add(definitions[op.Held], []);
        }

        // Reject an external or mutable input before forcing the result
        // shape. Opening a generic result can exhaust the shape budget.
        if (parts.Any(p => p.Kind != PartKind.Spread &&
            (p is not { Kind: PartKind.Member, Name: not null and not "__proto__" } ||
             !p.Value.TypeOf.Only(Kinds.Primitive)))) return;
        Dictionary<Operand, List<View>> sources = [];
        foreach (var part in parts)
        {
            if (part.Kind != PartKind.Spread || sources.ContainsKey(part.Value)) continue;
            if (LiteralInputs(part.Value, op) is not { Count: > 0 } inputs) return;
            sources.Add(part.Value, inputs);
        }
        if (sources.Count == 0) return;
        var arms = ShapeArms(op.Result.Type);
        if (arms is [View { ClassName: null, Tail.Kind: TailKind.Open or TailKind.Exact } expected])
        {
            if (!CopyFits(parts, sources, expected, omitted) || !DestinationsFit(op, sources, expected, omitted)) return;
        }
        else if (op.Kind != OpKind.Call || arms is not [var arm] || arm != Ty.Never || !OnlyKeys(op.Result)) return;

        // If every input has one layout we can keep subsequent private
        // edits on a map, including deletes through another local name.
        if (op.Kind == OpKind.Object && sources.Values.All(inputs =>
                inputs.Skip(1).All(v => v.Ordered.SequenceEqual(inputs[0].Ordered))))
        {
            MappedCopy(op, sources);
            if (changes.ContainsKey(op)) return;
        }
        // Below level 4 the copy itself is allowed. Only a later delete needs a map.
        if (level < 4 && op.Kind == OpKind.Object) return;

        // A dictionary shows every key, including those left out of the
        // parameter's type. Build a real record for callers of this helper.
        List<Op> steps = [];
        List<Part> fields = [];
        foreach (var part in parts)
            fields.Add(part.Kind == PartKind.Spread
                ? part with { Value = Snapshot(part.Value, op.At, steps) } : part);
        steps.Add(op.Kind == OpKind.Rest
            ? new(OpKind.Rest) { Operands = [fields[0].Value, .. op.Operands.Skip(1)], Result = op.Result, At = op.At }
            : new(OpKind.Object) { Parts = fields, Result = op.Result, At = op.At });
        proposed.Add(op, [.. steps]);
        Commit(proposed);
    }

    // spec: CMP-HIL-006(47). The copy has the type of its expression, which
    // names no hidden key. A fresh object may go to a place with further
    // optional members, and a hidden key can be one of those with another type.
    private bool DestinationsFit(Op op, Dictionary<Operand, List<View>> sources, View expected, HashSet<string> omitted)
    {
        var hidden = sources.Values.SelectMany(static inputs => inputs).SelectMany(static input => input.Ordered)
            .Where(field => !omitted.Contains(field.Key.Name) && !expected.Facts.Members.ContainsKey(field.Key)).ToArray();
        if (hidden.Length == 0 || !uses.TryGetValue(op.Result!, out var readers)) return true;
        foreach (var use in readers)
        {
            if (ReadsData(use, op.Result!) || use is { Kind: OpKind.Call, Relies: Relies.FixedGlobal,
                    Target: Target.Library { Name: "Console.log" or "JSON.stringify" } }) continue;
            switch (use)
            {
                case { Kind: OpKind.Return } when !function.IsAsync && !function.IsGenerator:
                    if (!Takes(function.Result)) return false;
                    break;
                case { Kind: OpKind.Store, Variable: { } local }:
                    if (!Takes(local.Type)) return false;
                    break;
                case { Kind: OpKind.Call, Target: Target.One { Function: var callee } } when use.Parts.All(static p => p.Kind == PartKind.Item):
                    for (var i = 0; i < use.Parts.Count; ++i)
                        if (use.Parts[i].Value == op.Result && (i >= callee.Parameters.Count || callee.Parameters[i].IsRest ||
                            !Takes(callee.Parameters[i].Type))) return false;
                    break;
                default: return false;
            }
        }
        return true;

        bool Takes(TypeRef place) => ShapeArms(place) is { } arms && arms.All(arm => arm is Atom ||
            arm is View { ClassName: null, Tail.Kind: TailKind.Open or TailKind.Exact } view && hidden.All(field =>
                !view.Facts.Members.TryGetValue(field.Key, out var slot) ||
                Safety.Assign(field.Type, slot.Type, Ownership.Shared).Status == Status.Proven));
    }

    // Whether the program deletes a member of this object, under this or another private name.
    private bool IsDeletedFrom(Op copy, List<Op> deletes) => deletes.Exists(delete =>
    {
        var at = delete.Operands[0];
        for (var remaining = definitions.Count; remaining-- > 0 && definitions.TryGetValue(at, out var source);)
        {
            if (source == copy) return true;
            if (source is not { Kind: OpKind.Store, Operands: [var input] }) return false;
            at = input;
        }
        return false;
    });

    // spec: CMP-HIL-006(47). Work backwards over possible last writes.
    // A later source masks an earlier field only if every caller supplies
    // that key. This avoids multiplying the alternatives of several inputs.
    private static bool CopyFits(IReadOnlyList<Part> parts, Dictionary<Operand, List<View>> sources,
        View expected, HashSet<string> omitted)
    {
        if (expected.Ordered.Any(m => m.Kind != MemberKind.Data || m.Key.Kind != KeyKind.Text) ||
            expected.Facts.Exclusions.Keys.Any(k => !omitted.Contains(k.Name))) return false;
        HashSet<string> covered = new(StringComparer.Ordinal);
        for (var i = parts.Count - 1; i >= 0; --i)
        {
            var part = parts[i];
            if (part.Name is { } name)
            {
                if (covered.Add(name) && (!expected.Facts.Members.TryGetValue(new(name), out var slot) ||
                    !HoldsKinds(slot.Type, part.Value.TypeOf.Kinds))) return false;
                continue;
            }
            var inputs = sources[part.Value];
            Dictionary<string, int> count = new(StringComparer.Ordinal);
            foreach (var input in inputs)
            {
                CompilationBudget.Checkpoint();
                foreach (var field in input.Ordered)
                {
                    var key = field.Key.Name;
                    if (omitted.Contains(key) || covered.Contains(key)) continue;
                    if (!expected.Facts.Members.TryGetValue(field.Key, out var slot))
                    {
                        if (!OwnName(key)) return false;
                        continue;
                    }
                    if (Safety.Assign(field.Type, slot.Type, Ownership.Shared).Status != Status.Proven) return false;
                    count[key] = count.GetValueOrDefault(key) + 1;
                }
            }
            foreach (var (key, n) in count)
                if (n == inputs.Count) covered.Add(key);
        }
        return expected.Ordered.All(m => m.Optional || covered.Contains(m.Key.Name));
    }

    private void MappedCopy(Op op, Dictionary<Operand, List<View>> sources)
    {
        List<Op> steps = [];
        Dictionary<string, Part> fields = new(StringComparer.Ordinal);
        foreach (var part in op.Parts)
        {
            if (part.Name is { } name)
            {
                fields[name] = part;
                continue;
            }
            foreach (var field in sources[part.Value][0].Ordered)
            {
                var type = field.Type == Ty.Number ? Number : field.Type == Ty.String ? TypeRef.Textual :
                    field.Type == Ty.Boolean ? TypeRef.Boolean : null;
                if (type == null) return;
                var item = Temp(type);
                steps.Add(new(OpKind.ReadAt) { Operands = [part.Value, Key(field.Key.Name)], Result = item,
                    Relies = Relies.PlainMember, At = op.At });
                fields[field.Key.Name] = new(PartKind.Member, field.Key.Name, item);
            }
        }
        var literal = new Op(OpKind.Object) { Parts = [.. fields.Values], Result = op.Result, At = op.At };
        if (Literal(literal)) TryObject(literal, op, steps);
    }
}
