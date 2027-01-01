namespace Caldril.Hil;

// Which functions lead to which, to say of each what it comes to through all of them. Functions that lead to each other
// come to the same, and one that adds nothing to what it leads to has the very set of that one, so that a large program
// in which nearly everything reaches nearly everything has few sets. A list of functions that many calls have in common,
// such as a method with all that take its place, is one step on the way and not an edge for each.
internal sealed class CallGraph
{
    private readonly IReadOnlyList<Function> functions;
    private readonly Dictionary<object, int> numbers = new(ReferenceEqualityComparer.Instance);
    private readonly List<int[]> next = [];
    // The circle each belongs to. What a circle leads to outside itself has a smaller number.
    private readonly int[] circle;
    private readonly List<int[]> members = [];

    internal CallGraph(IReadOnlyList<Function> functions, Func<Function, IEnumerable<IReadOnlyList<Function>>> leads)
    {
        this.functions = functions;
        foreach (var f in functions) numbers.Add(f, numbers.Count);
        var lists = new List<IReadOnlyList<Function>>();
        foreach (var f in functions) next.Add([.. leads(f).Select(NumberOf).Where(static to => to >= 0).Distinct()]);
        // A list is found where it is used.
        for (var i = 0; i < lists.Count; i++) next.Add([.. lists[i].Select(one => numbers.GetValueOrDefault(one, -1)).Where(static to => to >= 0).Distinct()]);
        circle = new int[next.Count];
        Circles();

        int NumberOf(IReadOnlyList<Function> list)
        {
            if (list.Count == 0) return -1;
            if (list.Count == 1) return numbers.GetValueOrDefault(list[0], -1);
            if (numbers.TryGetValue(list, out var known)) return known;
            lists.Add(list);
            return numbers[list] = numbers.Count;
        }
    }

    // The circles, those that are led to first (Tarjan), without recursion: calls go deep.
    private void Circles()
    {
        var (order, low) = (new int[next.Count], new int[next.Count]);
        var (open, isOpen) = (new Stack<int>(), new bool[next.Count]);
        var path = new Stack<(int Node, int Edge)>();
        var count = 0;
        for (var start = 0; start < next.Count; start++)
        {
            if (order[start] != 0) continue;
            path.Push((start, 0));
            while (path.TryPop(out var at))
            {
                var (node, edge) = at;
                if (edge == 0)
                {
                    order[node] = low[node] = ++count;
                    open.Push(node);
                    isOpen[node] = true;
                }
                else if (isOpen[next[node][edge - 1]]) low[node] = Math.Min(low[node], low[next[node][edge - 1]]);
                for (; edge < next[node].Length; edge++)
                {
                    var to = next[node][edge];
                    if (order[to] == 0) break;
                    if (isOpen[to]) low[node] = Math.Min(low[node], order[to]);
                }
                if (edge < next[node].Length)
                {
                    path.Push((node, edge + 1));
                    path.Push((next[node][edge], 0));
                    continue;
                }
                if (low[node] != order[node]) continue;
                var made = new List<int>();
                int one;
                do
                {
                    one = open.Pop();
                    isOpen[one] = false;
                    circle[one] = members.Count;
                    made.Add(one);
                } while (one != node);
                members.Add([.. made]);
            }
        }
    }

    // What each function comes to: its own and that of all it leads to. `without` is what does not go further than the
    // function, though it may come from one it leads to.
    internal Reached Of(int size, Func<Function, IEnumerable<int>> own, Func<Function, IEnumerable<int>>? without = null)
    {
        var sets = new IdSet[members.Count];
        var builder = new IdSet.Builder(size);
        var seen = new int[members.Count];
        for (var at = 0; at < sets.Length; at++)
        {
            // The largest of what it leads to first: most of them add nothing to it.
            IdSet? largest = null;
            foreach (var to in members[at].SelectMany(node => next[node]))
                if (circle[to] != at && (largest is null || sets[circle[to]].Count > largest.Count)) largest = sets[circle[to]];
            if (largest is not null) builder.Begin(largest);
            foreach (var node in members[at])
            {
                if (node < functions.Count)
                    foreach (var id in own(functions[node])) builder.Add(id);
                foreach (var to in next[node])
                {
                    var other = circle[to];
                    if (other == at || seen[other] == at + 1) continue;
                    seen[other] = at + 1;
                    if (sets[other] != largest) builder.Add(sets[other]);
                }
            }
            if (without is not null)
                foreach (var id in members[at].Where(node => node < functions.Count).SelectMany(node => without(functions[node]))) builder.Remove(id);
            sets[at] = builder.Take();
        }
        return new(this, sets);
    }

    internal sealed class Reached(CallGraph graph, IdSet[] sets)
    {
        internal IdSet this[Function f] => graph.numbers.TryGetValue(f, out var id) ? sets[graph.circle[id]] : IdSet.Empty;

        // Of all in a list together, where the list was one of those that lead somewhere.
        internal IEnumerable<IdSet> Of(IReadOnlyList<Function> list) => list.Count > 1 && graph.numbers.TryGetValue(list, out var id) ? [sets[graph.circle[id]]] : list.Select(f => this[f]);
    }
}
