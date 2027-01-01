namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private Obj eval { get => realm.Eval; set => realm.Eval = value; }
    private readonly ObjectTable<ReadOnlyMemory<char>> sources = new();
    private readonly Dictionary<(string, string), Class> scriptClasses = [];

    private Func<string, ScriptContext, Program> Compiler =>
        host?.Compile ?? throw Fail("Code is not made of a text here", "EvalError");

    private readonly Dictionary<string, string> referrers = [];

    private Module Parse(string text, ScriptContext context)
    {
        Tick();
        var parsed = Compiler(text, context);
        var script = parsed.Modules.Single();
        if ((script.Refusal ?? EarlyError(script)) is { } error) throw Fail(error.Message, "SyntaxError");
        if (!script.IsScript || script.Start.IsAsync || script.Requests.Count != 0)
            throw Fail("Expected a script", "SyntaxError");
        return script;
    }

    private Frame Script(Module script, Frame? parent)
    {
        var frame = new Frame(script.Start, parent) { This = global, Statement = new(U) };
        files[script.File] = script;
        modules[script.File] = frame;
        foreach (var c in script.Classes) scriptClasses[(script.File, c.Name)] = c;
        foreach (var code in script.Functions)
        {
            if (code.Kind == FunctionKind.Fields) fieldCode[code.Class!] = code;
            if (code.Kind == FunctionKind.Static) staticCode[code.Class!] = code;
        }
        return frame;
    }

    // CreateDynamicFunction. Parse the parameter list and body independently so a comment
    // or delimiter in one cannot be closed by the other. The name is not a local binding.
    private Obj DynamicFunction(string kind, Obj? target, object?[] args)
    {
        _ = Compiler;
        string prefix = kind switch
        {
            "GeneratorFunction" => "function*",
            "AsyncFunction" => "async function",
            "AsyncGeneratorFunction" => "async function*",
            _ => "function"
        };
        var parameters = string.Join(",", args.SkipLast(1).Select(Str));
        var body = args.Length == 0 ? "" : Str(args[^1]);
        string Source(string name, string list, string code) => $"{prefix} {name}({list}\n) {{\n{code}\n}}";
        Module Check(string list, string code)
        {
            var module = Parse("(" + Source("", list, code) + ")", new());
            if (module.Start.Body is not [{ Kind: OpKind.Function }, { Kind: OpKind.Give }])
                throw Fail("Invalid function source", "SyntaxError");
            return module;
        }
        if (parameters.Length > 0 && body.Length > 0)
        {
            Check(parameters, "");
            Check("", body);
        }
        var script = Check(parameters, body);
        var proto = target == null ? null : ConstructorPrototype(target, kind);
        var fun = Closure(Script(script, null), script.Start.Body[0].Function!, called: "anonymous");
        if (proto != null) fun.SetPrototype(proto);
        sources[fun] = Source("anonymous", parameters, body).AsMemory();
        return fun;
    }

    private static ScriptContext Context(Frame? caller)
    {
        if (caller == null) return new();
        Dictionary<string, Class> names = new(StringComparer.Ordinal);
        for (Frame? e = caller; e != null; e = e.Parent)
        {
            if (e.Code.Class is not { } c) continue;
            foreach (var field in c.Fields) if (field.Name.StartsWith('#')) names.TryAdd(field.Name, c);
            foreach (var method in c.Functions) if (method.Member is ['#', ..] key) names.TryAdd(key, c);
        }
        var outer = caller;
        while (outer != null && (outer.Evaluated || outer.Code.Kind == FunctionKind.Arrow)) outer = outer.Parent;
        return new(caller.Code.IsStrict, outer != null && outer.Code.Kind != FunctionKind.Module,
            caller.Home != null, outer?.Code is { Kind: FunctionKind.Constructor, Class.Base: not null },
            outer?.Code.Kind is FunctionKind.Fields or FunctionKind.Static, names);
    }

    // PerformEval. Even a sloppy eval has a fresh lexical environment.
    private object? Evaluate(object? source, Frame? caller, bool asScript = false)
    {
        if (source is not string text) return source;
        Enter();
        try
        {
            var script = Parse(text, Context(caller));
            var frame = Script(script, caller);
            if (caller != null) referrers[script.File] = referrers.GetValueOrDefault(caller.Code.File, caller.Code.File);
            if (caller != null)
            {
                frame.Receiver = caller.Receiver;
                frame.Target = caller.Target;
                frame.Arguments = caller.Arguments;
                frame.Home = caller.Home;
            }
            frame.Evaluated = !asScript;
            if (asScript) Link(script);
            else Instantiate(script, frame, caller);
            Execute(frame).GetAwaiter().GetResult().Unwrap();
            return frame.Statement!.Value;
        }
        finally { depth--; }
    }
}
