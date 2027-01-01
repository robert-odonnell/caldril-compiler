using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.Backend.Emission;

// Async lowering (engineering/typescript-evolution/phase-3/08-async.html), run
// on the program before it is emitted. It produces ordinary IR only.
//
// A parked fiber keeps its frames (VM-FIBER-001, VM-FIBER-005), so an async
// body needs no state machine: it runs as written, on a fiber of its own.
// Each async function f with result type T becomes:
//
// - f itself, now the wrapper: it allocates the task, spawns a fiber running
//   the worker (TASK_START, VM-FIBER-006), hands its turn to that fiber
//   and returns the task. The body has then
//   run to its first stop (VM-FIBER-006(6)). A reaction and
//   a queued function only register or queue the fiber.
// - the start environment `<>async{n}`: a closure environment holding the
//   task and f's arguments (receiver or environment first). A fiber's entry
//   takes exactly one argument, its closure's environment (VM-FIBER-006(1)),
//   so the arguments travel in it.
// - the worker `f<>worker{n}`, that environment's closure body: it calls the
//   body with the arguments and stores what it returns into the task.
// - the body `f<>body{n}`: f's statements, locals and kind unchanged, but
//   returning T instead of the task, called directly.
//
// A linked program owns its task classes and creates them only if it uses tasks.
// A task of T is an instance of its generic task class, `<>Promise<T>` at T.
// Its closed base `<>Task` has the
// two fields of views (Ir/Async.cs): the next object of the same task, and the closure that
// makes a view's result. Then comes the result, a whole cell over two slots as
// every field typed by a class's type parameter is. The closed class
// `<>Promise<Void>` has no result. One class for every result keeps a task's type the same
// whoever names it: a template that returns `Promise<T>` and its caller at
// T = number name the same instantiation (phase-3/30, section 7). An await
// (FunctionEmitter.Async.cs) awaits the task (AWAIT, VM-FIBER-005)
// and then reads the result.
//
// An async template (a generic function, a method of a generic class, a
// method with type parameters of its own, or a closure made in generic code)
// is lowered the same way, as templates: its body is a template over its type parameters, its start
// environment a generic class over them, and its worker that class's
// closure body, as a closure made in generic code is (09-generics.md,
// section 5, step 7).
internal static class AsyncLowering
{
    public const int ResultField = 2;
    public const ushort NextSlot = 0;
    public const ushort CompletionSlot = 1;
    public const ushort ResultSlot = 2;

    // `<>Task`'s virtual methods. `outcome` gives the result of a finished task as an Object, whatever its type. `see` makes
    // the task a view of another one, whose result is tested as this one's type when it is first awaited, by `accept`.
    public const int OutcomeSlot = 0;
    public const int SeeSlot = 1;
    public const int AcceptSlot = 2;

    public const string GenericTaskName = "<>Promise";
    public const string VoidTaskName = "<>Promise<Void>";
    public const string TaskBaseName = "<>Task";
    private const string StartPrefix = "<>async";

    private static bool HasAsyncCode(ExecutableProgram program) =>
        program.Functions.Any(static function => function.IsAsync || function.Locals.Any(local => local.Type == IrType.Settlement)) ||
        program.Templates.Any(static template => template.IsAsync || template.Locals.Any(local => local.Type == IrType.Settlement));

    public static bool UsesTasks(ExecutableProgram program) =>
        program.UsesTypeScriptTaskRuntime || HasAsyncCode(program) || TaskResults(program).Count != 0;

    public static ExecutableProgram Lower(ExecutableProgram program)
    {
        var results = TaskResults(program);
        if (!program.UsesTypeScriptTaskRuntime && results.Count == 0 && !HasAsyncCode(program))
            return program;
        foreach (var @class in program.Classes)
        {
            if (@class.Name is GenericTaskName or TaskBaseName || @class.Name.StartsWith(GenericTaskName + "<", StringComparison.Ordinal) ||
                @class.Name.StartsWith(StartPrefix, StringComparison.Ordinal))
                throw new NotSupportedException($"The class name '{@class.Name}' is reserved for async lowering.");
        }

        var classes = program.Classes.ToBuilder();
        var functions = program.Functions.ToBuilder();
        var templates = program.Templates.ToBuilder();
        var functionTypes = program.FunctionTypes.ToBuilder();
        var constructedTypes = program.ConstructedTypes.ToBuilder();

        var exports = program.Exports ?? new IrExports([], [], []);
        int TaskClass(IrClass layout)
        {
            var index = classes.Count;
            exports = exports with { Classes = exports.Classes.Add(new IrExportedClass(index, [])
                { Role = layout.Name == TaskBaseName ? ExportedIntrinsicTypeRole.Task : ExportedIntrinsicTypeRole.Ordinary }) };
            classes.Add(layout);
            return index;
        }

        // `() => void`: the type of a worker, and of a view's completion.
        var start = 0;
        while (start < functionTypes.Count && !(functionTypes[start].Parameters.IsEmpty && functionTypes[start].Result == IrType.Void))
            start++;
        if (start == functionTypes.Count)
            functionTypes.Add(new IrFunctionType([], IrType.Void));

        IrField[] shared = [new("next", IrType.Of(classes.Count).OrNull()), new("completion", IrType.FunctionOf(start).OrNull())];
        ImmutableArray<int> slots = [functions.Count, functions.Count + 1, functions.Count + 2];
        var taskBase = TaskClass(new IrClass(TaskBaseName, null, [.. shared], slots));
        var genericTask = TaskClass(new IrClass(GenericTaskName, taskBase, [.. shared, new IrField("result", IrType.ClassParameter(0))],
            [templates.Count, IrClass.InheritedSlot, templates.Count + 1]) { TypeParameterCount = 1 });
        var voidTask = TaskClass(new IrClass(VoidTaskName, taskBase, [.. shared], slots));

        int Construct(int @class, ImmutableArray<IrType> arguments)
        {
            for (var index = 0; index < constructedTypes.Count; index++)
            {
                if (constructedTypes[index].Class == @class && constructedTypes[index].Arguments.SequenceEqual(arguments))
                    return index;
            }
            constructedTypes.Add(new IrConstructedType(@class, arguments));
            return constructedTypes.Count - 1;
        }

        // Methods shared by all task results and the generic view's result conversion.
        {
            var outcome = IrType.Object.OrNull();
            IrFunction Outcome(int owner, IrType self, Func<IrExpression, IrExpression> read) =>
                new("outcome", IrFunctionKind.Method, owner, 0, [new IrLocal(0, "this", self)], outcome, [new IrStatement.Return(read(new IrExpression.Local(new IrLocal(0, "this", self))))]);
            IrFunction Method(string name, int owner, IrType self, IrLocal parameter, params ImmutableArray<IrStatement> body) =>
                new(name, IrFunctionKind.Method, owner, 1, [new IrLocal(0, "this", self), parameter], IrType.Void, body);
            var task = IrType.Of(taskBase);
            var seen = classes.Count;
            var (given, value) = (new IrLocal(1, "source", task), new IrLocal(1, "value", outcome));
            var accept = functions.Count + AcceptSlot;
            functions.Add(Outcome(taskBase, task, _ => new IrExpression.Null(outcome)));
            functions.Add(Method("see", taskBase, task, given, new IrStatement.SetField(new IrExpression.Local(new IrLocal(0, "this", task)), CompletionSlot,
                new IrExpression.Inject(new IrExpression.Closure(seen, [new IrExpression.Local(new IrLocal(0, "this", task)), new IrExpression.Local(given)], start), IrType.FunctionOf(start).OrNull())),
                new IrStatement.Return(null)));
            functions.Add(Method("accept", taskBase, task, value, new IrStatement.Return(null)));   // a task of Void has no result
            var instance = IrType.ConstructedOf(Construct(genericTask, [IrType.ClassParameter(0)]));
            templates.Add(Outcome(genericTask, instance,
                self => new IrExpression.Inject(new IrExpression.GetField(self, ResultField, IrType.ClassParameter(0)), outcome)));
            templates.Add(Method("accept", genericTask, instance, value, new IrStatement.SetField(new IrExpression.Local(new IrLocal(0, "this", instance)), ResultField,
                new IrExpression.Narrow(new IrExpression.Local(value), IrType.ClassParameter(0))), new IrStatement.Return(null)));
            var view = new IrLocal(0, "<>environment", IrType.Of(seen));
            classes.Add(new IrClass("<>seen", null, [new IrField("view", task), new IrField("source", task)], [], ClosureBody: functions.Count));
            functions.Add(new IrFunction("<>seen", IrFunctionKind.Closure, seen, 0, [view], IrType.Void,
            [
                new IrStatement.Evaluate(new IrExpression.Call(new IrCallee.Virtual(taskBase, AcceptSlot, accept),
                    [new IrExpression.GetField(new IrExpression.Local(view), 0, task),
                        new IrExpression.AwaitAny(new IrExpression.Inject(new IrExpression.GetField(new IrExpression.Local(view), 1, task), IrType.Object))], IrType.Void)),
                new IrStatement.Return(null),
            ]));
        }

        // The carrier of a task of `result` in the lowered IR, as the code
        // naming it names `result`: the void task class, or the generic task
        // class at the result.
        IrType TaskCarrier(IrType result) =>
            result == IrType.Void ? IrType.Of(voidTask) : IrType.ConstructedOf(Construct(genericTask, [result]));

        IrExpression NewTask(IrType result) =>
            result == IrType.Void ? new IrExpression.New(voidTask, null, []) : new IrExpression.NewGeneric(TaskCarrier(result), null, []);

        // Every task type's instantiation, so that the emitter finds each.
        foreach (var result in results)
        {
            if (result != IrType.Void)
                Construct(genericTask, [result]);
        }

        // The type with each type parameter replaced as `parameter` says; its
        // constructed and function types interned anew.
        IrType Substitute(IrType type, Func<IrType, IrType> parameter)
        {
            switch (type.Kind)
            {
                case IrTypeKind.ClassTypeParameter or IrTypeKind.FunctionTypeParameter:
                    return parameter(type) with { IsNullable = type.IsNullable || parameter(type).IsNullable };
                case IrTypeKind.Constructed:
                {
                    var constructed = constructedTypes[type.Index];
                    return IrType.ConstructedOf(Construct(constructed.Class, [.. constructed.Arguments.Select(argument => Substitute(argument, parameter))]))
                        with { IsNullable = type.IsNullable };
                }
                case IrTypeKind.Function:
                {
                    var function = functionTypes[type.Index];
                    var substituted = new IrFunctionType([.. function.Parameters.Select(each => Substitute(each, parameter))], Substitute(function.Result, parameter));
                    var index = 0;
                    while (index < functionTypes.Count && !(functionTypes[index].Result == substituted.Result && functionTypes[index].Parameters.SequenceEqual(substituted.Parameters)))
                        index++;
                    if (index == functionTypes.Count)
                        functionTypes.Add(substituted);
                    return IrType.FunctionOf(index) with { IsNullable = type.IsNullable };
                }
                case IrTypeKind.Array when !type.IsByteArray:
                    return IrType.ArrayOf(Substitute(type.ElementType(), parameter)) with { IsNullable = type.IsNullable };
                case IrTypeKind.Task:
                    return IrType.TaskOf(Substitute(type.TaskResult(), parameter)) with { IsNullable = type.IsNullable };
                default:
                    return type;
            }
        }

        // Only success writes a result. An escaping exception faults the worker's fiber.
        static ImmutableArray<IrStatement> Worker(IrLocal self, IrType result, IrType taskType, IrExpression run) =>
            result == IrType.Void
                ? [new IrStatement.Evaluate(run)]
                : [new IrStatement.SetField(new IrExpression.GetField(new IrExpression.Local(self), 0, taskType), ResultField, run)];

        // The wrapper's body: the task, the fiber that runs the worker, the task returned.
        // spec: VM-FIBER-006(7). Bind the task before its worker starts.
        ImmutableArray<IrStatement> Wrapper(IrLocal task, IrType result, IrExpression startClosure, IrLocal? source = null) =>
        [
            new IrStatement.Assign(task, NewTask(result)),
            new IrStatement.Evaluate(new IrExpression.StartTask(new IrExpression.Local(task), startClosure,
                source is null ? null : new IrExpression.Local(source))),
            new IrStatement.Return(new IrExpression.Local(task)),
        ];

        ImmutableArray<IrLocal> Arguments(IrFunction function)
        {
            var arguments = function.Locals.Take(function.ArgumentCount).ToImmutableArray();
            for (var position = 0; position < arguments.Length; position++)
            {
                if (arguments[position].Index != position)
                    throw new NotSupportedException($"The async function '{function.Name}' has its arguments out of order.");
            }
            return arguments;
        }

        void Check(IrFunction function)
        {
            if (function.Kind == IrFunctionKind.Constructor)
                throw new NotSupportedException($"The constructor of class {function.Owner} cannot be async.");
            if (function.ReturnType.Kind != IrTypeKind.Task)
                throw new NotSupportedException($"The async function '{function.Name}' must return a task, not {function.ReturnType}.");
        }

        for (var index = 0; index < program.Functions.Length; index++)
        {
            var function = program.Functions[index];
            if (!function.IsAsync)
                continue;
            Check(function);
            var result = function.ReturnType.TaskResult();
            var taskType = TaskCarrier(result);
            var arguments = Arguments(function);

            var suffix = index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var body = functions.Count;
            functions.Add(function with { Name = $"{function.Name}<>body{suffix}", ReturnType = result, IsAsync = false, IsReaction = false });

            var environment = classes.Count;
            var worker = functions.Count;
            classes.Add(new IrClass($"{StartPrefix}{suffix}", null,
                [new IrField("<>task", taskType), .. arguments.Select(static argument => new IrField(argument.Name, argument.Type))],
                [], ClosureBody: worker));

            var self = new IrLocal(0, "<>environment", IrType.Of(environment));
            var run = new IrExpression.Call(new IrCallee.Function(body),
                [.. arguments.Select((argument, position) =>
                    (IrExpression)new IrExpression.GetField(new IrExpression.Local(self), position + 1, argument.Type))],
                result);
            var workerBody = Worker(self, result, taskType, run);
            functions.Add(new IrFunction($"{function.Name}<>worker{suffix}", IrFunctionKind.Closure, environment, 0, [self], IrType.Void, workerBody)
                { Span = function.Span, IsAdapter = true });

            var task = new IrLocal(arguments.Length, "<>task", taskType);
            var closure = new IrExpression.Closure(environment,
                [new IrExpression.Local(task), .. arguments.Select(static argument => (IrExpression)new IrExpression.Local(argument))], start);
            functions[index] = function with { Variables = OfArguments(function, arguments), Locals = [.. arguments, task], Body = Wrapper(task, result, closure, function.IsReaction ? arguments[0] : null), IsAsync = false, IsReaction = false, IsAdapter = true };
        }

        for (var index = 0; index < program.Templates.Length; index++)
        {
            var template = program.Templates[index];
            if (!template.IsAsync)
                continue;
            Check(template);
            // The template's whole vector, as its code names it: its class's
            // parameters (for a method of a generic class), then its own.
            var classArity = template.Kind is IrFunctionKind.Method && template.Owner is { } owner ? program.Classes[owner].TypeParameterCount : 0;
            var arity = classArity + template.TypeParameterCount;
            IrType InTemplate(int position) => position < classArity ? IrType.ClassParameter(position) : IrType.FunctionParameter(position - classArity);
            int PositionOf(IrType parameter) => parameter.Kind == IrTypeKind.ClassTypeParameter ? parameter.Index : classArity + parameter.Index;
            IrType ToEnvironment(IrType type) => Substitute(type, parameter => IrType.ClassParameter(PositionOf(parameter)));
            IrType ToWorker(IrType type) => Substitute(type, parameter => IrType.FunctionParameter(PositionOf(parameter)));
            ImmutableArray<IrType> Vector(Func<int, IrType> at) => [.. Enumerable.Range(0, arity).Select(at)];

            var result = template.ReturnType.TaskResult();
            var arguments = Arguments(template);

            // A closure template's body copy cannot be a closure body too (only its environment's
            // ClosureBody is, CMP-GENERICS-015): it is a free template taking the environment as its
            // first parameter, which is what its local 0 already is.
            var body = templates.Count;
            templates.Add(template.Kind == IrFunctionKind.Closure
                ? template with
                {
                    Name = $"{template.Name}<>body{index}", Kind = IrFunctionKind.Free, Owner = null,
                    ParameterCount = template.ParameterCount + 1, ReturnType = result, IsAsync = false,
                }
                : template with { Name = $"{template.Name}<>body{index}", ReturnType = result, IsAsync = false, IsReaction = false });

            var environment = classes.Count;
            var worker = templates.Count;
            classes.Add(new IrClass($"{StartPrefix}{index}t", null,
                [new IrField("<>task", TaskCarrier(ToEnvironment(result))), .. arguments.Select(argument => new IrField(argument.Name, ToEnvironment(argument.Type)))],
                [], ClosureBody: worker) { TypeParameterCount = arity });

            var self = new IrLocal(0, "<>environment", IrType.ConstructedOf(Construct(environment, Vector(IrType.FunctionParameter))));
            var run = new IrExpression.Call(new IrCallee.Generic(body, Vector(IrType.FunctionParameter)),
                [.. arguments.Select((argument, position) =>
                    (IrExpression)new IrExpression.GetField(new IrExpression.Local(self), position + 1, ToWorker(argument.Type)))],
                ToWorker(result));
            var workerResult = ToWorker(result);
            var workerBody = Worker(self, workerResult, TaskCarrier(workerResult), run);
            templates.Add(new IrFunction($"{template.Name}<>worker{index}", IrFunctionKind.Closure, environment, 0, [self], IrType.Void, workerBody)
            {
                TypeParameterCount = arity,
                Namespace = template.Namespace,
                Span = template.Span,
                IsAdapter = true,
            });

            var task = new IrLocal(arguments.Length, "<>task", TaskCarrier(result));
            var closure = new IrExpression.GenericClosure(IrType.ConstructedOf(Construct(environment, Vector(InTemplate))),
                [new IrExpression.Local(task), .. arguments.Select(static argument => (IrExpression)new IrExpression.Local(argument))], start);
            templates[index] = template with { Variables = OfArguments(template, arguments), Locals = [.. arguments, task], Body = Wrapper(task, result, closure, template.IsReaction ? arguments[0] : null), IsAsync = false, IsReaction = false, IsAdapter = true };
        }

        return program with
        {
            Classes = classes.ToImmutable(),
            Exports = exports,
            Functions = functions.ToImmutable(),
            Templates = templates.ToImmutable(),
            FunctionTypes = functionTypes.ToImmutable(),
            ConstructedTypes = constructedTypes.ToImmutable(),
        };
    }

    // Every task type's result type the program's declarations name, in
    // first-mention order. An expression's task type always comes from a
    // declaration: a function's result, a local, a field or a function type.
    // A template's may name its type parameters: its task is the generic task
    // class at them.
    // What the wrapper, which starts the body and returns its task, still holds of the function's variables.
    private static ImmutableArray<IrVariable> OfArguments(IrFunction function, ImmutableArray<IrLocal> arguments) =>
        function.Variables.IsDefault ? default : [.. function.Variables.Where(variable => variable.IsHeldOnEntry && variable.Local < arguments.Length)];

    private static List<IrType> TaskResults(ExecutableProgram program)
    {
        var results = new List<IrType>();
        void Mention(IrType type)
        {
            if (type.Kind != IrTypeKind.Task)
                return;
            var result = type.TaskResult();
            if (result.Kind is IrTypeKind.Task or IrTypeKind.ExitCode ||
                result.Kind == IrTypeKind.Class && (uint)result.Index >= (uint)program.Classes.Length ||
                result.Kind == IrTypeKind.Function && (uint)result.Index >= (uint)program.FunctionTypes.Length ||
                result.Kind == IrTypeKind.Constructed && (uint)result.Index >= (uint)program.ConstructedTypes.Length)
                throw new NotSupportedException($"No task has a result of type {result}.");
            if (!results.Contains(result))
                results.Add(result);
        }

        foreach (var @class in program.Classes)
        {
            foreach (var field in @class.Fields)
                Mention(field.Type);
        }
        foreach (var function in program.Functions.Concat(program.Templates))
        {
            Mention(function.ReturnType);
            foreach (var local in function.Locals)
                Mention(local.Type);
        }
        foreach (var type in program.FunctionTypes)
        {
            Mention(type.Result);
            foreach (var parameter in type.Parameters)
                Mention(parameter);
        }
        return results;
    }
}

internal sealed partial class ModuleEmitterContext
{
    private readonly Dictionary<IrType, ModuleTypeReference> taskReferences = [];

    // The program's local index for the shared task definition: the void
    // task class, or the generic task class (AsyncLowering).
    private int TaskClass(IrType task)
    {
        var name = task.TaskResult() == IrType.Void ? AsyncLowering.VoidTaskName : AsyncLowering.GenericTaskName;
        for (var index = 0; index < program.Classes.Length; index++)
        {
            if (program.Classes[index].Name == name)
                return index;
        }
        throw new InvalidOperationException($"The program has no task class for {task.TaskResult()}: was it lowered (AsyncLowering)?");
    }

    // The base of every task class, and the type of the closure in a view's completion field.
    public IrType TaskBase { get => field == default ? field = FindTaskBase() : field; }

    public bool HasTasks => hasTasks ??= program.Classes.Any(static @class => @class.Name == AsyncLowering.TaskBaseName);

    private bool? hasTasks;

    public IrType Completion => program.Classes[TaskBase.Class].Fields[AsyncLowering.CompletionSlot].Type;

    private IrType FindTaskBase()
    {
        for (var index = 0; index < program.Classes.Length; index++)
            if (program.Classes[index].Name == AsyncLowering.TaskBaseName)
                return IrType.Of(index);
        throw new InvalidOperationException("The program has no task classes: was it lowered (AsyncLowering)?");
    }

    // A task's RMOD type: the void task class, or the generic task class at
    // the result.
    private ModuleTypeReference TaskReference(IrType task)
    {
        if (!taskReferences.TryGetValue(task, out var reference))
        {
            var result = task.TaskResult();
            var @class = TaskClass(task);
            if (result == IrType.Void)
            {
                reference = new ModuleTypeReference.Closed(new ClosedModuleTypeUse(classIdentities[@class], ModuleNullability.NonNullable));
            }
            else
            {
                // As ConstructedReference builds an instantiation: a task type
                // may be one no declaration names, such as a generic call's
                // result at the caller's type arguments.
                ImmutableArray<ModuleTypeReference> arguments = [TypeArgument(result)];
                reference = arguments[0] is ModuleTypeReference.Closed
                    ? ClosedConstructed(classIdentities[@class], arguments, ModuleNullability.NonNullable)
                    : new ModuleTypeReference.Constructed(classIdentities[@class], arguments, ModuleNullability.NonNullable);
            }
            taskReferences.Add(task, reference);
        }
        return reference;
    }
}
