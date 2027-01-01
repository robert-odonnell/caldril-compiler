namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private Dictionary<Operand, string> scriptMembers => realm.ScriptMembers;
    private Dictionary<string, (Frame Frame, Operand Value)> lexical => realm.Lexical;
    private Dictionary<string, Obj> wrappers => realm.Wrappers;
    private Dictionary<string, Obj> commonModules => realm.CommonModules;
    private HashSet<string> loading => realm.Loading;

    private void Link(Module module)
    {
        var frame = modules[module.File];
        if (module.IsCommonJs) CommonJs(module, frame);
        // Check the whole script before creating any binding. A conflict in
        // its last declaration must leave the global environment untouched.
        foreach (var binding in module.Globals)
        {
            var name = binding.Name;
            var prior = global.Own(name);
            if (lexical.ContainsKey(name) || !binding.IsMember && prior is { Configurable: false })
                throw Fail("Cannot redeclare " + name, "SyntaxError");
            if (binding.IsMember && (prior == null && !Extensible(global) ||
                binding.Value is Operand.Code && prior is { Configurable: false } &&
                (prior.IsAccessor || !prior.Writable || !prior.Enumerable)))
                throw Fail("Cannot declare " + name);
        }
        foreach (var binding in module.Globals)
        {
            var name = binding.Name;
            if (!binding.IsMember)
            {
                lexical[name] = (frame, binding.Value);
                continue;
            }
            // Read and write the property itself, including changes through globalThis.
            if (binding.Value is Operand.Code or Operand.Whole)
                Data(global, name, Value(frame, binding.Value), A.Enumerable | A.Writable);
            else if (global.Own(name) == null)
                Data(global, name, U, A.Enumerable | A.Writable);
            scriptMembers[binding.Value] = name;
        }
    }

    private void CommonJs(Module module, Frame frame)
    {
        var file = module.File;
        var scope = wrappers[file] = store.Create();
        var record = commonModules[file] = Create();
        var exports = Create();
        frame.This = exports;
        Data(record, "exports", exports, A.Ordinary);
        Data(scope, "module", record);
        Data(scope, "exports", exports);
        var path = ModulePath(file);
        Data(scope, "__filename", path);
        Data(scope, "__dirname", path[..Math.Max(1, path.LastIndexOf('/'))]);
        Data(scope, "require", Native("require", 1, (_, args) => Required(ResolveFile(file, Str(Arg(args))))));
    }

    // Runs the module, if it has not run before, and gives what it is. One that is still running gives what it has so far.
    private object? Required(string file)
    {
        if (!loading.Contains(file))
        {
            var task = LoadModule(file);
            if (!task.IsCompleted) throw Fail("Cannot require an asynchronous module");
            task.GetAwaiter().GetResult().Unwrap();
        }
        return Whole(files[file].Space);
    }

    private bool IsRequire(Frame env, object? callee) => callee is Obj && wrappers.TryGetValue(env.Code.File, out var scope) && scope.Own("require")?.Value == callee;

    // An identifier is deleted from the environment that supplied the binding.
    private bool DeleteName(Frame env, string name)
    {
        for (Frame? e = env; e != null; e = e.Parent)
        {
            if (e.With is { } scope && Has(scope, name) &&
                !(Get(scope, Sym("unscopables")) is Obj blocked && Truth(Get(blocked, name))))
                return Delete(scope, name);
            if (e.Added?.Remove(name) == true) return true;
            if (e.Deletable?.ContainsValue(name) == true) continue;
            if (e.Cells.Keys.Any(v => v.Written == name) || e.Functions.Keys.Any(f => f.IsDeclared && f.Called == name))
                return false;
            if (e.Code != e.Parent?.Code && (e.Code.HasOwnName && e.Code.Called == name ||
                name == "arguments" && e.Code.Kind is not (FunctionKind.Arrow or FunctionKind.Module))) return false;
        }
        return !lexical.ContainsKey(name) && Delete(global, name);
    }

    // The unscopables getter can remove the property after HasBinding.
    private object? ReadBinding(Frame env, Obj obj, string name)
    {
        if (Has(obj, name)) return Get(obj, name);
        if (env.Code.IsStrict) throw Fail(name + " is not defined", "ReferenceError");
        return U;
    }

    private void WriteBinding(Frame env, Obj obj, string name, object? value)
    {
        if (!Has(obj, name) && env.Code.IsStrict) throw Fail(name + " is not defined", "ReferenceError");
        if (!Set(obj, name, value, obj) && env.Code.IsStrict) throw Fail("Cannot write " + name);
    }

    private Obj? NameOwner(Frame env, string name)
    {
        if (With(env, name) is { } obj) return obj;
        return wrappers.TryGetValue(env.Code.File, out var scope) && scope.Own(name) != null ? scope : null;
    }
}
