namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private readonly ObjectTable<ByteBlock> buffers = new();
    private readonly ObjectTable<BufferView> views = new();

    private long ToIndex(object? value)
    {
        var n = Math.Truncate(Num(value));
        if (n < 0 || n > 9007199254740991d) throw Fail("Invalid index", "RangeError");
        return double.IsNaN(n) ? 0 : (long)n;
    }

    private int ByteLength(long size)
    {
        if (size > Array.MaxLength) throw Fail("Invalid buffer length", "RangeError");
        return (int)size;
    }

    private ByteBlock BlockOf(object? x) => buffers.GetValueOrDefault(Require(x)) ?? throw Fail("Expected an ArrayBuffer");
    private void Attached(ByteBlock block)
    {
        if (block.Detached) throw Fail("Detached ArrayBuffer");
    }

    private Obj Buffer(long length, long? maximum = null, Obj? target = null)
    {
        if (length > maximum) throw Fail("Invalid maximum length", "RangeError");
        var prototype = target == null ? null : ConstructorPrototype(target, "ArrayBuffer");
        int size = ByteLength(length);
        int? max = maximum is long n ? ByteLength(n) : null;
        Tick(size);
        var buffer = store.Create(prototype ?? prototypes["ArrayBuffer"]);
        buffers[buffer] = new(size, max);
        return buffer;
    }

    private ByteBlock OrdinaryBlock(object? x)
    {
        var block = BlockOf(x);
        return block.Shared ? throw Fail("Expected an ArrayBuffer") : block;
    }

    private Obj TransferBuffer(object? x, object? length, string method)
    {
        var source = OrdinaryBlock(x);
        long size = length == U ? source.Length : ToIndex(length);
        Attached(source);
        if (source.Immutable) throw Fail("Immutable ArrayBuffer");
        var result = Buffer(size, method == "transfer" ? source.Maximum : null);
        var dest = buffers[result];
        source.Bytes[..Math.Min(source.Length, dest.Length)].CopyTo(dest.Writable);
        if (method == "transferToImmutable") dest.MakeImmutable();
        source.Detach();
        return result;
    }

    private Obj SliceBuffer(Obj ctor, Obj x, object?[] args, bool immutable)
    {
        var source = OrdinaryBlock(x);
        Attached(source);
        int length = source.Length;
        int start = (int)Relative(Arg(args), length, 0);
        int end = (int)Relative(Arg(args, 1), length, length);
        int count = Math.Max(0, end - start);
        Obj result;
        if (immutable)
        {
            Attached(source);
            if (source.Length < end) throw Fail("Buffer shrank", "RangeError");
            result = Buffer(count);
        }
        else result = Construct(Species(x, ctor), [(double)count]);
        var dest = BlockOf(result);
        if (result == x || dest.Shared || dest.Detached || dest.Immutable || dest.Length < count) throw Fail("Invalid slice result");
        // Conversion and species construction may have changed the source.
        Attached(source);
        if (start < source.Length)
            source.Bytes.Slice(start, Math.Min(count, source.Length - start)).CopyTo(dest.Writable);
        if (immutable) dest.MakeImmutable();
        return result;
    }

    private void Buffers()
    {
        var proto = prototypes["ArrayBuffer"] = Create();
        var ctor = Builtin("ArrayBuffer", 1, (_, _) => throw Fail("ArrayBuffer requires new"), (target, a) =>
        {
            long length = ToIndex(Arg(a));
            var max = Arg(a, 1) is Obj options ? Get(options, "maxByteLength") : U;
            return Buffer(length, max == U ? null : ToIndex(max), target);
        });
        Data(proto, Sym("toStringTag"), "ArrayBuffer", A.Configurable);
        Getter(ctor, Sym("species"), (x, _) => x);
        Getter(proto, "byteLength", (x, _) => (double)OrdinaryBlock(x).Length);
        Getter(proto, "maxByteLength", (x, _) =>
        {
            var b = OrdinaryBlock(x);
            return b.Detached ? 0d : (double)(b.Maximum ?? b.Length);
        });
        Getter(proto, "resizable", (x, _) => OrdinaryBlock(x).Maximum != null);
        Getter(proto, "detached", (x, _) => OrdinaryBlock(x).Detached);
        Getter(proto, "immutable", (x, _) => OrdinaryBlock(x).Immutable);
        Fn(ctor, "isView", 1, (_, a) => Arg(a) is Obj o && views.ContainsKey(o));
        Fn(proto, "resize", 1, (x, a) =>
        {
            var b = OrdinaryBlock(x);
            if (b.Maximum == null) throw Fail("Fixed length ArrayBuffer");
            long size = ToIndex(Arg(a));
            Attached(b);
            if (size > b.Maximum) throw Fail("Invalid length", "RangeError");
            Tick(size);
            b.Resize((int)size);
            return U;
        });
        foreach (string method in new[] { "transfer", "transferToFixedLength", "transferToImmutable" })
            Fn(proto, method, 0, (x, a) => TransferBuffer(x, Arg(a), method));
        foreach (string method in new[] { "slice", "sliceToImmutable" })
            Fn(proto, method, 2, (x, a) => SliceBuffer(ctor, Require(x), a, method == "sliceToImmutable"));
        SharedBuffers();
        ViewLibrary();
        Atomics();
    }
}
