namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private Obj deny { get => realm.Deny; set => realm.Deny = value; }
    private readonly ObjectTable<Func<string, object?, Completion>> generators = new();
    private readonly ObjectTable<Func<string, object?, Obj>> asyncGenerators = new();

    private void FunctionObjects(Obj constructor)
    {
        var proto = prototypes["Function"];
        deny = Native("", 0, (_, _) => throw Fail("Restricted function property"));
        Data(deny, "length", 0d, A.None);
        Data(deny, "name", "", A.None);
        deny.PreventExtensions();
        foreach (string name in new[] { "caller", "arguments" })
            Define(proto, name, new(null, A.Accessor | A.Configurable, new(deny, deny)));
        Data(proto, Sym("hasInstance"), Native("[Symbol.hasInstance]", 1, (x, a) =>
            Callable(x) && OrdinaryInstance(Require(x), Arg(a))), A.None);

        foreach (string name in new[] { "GeneratorFunction", "AsyncGeneratorFunction", "AsyncFunction" })
        {
            var kind = prototypes[name] = Create("Function");
            var ctor = Native(name, 1, (_, a) => DynamicFunction(name, null, a));
            constructors[ctor] = (target, a) => Normal(DynamicFunction(name, target, a));
            ctor.SetPrototype(constructor);
            Data(ctor, "prototype", kind, A.None);
            Data(kind, "constructor", ctor, A.Configurable);
            Data(kind, Sym("toStringTag"), name, A.Configurable);
            if (name == "AsyncFunction") continue;
            bool async = name == "AsyncGeneratorFunction";
            var iterator = prototypes[async ? "AsyncGenerator" : "Generator"];
            Data(kind, "prototype", iterator, A.Configurable);
            Data(iterator, "constructor", kind, A.Configurable);
            foreach (string method in new[] { "next", "return", "throw" })
                Fn(iterator, method, 1, (x, a) =>
                {
                    if (!async)
                    {
                        if (x is Obj g && generators.TryGetValue(g, out var advance)) return advance(method, Arg(a));
                        throw Fail("Expected a generator");
                    }
                    if (x is Obj obj && asyncGenerators.TryGetValue(obj, out var enqueue)) return enqueue(method, Arg(a));
                    var rejected = Pending();
                    Settle(rejected, Error("TypeError", "Expected an async generator"), true);
                    return rejected.Object;
                });
        }
    }

    // A host without source text still has to produce NativeFunction syntax.
    private string NativeText(object? x)
    {
        if (!Callable(x)) throw Fail("Expected a function");
        if (sources.TryGetValue(Require(x), out var source)) return source.ToString();
        var name = functionNames.GetValueOrDefault(Require(x), "");
        if (name.Length != 0 && (char.IsAsciiDigit(name[0]) ||
            name.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '$' && c != '_'))) name = "";
        return "function " + name + "() { [native code] }";
    }
}
