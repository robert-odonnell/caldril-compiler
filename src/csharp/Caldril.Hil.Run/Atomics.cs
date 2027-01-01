namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private void Atomics()
    {
        var api = Create();
        Data(global, "Atomics", api);
        Data(api, Sym("toStringTag"), "Atomics", A.Configurable);
        Fn(api, "isLockFree", 1, (_, a) => Math.Truncate(Num(Arg(a))) is 1 or 2 or 4 or 8);
        Fn(api, "pause", 0, (_, a) =>
        {
            if (Arg(a) != U && Arg(a) is not double || Arg(a) is double n && !double.IsInteger(n))
                throw Fail("Expected an integer");
            Thread.Yield();
            return U;
        });
        foreach (string op in new[] { "load", "store", "add", "sub", "and", "or", "xor", "exchange", "compareExchange", "wait", "waitAsync", "notify" })
            Fn(api, op, op switch { "load" => 2, "compareExchange" or "wait" or "waitAsync" => 4, _ => 3 },
                (_, args) => Atomic(op, args));
    }

    // Conversion can run arbitrary code. Take the lock only after converting all arguments.
    private object Atomic(string op, object?[] args)
    {
        bool waiting = op is "wait" or "waitAsync";
        var view = Typed(Arg(args), !waiting && op is not ("notify" or "load"));
        if (waiting || op == "notify" ? view.Kind is not ("Int32" or "BigInt64") :
            view.Kind is "Float16" or "Float32" or "Float64" or "Uint8Clamped") throw Fail("Invalid atomic view");
        var block = view.Block;
        if (waiting && !block.Shared) throw Fail("Expected shared memory");
        var count = view.Count;
        long index = ToIndex(Arg(args, 1));
        if (index >= count) throw Fail("Invalid atomic index", "RangeError");
        int offset = (int)index * view.Width;
        if (waiting || op == "notify") return WaitOrNotify(view, offset, op, args);
        object value = op == "load" ? 0d : AtomicValue(view, Arg(args, 2));
        ulong bits = op == "load" ? 0 : Bits(view.Kind, value);
        ulong replacement = op == "compareExchange" ? Bits(view.Kind, Arg(args, 3)) : 0;
        lock (block)
        {
            if (view.Outside) throw Fail("Invalid atomic access");
            if (index >= view.Count) throw Fail("Invalid atomic index", "RangeError");
            var read = ReadBytes(view, offset, view.Kind, view.Width, true);
            if (op == "load") return read;
            var old = Bits(view.Kind, read);
            ulong next = op switch
            {
                "add" => unchecked(old + bits),
                "sub" => unchecked(old - bits),
                "and" => old & bits,
                "or" => old | bits,
                "xor" => old ^ bits,
                "compareExchange" => view.Width == 8 ? old == bits ? replacement : old :
                    ((bits ^ old) & ((1UL << (view.Width * 8)) - 1)) == 0 ? replacement : old,
                _ => bits
            };
            WriteBytes(view, offset, view.Width, true, next);
            return op == "store" ? value : read;
        }
    }

    private object AtomicValue(BufferView view, object? value)
    {
        if (view.Big) return Primitive(value, "number") switch
        {
            BigInteger b => b,
            bool b => b ? BigInteger.One : BigInteger.Zero,
            string s => Integer(s) ?? throw Fail("Invalid integer", "SyntaxError"),
            _ => throw Fail("Expected BigInt")
        };
        var n = Num(value);
        return double.IsNaN(n) || n == 0 ? 0d : Math.Truncate(n);
    }
}
