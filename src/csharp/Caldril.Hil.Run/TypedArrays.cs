namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private Dictionary<string, Obj> typedConstructors => realm.TypedConstructors;
    private Obj TypedResult(Obj ctor, object?[] args, BufferView? source = null, bool write = true)
    {
        var result = Construct(ctor, args);
        var v = Typed(result, write);
        if (args is [double count] && v.Count < count) throw Fail("Short typed array result");
        if (source != null && source.Big != v.Big) throw Fail("Mixed typed array content");
        return result;
    }

    private Obj TypedMap(Obj o, object?[] a, bool filter)
    {
        var v = Typed(o);
        int count = v.Count;
        if (!Callable(Arg(a))) throw Fail("Invalid typed array callback");
        Obj Make(int n) => TypedResult(Species(o, typedConstructors[v.Kind]), [(double)n], v);
        var mapped = filter ? null : Make(count);
        List<object?> kept = [];
        for (int i = 0; i < count; i++)
        {
            var value = Get(o, Index(i));
            var item = Call(a[0], Arg(a, 1), value, (double)i, o);
            if (mapped != null) Put(mapped, Index(i), item);
            else if (Truth(item)) kept.Add(value);
        }
        if (mapped != null) return mapped;
        var result = Make(kept.Count);
        for (int i = 0; i < kept.Count; i++) Put(result, Index(i), kept[i]);
        return result;
    }

    private Obj TypedFrom(object? self, object?[] args, bool of)
    {
        var ctor = Require(self);
        if (!constructors.ContainsKey(ctor)) throw Fail("Expected a constructor");
        var map = of ? U : Arg(args, 1);
        if (map != U && !Callable(map)) throw Fail("Expected a callback");
        var source = Arg(args);
        var items = of ? args : IterableList(source);
        long count = items?.LongLength ?? LengthOf(source);
        var result = TypedResult(ctor, [(double)count]);
        for (int i = 0; i < count; i++)
        {
            var item = items == null ? Get(source, Index(i)) : items[i];
            Put(result, Index(i), map == U ? item : Call(map, Arg(args, 2), item, (double)i));
        }
        return result;
    }

    private Obj TypedSlice(Obj o, object?[] a, bool share)
    {
        var v = Typed(o, check: !share);
        int length = v.Count;
        int start = (int)Relative(Arg(a), length, 0);
        int end = (int)Relative(Arg(a, 1), length, length);
        int count = Math.Max(0, end - start);
        var ctor = Species(o, typedConstructors[v.Kind]);
        if (share)
        {
            double offset = v.Start + start * v.Width;
            object?[] args = v.Length == null && Arg(a, 1) == U ? [v.Buffer, offset] : [v.Buffer, offset, (double)count];
            return TypedResult(ctor, args, v, false);
        }
        var result = TypedResult(ctor, [(double)count], v);
        if (count > 0)
        {
            int current = Typed(o).Count;
            CopyTyped(v, start, View(result), 0, Math.Max(0, Math.Min(end, current) - start), false);
        }
        return result;
    }

    // set reads a snapshot when views overlap. slice reads forwards even when
    // a species constructor returns another view of the same bytes.
    private void CopyTyped(BufferView source, int start, BufferView dest, int offset, int count, bool snapshot = true)
    {
        if (source.Big != dest.Big) throw Fail("Mixed typed array content");
        if (count == 0) return;
        int first = source.Start + start * source.Width;
        int next = dest.Start + offset * dest.Width;
        if (source.Kind == dest.Kind)
        {
            var bytes = source.Block.Bytes.Slice(first, count * source.Width);
            var target = dest.Block.Writable[next..];
            if (snapshot) bytes.CopyTo(target);
            else for (int i = 0; i < bytes.Length; i++) target[i] = bytes[i];
            return;
        }
        if (snapshot && source.Block == dest.Block)
        {
            var copy = new ByteBlock(count * source.Width);
            source.Block.Bytes.Slice(first, copy.Length).CopyTo(copy.Writable);
            source = source with { Block = copy, Start = 0, Length = copy.Length };
            start = 0;
        }
        for (int i = 0; i < count; i++)
        {
            Tick();
            var value = ReadBytes(source, (start + i) * source.Width, source.Kind, source.Width, true);
            WriteBytes(dest, (offset + i) * dest.Width, dest.Width, true, Bits(dest.Kind, value));
        }
    }

    private object TypedSet(object? receiver, object?[] args)
    {
        var v = Typed(receiver, true, false);
        long offset = Int(Arg(args, 1));
        if (offset < 0) throw Fail("Invalid offset", "RangeError");
        int length = Typed(receiver).Count;
        var source = Box(Arg(args));
        if (views.TryGetValue(source, out var other) && !other.Data)
        {
            int count = Typed(source).Count;
            if (count > length - offset) throw Fail("Invalid offset", "RangeError");
            CopyTyped(other, 0, v, (int)offset, count);
        }
        else
        {
            long count = LengthOf(source);
            if (count > length - offset) throw Fail("Invalid offset", "RangeError");
            for (int i = 0; i < count; i++)
            {
                Tick();
                Put(Require(receiver), Index(offset + i), Get(source, Index(i)));
            }
        }
        return U;
    }
}
