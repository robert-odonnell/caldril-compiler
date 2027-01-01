namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private Obj Builtin(string name, int length, Body body, Func<Obj, object?[], Obj>? construct = null)
    {
        var value = Native(name, length, body);
        Data(global, name, value);
        if (prototypes.TryGetValue(name, out var p))
        {
            Data(value, "prototype", p, A.None);
            Data(p, "constructor", value);
        }
        if (construct != null) constructors[value] = (target, a) => Normal(construct(target, a));
        return value;
    }

    private void Library()
    {
        prototypes["Object"] = store.Create();
        prototypes["Function"] = Create();
        origins[prototypes["Function"]] = realm;
        calls[prototypes["Function"]] = (_, _) => U;
        Data(prototypes["Function"], "length", 0d, A.Configurable);
        Data(prototypes["Function"], "name", "", A.Configurable);
        prototypes["Array"] = store.Create(prototypes["Object"], true);
        global = Create();
        Data(global, "globalThis", global);
        Data(global, "undefined", U, A.None);
        Data(global, "NaN", double.NaN, A.None);
        Data(global, "Infinity", double.PositiveInfinity, A.None);
        foreach (string name in new[] { "String", "Number", "Boolean", "Symbol", "BigInt", "Error" })
            prototypes[name] = Create();
        Errors();

        var console = Create();
        Data(global, "console", console);
        foreach (string method in new[] { "log", "warn", "error", "info", "debug" })
            Fn(console, method, 0, (_, a) =>
            {
                output.WriteLine(string.Join(" ", a.Select(x => Display(x))));
                return U;
            });

        var symbol = Builtin("Symbol", 0, (_, a) => NewSymbol(Arg(a) == U ? null : Str(a[0])));
        foreach (string name in new[] { "iterator", "asyncIterator", "toPrimitive", "hasInstance", "toStringTag", "species",
            "unscopables", "isConcatSpreadable", "dispose", "asyncDispose", "match", "matchAll", "replace", "search", "split" })
            Data(symbol, name, wellKnown.TryGetValue(name, out var shared) ? shared : wellKnown[name] = NewSymbol("Symbol." + name), A.None);

        foreach (string name in new[] { "String", "Number", "Boolean", "BigInt", "Symbol" })
        {
            object Unbox(object? x)
            {
                if (x is Obj o) x = boxes.GetValueOrDefault(o);
                return string.Equals(TypeOf(x), name, StringComparison.OrdinalIgnoreCase) ? x! : throw Fail("Expected " + name);
            }
            Fn(prototypes[name], "valueOf", 0, (x, _) => Unbox(x));
            Fn(prototypes[name], "toString", 0, (x, _) => Unbox(x) is Symbol s ? s.ToString() : Str(Unbox(x)));
        }
        boxes[prototypes["String"]] = "";
        boxes[prototypes["Number"]] = 0d;
        boxes[prototypes["Boolean"]] = false;
        Obj Wrapper(Obj target, object value)
        {
            var proto = ConstructorPrototype(target, value is string ? "String" : value is bool ? "Boolean" : "Number");
            var result = Box(value);
            if (proto is Obj o) result.SetPrototype(o);
            return result;
        }
        string StringValue(object?[] a) => a.Length == 0 ? "" : Str(a[0]);
        double NumberValue(object?[] a) => a.Length == 0 ? 0 : Numeric(a[0]) switch
        {
            BigInteger b => Rounded(b), var n => (double)n
        };
        Builtin("String", 1, (_, a) => Arg(a) is Symbol s ? s.ToString() : StringValue(a), (t, a) => Wrapper(t, StringValue(a)));
        Builtin("Number", 1, (_, a) => NumberValue(a), (t, a) => Wrapper(t, NumberValue(a)));
        Builtin("Boolean", 1, (_, a) => Truth(Arg(a)), (t, a) => Wrapper(t, Truth(Arg(a))));
        Builtin("BigInt", 1, (_, a) => Primitive(Arg(a), "number") switch
        {
            BigInteger b => b, bool b => b ? BigInteger.One : BigInteger.Zero,
            double d => double.IsInteger(d) ? new BigInteger(d) : throw Fail("Invalid integer", "RangeError"),
            string s => Integer(s) ?? throw Fail("Invalid integer", "SyntaxError"), _ => throw Fail("Expected integer")
        });
        foreach (string name in new[] { "BigInt", "Symbol" })
        {
            Data(prototypes[name], Sym("toStringTag"), name, A.Configurable);
            constructors[Require(Get(global, name))] = (_, _) => throw Fail(name + " does not accept new");
        }
        Obj ObjectValue(object?[] a) => Absent(Arg(a)) ? Create() : Box(a[0]);
        Obj objectConstructor = null!;
        objectConstructor = Builtin("Object", 1, (_, a) => ObjectValue(a), (target, a) => target == objectConstructor
            ? ObjectValue(a) : store.Create(ConstructorPrototype(target, "Object")));
        Fn(prototypes["Object"], "valueOf", 0, (x, _) => Box(x));
        Fn(prototypes["Object"], "toString", 0, (x, _) => Tag(x));
        var function = Builtin("Function", 1, (_, a) => DynamicFunction("Function", null, a),
            (target, a) => DynamicFunction("Function", target, a));
        eval = Native("eval", 1, (_, a) => Evaluate(Arg(a), null));
        Data(global, "eval", eval);
        Fn(prototypes["Function"], "call", 1, (x, a) => Call(x, Arg(a), [.. a.Skip(1)]));
        Fn(prototypes["Function"], "apply", 2, (x, a) => Callable(x)
            ? Call(x, Arg(a), Absent(Arg(a, 1)) ? [] : Arguments(a[1])) : throw Fail("Expected a function"));
        Iterators();
        FunctionObjects(function);
        ShadowRealms();
        Promises();
        Obj MakeArray(object?[] a)
        {
            if (a is not [double length]) return ArrayOf(a);
            var array = Create("Array");
            Put(array, "length", length);
            return array;
        }
        var array = Builtin("Array", 1, (_, a) => MakeArray(a), (target, a) =>
        {
            var proto = ConstructorPrototype(target, "Array");
            var value = MakeArray(a);
            if (proto is Obj p) value.SetPrototype(p);
            return value;
        });
        Fn(array, "isArray", 1, (_, a) => IsArray(Arg(a)));
        Arrays(array);
        AsyncLibrary();
        Symbols(symbol);
        Collections();
        SetMethods();
        WeakObjects();
        Cloning();
        IteratorMethods();
        DisposableStacks(false);
        DisposableStacks(true);
        Grouping();
        Json();
        Strings();
        RegularExpressions();
        ObjectLibrary();
        Numbers();
        Dates();
        Temporal();
        Internationalization();
        Proxies();
        Buffers();
        ByteStrings();
        Encodings();
        Urls();
        Fn(prototypes["Object"], "toLocaleString", 0, (x, _) => Call(Get(x, "toString"), x));
    }
}
