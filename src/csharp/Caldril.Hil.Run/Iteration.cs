namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private Obj Pair(object? value, bool done)
    {
        var result = Create();
        Data(result, "value", value, A.Ordinary);
        Data(result, "done", done, A.Ordinary);
        return result;
    }

    // Each family shares next and a prototype above Iterator.prototype.
    private readonly ObjectTable<(string Tag, Func<(bool Done, object? Value)> Step)> iterators = new();
    private Dictionary<string, Obj> iteratorNext => realm.IteratorNext;

    private Obj Iterator(IEnumerable<object?> source, string tag)
    {
        var cursor = source.GetEnumerator();
        return Iterator(() => cursor.MoveNext() ? (false, cursor.Current) : (true, U), tag);
    }

    private Obj Iterator(Func<(bool Done, object? Value)> step, string tag)
    {
        if (!prototypes.TryGetValue(tag, out var proto))
        {
            proto = prototypes[tag] = Create("Iterator");
            Data(proto, Sym("toStringTag"), tag, A.Configurable);
            var next = Native("next", 0, (self, _) =>
            {
                if (!iterators.TryGetValue(Require(self), out var record) || record.Tag != tag)
                    throw Fail("Incompatible iterator");
                var (done, value) = record.Step();
                return Pair(value, done);
            });
            Data(proto, "next", next);
            iteratorNext[tag] = next;
        }
        var iterator = store.Create(proto);
        uncloneable[iterator] = true;
        iterators[iterator] = (tag, step);
        return iterator;
    }

    private IEnumerable<object?> Characters(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            Tick();
            if (char.IsSurrogatePair(text, i)) yield return text.Substring(i++, 2);
            else yield return text[i].ToString();
        }
    }

    private long LengthOf(object? x)
    {
        double n = Num(Get(x, "length"));
        return double.IsNaN(n) ? 0 : (long)Math.Clamp(n, 0, 9007199254740991d);
    }

    private Func<(bool Done, object? Value)> ArrayItems(object? x, string kind)
    {
        long next = 0;
        return () =>
        {
            if (x == null) return (true, U);
            // The length getter can call next again. Save the index before that call.
            var array = x;
            long i = next;
            long length = array is Obj o && views.TryGetValue(o, out var v) && !v.Data ? Typed(o).Count : LengthOf(array);
            if (i >= length)
            {
                x = null;
                return (true, U);
            }
            next = i + 1;
            if (kind == "keys") return (false, (double)i);
            var value = Get(array, Index(i));
            return (false, kind == "entries" ? ArrayOf([(double)i, value]) : value);
        };
    }

    private void Iterators()
    {
        prototypes["Iterator"] = Create();
        Data(prototypes["Iterator"], Sym("iterator"), Native("[Symbol.iterator]", 0, (x, _) => x));
        prototypes["Generator"] = Create("Iterator");
        var asyncIterator = prototypes["AsyncIterator"] = Create();
        prototypes["AsyncGenerator"] = Create("AsyncIterator");
        Data(prototypes["Iterator"], Sym("dispose"), Native("[Symbol.dispose]", 0, (self, _) =>
        {
            var close = Get(self, "return");
            if (!Absent(close)) Call(close, self);
            return U;
        }));
        Data(asyncIterator, Sym("asyncDispose"), Native("[Symbol.asyncDispose]", 0, (self, _) =>
            Async(DisposeIterator(self))));
        foreach (string kind in new[] { "Iterator", "Generator", "AsyncGenerator" })
            Data(prototypes[kind], Sym("toStringTag"), kind, A.Configurable);
        var hidden = store.Create();
        foreach (string key in "at copyWithin entries fill find findIndex findLast findLastIndex flat flatMap includes keys toReversed toSorted toSpliced values".Split())
            Data(hidden, key, true, A.Ordinary);
        Data(prototypes["Array"], Sym("unscopables"), hidden, A.Configurable);
        Data(asyncIterator, Sym("asyncIterator"), Native("[Symbol.asyncIterator]", 0, (x, _) => x));
        foreach (string method in new[] { "values", "entries", "keys" })
            Fn(prototypes["Array"], method, 0, (x, _) => Iterator(ArrayItems(Box(x), method), "Array Iterator"));
        arrayValues = Get(prototypes["Array"], "values");
        Data(prototypes["Array"], Sym("iterator"), arrayValues);
        Data(prototypes["String"], Sym("iterator"), Native("[Symbol.iterator]", 0, (x, _) => Iterator(Characters(TextOf(x)), "String Iterator")));
    }

    private async Task<Completion> DisposeIterator(object? self)
    {
        var close = Get(self, "return");
        if (Absent(close)) return Normal(U);
        var end = await Await(Call(close, self));
        return end.Throws ? end : Normal(U);
    }

    private object? arrayValues { get => realm.ArrayValues; set => realm.ArrayValues = value; }

    private sealed class Cursor(Machine machine, Obj iterator, object? next)
    {
        internal bool Done;
        internal (bool Done, object? Value) Take(bool skip = false)
        {
            if (Done) return (true, U);
            machine.Tick();
            // A failure in the iterator itself does not call its return method.
            Done = true;
            // An intrinsic next creates a fresh pair whose properties only we can see.
            if (machine.iterators.TryGetValue(iterator, out var record) && machine.iteratorNext.TryGetValue(record.Tag, out var intrinsic) && next == intrinsic)
            {
                machine.Enter();
                try
                {
                    var (done, item) = record.Step();
                    Done = done;
                    return (done, skip ? U : item);
                }
                finally { machine.depth--; }
            }
            var result = machine.Require(machine.Call(next, iterator));
            if (machine.Truth(machine.Get(result, "done"))) return (true, U);
            var value = skip ? U : machine.Get(result, "value");
            Done = false;
            return (false, value);
        }
        internal void Close()
        {
            if (Done) return;
            Done = true;
            var end = machine.Get(iterator, "return");
            if (!Absent(end)) machine.Require(machine.Call(end, iterator));
        }
        internal IEnumerable<object?> All()
        {
            while (Take() is (false, var value)) yield return value;
        }
    }

    private Obj StartIterator(object? value) => Require(Call(Get(value, Sym("iterator")), value));
    private Cursor Open(object? value)
    {
        var iterator = StartIterator(value);
        return new(this, iterator, Get(iterator, "next"));
    }

    private IEnumerable<object?> Values(object? value) => Open(value).All();

    private sealed record Spread(object?[] Values);

    // A pattern shares the enclosing bindings. Close after defaults and nested
    // patterns, and preserve an earlier throw if return also fails.
    private async Task<Completion> BindItems(Frame env, Op op)
    {
        var cursor = Open(Value(env, op.Operands[0]));
        env.Temps[op.Item!.Id] = cursor;
        var result = await Block(env, op.Regions[0].Body);
        try { cursor.Close(); }
        catch (Thrown e) { if (!result.Throws) return Failure(e); }
        return result;
    }

    private readonly HashSet<Op> elisions = [.. program.Ops
        .Where(pair => pair.Op is { Kind: OpKind.Items, Item: not null })
        .SelectMany(pair => Elisions(pair.Op))];

    private static IEnumerable<Op> Elisions(Op items)
    {
        var body = items.Regions[0].Body;
        var used = Program.Walk(body).SelectMany(op => op.Uses).OfType<Operand.Temp>().Select(t => t.Id).ToHashSet();
        return body.Where(op => op.Kind == OpKind.ReadAt && op.Operands[0] == items.Item &&
            op.Result != null && !used.Contains(op.Result.Id));
    }

    private object? At(Frame env, Op op)
    {
        var obj = Value(env, op.Operands[0]);
        if (obj is not Cursor cursor)
        {
            // GetSuperBase precedes a possibly effectful ToPropertyKey.
            var parent = op.Detail != "super" ? null : op.Held == null ? env.Home?.Prototype : (Obj?)Value(env, op.Held);
            if (Absent(op.Detail == "super" ? parent : obj)) throw Fail("Missing property base");
            var key = ToKey(Value(env, op.Operands[1]));
            return op.Detail == "super" ? Read(Require(parent), key, obj) : Get(obj, key);
        }
        if (op.Operands[1] is Operand.Constant c && c.Text.EndsWith("...", StringComparison.Ordinal))
            return ArrayOf(cursor.All());
        // An elision advances the iterator without asking for the value.
        return cursor.Take(elisions.Contains(op)).Value;
    }

    private IEnumerable<object?> ForIn(object? value)
    {
        if (Absent(value)) yield break;
        HashSet<Key> seen = [];
        for (Obj? p = Box(value); p != null; p = Parent(p))
            foreach (var key in Keys(p))
                if (key.Kind == Caldril.Shapes.KeyKind.Text && Own(p, key) is { } own && seen.Add(key) && own.Enumerable)
                    yield return key.Name;
    }

    private async Task<Completion> Each(Frame env, Op op)
    {
        var x = Value(env, op.Operands[0]);
        if (op.Name == "await of") return await AwaitEach(env, op, x);
        var cursor = op.Name == "in" ? null : Open(x);
        var values = cursor?.All() ?? ForIn(x);
        foreach (var item in values)
        {
            env.Temps[op.Item!.Id] = item;
            var result = await Block(env.Block(), op.Regions[0].Body);
            if (!result.Abrupt || result.Targets(OpKind.Continue, op.Detail)) continue;
            try { cursor?.Close(); } catch (Thrown) when (result.Throws) { }
            if (result.Targets(OpKind.Break, op.Detail)) break;
            return result;
        }
        return Normal(U);
    }
}
