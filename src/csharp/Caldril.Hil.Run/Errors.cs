namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private void Errors()
    {
        foreach (string name in new[] { "Error", "TypeError", "ReferenceError", "SyntaxError", "RangeError", "URIError", "EvalError", "AggregateError", "SuppressedError" })
        {
            if (name != "Error") prototypes[name] = Create("Error");
            Data(prototypes[name], "name", name);
            Data(prototypes[name], "message", "");
            int index = name switch { "AggregateError" => 1, "SuppressedError" => 2, _ => 0 };
            Obj Make(Obj? target, object?[] a)
            {
                var proto = target == null ? null : ConstructorPrototype(target, name);
                var message = Arg(a, index);
                var error = Error(name, message == U ? null : Str(message));
                if (proto != null) error.SetPrototype(proto);
                if (name == "SuppressedError")
                {
                    Data(error, "error", Arg(a));
                    Data(error, "suppressed", Arg(a, 1));
                }
                else if (Arg(a, index + 1) is Obj options && Has(options, "cause"))
                    Data(error, "cause", Get(options, "cause"));
                if (name == "AggregateError") Data(error, "errors", ArrayOf(Values(Arg(a))));
                return error;
            }
            var ctor = Builtin(name, index + 1, (_, a) => Make(null, a), Make);
            if (name != "Error") ctor.SetPrototype(Require(Get(global, "Error")));
        }
        Fn(Require(Get(global, "Error")), "isError", 1, (_, a) => Arg(a) is Obj o && errors.ContainsKey(o));
        var home = prototypes["Error"];
        var get = Native("get stack", 0, (x, _) =>
        {
            var obj = Require(x);
            if (!errors.TryGetValue(obj, out var description)) return U;
            return errorSites.TryGetValue(obj, out var site) ? description + "\n    at " + site : description;
        });
        var set = Native("set stack", 1, (x, a) =>
        {
            var obj = Require(x);
            if (Arg(a) is not string stack) throw Fail("Expected stack text");
            SetIgnoringPrototype(obj, home, "stack", stack);
            return U;
        });
        Define(home, "stack", new(null, A.Accessor | A.Configurable, new(get, set)));
        Fn(prototypes["Error"], "toString", 0, (x, _) =>
        {
            var name = Get(Require(x), "name");
            string n = name == U ? "Error" : Str(name);
            var message = Get(x, "message");
            string m = message == U ? "" : Str(message);
            return n.Length == 0 ? m : m.Length == 0 ? n : n + ": " + m;
        });
    }

    private string Tag(object? x)
    {
        if (Absent(x)) return x == null ? "[object Null]" : "[object Undefined]";
        var obj = Box(x);
        if (boxes.TryGetValue(obj, out var boxed)) x = boxed;
        string name = x switch
        {
            string => "String", bool => "Boolean", double => "Number",
            Obj o when IsArray(o) => "Array", Obj o when errors.ContainsKey(o) => "Error",
            Obj o when patterns.ContainsKey(o) => "RegExp", Obj o when dateValues.ContainsKey(o) => "Date",
            Obj o when argumentObjects.ContainsKey(o) => "Arguments", _ when Callable(x) => "Function", _ => "Object"
        };
        return "[object " + (Get(obj, Sym("toStringTag")) as string ?? name) + "]";
    }
}
