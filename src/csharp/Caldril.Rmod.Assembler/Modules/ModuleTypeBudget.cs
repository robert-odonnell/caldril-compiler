using Caldril.Core;

namespace Caldril.Modules;

// Count shared subgraphs once, but charge their expanded cost at every use.
// This preflight also protects callers that construct an image without a reader.
internal sealed class ModuleTypeBudget(bool aggregate = false)
{
    private readonly Dictionary<ModuleTypeIdentity, (int Size, int Depth, long Text)> costs = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<ModuleTypeIdentity> active = new(ReferenceEqualityComparer.Instance);
    private long work;
    private long textWork;

    internal static void Validate(IEnumerable<ModuleTypeIdentity> types)
    {
        var budget = new ModuleTypeBudget(aggregate: true);
        foreach (var type in types)
            if (type is not null) budget.Check(type);
    }

    internal void Check(ModuleTypeIdentity type) => Visit(type, 0);

    private (int Size, int Depth, long Text) Visit(ModuleTypeIdentity type, int nesting)
    {
        CompilationBudget.Checkpoint();
        if (nesting > TypeLimits.Nesting) throw new ResourceLimitException($"Type nesting exceeds the limit of {TypeLimits.Nesting}.");
        if (costs.TryGetValue(type, out var cost)) return cost;
        if (!active.Add(type)) throw new InvalidDataException("Cyclic structural type identity.");
        var size = 1;
        var depth = 1;
        long text = type switch
        {
            ModuleTypeIdentity.StringChoice choice => choice.Values.IsDefault ? 0 : choice.Values.Sum(s => (long)(s?.Length ?? 0)),
            ModuleTypeIdentity.Nominal nominal => (long)(nominal.Module.Value?.Length ?? 0) + (nominal.Name?.Length ?? 0) +
                (nominal.Namespace.Segments.IsDefault ? 0 : nominal.Namespace.Segments.Sum(s => (long)(s?.Length ?? 0))),
            _ => 0
        };
        foreach (var child in Children(type))
        {
            if (child is null) continue; // The structural verifier diagnoses missing children.
            var nested = Visit(child, nesting + 1);
            size += nested.Size;
            text += nested.Text;
            depth = Math.Max(depth, nested.Depth + 1);
            if (size > TypeLimits.ExpandedSize) throw new ResourceLimitException($"Expanded type size exceeds the limit of {TypeLimits.ExpandedSize} nodes.");
        }
        if (depth > TypeLimits.Nesting) throw new ResourceLimitException($"Type nesting exceeds the limit of {TypeLimits.Nesting}.");
        active.Remove(type);
        if (text > 65536 || aggregate && (textWork += text) > 4_000_000)
            throw new ResourceLimitException("Expanded type text budget exceeded.");
        costs.Add(type, (size, depth, text));
        if (aggregate && (work += size) > 1_000_000)
            throw new ResourceLimitException("Type work exceeds the limit of 1000000 nodes.");
        return (size, depth, text);
    }

    private static IEnumerable<ModuleTypeIdentity> Children(ModuleTypeIdentity type) => type switch
    {
        ModuleTypeIdentity.Array array => [array.Element.Identity],
        ModuleTypeIdentity.Constructed constructed => constructed.Arguments.IsDefault ? [] : constructed.Arguments.Select(a => a.Identity).Prepend(constructed.Definition),
        ModuleTypeIdentity.Function function => function.Parameters.IsDefault ? [] : function.Parameters.Select(p => p.Type.Identity).Prepend(function.ReturnType.Identity),
        ModuleTypeIdentity.Union union => union.Members.IsDefault ? [] : union.Members.Select(m => m.Identity),
        ModuleTypeIdentity.Tuple tuple => tuple.Elements.IsDefault ? [] : tuple.Elements.Select(e => e.Identity),
        ModuleTypeIdentity.Shape shape => shape.Members.IsDefault ? [] : shape.Members.Where(static m => m is not null)
            .SelectMany(static m => (m.Parameters.IsDefault ? [] : m.Parameters.Select(static p => p.Identity)).Append(m.Type.Identity)),
        _ => []
    };
}
