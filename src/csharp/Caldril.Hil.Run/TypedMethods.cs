namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private void TypedMethods(Obj proto)
    {
        foreach (string method in new[] { "at", "includes", "join", "indexOf", "lastIndexOf", "reverse", "toLocaleString" })
            Fn(proto, method, method is "reverse" or "toLocaleString" ? 0 : 1, (x, a) =>
                ArrayMethod(method, Require(x), a, Typed(x, method == "reverse").Count));
        foreach (string method in new[] { "forEach", "every", "some", "find", "findIndex", "findLast", "findLastIndex", "reduce", "reduceRight" })
            Fn(proto, method, 1, (x, a) => Visit(method, Require(x), a, Typed(x).Count));
        foreach (string method in new[] { "entries", "keys", "values" })
            Fn(proto, method, 0, (x, _) =>
            {
                Typed(x);
                return Iterator(ArrayItems(x, method), "Array Iterator");
            });
        Data(proto, "toString", Get(prototypes["Array"], "toString"));
        Data(proto, Sym("iterator"), Get(proto, "values"));
        foreach (string method in new[] { "map", "filter" })
            Fn(proto, method, 1, (x, a) => TypedMap(Require(x), a, method == "filter"));
        foreach (string method in new[] { "sort", "toSorted" })
            Fn(proto, method, 1, (x, a) =>
            {
                if (Arg(a) != U && !Callable(a[0])) throw Fail("Expected a comparator");
                var v = Typed(x, method == "sort");
                var target = method == "sort" ? Require(x) : NewView(v.Kind, v.Width, [x]);
                return Sort(target, v.Count, Arg(a), true, true);
            });
        Fn(proto, "set", 1, TypedSet);
        foreach (string method in new[] { "slice", "subarray" })
            Fn(proto, method, 2, (x, a) => TypedSlice(Require(x), a, method == "subarray"));
        Fn(proto, "fill", 1, (x, a) =>
        {
            var v = Typed(x, true);
            int n = v.Count;
            var bits = Bits(v.Kind, Arg(a));
            int start = (int)Relative(Arg(a, 1), n, 0);
            int end = (int)Relative(Arg(a, 2), n, n);
            end = Math.Min(end, Typed(x).Count);
            for (int i = start; i < end; i++)
            {
                Tick();
                WriteBytes(v, i * v.Width, v.Width, true, bits);
            }
            return x;
        });
        Fn(proto, "copyWithin", 2, (x, a) =>
        {
            var v = Typed(x, true);
            int n = v.Count;
            int target = (int)Relative(Arg(a), n, 0);
            int start = (int)Relative(Arg(a, 1), n, 0);
            int end = (int)Relative(Arg(a, 2), n, n);
            int count = Math.Min(end - start, n - target);
            if (count > 0)
            {
                count = Math.Min(count, Typed(x).Count - Math.Max(start, target));
                if (count > 0) CopyTyped(v, start, v, target, count);
            }
            return x;
        });
        foreach (string method in new[] { "with", "toReversed" })
            Fn(proto, method, method == "with" ? 2 : 0, (x, a) =>
            {
                var v = Typed(x);
                int n = v.Count;
                long index = -1;
                ulong bits = 0;
                if (method == "with")
                {
                    index = Int(Arg(a));
                    if (index < 0) index += n;
                    bits = Bits(v.Kind, Arg(a, 1));
                    if (index < 0 || index >= v.Count) throw Fail("Invalid index", "RangeError");
                }
                var result = NewView(v.Kind, v.Width, [(double)n]);
                var dest = View(result);
                for (int i = 0; i < n; i++)
                {
                    Tick();
                    if (i == index) WriteBytes(dest, i * v.Width, v.Width, true, bits);
                    else Put(result, Index(i), Get(x, Index(method == "with" ? i : n - 1 - i)));
                }
                return result;
            });
    }
}
