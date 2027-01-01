using System.Diagnostics.CodeAnalysis;

namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    // Only objects with live exports or mapped arguments need this table.
    private sealed class PropertySlots<T> where T : class
    {
        private readonly ObjectTable<Dictionary<Key, T>> slots = new();

        internal T this[(Obj Owner, Key Name) key]
        {
            set
            {
                if (!slots.TryGetValue(key.Owner, out var table)) slots[key.Owner] = table = [];
                table[key.Name] = value;
            }
        }

        internal bool TryGetValue((Obj Owner, Key Name) key, [NotNullWhen(true)] out T? value)
        {
            value = slots.GetValueOrDefault(key.Owner)?.GetValueOrDefault(key.Name);
            return value != null;
        }

        internal bool ContainsKey((Obj Owner, Key Name) key) => TryGetValue(key, out _);
        internal void Remove((Obj Owner, Key Name) key) => slots.GetValueOrDefault(key.Owner)?.Remove(key.Name);
    }
}
