namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private Obj SharedBuffer(ByteBlock block, Obj? prototype = null)
    {
        var obj = store.Create(prototype ?? prototypes["SharedArrayBuffer"]);
        buffers[obj] = block;
        return obj;
    }

    private ByteBlock SharedBlock(object? x)
    {
        var block = BlockOf(x);
        return block.Shared ? block : throw Fail("Expected a SharedArrayBuffer");
    }

    private void SharedBuffers()
    {
        const string name = "SharedArrayBuffer";
        var proto = prototypes[name] = Create();
        var ctor = Builtin(name, 1, (_, _) => throw Fail("SharedArrayBuffer requires new"), (target, args) =>
        {
            long length = ToIndex(Arg(args));
            var limit = Arg(args, 1) is Obj options ? Get(options, "maxByteLength") : U;
            long? maximum = limit == U ? null : ToIndex(limit);
            if (maximum < length) throw Fail("Invalid maximum", "RangeError");
            var prototype = ConstructorPrototype(target, name);
            int capacity = ByteLength(maximum ?? length);
            Tick(capacity);
            return SharedBuffer(new((int)length, maximum == null ? null : capacity, shared: true), prototype);
        });
        Data(proto, Sym("toStringTag"), name, A.Configurable);
        Getter(ctor, Sym("species"), (x, _) => x);
        Getter(proto, "byteLength", (x, _) => (double)SharedBlock(x).Length);
        Getter(proto, "growable", (x, _) => SharedBlock(x).Maximum != null);
        Getter(proto, "maxByteLength", (x, _) =>
        {
            var block = SharedBlock(x);
            return (double)(block.Maximum ?? block.Length);
        });
        Fn(proto, "grow", 1, (x, args) =>
        {
            var block = SharedBlock(x);
            if (block.Maximum == null) throw Fail("Fixed length SharedArrayBuffer");
            long size = ToIndex(Arg(args));
            lock (block)
            {
                if (size < block.Length || size > block.Maximum) throw Fail("Invalid length", "RangeError");
                block.Grow((int)size);
            }
            return U;
        });
        Fn(proto, "slice", 2, (x, args) =>
        {
            var source = SharedBlock(x);
            int length = source.Length;
            int start = (int)Relative(Arg(args), length, 0);
            int end = (int)Relative(Arg(args, 1), length, length);
            int count = Math.Max(0, end - start);
            var result = Construct(Species(Require(x), ctor), [(double)count]);
            var dest = SharedBlock(result);
            if (source == dest || dest.Length < count) throw Fail("Invalid slice result");
            source.Bytes.Slice(start, count).CopyTo(dest.Writable);
            return result;
        });
    }
}
