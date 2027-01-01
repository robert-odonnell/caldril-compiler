namespace Caldril.Backend.Ir;

// Async functions and await (engineering/typescript-evolution/phase-3/08-async.html).
//
// Calling an async function runs its body at once, on a fiber of its own, up to
// the body's first stop, and then gives the caller the task (VM-FIBER-006(6),
// VM-FIBER-006(6)). A fiber keeps its own call stack, so an await suspends the
// whole frame: locals, cells and loops need no rewriting.

public sealed partial record ExecutableProgram
{
    // Also covers tasks used only in expressions, e.g. awaiting an imported function.
    public bool UsesTypeScriptTaskRuntime { get; init; }
}

public readonly partial record struct IrType
{
    // The packed kind and index suffice except for arrays, whose exact element
    // type is structural. Keep that descriptor with an array-valued task.
    private IrType(int packedResult, ArrayElement? resultElement) : this(IrTypeKind.Task, packedResult)
    {
        element = resultElement;
    }

    // A task: what calling an async function returns, `Promise<T>` in
    // TypeScript. Its result is any type but ExitCode and another task
    // (TypeScript flattens a promise of a promise); a task of Void completes
    // without a value. Two task types are equal when their result types are:
    // TaskOf(Number) == TaskOf(Number).
    public static IrType TaskOf(IrType result)
    {
        if (result.Kind is IrTypeKind.Task or IrTypeKind.ExitCode || (int)result.Kind > byte.MaxValue - 1)
            throw new NotSupportedException($"A task cannot have a result of type {result}.");
        if (result.Index < -1 || result.Index >= (1 << 22) - 1)
            throw new NotSupportedException($"A task's result type index {result.Index} is out of range.");
        // The result's kind in the low byte, its nullability (Ir/Unions.cs) in
        // bit 8, and its index (plus one, so -1 fits) above that: an IrType
        // has no room for a nested type, and dropping the nullability would
        // let an awaited `T | null` read as a `T` that is never null.
        return new((int)result.Kind | (result.IsNullable ? 1 << 8 : 0) | ((result.Index + 1) << 9), result.element);
    }

    // The type of a task's result: what awaiting it gives. A method, not a
    // property, so that a record's ToString, which prints every property,
    // never calls it on a type that is not a task.
    public IrType TaskResult() => Kind == IrTypeKind.Task
        ? (element is { } array ? new IrType(array) : new IrType((IrTypeKind)(Index & 0xFF), (Index >> 9) - 1)) with { IsNullable = (Index & (1 << 8)) != 0 }
        : throw new InvalidOperationException($"A {Kind} is not a task, so it cannot be awaited.");
}

public sealed partial record IrFunction
{
    // An async function. Its ReturnType is a task, TaskOf(T); its body is
    // written as if it returned T directly (each Return gives a T, or nothing
    // for a task of Void). Calling it allocates the task, runs the body on a
    // fiber of its own up to its first stop, and returns the task.
    // A free function, a method or a closure body can be async; a constructor
    // cannot.
    public bool IsAsync { get; init; }

    // VM-FIBER-006(3): register the worker on the task in the first parameter.
    public bool IsReaction { get; init; }
}

public abstract partial record IrExpression
{
    // Waits until the task's body has finished, then gives its result (nothing
    // for a task of Void). Valid in any function, not only an async one, so a
    // module's entry point can await (top-level await). A task whose body ended
    // with an uncaught exception rethrows it here (VM-FIBER-005(4)). Awaiting a
    // finished task gives its result again at once, or, when TakesTurn, after
    // every job then ready has had its turn (VM-FIBER-005(5)).
    public sealed record Await(IrExpression Task, bool TakesTurn = false) : IrExpression(Task.Type.TaskResult());

    // VM-FIBER-006(4): allocation initializes an out-local with the private capability.
    public sealed record PendingTask(IrType TaskType, IrLocal Capability) : IrExpression(TaskType);
    // VM-FIBER-006(5). Consume the registered reaction's source once, forwarding a foreign soft fault.
    public sealed record ForwardFault(IrExpression Task, IrExpression Capability, bool Claimed) : IrExpression(IrType.Boolean);
    public sealed record ClaimTask(IrExpression Task, IrExpression Capability) : IrExpression(IrType.Boolean);
    public sealed record SettleTask(IrExpression Task, IrExpression Capability, IrExpression? Value, bool Rejected)
        : IrExpression(IrType.Void);

    // spec: VM-FIBER-006(7). Only the wrapper binds a worker to a fresh task.
    internal sealed record StartTask(IrExpression Task, IrExpression Worker, IrExpression? Source) : IrExpression(IrType.Void);

    // A task identity is comparable. It cannot join or settle the task.
    public sealed record TaskFiber(IrExpression Task) : IrExpression(IrType.I32);
    public sealed record Reaction(IrExpression Source, IrExpression Worker) : IrExpression(IrType.ExitCode);

    // A task seen as one of another result type: an object of that type's own class with the source's fiber, so it
    // settles when the source does, in the same turn, and a rejection of it is the source's. The objects of one task
    // are linked in a ring and there is one for each type, so `===` still tells tasks apart.
    // Task is a task of any result type, or an Object that holds one.
    // FindTaskView gives the one that the source's ring has, or null. NewTaskView makes one and links it.
    public sealed record FindTaskView(IrExpression Task, IrType TaskType) : IrExpression(TaskType with { IsNullable = true });
    public sealed record NewTaskView(IrExpression Task, IrType TaskType) : IrExpression(TaskType);

    // The key of an Object in a weak table, which tells objects apart: for a task the one of its ring that the table
    // has, and otherwise the Object itself. The ring's objects are alive together, so whichever the table has does.
    public sealed record WeakKey(IrExpression Table, IrExpression Key) : IrExpression(IrType.Object);

    // Awaits the task of whatever result type that an Object holds, and gives its result as an Object (undefined for one
    // of Void). HasType of an Object and any task type tests for a task alone, since each is seen as any other by a view.
    public sealed record AwaitAny(IrExpression Value, bool TakesTurn = false) : IrExpression(IrType.Object.OrNull());

    // A view's result is made by its completion, a closure `() => void` that the first await of it calls after the
    // fiber has finished, and that stores the result.
    public sealed record SetTaskCompletion(IrExpression Task, IrExpression Completion) : IrExpression(IrType.Void);
    public sealed record SetTaskResult(IrExpression Task, IrExpression Value) : IrExpression(IrType.Void);

    // Evaluates Value, then suspends the running fiber once before giving it
    // (FiberTurn): the fiber goes behind the ready jobs, so each of them runs
    // first, and no timer or outside event does (VM-FIBER-005(6)).
    public sealed record Suspend(IrExpression Value) : IrExpression(Value.Type);
}
