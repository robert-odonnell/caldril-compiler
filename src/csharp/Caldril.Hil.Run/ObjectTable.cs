using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Caldril.Hil.Run;

// An internal slot lives as long as its owner, even if its value points
// back to the owner. A table of weak keys and strong values would leak.
internal sealed class ObjectTable<T>
{
    private sealed class Box(T value)
    {
        internal T Value = value;
    }

    private readonly ConditionalWeakTable<Obj, Box> values = new();

    internal T this[Obj owner]
    {
        get => values.TryGetValue(owner, out var box) ? box.Value : throw new KeyNotFoundException();
        set
        {
            if (values.TryGetValue(owner, out var box)) box.Value = value;
            else values.Add(owner, new(value));
        }
    }

    internal bool ContainsKey(Obj owner) => values.TryGetValue(owner, out _);
    internal bool Remove(Obj owner) => values.Remove(owner);

    internal bool TryGetValue(Obj owner, [MaybeNullWhen(false)] out T value)
    {
        if (values.TryGetValue(owner, out var box))
        {
            value = box.Value;
            return true;
        }
        value = default;
        return false;
    }

    internal T? GetValueOrDefault(Obj owner) => TryGetValue(owner, out var value) ? value : default;
    internal T GetValueOrDefault(Obj owner, T fallback) => TryGetValue(owner, out var value) ? value : fallback;
}
