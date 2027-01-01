namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private readonly ObjectTable<(string Kind, List<Entry?> Items)> collections = new();
    private static int FindEntry(List<Entry?> table, object? key) =>
        table.FindIndex(e => e != null && Equals(e.Key, key));

    private void SetMethods()
    {
        foreach (var name in new[] { "union", "intersection", "difference", "symmetricDifference", "isSubsetOf", "isSupersetOf", "isDisjointFrom" })
            Fn(prototypes["Set"], name, 1, (x, a) => SetMethod(name, Require(x), Require(Arg(a))));
    }

    private object SetMethod(string name, Obj self, Obj other)
    {
        if (!collections.TryGetValue(self, out var data) || data.Kind != "Set") throw Fail("Expected a set");
        var source = data.Items;
        double size = Math.Truncate(Num(Get(other, "size")));
        if (double.IsNaN(size)) throw Fail("Invalid set size");
        if (size < 0) throw Fail("Negative set size", "RangeError");
        var has = Get(other, "has");
        if (!Callable(has)) throw Fail("Expected has");
        var keys = Get(other, "keys");
        if (!Callable(keys)) throw Fail("Expected keys");
        int count = source.Count(e => e != null);
        if (name == "isSubsetOf" && count > size || name == "isSupersetOf" && count < size) return false;
        bool query = name.StartsWith("is", StringComparison.Ordinal);
        List<Entry?> result = query || name == "intersection" ? [] : [.. source];
        void Add(object? x)
        {
            if (FindEntry(result, x) < 0) result.Add(new(x, x));
        }
        if (name == "isSubsetOf" || count <= size && name is "intersection" or "isDisjointFrom" or "difference")
        {
            var table = name == "difference" ? result : source;
            for (int i = 0; i < table.Count; i++)
            {
                if (table[i] is not { } entry) continue;
                bool present = Truth(Call(has, other, entry.Key));
                if (query && present == (name == "isDisjointFrom")) return false;
                if (present && name == "intersection") Add(entry.Key);
                if (present && name == "difference") result[i] = null;
            }
        }
        else
        {
            var iterator = Require(Call(keys, other));
            var cursor = new Cursor(this, iterator, Get(iterator, "next"));
            foreach (var item in cursor.All())
            {
                var key = item is 0d ? 0d : item;
                bool present = FindEntry(source, key) >= 0;
                if (query && present == (name == "isDisjointFrom")) { cursor.Close(); return false; }
                if (name == "union" || name == "intersection" && present || name == "symmetricDifference" && !present) Add(key);
                else if (name is "difference" or "symmetricDifference" && FindEntry(result, key) is int i && i >= 0)
                    result[i] = null;
            }
        }
        if (query) return true;
        var set = Create("Set");
        collections[set] = ("Set", result);
        return set;
    }
}
