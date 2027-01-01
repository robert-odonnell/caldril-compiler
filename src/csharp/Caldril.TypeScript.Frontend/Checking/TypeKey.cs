using System.Diagnostics.CodeAnalysis;

namespace Caldril.TypeScript.Frontend.Checking;

// Most entries need only two type ids. Keep text for longer lists and for
// keys that also describe an alias, an origin or generic arguments.
internal readonly record struct TypeKey(int Left, int Right, string? Text = null)
{
    internal TypeKey(string text) : this(0, 0, text) { }
}

internal sealed class TypeKeyTable<T>
{
    private readonly Dictionary<(int, int), T> pairs = [];
    private readonly Dictionary<string, T> other = new(StringComparer.Ordinal);

    internal int Count => pairs.Count + other.Count;

    internal bool TryGetValue(TypeKey key, [MaybeNullWhen(false)] out T value) =>
        key.Text is null ? pairs.TryGetValue((key.Left, key.Right), out value) : other.TryGetValue(key.Text, out value);

    internal T this[TypeKey key]
    {
        set
        {
            if (key.Text is null) pairs[(key.Left, key.Right)] = value;
            else other[key.Text] = value;
        }
    }
}

// Queries about one type share its id. Keep each kind of answer on its own pages.
internal sealed class TypeCache
{
    private readonly LinkTable<Type>?[] kinds = new LinkTable<Type>?[Enum.GetValues<CachedTypeKind>().Length];

    internal Type? GetValueOrDefault((CachedTypeKind Kind, int Id) key) =>
        kinds[(int)key.Kind]?.Get(key.Id);

    internal bool TryGetValue((CachedTypeKind Kind, int Id) key, [NotNullWhen(true)] out Type? value)
    {
        value = GetValueOrDefault(key);
        return value is not null;
    }

    internal Type this[(CachedTypeKind Kind, int Id) key]
    {
        set => (kinds[(int)key.Kind] ??= new()).Set(key.Id, value);
    }
}
