namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private sealed class ClassValue(Class code, Frame env, Obj ctor, Obj proto, Obj methods)
    {
        internal Class Code => code;
        internal Frame Env => env;
        internal Obj Original = ctor;
        internal Obj Constructor = ctor;
        internal Obj Prototype => proto;
        internal Key? PropertyName;
        internal Dictionary<int, Key> Keys = [];
        internal ObjectTable<Obj> Private = new();
        internal Obj PrivateMethods = methods;
        internal HashSet<Key> StaticMethods = [];
        internal List<Obj> Initializers = [], StaticInitializers = [], ClassInitializers = [];
        internal Dictionary<MemberSite, FieldPlan> Fields = [];
        internal Obj? Metadata;
        internal Obj Home(MemberSite site) => site.IsPrivate
            ? site.IsStatic ? Private[Original] : PrivateMethods
            : site.IsStatic ? Original : Prototype;
    }

    private readonly record struct MemberSite(Key Key, bool IsStatic, bool IsPrivate);
    private sealed class FieldPlan
    {
        internal List<Obj> Before = [], After = [];
        internal ObjectTable<object?> Values = new();
    }

    // For new without a callee operand, OneOf.Method is the class identifier.
    private readonly Dictionary<string, Class> namedClasses = program.Modules.SelectMany(m => m.Classes)
        .ToDictionary(c => c.Name, StringComparer.Ordinal);
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Frame, Dictionary<Class, ClassValue>> classes = new();
    private readonly Dictionary<Class, Function> fieldCode = program.Functions
        .Where(f => f.Kind == FunctionKind.Fields).ToDictionary(f => f.Class!);
    private readonly Dictionary<Class, Function> staticCode = program.Functions
        .Where(f => f.Kind == FunctionKind.Static).ToDictionary(f => f.Class!);

    private ClassValue ClassOf(Frame env, Class c) => FindClass(env, c) ??
        throw Fail("Cannot access '" + c.Called + "' before initialization", "ReferenceError");

    // Private names are in scope even while the computed keys are evaluated.
    private ClassValue? FindClass(Frame env, Class c)
    {
        for (Frame? f = env; f != null; f = f.Parent)
            if (classes.TryGetValue(f, out var table) && table.TryGetValue(c, out var info)) return info;
        return classes.TryGetValue(modules[c.File], out var top) ? top.GetValueOrDefault(c) : null;
    }

    private Completion MakeClass(Frame env, Op op)
    {
        var c = op.Class!;
        Key? property = classNames.TryGetValue(c, out var operandKey) ? ToKey(Value(env, operandKey)) : (Key?)null;
        var parent = c.Base == null ? null : Value(env, c.Base);
        if (c.Base != null && parent != null && (parent is not Obj o || !constructors.ContainsKey(o)))
            throw Fail("Invalid base class");
        var ancestor = c.Base == null ? prototypes["Object"] : parent == null ? null : Get(parent, "prototype");
        if (ancestor is not (null or Obj)) throw Fail("Invalid prototype");
        var proto = store.Create((Obj?)ancestor);
        var ctor = c.Functions.FirstOrDefault(f => f.Kind == FunctionKind.Constructor);
        var called = property is { } keyName ? FunctionName(keyName, FunctionKind.Function) : c.Called;
        var fun = Native(called, ctor?.Length ?? 0, (_, _) => throw Fail("Class constructor requires new"));
        if (!c.Source.IsEmpty) sources[fun] = c.Source;
        Data(fun, "prototype", proto, A.None);
        Data(proto, "constructor", fun);
        if (parent is Obj baseClass) fun.SetPrototype(baseClass);
        var scope = env.Block();
        var info = classes.GetOrCreateValue(env)[c] = classes.GetOrCreateValue(scope)[c] = new(c, scope, fun, proto, store.Create());
        info.PropertyName = property;
        info.Private[fun] = store.Create();
        int i = 0;
        foreach (var operand in op.Operands.Skip(c.Base == null ? 0 : 1))
            info.Keys[++i] = ToKey(Value(env, operand));
        // Methods and accessors are made in the order they are written.
        for (int at = 0; at <= c.Functions.Count; at++)
        {
            foreach (var field in c.Fields.Where(field => field.IsAccessor && field.After == at))
            {
                var codeByClass = field.IsStatic ? staticCode : fieldCode;
                if (!codeByClass.TryGetValue(c, out var initializer) || !initializer.Body.Exists(op =>
                    op.Detail == "behind" && (field.Key == null ? op.Name == field.Name :
                        op.Kind == OpKind.WriteAt && op.Operands[1] == field.Key))) continue;
                var name = field.Key == null ? Member(field.Name) : ToKey(Value(scope, field.Key));
                AutoAccessor(info, new(name, field.IsStatic, field.Key == null && field.Name.StartsWith('#')));
            }
            if (at == c.Functions.Count) break;
            var f = c.Functions[at];
            if (f.Kind is not (FunctionKind.Method or FunctionKind.Getter or FunctionKind.Setter)) continue;
            var key = f.Key == null ? Member(f.Member!) : ToKey(Value(scope, f.Key));
            var home = f.IsStatic ? fun : proto;
            var fn = Closure(scope, f, home, FunctionName(key, f.Kind));
            var site = new MemberSite(key, f.IsStatic, f.Key == null && f.Member!.StartsWith('#'));
            Method(info.Home(site), key, fn, f.Kind, false);
            if (site.IsStatic && site.IsPrivate) info.StaticMethods.Add(key);
        }
        constructors[fun] = (target, args) =>
        {
            object? self = Early;
            if (c.Base == null || ctor == null)
            {
                var instance = c.Base == null
                    ? Normal(store.Create(ConstructorPrototype(target, "Object")))
                    : Build(fun.Prototype, args, target);
                if (instance.Abrupt) return instance;
                self = Require(instance.Value);
                var initialized = Initialize(info, (Obj)self);
                if (initialized.Abrupt) return initialized;
            }
            return ctor == null ? Normal(self) : Invoke(scope, ctor, fun, self, args, target, proto).GetAwaiter().GetResult();
        };
        if (op.Target is Target.One code)
        {
            var result = Execute(new(code.Function, scope) { This = fun, Home = fun }).GetAwaiter().GetResult();
            if (result.Abrupt) return result;
        }
        return Normal(fun);
    }

    private Completion Initialize(ClassValue info, Obj self)
    {
        // A base constructor may return the same object more than once.
        if (!info.Private.TryGetValue(self, out var hidden)) info.Private[self] = hidden = store.Create();
        foreach (var key in info.PrivateMethods.OwnKeys())
        {
            if (hidden.Own(key) != null) throw Fail("Duplicate private member");
            Define(hidden, key, info.PrivateMethods.Own(key)!);
        }
        foreach (var fn in info.Initializers)
        {
            var result = Apply(fn, self, []);
            if (result.Abrupt) return result;
        }
        if (!info.Code.CallsFields && fieldCode.TryGetValue(info.Code, out var fields))
            return Execute(new(fields, info.Env) { This = self, Home = info.Prototype }).GetAwaiter().GetResult();
        return Normal(U);
    }

    private Completion Super(Frame env, object?[] args)
    {
        var owner = env;
        while (owner.Code.Kind == FunctionKind.Arrow || owner.Evaluated) owner = owner.Parent!;
        var info = ClassOf(owner, owner.Code.Class!);
        var result = Build(info.Original.Prototype, args, Require(env.Target));
        if (result.Abrupt) return result;
        if (env.This != Early) return Failure(Fail("Super constructor already called", "ReferenceError"));
        env.This = result.Value;
        var initialized = Initialize(info, Require(result.Value));
        return initialized.Abrupt ? initialized : result;
    }

    private Completion StaticMembers(ClassValue info, Function? code, Obj self)
    {
        foreach (var fn in info.StaticInitializers)
        {
            var result = Apply(fn, self, []);
            if (result.Abrupt) return result;
        }
        if (code != null)
        {
            var result = Execute(new(code, info.Env) { This = self, Home = self }).GetAwaiter().GetResult();
            if (result.Abrupt) return result;
        }
        foreach (var fn in info.ClassInitializers)
        {
            var result = Apply(fn, self, []);
            if (result.Abrupt) return result;
        }
        return Normal(self);
    }

    private void AutoAccessor(ClassValue info, MemberSite site)
    {
        var field = info.Fields[site] = new();
        var name = FunctionName(site.Key, FunctionKind.Method);
        Obj Checked(object? self) => self is Obj obj && field.Values.ContainsKey(obj)
            ? obj : throw Fail("Invalid accessor receiver");
        var get = Native("get " + name, 0, (self, _) => field.Values[Checked(self)]);
        var set = Native("set " + name, 1, (self, args) =>
        {
            field.Values[Checked(self)] = Arg(args);
            return U;
        });
        Define(info.Home(site), site.Key, new(null, A.Accessor | A.Configurable, new(get, set)));
    }

    private Obj Private(ClassValue info, object? receiver, Key key)
    {
        if (info.Private.TryGetValue(Require(receiver), out var hidden) && hidden.Own(key) != null) return hidden;
        throw Fail("Invalid private member receiver");
    }

    private object? ReadMember(Frame env, Op op, object? self, string name)
    {
        var key = Member(name);
        if (op.Detail == "super") return Read(Require(env.Home?.Prototype), key, self);
        if (op.Class is { } c)
        {
            var info = FindClass(env, c) ?? throw Fail("Invalid private member receiver");
            var hidden = Private(info, self, key);
            if (hidden.Own(key)!.Accessors is { Get: null }) throw Fail("Missing private getter");
            return Read(hidden, key, self);
        }
        return Get(self, key);
    }

    private void SetPrivate(ClassValue info, object? self, Key key, object? data)
    {
        var hidden = Private(info, self, key);
        if (!hidden.Own(key)!.IsAccessor && (self == info.Original ? info.StaticMethods.Contains(key) : info.PrivateMethods.Own(key) != null))
            throw Fail("Invalid private write");
        if (!Set(hidden, key, data, hidden.Own(key)!.IsAccessor ? self : hidden)) throw Fail("Invalid private write");
    }

    private void WriteMember(Frame env, Op op, object? receiver, Key key, object? data, Obj? superBase)
    {
        FieldPlan? plan = null;
        if (env.Code.Kind is FunctionKind.Fields or FunctionKind.Static &&
            op.Operands[0] is Operand.Named { Variable.Kind: VariableKind.This })
        {
            var info = ClassOf(env, env.Code.Class!);
            var site = new MemberSite(key, env.Code.IsStatic, op.Class != null);
            if (info.Fields.TryGetValue(site, out var field) && op.Detail is "define" or "behind" or "first")
            {
                plan = field;
                foreach (var fn in plan.Before) data = Call(fn, receiver, data);
            }
        }
        if (op.Detail == "behind")
        {
            if (plan == null) throw new Stop("Missing accessor field");
            plan.Values[Require(receiver)] = data;
        }
        else if (op.Class is { } c)
        {
            var info = FindClass(env, c) ?? throw Fail("Invalid private member receiver");
            if (op.Detail == "define")
            {
                var obj = Require(receiver);
                if (deferred.ContainsKey(obj)) throw Fail("Cannot install a private field on a deferred namespace");
                if (!info.Private.TryGetValue(obj, out var hidden)) info.Private[obj] = hidden = store.Create();
                if (hidden.Own(key) != null) throw Fail("Duplicate private member");
                Data(hidden, key, data, A.Writable);
            }
            else SetPrivate(info, receiver, key, data);
        }
        else if (op.Detail == "define") Data(Require(receiver), key, data, A.Ordinary);
        else if (!Set(op.Detail == "super" ? Require(superBase) : Box(receiver), key, data, receiver) && env.Code.IsStrict)
            throw Fail("Cannot write " + StrKey(key));
        if (plan != null) foreach (var fn in plan.After) Call(fn, receiver);
    }
}
