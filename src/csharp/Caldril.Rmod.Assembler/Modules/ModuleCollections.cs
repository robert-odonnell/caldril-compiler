using System.Collections;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;

namespace Caldril.Modules;

/// <summary>
/// An immutable, one-based table keyed by an RMOD-specific typed identifier.
/// The default identifier value (zero) never names an entry.
/// </summary>
[SuppressMessage(
    "Naming",
    "CA1710:Identifiers should have correct suffix",
    Justification = "FrozenArena is the normative assembler model name.")]
public sealed class FrozenArena<TId, TValue> : IReadOnlyCollection<TValue>
    where TId : struct, IModuleArenaId<TId>
    where TValue : class
{
    private readonly ImmutableArray<TValue> values;

    internal FrozenArena(ImmutableArray<TValue> values)
    {
        if (values.IsDefault)
            throw new ArgumentException("An arena must be initialized.", nameof(values));
        this.values = values;
    }

    [SuppressMessage(
        "Design",
        "CA1000:Do not declare static members on generic types",
        Justification = "The typed empty arena preserves its key/value type relationship.")]
    public static FrozenArena<TId, TValue> Empty { get; } = new([]);

    public int Count => values.Length;
    public int Length => values.Length;
    public ImmutableArray<TValue> Values => values;

    public TValue this[TId id]
    {
        get
        {
            var index = id.Value - 1;
            if ((uint)index >= (uint)values.Length)
                throw new ArgumentOutOfRangeException(nameof(id), $"Invalid {typeof(TId).Name} value {id.Value}.");
            return values[index];
        }
    }

    public IEnumerator<TValue> GetEnumerator() => ((IEnumerable<TValue>)values).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        return GetEnumerator();
    }
}

/// <summary>
/// The immutable RMOD string table. Its typed construction API is one-based;
/// RMOD v6 serializes checked zero-based string-table indexes.
/// </summary>
[SuppressMessage(
    "Naming",
    "CA1710:Identifiers should have correct suffix",
    Justification = "ModuleStringPool is the normative assembler model name.")]
public sealed class ModuleStringPool : IReadOnlyCollection<string>
{
    private readonly ImmutableArray<string> values;

    internal ModuleStringPool(ImmutableArray<string> values, int debugDocumentCount = 0)
    {
        if (values.IsDefault)
            throw new ArgumentException("A string pool must be initialized.", nameof(values));
        this.values = values;
        DebugDocumentCount = debugDocumentCount;
    }

    public int Count => values.Length;
    public int Length => values.Length;
    public ImmutableArray<string> Values => values;
    internal int DebugDocumentCount { get; }
    internal ReadOnlySpan<string> OrdinaryValues => values.AsSpan(0, values.Length - DebugDocumentCount);

    public string this[ModuleStringId id]
    {
        get
        {
            var index = id.Value - 1;
            if ((uint)index >= (uint)values.Length)
                throw new ArgumentOutOfRangeException(nameof(id), $"Invalid ModuleStringId value {id.Value}.");
            return values[index];
        }
    }

    public IEnumerator<string> GetEnumerator() => ((IEnumerable<string>)values).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        return GetEnumerator();
    }
}

internal sealed class ArenaBuilder<TId, TValue>
    where TId : struct, IModuleArenaId<TId>
    where TValue : class
{
    private readonly List<TValue> values = [];

    public int Count => values.Count;

    public TId Add(TValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        values.Add(value);
        return TId.FromValue(values.Count);
    }

    public FrozenArena<TId, TValue> Freeze() => new([.. values]);
}
