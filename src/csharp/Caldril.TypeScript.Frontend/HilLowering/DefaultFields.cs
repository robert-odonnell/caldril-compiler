using Caldril.Hil;
using Caldril.Shapes;
using Op = Caldril.Hil.Op;
using Program = Caldril.Hil.Program;
using Operand = Caldril.Hil.Operand;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly Dictionary<Op, View> defaultLayouts = [];

    private readonly Dictionary<Op, Op> partialJoins = [];

    private readonly HashSet<(Op Copy, string Field)> requiredCopyFields = [];

    // spec: TS-COLLECTION-001(44), TS-OBJECT-019(2). Reserve space
    // for missing properties without creating own keys. A typed use
    // of a required field checks it after the pattern or test.
    private void PlanDefaults()
    {
        foreach (var scope in program.Functions)
        {
            var steps = StepsOf(scope);
            // Only an object or a choice of one starts any of this.
            if (!Array.Exists(steps, static s => s.Kind is OpKind.If or OpKind.Object or OpKind.Rest)) continue;
            Dictionary<Operand, HashSet<Key>> missing = [];
            Dictionary<Operand, Op>? makers = null;
            Op? MadeBy(Operand value) =>
                (makers ??= steps.Where(s => s.Result != null).ToDictionary(Operand (s) => s.Result!)).GetValueOrDefault(value);
            // spec: CMP-HIL-006(16). A removed field starts absent and
            // enters the enumeration order only on its first write.
            if (project != null)
                foreach (var copy in steps)
                    if (copy.Kind == OpKind.Rest && project.RestPlaces.TryGetValue(copy, out var place) &&
                        copy.Result?.Type.Shape?.Value.Arms.ToArray() is [View rest] &&
                        place.Shape?.Value.Arms.ToArray() is [View destination])
                        defaultLayouts[copy] = new View(rest.Ordered.Concat(destination.Ordered.Where(m =>
                            m.Optional && !rest.Keys.Contains(m.Key))));
            foreach (var step in steps)
            {
                if (step.Kind == OpKind.Store && step.Variable is { Changes: false } local &&
                    step.Operands is [var stored] && missing.TryGetValue(stored, out var keys))
                    missing[new Operand.Named(local)] = keys;
                if (step.Kind is not (OpKind.If or OpKind.Object) || step.Result is not { } result || result.Type.Shape?.Value.Arms.Where(a => a != Ty.Null && a != Ty.Undefined).ToArray() is not
                    [View { ClassName: null, Tail.Kind: TailKind.Open or TailKind.Exact } wanted]) continue;
                if (step.Kind == OpKind.If)
                {
                    if (step.Operands[0] is not Operand.Temp test || MadeBy(test) is not
                        { Kind: OpKind.Absent or OpKind.Truth, Operands: [var input] } ||
                        input is not Operand.Temp read || !read.Type.May(Kinds.Absent) && MadeBy(read)?.Detail != "or absent") continue;
                    foreach (var region in step.Regions)
                    {
                        if (region.Body is not [.., { Kind: OpKind.Object, Result: { } made } literal,
                            { Kind: OpKind.Give, Operands: [var arm] }] || arm != made ||
                            made.Type.Shape?.Value.Arms.ToArray() is not [View { Tail.Kind: TailKind.Exact } layout]) continue;
                        var extra = wanted.Ordered.Where(m => !layout.Keys.Contains(m.Key)).ToArray();
                        var absentKeys = wanted.Ordered.Where(m => !m.Optional &&
                            !layout.Ordered.Any(field => field.Key == m.Key && !field.Optional)).Select(m => m.Key).ToHashSet();
                        if (absentKeys.Count == 0 || extra.Any(m => m.Kind != MemberKind.Data || m.Key.Kind != KeyKind.Text)) continue;
                        // spec: CMP-HIL-005(9,11). The literal has its own layout.
                        // Adding an optional slot cannot satisfy a required view.
                        // A value that goes anywhere else needs the common one.
                        if (steps.Any(s => s.Kind == OpKind.Store && s.Operands is [var value] && value == result) && OnlyLookups(result))
                        {
                            partialJoins[step] = literal;
                            defaultLayouts[literal] = layout;
                        }
                        else if (extra.Length != 0)
                            defaultLayouts[literal] = new View([.. layout.Ordered, .. extra.Select(m => m with { Optional = true })]);
                        missing[result] = absentKeys;
                    }
                }
                if (step.Kind != OpKind.Object || !step.Parts.Any(p => p.Kind == PartKind.Spread)) continue;
                HashSet<Key> absent = [];
                HashSet<Key> overwritten = [];
                // What a member before the spread supplies is there, whatever the spread adds.
                HashSet<Key> definite = [];
                foreach (var part in step.Parts)
                {
                    // spec: TS-PATTERN-013(9). A nullish operand
                    // contributes no keys. Earlier definite writes survive.
                    if (part.Kind == PartKind.Spread && part.Value.TypeOf.May(Kinds.Absent) &&
                        part.Value.TypeOf.Shape?.Value is { } optional)
                        foreach (var key in optional.Arms.OfType<View>().SelectMany(v => v.Keys))
                            if (!step.Parts.Any(p => p.Kind == PartKind.Member && p.Name == key.Name))
                                absent.Add(key);
                    // spec: TS-PATTERN-013(9). An own property whose
                    // value is undefined replaces an earlier object, even
                    // where the inferred spread type omits undefined.
                    if (part.Kind == PartKind.Spread && part.Value.TypeOf.Shape?.Value is { } spread)
                        foreach (var field in spread.Arms.OfType<View>().SelectMany(v => v.Ordered))
                            if (field.Type.Arms.Contains(Ty.Undefined) &&
                                wanted.Ordered.Any(m => m.Key == field.Key && m.Type.Arms.ToArray() is [View]))
                                overwritten.Add(field.Key);
                    if (part.Kind == PartKind.Spread && missing.TryGetValue(part.Value, out var fields))
                        absent.UnionWith(fields.Where(key => !definite.Contains(key)));
                    if (part.Kind == PartKind.Member && part.Name != null)
                    {
                        definite.Add(new Key(part.Name));
                        absent.Remove(new Key(part.Name));
                        overwritten.Remove(new Key(part.Name));
                    }
                }
                // spec: CMP-HIL-005(3,5,9). Keep an inferred copy's actual
                // fields. At a typed destination a required object must
                // still be present, even when its storage is erased.
                if (overwritten.Count != 0)
                {
                    var destination = Consumers(scope, result) switch
                    {
                        [{ Kind: OpKind.Return }] => scope.Result,
                        [{ Kind: OpKind.Store, Variable: { IsInferred: false } target }] => target.Type,
                        [{ Kind: OpKind.View, Result: { } view }] => view.Type,
                        _ => null,
                    };
                    foreach (var key in overwritten)
                    {
                        unionFields.Add((wanted, key.Name));
                        // The variable describes the same record.
                        if (Consumers(scope, result) is [{ Kind: OpKind.Store, Variable: { IsInferred: true } own }] &&
                            own.Type.Shape?.Value.Arms.ToArray() is [View { ClassName: null, Tail.Kind: TailKind.Exact } held])
                            unionFields.Add((held, key.Name));
                        if (destination?.Shape?.Value.Arms.ToArray() is [View declared] &&
                            declared.Ordered.Any(m => m.Key == key && !m.Optional && m.Type.Arms.ToArray() is [View]))
                            requiredCopyFields.Add((step, key.Name));
                    }
                }
                if (absent.Count == 0) continue;
                defaultLayouts[step] = new View(wanted.Ordered.Select(m => absent.Contains(m.Key) ? m with { Optional = true } : m));
                missing[result] = absent;
            }

            // Every use of the value, and of its private copies, is a lookup or a test.
            bool OnlyLookups(Operand row) => steps.Where(s => s.Uses.Contains(row)).All(use => use.Kind switch
            {
                OpKind.Store => use.Variable is { Kind: VariableKind.Const, IsInferred: true, IsCaptured: false } copy &&
                    copy.Owner == scope && !exported.Contains(copy) && OnlyLookups(new Operand.Named(copy)),
                OpKind.Read or OpKind.Same or OpKind.Has or OpKind.Truth or OpKind.Absent => true,
                _ => false,
            });
        }
    }
}
