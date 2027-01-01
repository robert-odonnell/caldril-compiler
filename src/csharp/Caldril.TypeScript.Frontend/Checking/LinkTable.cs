using System.Numerics;

namespace Caldril.TypeScript.Frontend.Checking;

// A checker uses only some of the nodes, symbols or types in a file. Keep a page for
// each group of ids it uses, with a bit for each link and no space for absent ones.
internal sealed class LinkTable<T> where T : class
{
    private readonly Dictionary<int, Block[]> pages = [];

    internal T? Get(int id) =>
        pages.TryGetValue(id >> 12, out var page) ? page[(id >> 6) & 63].Find(1UL << id) : null;

    private ref Block For(int id)
    {
        if (!pages.TryGetValue(id >> 12, out var page))
            pages[id >> 12] = page = new Block[64];
        return ref page[(id >> 6) & 63];
    }

    internal void Set(int id, T? value)
    {
        if (value is not null) For(id).Put(1UL << id, value);
        else if (pages.TryGetValue(id >> 12, out var page)) page[(id >> 6) & 63].Clear(1UL << id);
    }

    private struct Block
    {
        private ulong present;
        private object? links;

        internal readonly T? Find(ulong bit)
        {
            if ((present & bit) == 0)
                return null;
            return links is T[] several ? several[BitOperations.PopCount(present & (bit - 1))] : (T?)links;
        }

        internal void Clear(ulong bit)
        {
            if ((present & bit) == 0) return;
            if (links is T?[] several) several[BitOperations.PopCount(present & (bit - 1))] = null;
            else
            {
                present = 0;
                links = null;
            }
        }

        internal void Put(ulong bit, T link)
        {
            if ((present & bit) != 0)
            {
                if (links is T[] several) several[BitOperations.PopCount(present & (bit - 1))] = link;
                else links = link;
            }
            else if (links is null)
                links = link;
            else if (links is T previous)
                links = bit < present ? new[] { link, previous } : new[] { previous, link };
            else
            {
                var many = (T[])links;
                var count = BitOperations.PopCount(present);
                var index = BitOperations.PopCount(present & (bit - 1));
                if (count == many.Length)
                {
                    Array.Resize(ref many, count * 2);
                    links = many;
                }
                Array.Copy(many, index, many, index + 1, count - index);
                many[index] = link;
            }
            present |= bit;
        }
    }
}

internal static class LinkTables
{
    internal static T GetOrCreate<T>(this LinkTable<T> table, int id) where T : class, new()
    {
        if (table.Get(id) is { } known) return known;
        var link = new T();
        table.Set(id, link);
        return link;
    }
}
