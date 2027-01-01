namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private sealed class Cell(object? value)
    {
        internal object? Value = value;
    }
    private sealed class Frame(Function code, Frame? parent)
    {
        internal Function Code => code;
        internal Frame? Parent => parent;
        internal Dictionary<Variable, Cell> Cells = [];
        internal Dictionary<Function, Obj> Functions = [];
        internal Dictionary<int, object?> Temps = [];
        internal Cell Receiver = new(U);
        internal Cell? Statement;
        internal Dictionary<string, Cell>? Added;
        internal Dictionary<Operand, string>? Deletable;
        internal Frame? VariableScope;
        internal bool Evaluated, TakingParameters;
        internal Dictionary<Function, Action<object?>>? Publish;
        internal Variable? CatchParameter;
        internal object? This { get => Receiver.Value; set => Receiver.Value = value; }
        internal Lazy<Obj>? Arguments;
        internal object? Target = U, Caught = U;
        internal Generator? Generator;
        internal Obj? Home, With;
        internal Stack<Resource>? Resources;
        internal Frame Block() => new(code, this)
        {
            Deletable = Deletable, Publish = Publish, Statement = Statement, VariableScope = VariableScope, Evaluated = Evaluated,
            Temps = Temps, Generator = Generator, Receiver = Receiver, Arguments = Arguments, Target = Target, Home = Home, Caught = Caught, Resources = Resources
        };
    }
    private Dictionary<string, Frame> modules => realm.Modules;
    private delegate object? Body(object? self, object?[] args);
    private readonly ObjectTable<Body> calls = new();
    private readonly ObjectTable<Func<Obj, object?[], Completion>> constructors = new();
    private readonly ObjectTable<string> functionNames = new();
    private readonly ObjectTable<bool> argumentObjects = new();
    private readonly PropertySlots<Cell> mapped = new();

    private static object? Arg(object?[] args, int i = 0) => i < args.Length ? args[i] : U;
    private static Frame? Find(Frame? env, Function code)
    {
        for (; env != null; env = env.Parent)
            if (env.Code == code) return env;
        return null;
    }

    private Cell Binding(Frame env, Variable variable)
    {
        for (Frame? f = env; f != null; f = f.Parent)
            if (f.Cells.TryGetValue(variable, out var cell)) return cell;
        var owner = Find(env, variable.Owner) ?? modules[variable.Owner.File];
        while (owner.Parent?.Code == owner.Code) owner = owner.Parent;
        if (owner.Cells.TryGetValue(variable, out var existing)) return existing;
        // A var declaration shares the arguments binding created on entry.
        if (variable.Kind == VariableKind.Var && variable.Written == "arguments" &&
            owner.Code.Kind != FunctionKind.Arrow && owner.Arguments != null)
            return owner.Cells[variable] = new(owner.Arguments.Value);
        return owner.Cells[variable] = new(variable.Kind == VariableKind.Var ? U : Early);
    }

    private object? Load(Frame env, Variable variable, bool resolved = false)
    {
        if (variable.Kind == VariableKind.Var && Find(env, variable.Owner)?.Deletable?.TryGetValue(new Operand.Named(variable), out var name) == true)
            return Global(env, name);
        if (!resolved && Shadow(env, variable) is { } hidden) return hidden.Value;
        if (!resolved && With(env, variable.Written, variable) is { } obj) return ReadBinding(env, obj, variable.Written);
        if (variable.Kind == VariableKind.Var && scriptMembers.TryGetValue(new Operand.Named(variable), out var member))
            return Get(global, member);
        var value = variable.Kind == VariableKind.This
            ? (Find(env, variable.Owner) ?? env).This : Binding(env, variable).Value;
        return value == Early ? throw Fail("Cannot access '" + variable.Name + "' before initialization", "ReferenceError") : value;
    }

    private bool Callable(object? value) => value is Obj o && calls.ContainsKey(o);
    private object? Call(object? value, object? receiver, params object?[] args) =>
        Apply(value, receiver, args).Unwrap();

    private Completion Apply(object? value, object? receiver, object?[] args)
    {
        Enter();
        var caller = realm;
        try
        {
            while (true)
            {
                if (value is not Obj o || !calls.TryGetValue(o, out var body)) return Failure(Fail("Value is not callable"));
                if (origins.TryGetValue(o, out var origin)) realm = origin;
                var result = body(receiver, args);
                if (result is not Completion completion) return Normal(result);
                if (completion.Abrupt || completion.Value is not TailCall tail) return completion;
                Tick();
                (value, receiver, args) = tail;
            }
        }
        catch (Thrown e) { return Failure(e); }
        finally { realm = caller; depth--; }
    }
    private void Enter()
    {
        Tick();
        if (depth >= limits.Depth || !System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw Fail("Maximum call stack size exceeded", "RangeError");
        depth++;
    }

    private Obj Construct(object? value, object?[] args, Obj? target = null) =>
        Require(Build(value, args, target).Unwrap());

    // A derived constructor's final return check runs after its execution context is popped.
    private Realm? constructing;

    private Completion Build(object? value, object?[] args, Obj? target = null)
    {
        if (value is not Obj o || !constructors.TryGetValue(o, out var build) ||
            target != null && !constructors.ContainsKey(target)) return Failure(Fail("Value is not a constructor"));
        Enter();
        var caller = realm;
        var outer = constructing;
        constructing = caller;
        try
        {
            if (origins.TryGetValue(o, out var origin)) realm = origin;
            return build(target ?? o, args);
        }
        catch (Thrown e) { return Failure(e); }
        finally { constructing = outer; realm = caller; depth--; }
    }

    private Obj Native(string name, int length, Body body)
    {
        var o = Create("Function");
        Data(o, "length", (double)length, A.Configurable);
        Data(o, "name", name, A.Configurable);
        origins[o] = realm;
        functionNames[o] = name;
        calls[o] = body;
        return o;
    }
    private void Fn(Obj o, string name, int length, Body body) => Data(o, name, Native(name, length, body));

    private static bool OwnName(Frame env, string name)
    {
        for (Frame? f = env; f != null; f = f.Parent)
            if (f.Code.HasOwnName && f.Code.Called == name) return true;
        return false;
    }

    private string FunctionName(Key key, FunctionKind kind)
    {
        string name = KeyValue(key) is Symbol s ? s.Description == null ? "" : "[" + s.Description + "]" : key.Name;
        return kind switch { FunctionKind.Getter => "get " + name, FunctionKind.Setter => "set " + name, _ => name };
    }

    private object? NamedValue(Frame env, Operand operand, Key key, bool computed)
    {
        var value = Value(env, operand);
        // A computed key can differ from the literal name a type suggested.
        if (operand is Operand.Code { Function: { HasOwnName: false, IsDeclared: false } code }
            && (code.Called == null || computed && code.Called.Length != 0) && value is Obj fn)
        {
            var name = FunctionName(key, FunctionKind.Function);
            Data(fn, "name", name, A.Configurable);
            functionNames[fn] = name;
        }
        return value;
    }

    private object? Code(Frame env, Function f)
    {
        if (f.IsDeclared && f.Within != null && Find(env, f.Within)?.Deletable?.TryGetValue(new Operand.Code(f), out var name) == true)
            return Global(env, name);
        if (f.IsDeclared && scriptMembers.TryGetValue(new Operand.Code(f), out var member))
            return Get(global, member);
        for (Frame? frame = env; frame != null; frame = frame.Parent)
            if (frame.Functions.TryGetValue(f, out var fun)) return fun;
        // One that a block declares is made where the block starts. This one is the whole function's, wherever it is first read.
        var scope = f.Within == null ? modules[f.File] : Find(env, f.Within) ?? modules[f.File];
        while (scope.Parent?.Code == scope.Code) scope = scope.Parent;
        if (scope.Functions.TryGetValue(f, out var existing)) return existing;
        if (!f.IsDeclared)
            throw Fail("Cannot access '" + f.Called + "' before initialization", "ReferenceError");
        return scope.Functions[f] = Closure(scope, f);
    }

    private Obj Closure(Frame env, Function f, Obj? home = null, string? called = null)
    {
        Obj fun = null!;
        fun = Native(called ?? f.Called ?? "", f.Length, (self, args) =>
            f.IsGenerator ? Generate(Enter(env, f, fun, self, args, U, home), fun) :
            f.IsAsync ? Async(Invoke(env, f, fun, self, args, U, home)) :
            Invoke(env, f, fun, self, args, U, home).GetAwaiter().GetResult());
        if (!f.Source.IsEmpty) sources[fun] = f.Source;
        if (f.IsAsync || f.IsGenerator)
            fun.SetPrototype(prototypes[f.IsGenerator ? f.IsAsync ? "AsyncGeneratorFunction" : "GeneratorFunction" : "AsyncFunction"]);
        if (f.IsGenerator) Data(fun, "prototype", Create(f.IsAsync ? "AsyncGenerator" : "Generator"), A.Writable);
        if (f.Kind == FunctionKind.Function && !f.IsGenerator && !f.IsAsync)
        {
            // The legacy extension is confined to sloppy ordinary functions.
            // Never disclose the caller or another frame's arguments.
            if (!f.IsStrict)
            {
                Data(fun, "caller", null, A.None);
                Data(fun, "arguments", null, A.None);
            }
            var proto = Create();
            Data(fun, "prototype", proto, A.Writable);
            Data(proto, "constructor", fun);
            constructors[fun] = (target, args) =>
            {
                var self = store.Create(ConstructorPrototype(target, "Object"));
                var result = Invoke(env, f, fun, self, args, target, null).GetAwaiter().GetResult();
                return result.Abrupt || result.Value is Obj ? result : Normal(self);
            };
        }
        return fun;
    }

    // A call takes the parameters at once. The body of a generator waits for the first `next`.
    private Obj Generate(Frame frame, Obj fun)
    {
        frame.TakingParameters = true;
        var taking = frame.Code.ParameterSteps == 0 ? Normal(U) : Block(frame, frame.Code.Body.GetRange(0, frame.Code.ParameterSteps)).AsTask().GetAwaiter().GetResult();
        frame.TakingParameters = false;
        taking.Unwrap();
        Task<Completion> Body(Generator generator)
        {
            frame.Generator = generator;
            return Execute(frame, frame.Code.ParameterSteps);
        }
        return frame.Code.IsAsync ? AsyncGenerator(fun, Body) : GeneratorObject(fun, Body);
    }

    private Frame Enter(Frame env, Function f, Obj fun, object? self, object?[] args, object? target, Obj? home)
    {
        var frame = new Frame(f, env) { This = self, Target = target, Home = home };
        if (f.HasOwnName) frame.Functions[f] = fun;
        for (int i = 0; i < f.Parameters.Count; i++)
        {
            var p = f.Parameters[i];
            frame.Cells[p] = new(p.IsRest ? ArrayOf(args.Skip(i)) : Arg(args, i));
        }
        if (f.Kind == FunctionKind.Arrow)
        {
            frame.Receiver = env.Receiver;
            frame.Target = env.Target;
            frame.Arguments = env.Arguments;
            frame.Home = env.Home;
        }
        else
        {
            if (!f.IsStrict) frame.This = Absent(self) ? global : Box(self);
            // Keep the original arguments for arrows and blocks. Most calls never read them.
            if (!closedScopes.Contains(f)) frame.Arguments = new(() => MakeArguments(frame, fun, args));
        }
        return frame;
    }

    private Obj MakeArguments(Frame frame, Obj fun, object?[] args)
    {
        var f = frame.Code;
        var arguments = Create();
        argumentObjects[arguments] = true;
        Data(arguments, Sym("iterator"), arrayValues);
        Data(arguments, "length", (double)args.Length);
        bool simple = f.SharesArguments || !f.IsStrict && f.Parameters.Count == 0;
        for (int i = 0; i < args.Length; i++) Data(arguments, Index(i), args[i], A.Ordinary);
        // Only the last parameter of a given name shares a binding with an argument.
        if (f.SharesArguments)
        {
            HashSet<string> seen = new(StringComparer.Ordinal);
            for (int i = f.Parameters.Count - 1; i >= 0; i--)
            {
                var p = f.Parameters[i];
                if (seen.Add(p.Written) && i < args.Length) mapped[(arguments, Index(i))] = frame.Cells[p];
            }
        }
        if (simple) Data(arguments, "callee", fun);
        else Define(arguments, "callee", new(null, A.Accessor, new(deny, deny)));
        return arguments;
    }

    private async Task<Completion> Invoke(Frame env, Function f, Obj fun, object? self, object?[] args, object? target, Obj? home)
    {
        var frame = Enter(env, f, fun, self, args, target, home);
        var result = await Execute(frame);
        if (result.Abrupt || f.Kind != FunctionKind.Constructor || result.Value is Obj) return result;
        if (result.Value != U && f.Class?.Base != null)
            return InRealm(constructing!, () => Failure(Fail("Derived constructor returned a primitive")));
        return frame.This == Early ? InRealm(constructing!, () => Failure(Fail("Must call super constructor", "ReferenceError"))) : Normal(frame.This);
    }

    private async Task<Completion> Execute(Frame frame, int after = 0)
    {
        if (after == 0 && frame.Code.HasDirectEval && frame.Code.ParameterSteps > 0)
        {
            frame.TakingParameters = true;
            after = frame.Code.ParameterSteps;
            var taking = await Block(frame, frame.Code.Body.GetRange(0, after));
            frame.TakingParameters = false;
            if (taking.Abrupt) return taking;
        }
        var result = await Block(frame, after == 0 ? frame.Code.Body : frame.Code.Body.GetRange(after, frame.Code.Body.Count - after));
        LeaveFrame(frame);
        return result.Kind == OpKind.Return ? Normal(result.Value) : result;
    }

    private bool InstanceOf(object? value, object? constructor)
    {
        var f = Require(constructor);
        var custom = Get(f, Sym("hasInstance"));
        if (!Absent(custom)) return Truth(Call(custom, f, value));
        if (!Callable(f)) throw Fail("Expected a callable");
        return OrdinaryInstance(f, value);
    }

    private bool OrdinaryInstance(Obj f, object? value)
    {
        if (bound.TryGetValue(f, out var inner)) return InstanceOf(value, inner);
        if (value is not Obj o) return false;
        var prototype = Require(Get(f, "prototype"));
        for (var p = Parent(o); p != null; p = Parent(p)) if (p == prototype) return true;
        return false;
    }
}
