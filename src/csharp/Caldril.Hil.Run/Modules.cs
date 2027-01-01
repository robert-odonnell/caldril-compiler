namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private readonly Dictionary<string, Module> files = program.Modules.ToDictionary(m => m.File, StringComparer.Ordinal);
    private Dictionary<string, Obj> namespaces => realm.Namespaces;
    private Dictionary<string, Obj> meta => realm.Meta;
    private Dictionary<Space, Obj> spaces => realm.Spaces;
    private readonly PropertySlots<Func<object?>> live = new();

    private Fault? Refused(string file, HashSet<string> seen)
    {
        if (!seen.Add(file) || !files.TryGetValue(file, out var module)) return null;
        return module.Refusal ?? EarlyError(module) ?? module.Requests.Select(request => request is { File: { } asked, Attributes: null } ? Refused(asked, seen) : null).FirstOrDefault(static found => found != null);
    }

    // Check invalid syntax and literals even in unreachable code.
    private Fault? EarlyError(Module module)
    {
        foreach (var op in module.Functions.SelectMany(static f => Program.Walk(f.Body)))
        {
            if (op.Kind == OpKind.Unsupported && op.Name!.StartsWith(Op.Invalid, StringComparison.Ordinal))
                return new(null, op.Name, op.At);
            if (op.Kind == OpKind.Object && op.Parts.Count(static part => part.Kind == PartKind.Prototype) > 1)
                return new(null, "Duplicate prototype setter", op.At);
            if (op.Kind != OpKind.Regex) continue;
            try { PatternLiteral(op.Name!); }
            catch (Thrown) { return new(null, "Invalid regular expression " + op.Name, op.At); }
        }
        return null;
    }

    private async Task<Completion> ExecuteModule(Module module)
    {
        var frame = modules[module.File];
        var end = await Execute(frame);
        if (!end.Abrupt && module.IsCommonJs)
        {
            if (module.Exports.Find(e => e.Name == "=")?.Value is { } value)
                Put(commonModules[module.File], "exports", Value(frame, value));
            else if (module.Exports.Count > 0)
            {
                var exports = Require(frame.This);
                var ns = Namespace(module.File);
                foreach (var name in ExportNames(module.File, []).Distinct())
                {
                    Data(exports, name, U, A.Ordinary);
                    live[(exports, name)] = () => Get(ns, name);
                }
            }
        }
        return end;
    }

    private static readonly string?[] Endings = [".ts", ".tsx", ".cts", ".js", ".cjs", ".jsx", "/index.ts", "/index.js"];

    // HIL module names are paths under a virtual root on every host.
    private static string ModulePath(string file, string? from = null)
    {
        var root = Path.GetFullPath("/");
        var directory = from == null ? root : Path.GetDirectoryName(Path.GetFullPath(from, root))!;
        return "/" + Path.GetRelativePath(root, Path.GetFullPath(file, directory)).Replace(Path.DirectorySeparatorChar, '/');
    }

    private string ResolveFile(string file, string specifier)
    {
        file = referrers.GetValueOrDefault(file, file);
        var requested = files[file].Requests.FirstOrDefault(r => r.Specifier == specifier);
        if (requested?.File != null) return requested.File;
        if (specifier.StartsWith('.'))
        {
            var path = ModulePath(specifier, file);
            foreach (var candidate in files.Keys)
            {
                string absolute = ModulePath(candidate);
                if (absolute == path || Endings.Contains(absolute.StartsWith(path, StringComparison.Ordinal) ? absolute[path.Length..] : null))
                    return candidate;
            }
        }
        // Programs ask whether a module is there by asking for it.
        var missing = Error("Error", "Cannot find module '" + specifier + "'");
        Data(missing, "code", "MODULE_NOT_FOUND");
        throw new Thrown(missing, at);
    }

    private Obj Import(Frame env, Space? space, object? specifier, object? options, string? phase)
    {
        var p = Pending();
        string name;
        string? kind;
        try
        {
            name = Str(specifier);
            kind = ImportType(options);
        }
        catch (Thrown e) { Settle(p, e.Value, true); return p.Object; }
        async Task Fetch()
        {
            try
            {
                bool defer = phase == "defer";
                if (phase == "source") { Resolve(p, ModuleSource(name)); return; }
                if (kind != null)
                {
                    Resolve(p, DataModule(env.Code.File, name, kind, defer));
                    return;
                }
                var file = space?.File ?? ResolveFile(env.Code.File, name);
                if (defer)
                {
                    if (Refused(file, []) is { } fault) throw Fail(fault.Message, "SyntaxError");
                    var dependencies = AsyncDependencies(file, []).Select(LoadModule).ToList();
                    foreach (var task in dependencies) (await task).Unwrap();
                }
                else (await LoadModule(file)).Unwrap();
                Resolve(p, Namespace(file, defer));
            }
            catch (Thrown e) { Settle(p, e.Value, true); }
        }
        jobs.Enqueue(Job(() => Watch(Fetch())));
        return p.Object;
    }

    private Obj Meta(Frame env)
    {
        if (meta.TryGetValue(env.Code.File, out var value)) return value;
        var obj = meta[env.Code.File] = store.Create();
        Put(obj, "url", new Uri(Path.GetFullPath(env.Code.File, "/")).AbsoluteUri);
        return obj;
    }

    private IEnumerable<string> ExportNames(string file, HashSet<string> visited)
    {
        if (!visited.Add(file)) yield break;
        // What a CommonJS module gives is known when it has run.
        if (Given(file) is { } given)
        {
            yield return "default";
            foreach (var key in (given as Obj)?.OwnKeys() ?? [])
                if (key.Kind == Caldril.Shapes.KeyKind.Text && key != "default" && ((Obj)given!).Own(key) is { Enumerable: true }) yield return key.Name;
        }
        foreach (var e in files[file].Exports)
            if (e.Name != "*") yield return e.Name;
            else if (e.From?.File is { } from)
                foreach (var key in ExportNames(from, visited))
                    if (key != "default") yield return key;
    }

    private Func<object?> SourceReader(string name)
    {
        if (!realm.SourceReaders.TryGetValue(name, out var read))
            read = realm.SourceReaders[name] = () => ModuleSource(name);
        return read;
    }

    private sealed record BindingSite(string File, Operand? Value, Func<object?>? Read = null);

    // The `module.exports` of a CommonJS file whose exports are not written as TypeScript has them.
    private object? Given(string file) => commonModules.TryGetValue(file, out var record) && files[file].Exports.Count == 0 ? Get(record, "exports") : null;
    private BindingSite? ResolveExport(string file, string name, HashSet<(string, string)> visited)
    {
        if (!visited.Add((file, name))) return null;
        if (Given(file) is { } given)
            return name == "default" ? new(file, null, () => given) : given is Obj of && of.Lookup(name) != null ? new(file, null, () => Get(of, name)) : null;
        var exports = files[file].Exports;
        if (exports.Find(e => e.Name == name) is { } direct)
        {
            if (direct.From is { } request && (request.Attributes != null || request.Phase != null))
                return request.Phase == "source" ? new(request.Specifier, null, SourceReader(request.Specifier)) :
                    new(file, null, () => Imported(file, request, direct.Of!));
            if (direct.From?.File is not { } from) return new(file, direct.Value);
            return direct.Of == "*" ? new(from, null) : ResolveExport(from, direct.Of!, visited);
        }
        if (name == "default") return null;
        BindingSite? found = null;
        foreach (var star in exports.Where(e => e.Name == "*"))
        {
            if (star.From?.File is not { } via || ResolveExport(via, name, [.. visited]) is not { } site) continue;
            if (found != null && site != found) return null;
            found = site;
        }
        return found;
    }

    private Obj Namespace(string file, bool defer = false)
    {
        var id = defer ? "defer\0" + file : file;
        if (namespaces.TryGetValue(id, out var obj)) return obj;
        obj = namespaces[id] = store.Create();
        foreach (var name in ExportNames(file, []).Distinct().Order(StringComparer.Ordinal))
        {
            if (defer && name == "then" || ResolveExport(file, name, []) is not { } site) continue;
            Data(obj, name, U, A.Enumerable | A.Writable);
            live[(obj, name)] = () => site.Read != null ? site.Read() : site.Value == null ? Namespace(site.File) : Value(modules[site.File], site.Value);
        }
        Data(obj, Sym("toStringTag"), defer ? "Deferred Module" : "Module", A.None);
        obj.PreventExtensions();
        if (defer) deferred[obj] = (realm, file);
        return obj;
    }

    private object? Whole(Space space)
    {
        var env = modules[space.File];
        if (space.Kind == SpaceKind.Module)
        {
            if (commonModules.TryGetValue(space.File, out var record)) return Get(record, "exports");
            var assignment = files[space.File].Exports.Find(e => e.Name == "=");
            return assignment?.Value == null ? Namespace(space.File) : Value(env, assignment.Value);
        }
        if (spaces.TryGetValue(space, out var obj)) return obj;
        return space.Kind == SpaceKind.Namespace ? U : spaces[space] = Create();
    }

    private Obj OpenNamespace(Frame env, Space space, IReadOnlyList<Part> exports)
    {
        if (!spaces.TryGetValue(space, out var obj))
        {
            obj = spaces[space] = Create();
            if (scriptMembers.TryGetValue(new Operand.Whole(space), out var name)) Put(global, name, obj);
        }
        foreach (var part in exports)
        {
            var key = (obj, (Key)part.Name!);
            if (live.ContainsKey(key)) continue;
            if (part.Value is Operand.Code)
                Data(obj, part.Name!, Value(env, part.Value), A.Ordinary);
            else
            {
                Data(obj, part.Name!, U, A.Ordinary);
                // A write from outside and one in the namespace change the same variable.
                if (part.Value is Operand.Named local)
                    mapped[key] = env.Cells[local.Variable] = new(U);
                else
                    live[key] = () => Value(env, part.Value);
            }
        }
        return obj;
    }

    private Obj EnumValue(Frame env, Op op)
    {
        var obj = Require(Whole(op.Space!));
        foreach (var part in op.Parts)
        {
            var value = Value(env, part.Value);
            Put(obj, part.Name!, value);
            if (value is double) Put(obj, Str(value), part.Name);
        }
        return obj;
    }

    private object? Element(Frame env, Op op)
    {
        var jsx = files[env.Code.File].Jsx ?? throw new Stop("Missing JSX runtime");
        var runtime = jsx.Source == null ? null : Namespace(ResolveFile(env.Code.File, jsx.Source));
        object? tag = op.Target switch
        {
            Target.Value v => Value(env, v.Held),
            Target.One t => Code(env, t.Function),
            _ => op.Name != "" ? op.Name : Get(runtime, jsx.Fragment)
        };
        var props = Create();
        List<object?> children = [];
        object? key = U;
        foreach (var part in op.Parts)
        {
            var value = Value(env, part.Value);
            if (part.Kind == PartKind.Item) children.Add(value);
            else if (part.Kind == PartKind.Spread && part.Name == "children")
                children.AddRange(value is Spread spread ? spread.Values : Values(value));
            else if (part.Kind == PartKind.Spread) Copy(props, value);
            else if (part.Name == "key" && runtime != null) key = value;
            else Put(props, part.Name!, value);
        }
        if (runtime == null)
        {
            var receiver = op.Operands.Count == 0 ? U : Value(env, op.Operands[0]);
            var factory = Value(env, op.Held!);
            bool attributes = op.Parts.Any(p => p.Kind == PartKind.Member || p.Kind == PartKind.Spread && p.Name != "children");
            return Call(factory, receiver, [tag, attributes ? props : null, .. children]);
        }
        if (children.Count != 0) Put(props, "children", children.Count == 1 ? children[0] : ArrayOf(children));
        return Call(Get(runtime, children.Count > 1 ? "jsxs" : "jsx"), U, tag, props, key);
    }
}
