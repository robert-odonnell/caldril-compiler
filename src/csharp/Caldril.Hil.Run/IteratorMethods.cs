namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    // As with array iterators, borrowing next uses the state of the receiver.
    private Func<Func<object?>, Func<object?>, Obj> IteratorFamily(string? tag)
    {
        var proto = Create("Iterator");
        if (tag != null) Data(proto, Sym("toStringTag"), tag, A.Configurable);
        ObjectTable<(Func<object?> Next, Func<object?> Close)> states = new();
        (Func<object?> Next, Func<object?> Close) State(object? self) =>
            states.TryGetValue(Require(self), out var state) ? state : throw Fail("Incompatible iterator");
        Fn(proto, "next", 0, (self, _) => State(self).Next());
        Fn(proto, "return", 0, (self, _) => State(self).Close());
        return (next, close) =>
        {
            var iterator = store.Create(proto);
            uncloneable[iterator] = true;
            states[iterator] = (next, close);
            return iterator;
        };
    }

    private Func<Func<object?>, Func<object?>, Obj> makeHelper { get => realm.MakeHelper; set => realm.MakeHelper = value; }

    private Cursor FlattenIterator(object? value)
    {
        if (value is not Obj) throw Fail("Expected an iterable object");
        var method = Get(value, Sym("iterator"));
        var it = Require(Absent(method) ? value : Call(method, value));
        return new(this, it, Get(it, "next"));
    }

    // IteratorCloseAll visits the innermost iterator first. A pending throw wins.
    private static void CloseAll(List<Cursor> open, bool throwing = false)
    {
        Thrown? error = null;
        for (int i = open.Count - 1; i >= 0; i--)
            try { open[i].Close(); }
            catch (Thrown e) { error ??= e; }
        if (!throwing && error != null) throw error;
    }

    private Obj Helper(IEnumerable<object?> items, List<Cursor> open)
    {
        var source = items.GetEnumerator();
        bool started = false, running = false, done = false;
        object? Resume(bool close)
        {
            if (running) throw Fail("Iterator helper is already running");
            if (done) return Pair(U, true);
            running = true;
            try
            {
                if (close)
                {
                    // Before the first yield a recursive return sees a completed helper.
                    if (!started) running = false;
                    done = true;
                    CloseAll(open);
                }
                else
                {
                    started = true;
                    if (source.MoveNext()) return Pair(source.Current, false);
                    done = true;
                }
                return Pair(U, true);
            }
            catch (Thrown)
            {
                if (!done) CloseAll(open, true);
                done = true;
                throw;
            }
            finally { running = false; }
        }
        return makeHelper(() => Resume(false), () => Resume(true));
    }

    private void IteratorMethods()
    {
        var proto = prototypes["Iterator"];
        var wrap = IteratorFamily(null);
        makeHelper = IteratorFamily("Iterator Helper");
        var ctor = Builtin("Iterator", 0, (_, _) => throw Fail("Iterator is abstract"));
        constructors[ctor] = (target, _) => target == ctor ? throw Fail("Iterator is abstract") :
            Normal(store.Create(ConstructorPrototype(target, "Iterator")));
        void Inherited(Key key, object value)
        {
            var get = Native(FunctionName(key, FunctionKind.Getter), 0, (_, _) => value);
            var set = Native(FunctionName(key, FunctionKind.Setter), 1, (x, a) =>
            {
                SetIgnoringPrototype(Require(x), proto, key, Arg(a));
                return U;
            });
            Define(proto, key, new(null, A.Accessor | A.Configurable, new(get, set)));
        }
        Inherited("constructor", ctor);
        Inherited(Sym("toStringTag"), "Iterator");
        Fn(ctor, "from", 1, (_, a) =>
        {
            var value = Arg(a);
            if (value is not (Obj or string)) throw Fail("Expected an iterable");
            var method = Get(value, Sym("iterator"));
            var it = Require(Absent(method) ? value : Call(method, value));
            var next = Get(it, "next");
            for (var p = Parent(it); p != null; p = Parent(p)) if (p == proto) return it;
            return wrap(() => Call(next, it), () =>
            {
                var close = Get(it, "return");
                return Absent(close) ? Pair(U, true) : Call(close, it);
            });
        });
        Fn(ctor, "concat", 0, (_, a) => ConcatIterators(a));
        Fn(ctor, "zip", 1, (_, a) => Zip(a, false));
        Fn(ctor, "zipKeyed", 1, (_, a) => Zip(a, true));
        foreach (string name in new[] { "map", "filter", "take", "drop", "flatMap", "chunks", "windows" })
            Fn(proto, name, 1, (x, a) => LazyIterator(name, Require(x), a));
        foreach (string name in new[] { "toArray", "forEach", "find", "every", "some", "reduce", "includes", "join" })
            Fn(proto, name, name == "toArray" ? 0 : 1, (x, a) => ConsumeIterator(name, Require(x), a));
    }

    // Argument errors close the receiver without asking for its next method.
    private void CloseOnError(Obj obj) => CloseAll([new(this, obj, U)], true);

    private Obj LazyIterator(string name, Obj obj, object?[] args)
    {
        var arg = Arg(args);
        double limit = 0;
        bool partial = false;
        try
        {
            if (name is "take" or "drop")
            {
                limit = Math.Truncate(Num(arg));
                if (double.IsNaN(limit) || limit < 0 || double.IsFinite(limit) && limit > 9007199254740991d)
                    throw Fail("Invalid limit", "RangeError");
            }
            else if (name is "chunks" or "windows")
            {
                if (arg is not double n || !double.IsInteger(n)) throw Fail("Expected an integer");
                if (n is < 1 or > uint.MaxValue) throw Fail("Invalid size", "RangeError");
                limit = n;
                if (name == "windows" && Arg(args, 1) != U)
                    partial = args[1] switch { "only-full" => false, "allow-partial" => true, _ => throw Fail("Invalid windows option") };
            }
            else if (!Callable(arg)) throw Fail("Expected a callback");
        }
        catch (Thrown) { CloseOnError(obj); throw; }
        var cursor = new Cursor(this, obj, Get(obj, "next"));
        List<Cursor> open = [cursor];
        return Helper(Items(), open);

        IEnumerable<object?> Items()
        {
            if (name == "drop")
                for (long j = 0; j < limit; j++) if (cursor.Take(true).Done) yield break;
            Queue<object?> group = [];
            for (long i = 0; ; i++)
            {
                if (name == "take" && i >= limit) { cursor.Close(); yield break; }
                var (done, value) = cursor.Take();
                if (done)
                {
                    if ((name == "chunks" || partial) && group.Count > 0 && group.Count < limit)
                        yield return ArrayOf(group);
                    yield break;
                }
                if (name is "take" or "drop") yield return value;
                else if (name is "chunks" or "windows")
                {
                    if (group.Count == limit) group.Dequeue();
                    group.Enqueue(value);
                    if (group.Count != limit) continue;
                    yield return ArrayOf(group);
                    if (name == "chunks") group.Clear();
                }
                else
                {
                    var item = Call(arg, U, value, (double)i);
                    if (name == "map") yield return item;
                    else if (name == "filter") { if (Truth(item)) yield return value; }
                    else
                    {
                        var inner = FlattenIterator(item);
                        open.Add(inner);
                        foreach (var each in inner.All()) yield return each;
                        open.RemoveAt(1);
                    }
                }
            }
        }
    }

    private object? ConsumeIterator(string name, Obj obj, object?[] a)
    {
        var arg = Arg(a);
        double skip = 0;
        string separator = ",";
        try
        {
            if (name == "includes")
            {
                if (Arg(a, 1) != U)
                {
                    if (a[1] is not double n || !double.IsInteger(n) && !double.IsInfinity(n)) throw Fail("Invalid skip");
                    if (n < 0 || double.IsFinite(n) && n > 9007199254740991d) throw Fail("Invalid skip", "RangeError");
                    skip = n;
                }
            }
            else if (name == "join") separator = arg == U ? "," : Str(arg);
            else if (name != "toArray" && !Callable(arg)) throw Fail("Expected a callback");
        }
        catch (Thrown) { CloseOnError(obj); throw; }
        var it = new Cursor(this, obj, Get(obj, "next"));
        if (name == "toArray") return ArrayOf(it.All());
        var text = new System.Text.StringBuilder();
        object? acc = Arg(a, 1);
        long i = 0;
        try
        {
            foreach (var value in it.All())
            {
                double index = i++;
                if (name == "join")
                {
                    if (index > 0) text.Append(separator);
                    if (!Absent(value)) text.Append(Str(value));
                }
                else if (name == "includes")
                {
                    if (index >= skip && Equals(value, arg)) { it.Close(); return true; }
                }
                else if (name == "reduce")
                    acc = index == 0 && a.Length < 2 ? value : Call(arg, U, acc, value, index);
                else
                {
                    bool yes = Truth(Call(arg, U, value, index));
                    if (name == "some" && yes || name == "every" && !yes) { it.Close(); return yes; }
                    if (name == "find" && yes) { it.Close(); return value; }
                }
            }
            return name switch
            {
                "some" or "includes" => false, "every" => true, "join" => text.ToString(),
                "reduce" => i == 0 && a.Length < 2 ? throw Fail("Expected an initial value") : acc,
                _ => U
            };
        }
        catch (Thrown) { CloseAll([it], true); throw; }
    }

    private void Grouping()
    {
        foreach (string name in new[] { "Map", "Object" })
        {
            var ctor = Require(Get(global, name));
            Fn(ctor, "groupBy", 2, (_, a) =>
            {
                var callback = Arg(a, 1);
                if (!Callable(callback)) throw Fail("Expected a callback");
                var result = name == "Map" ? Construct(ctor, []) : store.Create();
                var cursor = Open(Arg(a));
                double index = 0;
                try
                {
                    foreach (var value in cursor.All())
                    {
                        var key = Call(callback, U, value, index++);
                        Obj group;
                        if (name == "Map")
                        {
                            if (Call(Get(result, "get"), result, key) is Obj existing) group = existing;
                            else Call(Get(result, "set"), result, key, group = Create("Array"));
                        }
                        else
                        {
                            var property = ToKey(key);
                            if (Get(result, property) is Obj existing) group = existing;
                            else Put(result, property, group = Create("Array"));
                        }
                        Append(group, value);
                    }
                }
                finally { cursor.Close(); }
                return result;
            });
        }
    }
}
