namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private Obj arrayConstructor { get => realm.ArrayConstructor; set => realm.ArrayConstructor = value; }
    private Obj ArraySpecies(Obj source, long length)
    {
        var ctor = IsArray(source) ? Species(source, arrayConstructor) : arrayConstructor;
        return Construct(ctor, [(double)length]);
    }

    private Obj ArrayFrom(object? receiver, object?[] args, bool of)
    {
        object? source = Arg(args);
        object? map = of ? U : Arg(args, 1);
        if (map != U && !Callable(map)) throw Fail("Expected a mapper");
        var iterator = of ? U : Get(source, Sym("iterator"));
        if (!Absent(iterator) && !Callable(iterator)) throw Fail("Invalid iterator");
        var target = receiver is Obj c && constructors.ContainsKey(c) ? c : arrayConstructor;
        long count = of ? args.Length : Absent(iterator) ? LengthOf(source) : 0;
        var result = Construct(target, Absent(iterator) ? [(double)count] : []);
        long index = 0;
        if (Absent(iterator))
        {
            for (long i = 0; i < count; i++) Add(of ? args[i] : Get(source, Index(i)));
        }
        else
        {
            var it = Require(Call(iterator, source));
            var cursor = new Cursor(this, it, Get(it, "next"));
            foreach (var x in cursor.All())
                try { Add(x); }
                catch (Thrown) { try { cursor.Close(); } catch (Thrown) { } throw; }
        }
        Put(result, "length", (double)index);
        return result;
        void Add(object? x)
        {
            var item = map == U ? x : Call(map, Arg(args, 2), x, (double)index);
            Data(result, Index(index++), item, A.Ordinary);
        }
    }

    private Obj Concat(Obj source, object?[] args)
    {
        var result = ArraySpecies(source, 0);
        long index = 0;
        foreach (var piece in args.Prepend(source))
        {
            var spread = piece is Obj ? Get(piece, Sym("isConcatSpreadable")) : false;
            if (piece is Obj part && (spread == U ? IsArray(part) : Truth(spread)))
            {
                long size = LengthOf(part);
                if (index + size > 9007199254740991L) throw Fail("Array too long");
                for (long i = 0; i < size; i++, index++)
                {
                    Tick();
                    if (Has(part, Index(i))) Data(result, Index(index), Get(part, Index(i)), A.Ordinary);
                }
            }
            else Data(result, Index(index++), piece, A.Ordinary);
        }
        Put(result, "length", (double)index);
        return result;
    }

    private long Flatten(Obj output, long index, object? value, long levels)
    {
        if (levels <= 0 || value is not Obj o || !IsArray(o))
        {
            if (index >= 9007199254740991L) throw Fail("Array too long");
            Data(output, Index(index), value, A.Ordinary);
            return index + 1;
        }
        Enter();
        try
        {
            long n = LengthOf(o);
            for (long i = 0; i < n; i++)
            {
                Tick();
                if (Has(o, Index(i))) index = Flatten(output, index, Get(o, Index(i)), levels - 1);
            }
            return index;
        }
        finally { depth--; }
    }
}
