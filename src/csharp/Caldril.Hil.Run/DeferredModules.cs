namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private readonly ObjectTable<(Realm Realm, string File)> deferred = new();

    private string? StaticType(Request request)
    {
        if (request.Attributes is null or []) return null;
        if (request.Attributes is [{ Name: "type", Value: "json" or "text" or "bytes" } type]) return type.Value;
        throw Fail("Unsupported import attributes");
    }

    private object? Imported(string from, Request request, string name)
    {
        if (request.Phase == "source") return ModuleSource(request.Specifier);
        bool defer = request.Phase == "defer";
        var space = StaticType(request) is { } type ? DataModule(from, request.Specifier, type, defer) :
            Namespace(request.File ?? ResolveFile(from, request.Specifier), defer);
        return name == "*" ? space : Get(space, name);
    }

    // Defer the synchronous part of a graph. Modules with top-level await
    // still start when the importer does, along with their dependencies.
    private IEnumerable<string> AsyncDependencies(string file, HashSet<string> seen)
    {
        if (!seen.Add(file)) yield break;
        var module = files[file];
        if (module.Start.IsAsync) { yield return file; yield break; }
        foreach (var request in module.Requests)
            if (request.Phase == "source") ModuleSource(request.Specifier);
            else if (StaticType(request) is { } type) DataModule(file, request.Specifier, type);
            else
                foreach (var child in AsyncDependencies(request.File ?? ResolveFile(file, request.Specifier), seen))
                    yield return child;
    }

    private IEnumerable<string> Dependencies(Module module)
    {
        foreach (var request in module.Requests)
        {
            if (request.Phase == "source") { ModuleSource(request.Specifier); continue; }
            if (StaticType(request) is { } type)
            {
                DataModule(module.File, request.Specifier, type);
                continue;
            }
            if (request.Phase == "defer")
            {
                foreach (var file in AsyncDependencies(request.File ?? ResolveFile(module.File, request.Specifier), []))
                    yield return file;
            }
            else yield return request.File ?? throw new Stop("Not run: missing module " + request.Specifier);
        }
    }

    // Do not start any sibling while a dependency is still evaluating.
    private bool ReadyForSync(string file, HashSet<string> seen)
    {
        if (!seen.Add(file)) return true;
        if (evaluations.TryGetValue(file, out var entry)) return entry.Result != null;
        return !files[file].Start.IsAsync && Dependencies(files[file]).All(child => ReadyForSync(child, seen));
    }

    private void ReadNamespace(Obj obj, Key? property = null)
    {
        if (property is { } key && (key.Kind != Caldril.Shapes.KeyKind.Text || key == "then") ||
            !deferred.TryGetValue(obj, out var item)) return;
        InRealm(item.Realm, () =>
        {
            if (!ReadyForSync(item.File, [])) throw Fail("Module still evaluating");
            var task = LoadModule(item.File);
            if (!task.IsCompleted) throw Fail("Module still awaiting evaluation");
            task.GetAwaiter().GetResult().Unwrap();
            deferred.Remove(obj);
            return U;
        });
    }
}
