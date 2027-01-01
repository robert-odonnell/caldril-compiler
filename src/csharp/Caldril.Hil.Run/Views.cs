namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private sealed record BufferView(Obj Buffer, ByteBlock Block, int Start, int? Length, string Kind, int Width)
    {
        internal bool Data => Kind == "DataView";
        internal bool Big => Kind is "BigInt64" or "BigUint64";
        internal bool Outside => Block.ViewLength(Start, Length, Width) == null;
        internal int Size => Block.ViewLength(Start, Length, Width) ?? 0;
        internal int Count => Size / Width;
    }

    private BufferView View(object? x) => views.GetValueOrDefault(Require(x)) ?? throw Fail("Expected a buffer view");

    private BufferView Typed(object? x, bool write = false, bool check = true)
    {
        var v = View(x);
        if (v.Data || check && v.Outside || write && v.Block.Immutable) throw Fail("Invalid typed array");
        return v;
    }

    private BufferView DataView(object? x)
    {
        var v = View(x);
        return v.Data ? v : throw Fail("Expected DataView");
    }

    private Obj NewDataView(Obj target, object?[] a)
    {
        var buffer = Require(Arg(a));
        var b = BlockOf(buffer);
        long offset = ToIndex(Arg(a, 1));
        Attached(b);
        int available = b.Length;
        if (offset > available) throw Fail("Invalid offset", "RangeError");
        long? length = Arg(a, 2) != U ? ToIndex(a[2]) : b.Maximum == null ? available - offset : null;
        if (offset + length > available) throw Fail("Invalid length", "RangeError");
        var o = store.Create(ConstructorPrototype(target, "DataView"));
        Attached(b);
        if (offset + (length ?? 0) > b.Length) throw Fail("Invalid bounds", "RangeError");
        views[o] = new(buffer, b, (int)offset, (int?)length, "DataView", 1);
        return o;
    }

    private Obj NewView(string kind, int width, object?[] a, Obj? target = null)
    {
        var source = Arg(a);
        // A primitive length is converted before the prototype is read.
        long count = source is Obj ? 0 : ToIndex(source);
        var prototype = target == null ? null : ConstructorPrototype(target, kind + "Array");
        var o = store.Create(prototype ?? prototypes[kind + "Array"]);
        if (source is Obj buffer && buffers.TryGetValue(buffer, out var b))
        {
            long offset = ToIndex(Arg(a, 1));
            if (offset % width != 0) throw Fail("Unaligned view", "RangeError");
            long? size = Arg(a, 2) == U ? null : ToIndex(a[2]) * width;
            Attached(b);
            if (b.Maximum == null) size ??= b.Length - offset;
            if (offset + (size ?? 0) > b.Length || size < 0 || size is long n && n % width != 0)
                throw Fail("Invalid buffer view bounds", "RangeError");
            views[o] = new(buffer, b, (int)offset, (int?)size, kind, width);
            return o;
        }

        object?[]? values = null;
        BufferView? other = null;
        if (source is Obj obj)
        {
            if (views.TryGetValue(obj, out var v) && !v.Data)
            {
                other = Typed(obj);
                count = other.Count;
            }
            else
            {
                values = IterableList(obj);
                count = values?.LongLength ?? LengthOf(obj);
            }
        }
        var dest = Buffer(count * width);
        var view = views[o] = new(dest, buffers[dest], 0, buffers[dest].Length, kind, width);
        if (other != null) CopyTyped(other, 0, view, 0, (int)count);
        else if (source is Obj)
            for (int i = 0; i < count; i++)
            {
                Tick();
                var value = values == null ? Get(source, Index(i)) : values[i];
                // The new view and its fixed buffer have not escaped.
                WriteBytes(view, i * width, width, true, Bits(kind, value));
            }
        return o;
    }

    private object?[]? IterableList(object? source)
    {
        var method = Get(source, Sym("iterator"));
        if (Absent(method)) return null;
        var it = Require(Call(method, source));
        return [.. new Cursor(this, it, Get(it, "next")).All()];
    }

    private void ViewLibrary()
    {
        var data = prototypes["DataView"] = Create();
        Builtin("DataView", 1, (_, _) => throw Fail("DataView requires new"), NewDataView);
        Data(data, Sym("toStringTag"), "DataView", A.Configurable);
        Getter(data, "buffer", (x, _) => DataView(x).Buffer);
        foreach (string name in new[] { "byteOffset", "byteLength" })
            Getter(data, name, (x, _) =>
            {
                var v = DataView(x);
                if (v.Outside) return 0d;
                return name == "byteOffset" ? (double)v.Start : (double)v.Size;
            });

        var typed = Create();
        var ctor = Native("TypedArray", 0, (_, _) => throw Fail("Abstract TypedArray"));
        constructors[ctor] = (_, _) => throw Fail("Abstract TypedArray");
        Data(ctor, "prototype", typed, A.None);
        Data(typed, "constructor", ctor);
        Getter(ctor, Sym("species"), (x, _) => x);
        Fn(ctor, "from", 1, (x, a) => TypedFrom(x, a, false));
        Fn(ctor, "of", 0, (x, a) => TypedFrom(x, a, true));
        Getter(typed, Sym("toStringTag"), (x, _) => x is Obj o && views.TryGetValue(o, out var v) && !v.Data ? v.Kind + "Array" : U);
        Getter(typed, "buffer", (x, _) => Typed(x, check: false).Buffer);
        Getter(typed, "byteOffset", (x, _) => Typed(x, check: false) is { Outside: false } v ? (double)v.Start : 0d);
        Getter(typed, "byteLength", (x, _) => (double)Typed(x, check: false).Size);
        Getter(typed, "length", (x, _) => (double)Typed(x, check: false).Count);
        TypedMethods(typed);
        foreach (var (kind, width) in new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["Uint8"] = 1, ["Int8"] = 1, ["Uint8Clamped"] = 1, ["Uint16"] = 2, ["Int16"] = 2,
            ["Int32"] = 4, ["Uint32"] = 4, ["Float16"] = 2, ["Float32"] = 4, ["Float64"] = 8,
            ["BigInt64"] = 8, ["BigUint64"] = 8
        })
        {
            string name = kind + "Array";
            var p = prototypes[name] = store.Create(typed);
            var c = Builtin(name, 3, (_, _) => throw Fail(name + " requires new"), (t, a) => NewView(kind, width, a, t));
            typedConstructors[kind] = c;
            c.SetPrototype(ctor);
            Data(p, "BYTES_PER_ELEMENT", (double)width, A.None);
            Data(c, "BYTES_PER_ELEMENT", (double)width, A.None);
            if (kind == "Uint8Clamped") continue;
            foreach (bool write in new[] { false, true })
                Fn(data, (write ? "set" : "get") + kind, write ? 2 : 1, (x, a) =>
                {
                    var v = DataView(x);
                    if (write && v.Block.Immutable) throw Fail("Immutable ArrayBuffer");
                    long offset = ToIndex(Arg(a));
                    ulong bits = write ? Bits(kind, Arg(a, 1)) : 0;
                    bool little = Truth(Arg(a, write ? 2 : 1));
                    if (v.Outside) throw Fail("DataView out of bounds");
                    if (offset > v.Size - width) throw Fail("Invalid offset", "RangeError");
                    if (!write) return ReadBytes(v, (int)offset, kind, width, little);
                    WriteBytes(v, (int)offset, width, little, bits);
                    return U;
                });
        }
    }
}
