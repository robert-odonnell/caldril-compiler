namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private static long Truncate(double n) => double.IsNaN(n) ? 0 : (long)Math.Clamp(n, -9007199254740991d, 9007199254740991d);
    private long Int(object? x) => Truncate(Num(x));
    private long Relative(object? value, long length, long fallback)
    {
        if (value == U) return fallback;
        var index = Int(value);
        return index < 0 ? Math.Max(length + index, 0) : Math.Min(index, length);
    }

    private void Remove(Obj o, Key key)
    {
        if (!Delete(o, key)) throw Fail("Cannot delete " + StrKey(key));
        mapped.Remove((o, key));
    }

    private void Transfer(Obj from, long source, Obj to, long target)
    {
        if (!Has(from, Index(source))) Remove(to, Index(target));
        else Put(to, Index(target), Get(from, Index(source)));
    }

    private void Arrays(Obj ctor)
    {
        var proto = prototypes["Array"];
        arrayConstructor = ctor;
        Getter(ctor, Sym("species"), (x, _) => x);
        Fn(ctor, "of", 0, (x, a) => ArrayFrom(x, a, true));
        Fn(ctor, "from", 1, (x, a) => ArrayFrom(x, a, false));
        foreach (string name in new[] { "map", "filter", "some", "every", "find", "findIndex", "findLast", "findLastIndex",
            "reduce", "reduceRight", "flatMap", "forEach" })
            Fn(proto, name, 1, (x, a) => Visit(name, Box(x), a));
        foreach (string name in new[] { "push", "pop", "shift", "unshift", "splice", "slice", "at", "includes", "indexOf",
            "lastIndexOf", "reverse", "toReversed", "fill", "flat", "concat", "sort", "toSorted", "join", "copyWithin", "with" })
            Fn(proto, name, name switch
            {
                "pop" or "shift" or "reverse" or "toReversed" or "flat" => 0,
                "splice" or "slice" or "copyWithin" or "with" => 2, _ => 1
            }, (x, a) => ArrayMethod(name, Box(x), a));
        Fn(proto, "toSpliced", 2, (x, a) =>
        {
            long n = LengthOf(x);
            long start = Relative(Arg(a), n, 0);
            long remove = a.Length == 0 ? 0 : a.Length == 1 ? n - start : Math.Clamp(Int(a[1]), 0, n - start);
            long size = n - remove + Math.Max(0, a.Length - 2);
            if (size > 9007199254740991L) throw Fail("Array too long");
            if (size > uint.MaxValue) throw Fail("Invalid array length", "RangeError");
            var result = Create("Array");
            for (long i = 0; i < start; i++) Append(result, Get(x, Index(i)));
            foreach (var item in a.Skip(2)) Append(result, item);
            for (long i = start + remove; i < n; i++) Append(result, Get(x, Index(i)));
            return result;
        });
        Fn(proto, "toLocaleString", 0, (x, a) => ArrayMethod("toLocaleString", Box(x), a));
        Fn(proto, "toString", 0, (x, _) =>
        {
            var obj = Box(x);
            var join = Get(obj, "join");
            return Callable(join) ? Call(join, obj) : Tag(obj);
        });
    }

    private object? Visit(string name, Obj o, object?[] a, int? typedLength = null)
    {
        long n = typedLength ?? LengthOf(o);
        var fn = Arg(a);
        if (!Callable(fn)) throw Fail("Expected a callback");
        var result = name is "map" or "filter" or "flatMap" ? ArraySpecies(o, name == "map" ? n : 0) : Create("Array");
        long next = 0;
        bool reduce = name is "reduce" or "reduceRight";
        bool initial = a.Length > 1;
        object? acc = Arg(a, 1);
        for (long j = 0; j < n; j++)
        {
            Tick();
            long i = name is "reduceRight" or "findLast" or "findLastIndex" ? n - j - 1 : j;
            if (typedLength == null && !name.StartsWith("find", StringComparison.Ordinal) && !Has(o, Index(i))) continue;
            var value = Get(o, Index(i));
            if (reduce)
            {
                acc = initial ? Call(fn, U, acc, value, (double)i, o) : value;
                initial = true;
                continue;
            }
            var mapped = Call(fn, Arg(a, 1), value, (double)i, o);
            bool yes = Truth(mapped);
            switch (name)
            {
                case "map": Data(result, Index(i), mapped, A.Ordinary); break;
                case "flatMap": next = Flatten(result, next, mapped, 1); break;
                case "filter" when yes: Data(result, Index(next++), value, A.Ordinary); break;
                case "some" when yes: return true;
                case "every" when !yes: return false;
                case "find" or "findLast" when yes: return value;
                case "findIndex" or "findLastIndex" when yes: return (double)i;
            }
        }
        if (reduce) return initial ? acc : throw Fail("Reduce of empty array with no initial value");
        return name switch
        {
            "some" => false, "every" => true, "findIndex" or "findLastIndex" => -1d,
            "map" or "filter" or "flatMap" => result, _ => U
        };
    }

    private readonly HashSet<Obj> joining = [];
    private object? ArrayMethod(string name, Obj o, object?[] a, int? typedLength = null)
    {
        if (name == "concat") return Concat(o, a);
        if (name is "sort" or "toSorted" && Arg(a) != U && !Callable(a[0])) throw Fail("Expected a comparator");
        long n = typedLength ?? LengthOf(o);
        var x = Arg(a);
        var y = Arg(a, 1);
        var result = Create("Array");
        switch (name)
        {
            case "join" or "toLocaleString":
                string separator = name == "toLocaleString" || x == U ? "," : Str(x);
                if (!joining.Add(o)) return "";
                try
                {
                    var text = new System.Text.StringBuilder();
                    for (long i = 0; i < n; i++)
                    {
                        Tick();
                        if (i != 0) text.Append(separator);
                        var item = Get(o, Index(i));
                        if (!Absent(item)) text.Append(Str(name == "join" ? item : Call(Get(item, "toLocaleString"), item, Arg(a), Arg(a, 1))));
                    }
                    return text.ToString();
                }
                finally { joining.Remove(o); }
            case "at" or "with":
                long at = Int(x);
                if (at < 0) at += n;
                if (name == "at") return at < 0 || at >= n ? U : Get(o, Index(at));
                if (at < 0 || at >= n) throw Fail("Invalid index", "RangeError");
                if (n > uint.MaxValue) throw Fail("Invalid array length", "RangeError");
                for (long i = 0; i < n; i++) Append(result, i == at ? y : Get(o, Index(i)));
                return result;
            case "flat":
                long levels = x == U ? 1 : Math.Max(0, Int(x));
                result = ArraySpecies(o, 0);
                long next = 0;
                for (long i = 0; i < n; i++)
                {
                    Tick();
                    if (Has(o, Index(i))) next = Flatten(result, next, Get(o, Index(i)), levels);
                }
                return result;
            case "includes" or "indexOf" or "lastIndexOf":
                bool last = name == "lastIndexOf";
                if (n == 0) return name == "includes" ? false : -1d;
                long begin = last && a.Length < 2 ? n - 1 : Int(y);
                if (begin < 0) begin += n;
                for (long i = last ? Math.Min(begin, n - 1) : Math.Max(begin, 0); i >= 0 && i < n; i += last ? -1 : 1)
                {
                    Tick();
                    if (name == "includes" ? Equals(x, Get(o, Index(i))) : Has(o, Index(i)) && Same(x, Get(o, Index(i))))
                        return name == "includes" ? true : (double)i;
                }
                return name == "includes" ? false : -1d;
            case "sort" or "toSorted": return Sort(o, n, x, name == "sort");
            case "reverse":
                for (long i = 0; i < n / 2; i++)
                {
                    Tick();
                    string left = Index(i), right = Index(n - i - 1);
                    bool has = Has(o, left);
                    var old = has ? Get(o, left) : U;
                    bool upper = Has(o, right);
                    var other = upper ? Get(o, right) : U;
                    if (upper) Put(o, left, other);
                    else if (has) Remove(o, left);
                    if (has) Put(o, right, old);
                    else if (upper) Remove(o, right);
                }
                return o;
            case "toReversed":
                if (n > uint.MaxValue) throw Fail("Invalid array length", "RangeError");
                for (long i = n; i > 0; i--) Append(result, Get(o, Index(i - 1)));
                return result;
            case "fill" or "copyWithin":
                long target = name == "fill" ? 0 : Relative(x, n, 0);
                long from = Relative(y, n, 0), end = Relative(Arg(a, 2), n, n);
                long count = Math.Min(end - from, n - target);
                for (long i = 0; i < count; i++)
                {
                    Tick();
                    long j = target > from ? count - i - 1 : i;
                    if (name == "fill") Put(o, Index(from + i), x);
                    else Transfer(o, from + j, o, target + j);
                }
                return o;
        }

        long start = name switch { "push" => n, "pop" => Math.Max(0, n - 1), "unshift" or "shift" => 0, _ => Relative(x, n, 0) };
        long remove = name switch
        {
            "slice" => Math.Max(0, Relative(y, n, n) - start), "pop" or "shift" => Math.Min(1, n),
            "splice" => a.Length == 0 ? 0 : a.Length == 1 ? n - start : Math.Clamp(Int(y), 0, n - start), _ => 0
        };
        long addCount = name switch { "push" or "unshift" => a.Length, "splice" => Math.Max(0, a.Length - 2), _ => 0 };
        if (n - remove + addCount > 9007199254740991L) throw Fail("Array too long");
        if (name is "slice" or "splice") result = ArraySpecies(o, remove);
        object? removed = U;
        if (name is "pop" or "shift")
        {
            if (remove > 0) removed = Get(o, Index(start));
        }
        else if (name is "slice" or "splice")
        {
            for (long i = 0; i < remove; i++)
            {
                Tick();
                if (Has(o, Index(start + i))) Data(result, Index(i), Get(o, Index(start + i)), A.Ordinary);
            }
            Put(result, "length", (double)remove);
        }
        if (name == "slice") return result;
        var add = name switch { "push" or "unshift" => a, "splice" => a.Skip(2).ToArray(), _ => [] };
        long delta = add.Length - remove;
        if (delta < 0)
        {
            for (long i = start + remove; i < n; i++) { Tick(); Transfer(o, i, o, i + delta); }
            for (long i = n; i > n + delta; i--) Remove(o, Index(i - 1));
        }
        else if (delta > 0)
            for (long i = n - 1; i >= start + remove; i--) { Tick(); Transfer(o, i, o, i + delta); }
        for (int i = 0; i < add.Length; i++) Put(o, Index(start + i), add[i]);
        Put(o, "length", (double)(n + delta));
        return name switch { "push" or "unshift" => (double)(n + delta), "splice" => result, _ => removed };
    }

    private Obj Sort(Obj o, long length, object? compare, bool inPlace, bool typed = false)
    {
        if (compare != U && !Callable(compare)) throw Fail("Expected a comparison function");
        if (inPlace && length <= 1) return o;
        if (!inPlace && length > uint.MaxValue) throw Fail("Invalid array length", "RangeError");
        List<object?> values = [];
        for (long i = 0; i < length; i++)
        {
            Tick();
            if (!inPlace || Has(o, Index(i))) values.Add(Get(o, Index(i)));
        }
        static bool Larger(object? a, object? b)
        {
            if (a is BigInteger x && b is BigInteger y) return x > y;
            double n = (double)a!, m = (double)b!;
            return !double.IsNaN(m) && (double.IsNaN(n) || n > m || n == 0 && m == 0 && !double.IsNegative(n) && double.IsNegative(m));
        }
        bool Greater(object? a, object? b) => typed && compare == U ? Larger(a, b) : b != U && (a == U || (compare == U
            ? string.CompareOrdinal(Str(a), Str(b)) > 0 : Num(Call(compare, U, a, b)) > 0));
        // Merge from the left on ties. The comparator can run arbitrary user code.
        var scratch = new object?[values.Count];
        void Merge(int start, int end)
        {
            if (end - start < 2) return;
            int mid = start + (end - start) / 2;
            Merge(start, mid);
            Merge(mid, end);
            int left = start, right = mid;
            for (int i = start; i < end; i++)
            {
                Tick();
                scratch[i] = left == mid || right < end && Greater(values[left], values[right])
                    ? values[right++] : values[left++];
            }
            for (int i = start; i < end; i++) values[i] = scratch[i];
        }
        Merge(0, values.Count);
        if (!inPlace) return ArrayOf(values);
        for (int i = 0; i < values.Count; i++) Put(o, Index(i), values[i]);
        for (long i = values.Count; i < length; i++) Remove(o, Index(i));
        return o;
    }
}
