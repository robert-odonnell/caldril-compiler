using System.Numerics;
namespace Caldril.Hil;

// Names and other things by number, in the order they are first seen.
internal sealed class Numbers<T> where T : notnull
{
    private readonly Dictionary<T, int> known = [];
    internal List<T> All { get; } = [];

    internal int Of(T one)
    {
        if (known.TryGetValue(one, out var id)) return id;
        known[one] = All.Count;
        All.Add(one);
        return All.Count - 1;
    }

    internal int? Known(T one) => known.TryGetValue(one, out var id) ? id : null;
}

// A set of numbers that does not change any more. A small one is a list in order, and a large one a bit for each number,
// or another set with what there is besides: in a large program most are the set of a function that is called, and little more.
internal sealed class IdSet
{
    internal static readonly IdSet Empty = new(null, [], null, 0);
    // How many sets one can be made of. Each has to be looked in.
    private const int Deepest = 12;
    private readonly IdSet? of;
    private readonly int[] few;
    private readonly ulong[]? bits;
    private readonly int depth;

    private IdSet(IdSet? of, int[] few, ulong[]? bits, int count) => (this.of, this.few, this.bits, Count, depth) = (of, few, bits, count, of is null ? 0 : of.depth + 1);

    internal int Count { get; }

    internal bool Contains(int id)
    {
        for (var at = this; at is not null; at = at.of)
            if (at.bits is null ? Array.BinarySearch(at.few, id) >= 0 : (uint)(id >> 6) < at.bits.Length && (at.bits[id >> 6] >> (id & 63) & 1) != 0) return true;
        return false;
    }

    internal IEnumerable<int> Ids
    {
        get
        {
            List<int> all = [];
            for (var at = this; at is not null; at = at.of)
            {
                all.AddRange(at.few);
                for (var word = 0; word < at.bits?.Length; word++)
                    for (var left = at.bits[word]; left != 0; left &= left - 1) all.Add((word << 6) + BitOperations.TrailingZeroCount(left));
            }
            all.Sort();
            return all;
        }
    }

    // What one is made with, and then the next. It begins with a set that is all in it, if there is one.
    internal sealed class Builder(int size)
    {
        private readonly ulong[] bits = new ulong[(size + 63) >> 6];
        // The words that are not zero, or were not.
        private readonly List<int> touched = [];
        private readonly List<int> more = [];
        private IdSet? first;
        private int count;

        internal void Begin(IdSet set)
        {
            Add(set);
            more.Clear();
            first = set;
        }

        internal void Add(int id) => Add(id >> 6, 1UL << (id & 63));

        private void Add(int at, ulong given)
        {
            var before = bits[at];
            var fresh = given & ~before;
            if (fresh == 0) return;
            if (before == 0) touched.Add(at);
            count += BitOperations.PopCount(fresh);
            bits[at] = before | fresh;
            for (var left = fresh; left != 0; left &= left - 1) more.Add((at << 6) + BitOperations.TrailingZeroCount(left));
        }

        internal void Add(IdSet other)
        {
            for (var at = other; at is not null; at = at.of)
            {
                foreach (var id in at.few) Add(id);
                for (var word = 0; word < at.bits?.Length; word++)
                    if (at.bits[word] != 0) Add(word, at.bits[word]);
            }
        }

        internal void Remove(int id)
        {
            var bit = 1UL << (id & 63);
            if ((bits[id >> 6] & bit) == 0) return;
            bits[id >> 6] &= ~bit;
            count--;
            if (!more.Remove(id)) first = null;
        }

        // Takes what was added, and is empty again.
        internal IdSet Take()
        {
            IdSet made;
            if (count == 0) made = Empty;
            else if (first?.Count == count) made = first;
            else if (first is { Count: > 0 } && first.depth < Deepest && more.Count <= 2 * bits.Length)
            {
                more.Sort();
                made = new(first, [.. more], null, count);
            }
            else if (count <= 2 * bits.Length) made = new(null, [.. All()], null, count);
            else made = new(null, [], (ulong[])bits.Clone(), count);
            foreach (var at in touched) bits[at] = 0;
            touched.Clear();
            more.Clear();
            (first, count) = (null, 0);
            return made;
        }

        private IEnumerable<int> All()
        {
            touched.Sort();
            var last = -1;
            foreach (var at in touched)
            {
                // One that became zero and was filled again is there twice.
                if (at == last) continue;
                last = at;
                for (var left = bits[at]; left != 0; left &= left - 1) yield return (at << 6) + BitOperations.TrailingZeroCount(left);
            }
        }
    }
}
