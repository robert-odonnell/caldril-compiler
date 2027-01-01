namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private Obj ConcatIterators(object?[] args)
    {
        List<(Obj Source, object? Method)> sources = [];
        foreach (var item in args)
        {
            var obj = Require(item);
            var method = Get(obj, Sym("iterator"));
            if (!Callable(method)) throw Fail("Expected an iterable");
            sources.Add((obj, method));
        }
        List<Cursor> open = [];
        return Helper(Items(), open);

        IEnumerable<object?> Items()
        {
            foreach (var (source, method) in sources)
            {
                var it = Require(Call(method, source));
                var cursor = new Cursor(this, it, Get(it, "next"));
                open.Add(cursor);
                foreach (var value in cursor.All()) yield return value;
                open.Clear();
            }
        }
    }

    private Obj Zip(object?[] args, bool keyed)
    {
        var source = Require(Arg(args));
        var options = Arg(args, 1) == U ? null : Require(args[1]);
        var option = options == null ? U : Get(options, "mode");
        string mode = option == U ? "shortest" : option as string ?? throw Fail("Expected a string");
        if (mode is not ("shortest" or "longest" or "strict")) throw Fail("Invalid zip mode");
        var padding = mode == "longest" ? Get(options, "padding") : U;
        if (padding != U) Require(padding);
        List<Cursor> iters = [];
        List<Key> keys = [];
        List<object?> fill = [];
        Cursor? outer = null;
        try
        {
            if (keyed)
            {
                foreach (var key in Keys(source))
                {
                    if (Own(source, key)?.Enumerable != true) continue;
                    var value = Get(source, key);
                    if (value == U) continue;
                    keys.Add(key);
                    iters.Add(FlattenIterator(value));
                }
                if (padding != U) foreach (var key in keys) fill.Add(Get(padding, key));
            }
            else
            {
                outer = Open(source);
                foreach (var value in outer.All()) iters.Add(FlattenIterator(value));
                if (padding != U)
                {
                    var pad = Open(padding);
                    while (fill.Count < iters.Count && pad.Take() is (false, var item)) fill.Add(item);
                    pad.Close();
                }
            }
        }
        catch (Thrown)
        {
            if (outer != null) iters.Insert(0, outer);
            CloseAll(iters, true);
            throw;
        }
        return Helper(Rows(), iters);

        IEnumerable<object?> Rows()
        {
            while (true)
            {
                bool any = false;
                var row = keyed ? store.Create() : Create("Array");
                for (int i = 0; i < iters.Count; i++)
                {
                    var (done, value) = iters[i].Take();
                    if (!done) any = true;
                    else if (mode == "shortest") { CloseAll(iters); yield break; }
                    else if (mode == "strict")
                    {
                        if (i != 0) throw Fail("Unequal iterator lengths");
                        for (int j = 1; j < iters.Count; j++)
                            if (!iters[j].Take(true).Done) throw Fail("Unequal iterator lengths");
                        yield break;
                    }
                    else value = i < fill.Count ? fill[i] : U;
                    if (keyed) Data(row, keys[i], value, A.Ordinary);
                    else Append(row, value);
                }
                if (!any) yield break;
                yield return row;
            }
        }
    }
}
