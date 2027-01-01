namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    // Without a static function the last decoration ends class evaluation.
    private readonly HashSet<Op> lastDecorations = [.. program.Ops
        .Where(pair => pair.Op.Kind == OpKind.Decorate)
        .GroupBy(pair => pair.Op.Class!).Select(group => group.Last().Op)];

    private Obj Decorate(Frame env, Op op)
    {
        var info = ClassOf(env, op.Class!);
        var ctor = Require(Value(env, op.Operands[0]));
        bool isStatic = op.Detail!.StartsWith("static ", StringComparison.Ordinal);
        var kind = isStatic ? op.Detail[7..] : op.Detail;
        var key = kind == "class" ? (Key)info.Code.Called : op.Operands.Count > 1
            ? ToKey(Value(env, op.Operands[1])) : Member(op.Name!);
        var site = new MemberSite(key, isStatic, op.Operands.Count == 1 && op.Name?.StartsWith('#') == true);
        if (info.Code.Decorators == DecoratorRules.Experimental)
            return Experimental(env, op, info, ctor, site, kind);

        var home = info.Home(site);
        var old = home.Own(key);
        object? current = kind switch
        {
            "class" => ctor, "field" => U, "getter" => old!.Accessors!.Get,
            "setter" => old!.Accessors!.Set, "accessor" => U, _ => old!.Value
        };
        var get = old?.Accessors?.Get;
        var set = old?.Accessors?.Set;
        FieldPlan? field = null;
        if (kind is "field" or "accessor" && !info.Fields.TryGetValue(site, out field))
            info.Fields[site] = field = new();
        var added = field?.After ?? (kind == "class" ? info.ClassInitializers :
            isStatic ? info.StaticInitializers : info.Initializers);
        var decorators = op.Parts.Select(p => Value(env, p.Value)).ToArray();
        for (int i = decorators.Length - 1; i >= 0; i--)
        {
            var ctx = Context(info, site, kind);
            bool open = true;
            Data(ctx, "addInitializer", Native("addInitializer", 1, (_, a) =>
            {
                if (!open) throw Fail("Decoration has finished");
                added.Add(DecoratorFunction(Arg(a)));
                return U;
            }), A.Ordinary);
            if (kind == "accessor")
            {
                var pair = Create();
                Data(pair, "get", get, A.Ordinary);
                Data(pair, "set", set, A.Ordinary);
                current = pair;
            }
            object? result;
            try { result = Call(decorators[i], U, current, ctx); }
            finally { open = false; }
            if (result == U) continue;
            if (kind == "accessor")
            {
                var replacement = Require(result);
                var read = Get(replacement, "get");
                if (read != U) get = DecoratorFunction(read);
                var write = Get(replacement, "set");
                if (write != U) set = DecoratorFunction(write);
                result = Get(replacement, "init");
                if (result == U) continue;
            }
            var fn = DecoratorFunction(result);
            if (field != null) field.Before.Insert(0, fn);
            else current = fn;
        }
        switch (kind)
        {
            case "class": info.Constructor = Require(current); break;
            case "field": break;
            case "accessor": Define(home, key, new(null, old!.Flags, new(get, set))); break;
            default:
                Method(home, key, Require(current), kind switch
                {
                    "getter" => FunctionKind.Getter, "setter" => FunctionKind.Setter, _ => FunctionKind.Method
                }, false);
                break;
        }
        if (lastDecorations.Contains(op))
        {
            if (info.Metadata != null && Get(Get(global, "Symbol"), "metadata") is Symbol symbol)
                Data(info.Constructor, symbol.Key, info.Metadata, A.Ordinary);
            if (!staticCode.ContainsKey(info.Code))
                StaticMembers(info, null, info.Constructor).Unwrap();
        }
        return info.Constructor;
    }

    private Obj DecoratorFunction(object? result) => Callable(result) ? Require(result) : throw Fail("Expected a function");

    private Obj Context(ClassValue info, MemberSite site, string kind)
    {
        var ctx = Create();
        var key = site.Key;
        Data(ctx, "kind", kind, A.Ordinary);
        Data(ctx, "name", KeyValue(key), A.Ordinary);
        if (info.Metadata == null && Get(Get(global, "Symbol"), "metadata") is Symbol symbol)
        {
            var parent = info.Code.Base == null ? null : Get(info.Original.Prototype, symbol.Key) as Obj;
            info.Metadata = store.Create(parent);
        }
        Data(ctx, "metadata", info.Metadata ?? U, A.Ordinary);
        if (kind == "class") return ctx;
        Data(ctx, "static", site.IsStatic, A.Ordinary);
        Data(ctx, "private", site.IsPrivate, A.Ordinary);
        var access = Create();
        Data(ctx, "access", access, A.Ordinary);
        Data(access, "has", Native("has", 1, (_, a) => site.IsPrivate
            ? info.Private.TryGetValue(Require(Arg(a)), out var hidden) && hidden.Own(key) != null
            : Has(Require(Arg(a)), key)), A.Ordinary);
        if (kind != "setter")
            Data(access, "get", Native("get", 1, (_, a) => site.IsPrivate
                ? Read(Private(info, Arg(a), key), key, Arg(a)) : Get(Arg(a), key)), A.Ordinary);
        if (kind is "setter" or "field" or "accessor")
            Data(access, "set", Native("set", 2, (_, a) =>
            {
                if (site.IsPrivate) SetPrivate(info, Arg(a), key, Arg(a, 1));
                else Put(Require(Arg(a)), key, Arg(a, 1));
                return U;
            }), A.Ordinary);
        return ctx;
    }
}
