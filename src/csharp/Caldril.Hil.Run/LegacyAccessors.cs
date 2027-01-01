namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    // Annex B.2.2. The lookup methods stop even at a data property.
    private void LegacyAccessors(Obj proto)
    {
        foreach (bool getter in new[] { true, false })
        {
            string kind = getter ? "Getter" : "Setter";
            Fn(proto, "__define" + kind + "__", 2, (x, a) =>
            {
                var obj = Box(x);
                var fn = Arg(a, 1);
                if (!Callable(fn)) throw Fail("Expected an accessor");
                var key = ToKey(Arg(a));
                var desc = store.Create();
                Data(desc, getter ? "get" : "set", fn, A.Ordinary);
                Data(desc, "configurable", true, A.Ordinary);
                Data(desc, "enumerable", true, A.Ordinary);
                if (!DefineChange(obj, key, Description(desc))) throw Fail("Cannot define accessor");
                return U;
            });
            Fn(proto, "__lookup" + kind + "__", 1, (x, a) =>
            {
                var obj = Box(x);
                var key = ToKey(Arg(a));
                for (Obj? p = obj; p != null; p = Parent(p))
                    if (Own(p, key) is { } own) return (getter ? own.Accessors?.Get : own.Accessors?.Set) ?? U;
                return U;
            });
        }
    }

    private void SetIgnoringPrototype(Obj obj, Obj home, Key key, object? value)
    {
        if (obj == home) throw Fail("Cannot overwrite prototype property");
        if (Own(obj, key) == null) Data(obj, key, value, A.Ordinary);
        else Put(obj, key, value);
    }
}
