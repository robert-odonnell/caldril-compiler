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
            if (!CanCopy(op.Result, parts, sources, expected, omitted, proposed)) return;
        }
        else if (op.Kind != OpKind.Call || arms is not [var arm] || arm != Ty.Never || !OnlyKeys(op.Result)) return;

        // If every input has one layout we can keep subsequent private
        // edits on a map, including deletes through another local name.
        if (op.Kind == OpKind.Object && proposed.Count == 0 && sources.Values.All(inputs =>
                inputs.Skip(1).All(v => v.Ordered.SequenceEqual(inputs[0].Ordered))))
        {
            MappedCopy(op, sources);
            if (changes.ContainsKey(op)) return;
        }
        // Below level 4 the copy itself is allowed. A view can still need proof.
        if (level < 4 && op.Kind == OpKind.Object && proposed.Count == 0) return;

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

    // spec: CMP-HIL-006(47,48). Collect the types a copy reaches. A
    // destination can expose an optional key omitted by the expression.
    // A view can be replaced only on a private chain ending in a return.
    private bool CheckCopyUses(Operand root, Ty copy, Dictionary<Op, Op[]> proposed)
    {
        Queue<Operand> pending = [];
        HashSet<Operand> seen = [];
        pending.Enqueue(root);
        var privateChain = true;
        Op? view = null;
        while (pending.TryDequeue(out var value))
        {
            if (!seen.Add(value)) return false;
            if (!uses.TryGetValue(value, out var readers)) continue;
            privateChain &= readers.Count == 1;
            foreach (var use in readers.Distinct())
            {
                CompilationBudget.Checkpoint();
                if (ReadsData(use, value) || use is { Kind: OpKind.Call, Relies: Relies.FixedGlobal,
                        Target: Target.Library { Name: "Console.log" or "JSON.stringify" } }) continue;
                switch (use)
                {
                    case { Kind: OpKind.Return } when !function.IsAsync && !function.IsGenerator:
                        if (!Takes(function.Result)) return false;
                        break;
                    case { Kind: OpKind.Store, Variable: { } local }:
                        if (!Takes(local.Type)) return false;
                        if (Private(local)) pending.Enqueue(new Operand.Named(local));
                        else privateChain = false;
                        break;
                    case { Kind: OpKind.View, Result: { } target, Operands: [var source] } when CopyView(use):
                        if (view != null || source != value || !Takes(target.Type) ||
                            uses.GetValueOrDefault(target) is not [{ Kind: OpKind.Return } exit] ||
                            function.Body.LastOrDefault() != exit || function.IsAsync || function.IsGenerator) return false;
                        view = use;
                        pending.Enqueue(target);
                        break;
                    case { Kind: OpKind.Call, Target: Target.One { Function: var callee } }
                        when use.Parts.All(static p => p.Kind == PartKind.Item):
                        privateChain = false;
                        for (var i = 0; i < use.Parts.Count; ++i)
                            if (use.Parts[i].Value == value && (i >= callee.Parameters.Count || callee.Parameters[i].IsRest ||
                                !Takes(callee.Parameters[i].Type))) return false;
                        break;
                    case { Kind: OpKind.Delete or OpKind.Write or OpKind.WriteAt or OpKind.ReadAt,
                        Operands: [var receiver, ..] } when receiver == value && use.Operands.Skip(1).All(v => v != value):
                    case { Kind: OpKind.Has, Operands: [_, var owner] } when owner == value:
                    case { Kind: OpKind.ForEach } when keyLoops.Contains(use):
                        privateChain = false;
                        break;
                    default: return false;
                }
            }
        }
        if (view == null) return true;
        if (!privateChain) return false;
        proposed.Add(view, [new(OpKind.Narrow) { Operands = view.Operands, From = view.Operands[0].TypeOf,
            Result = view.Result, At = view.At }]);
        return true;

        bool Takes(TypeRef type) => ShapeArms(type) is { Length: > 0 } arms &&
            arms.All(arm => arm is Atom or View { ClassName: null, Tail.Kind: TailKind.Open or TailKind.Exact }) &&
            Proven(Evidence.Initializes(copy, Ty.Or(arms.Select(Visible))));
    }

    // An inferred literal type describes the visible fields here. The
    // actual set of keys comes from the sources of the copy.
    private static Ty Visible(Ty type) => type is View { Tail.Kind: TailKind.Exact } row
        ? new View(row.Ordered, Tail.Open, row.Facts.Exclusions) : type;

    private bool CopyView(Op op) => op is { Kind: OpKind.View, Result.Type.Kinds: Kinds.Object,
        Relies: Relies.ViewHolds, Operands: [{ TypeOf.Kinds: Kinds.Object }], IsOpen: false } &&
        Bans.Refusals(op, level).Any(b => b.Name is "a view that can stop being true" or
            "an optional member the source does not mention");

    // Below level four only a deletion or a refused view needs the copy.
    private void IndexCopiedUse(Op use)
    {
        var value = use.Operands[0];
        for (var remaining = definitions.Count; remaining-- > 0 && definitions.TryGetValue(value, out var source);)
        {
            if (source.Kind == OpKind.Object)
            {
                if (source is { Relies: Relies.AllShown or Relies.None, Detail: null, IsOpen: false } &&
                    source.Parts.Any(p => p.Kind == PartKind.Spread)) copied.Add(source);
                return;
            }
            if (source is not { Kind: OpKind.Store, Operands: [var input] }) return;
            value = input;
        }
    }

    // spec: CMP-HIL-006(47,48). Preserve the spread grouping. The
    // algebra decides presence, possible last writes and their fitness
    // for each destination. Deferred questions cannot prove a copy.
    private bool CanCopy(Operand result, IReadOnlyList<Part> parts, Dictionary<Operand, List<View>> sources,
        View expected, HashSet<string> omitted, Dictionary<Op, Op[]> proposed)
    {
        if (expected.Ordered.Any(m => m.Kind != MemberKind.Data || m.Key.Kind != KeyKind.Text) ||
            expected.Facts.Exclusions.Keys.Any(k => !omitted.Contains(k.Name))) return false;
        HashSet<Key> keys = [.. expected.Keys];
        Dictionary<Operand, Ty> inputs = [];
        foreach (var (value, records) in sources)
        {
            foreach (var key in records.SelectMany(row => row.Keys))
                if (!omitted.Contains(key.Name) && keys.Add(key) && !OwnName(key.Name)) return false;
            inputs.Add(value, Ty.Or(records));
        }
        Ty? expression = null;
        Dictionary<string, Member> fields = new(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            if (part.Name is { } name)
            {
                fields[name] = new(name, HilShapes.StoredType(part.Value));
                continue;
            }
            Flush();
            Join(inputs[part.Value]);
        }
        Flush();
        if (expression == null) return false;
        if (omitted.Count != 0) expression = Symbolic.Remove(expression, [.. omitted.Select(key => new Key(key))]);
        return Proven(Evidence.Initializes(expression, Visible(expected))) &&
            (keys.Count == expected.Ordered.Length || CheckCopyUses(result, expression, proposed));

        void Join(Ty next) => expression = expression == null ? next : Symbolic.Join(expression, next);
        void Flush()
        {
            if (fields.Count == 0) return;
            Join(new View(fields.Values, Tail.Exact));
            fields.Clear();
        }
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
            if (!LoadFields(part.Value, sources[part.Value][0], op.At, steps, fields)) return;
        }
        var literal = new Op(OpKind.Object) { Parts = [.. fields.Values], Result = op.Result, At = op.At };
        if (Literal(literal)) TryObject(literal, op, steps);
    }
    private bool LoadFields(Operand input, View view, Place at, List<Op> steps, Dictionary<string, Part> fields)
    {
        foreach (var field in view.Ordered)
        {
            var type = field.Type == Ty.Number ? Number : field.Type == Ty.String ? TypeRef.Textual :
                field.Type == Ty.Boolean ? TypeRef.Boolean : null;
            if (type == null) return false;
            var item = Temp(type);
            steps.Add(new(OpKind.ReadAt) { Operands = [input, Key(field.Key.Name)], Result = item,
                Relies = Relies.PlainMember, At = at });
            fields[field.Key.Name] = new(PartKind.Member, field.Key.Name, item);
        }
        return true;
    }
}
