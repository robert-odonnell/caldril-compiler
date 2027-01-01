namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private Obj AbstractModuleSource()
    {
        var ctor = Native("AbstractModuleSource", 0, (_, _) => throw Fail("Abstract module source"));
        constructors[ctor] = (_, _) => throw Fail("Abstract module source");
        var proto = realm.SourcePrototype = Create();
        Data(ctor, "prototype", proto, A.None);
        Data(proto, "constructor", ctor);
        Getter(proto, Sym("toStringTag"), (_, _) => U);
        return ctor;
    }

    private Obj ModuleSource(string name)
    {
        if (host?.ModuleSources?.Contains(name) != true) throw Fail("The module has no source representation", "SyntaxError");
        if (!realm.ModuleSources.TryGetValue(name, out var source))
        {
            if (realm.SourcePrototype == null) AbstractModuleSource();
            source = realm.ModuleSources[name] = store.Create(realm.SourcePrototype);
        }
        return source;
    }

    private string? ImportType(object? options)
    {
        if (options == U) return null;
        var attributes = Get(Require(options), "with");
        if (attributes == U) return null;
        var obj = Require(attributes);
        // EnumerableOwnProperties reads every value before their types are checked.
        List<(string Name, object? Value)> entries = [];
        foreach (var key in Keys(obj).ToArray())
            if (key.Kind == Caldril.Shapes.KeyKind.Text && Own(obj, key)?.Enumerable == true)
                entries.Add((key.Name, Get(obj, key)));
        if (entries.Count == 0) return null;
        return entries is [("type", string kind)] && kind is "json" or "text" or "bytes"
            ? kind : throw Fail("Unsupported import attributes");
    }

    // The host supplies data, just as it supplies the compiled modules.
    private Obj DataModule(string from, string name, string kind, bool defer = false)
    {
        var file = ModulePath(name, from)[1..];
        if (host?.DataModules is not { } dataModules || !dataModules.TryGetValue(file, out var bytes)) throw Fail("Missing data module");
        string id = kind + "\0" + file;
        if (defer) id = "defer\0" + id;
        if (namespaces.TryGetValue(id, out var known)) return known;
        object? value;
        if (defer) value = Get(DataModule(from, name, kind), "default");
        else if (kind == "bytes")
        {
            var buffer = Buffer(bytes.Length);
            bytes.CopyTo(buffers[buffer].Writable);
            buffers[buffer].MakeImmutable();
            value = NewView("Uint8", 1, [buffer]);
        }
        else
        {
            string text = System.Text.Encoding.UTF8.GetString(bytes);
            value = kind == "json" ? new JsonReader(this, text).Parse(U) : text;
        }
        var obj = namespaces[id] = store.Create();
        Data(obj, "default", U, A.Enumerable | A.Writable);
        live[(obj, "default")] = () => value;
        Data(obj, Sym("toStringTag"), defer ? "Deferred Module" : "Module", A.None);
        obj.PreventExtensions();
        return obj;
    }
}
