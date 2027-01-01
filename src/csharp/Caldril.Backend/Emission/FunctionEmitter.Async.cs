using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Rmod;

namespace Caldril.Backend.Emission;

// Await (engineering/typescript-evolution/phase-3/08-async.html). Async
// functions themselves are lowered to ordinary IR before emission
// (AsyncLowering, ModuleEmitter.Async.cs).
internal sealed partial class FunctionEmitter
{
    // spec: VM-FIBER-006(7). The base carries the private binding. The
    // original closed receiver still determines the result field.
    private Register TaskBaseOf(Register value)
    {
        var held = Acquire(context.TaskBase);
        code.EmitMove(held, value);
        return held;
    }

    private Register? StartTask(IrExpression.StartTask start)
    {
        var task = TaskIn(start.Task);
        var worker = Value(start.Worker);
        if (start.Source is null)
            code.EmitTaskStart(task, worker);
        else
        {
            var source = TaskIn(start.Source);
            code.EmitFiberReact(task, source, worker);
            Release(source);
        }
        Release(worker);
        Release(task);
        return null;
    }

    private Register EmitPendingTask(IrExpression.PendingTask create)
    {
        var task = NewObject(create.Type, context.Reference(create.Type));
        var held = TaskBaseOf(task);
        var capability = Acquire(create.Capability.Type);
        code.EmitFiberPending(held, capability);
        code.EmitStoreLocal(Slot(create.Capability), capability);
        Release(capability);
        Release(held);
        return task;
    }

    private Register? EmitTaskSettlement(IrExpression target, IrExpression authority, OpCode operation,
        IrExpression? value = null, bool alreadyClaimed = false)
    {
        var task = Value(target);
        var capability = Value(authority);
        var held = TaskBaseOf(task);
        Register? result = null;
        if (operation is OpCode.FiberClaim or OpCode.FiberForwardFault)
        {
            result = Acquire(IrType.Boolean);
            if (operation == OpCode.FiberClaim)
                code.EmitFiberClaim(result.Value, held, capability);
            else
                code.EmitFiberForwardFault(result.Value, held, capability, context.ErrorCode, alreadyClaimed);
        }
        else
        {
            if (value is not null)
            {
                var stored = Value(value);
                code.EmitStoreFieldWide(task, AsyncLowering.ResultSlot, stored);
                Release(stored);
            }
            code.EmitFiberSettle(held, capability, operation == OpCode.FiberReject);
        }
        Release(held);
        Release(capability);
        Release(task);
        return result;
    }

    // `await task`: join the fiber that runs the task's body, then read the
    // result the body stored into the task.
    //
    // A fault rethrows the original exception through this instruction's
    // handlers. Only a successful join reaches the result read (VM-FIBER-005).
    // TakesTurn selects the await that gives up its turn to a finished task too.
    private Register? EmitAwait(IrExpression.Await awaiting)
    {
        if (awaiting.Task.Type.Kind != IrTypeKind.Task)
            throw new NotSupportedException($"Only a task can be awaited, not {awaiting.Task.Type}.");
        var task = Value(awaiting.Task);
        EmitJoin(task, awaiting.TakesTurn);
        Register? result = null;
        if (awaiting.Type != IrType.Void)
        {
            EmitTaskCompletion(task);
            result = Acquire(awaiting.Type);
            code.EmitLoadFieldWide(result.Value, task, AsyncLowering.ResultSlot);
        }
        Release(task);
        return result;
    }

    private void EmitJoin(Register task, bool takesTurn)
    {
        var held = TaskBaseOf(task);
        code.EmitAwait(held, takesTurn);
        Release(held);
    }

    // The task's own class says what its result is (AsyncLowering, OutcomeSlot).
    private Register EmitAwaitAny(IrExpression.AwaitAny awaiting)
    {
        var task = TaskIn(awaiting.Value);
        EmitJoin(task, awaiting.TakesTurn);
        EmitTaskCompletion(task);
        var frame = PrepareCallWindow([], awaiting.Type, task);
        virtualCalls.Add((code.EmitCallVirtualWindow(frame, AsyncLowering.OutcomeSlot), context.TaskBase.Class, AsyncLowering.OutcomeSlot, IrClass.InheritedSlot));
        Release(task);
        return frame.Result!.Value;
    }

    // A task of any result type, or an Object that holds one, as the base of every task class.
    private Register TaskIn(IrExpression task)
    {
        var value = Value(task);
        var held = Acquire(context.TaskBase);
        code.EmitMove(held, value);
        Release(value);
        return held;
    }

    // The first await of a view makes its result.
    private void EmitTaskCompletion(Register task)
    {
        var type = context.Completion;
        var completion = Acquire(type);
        code.EmitLoadField(completion, task, AsyncLowering.CompletionSlot);
        var made = code.CreateLabel();
        BranchIfNull(completion, type, made);
        var callee = Acquire(type.NonNull());
        code.EmitMove(callee, completion);
        var none = EmitNull(new IrExpression.Null(type));
        code.EmitStoreField(task, AsyncLowering.CompletionSlot, none);
        Release(none);
        var argumentBase = PackArguments([callee], 0);
        callWindows.Add(new((int)argumentBase.Value, 1));
        closureCalls.Add((code.EmitCallClosureWindow(new RegisterCallWindow(argumentBase, null)), type.NonNull()));
        Release(callee);
        code.MarkLabel(made);
        Release(completion);
    }

    // An Object holds a promise as it was given, and a read of it as any task type gives the view of that type. Nothing
    // here knows the type of its result, so the first await tests that (AsyncLowering, SeeSlot).
    private Register EmitTaskSeenAs(IrExpression.Narrow narrow)
    {
        var target = narrow.Target;
        var given = Value(narrow.Value);
        var result = Acquire(target);
        var (absent, end) = (code.CreateLabel(), code.CreateLabel());
        if (target.IsNullable)
            BranchIfNull(given, narrow.Value.Type, absent);
        else
            TrapIfNull(given, narrow.Value.Type, target, narrow.NullMessage);
        var source = TypeOperation(OpCode.Cast, context.TaskBase, context.MemberWitness(context.TaskBase), given);
        var known = EmitFindTaskView(source, target.OrNull());
        var make = code.CreateLabel();
        BranchIfNull(known, target.OrNull(), make);
        code.EmitMove(result, known);
        code.EmitBranch(end);
        code.MarkLabel(make);
        Release(known);
        var view = EmitNewTaskView(source, target.NonNull());
        code.EmitMove(result, view);
        var receiver = Acquire(context.TaskBase);
        code.EmitMove(receiver, view);
        Release(view);
        var frame = new RegisterCallWindow(PackArguments([receiver, source], 0), null);
        callWindows.Add(new((int)frame.ArgumentBase.Value, 2));
        virtualCalls.Add((code.EmitCallVirtualWindow(frame, AsyncLowering.SeeSlot), context.TaskBase.Class, AsyncLowering.SeeSlot, IrClass.InheritedSlot));
        Release(receiver);
        Release(source);
        if (target.IsNullable)
        {
            // null stays null, and undefined undefined.
            code.EmitBranch(end);
            code.MarkLabel(absent);
            code.EmitMove(result, given);
        }
        code.MarkLabel(end);
        Release(given);
        return result;
    }

    private Register EmitFindTaskView(IrExpression.FindTaskView find)
    {
        var source = TaskIn(find.Task);
        var result = EmitFindTaskView(source, find.Type);
        Release(source);
        return result;
    }

    private Register EmitFindTaskView(Register source, IrType type)
    {
        var link = context.TaskBase.OrNull();
        var witness = context.MemberWitness(type.NonNull());
        var at = Acquire(link);
        code.EmitMove(at, source);
        var result = EmitNull(new IrExpression.Null(type));
        var (top, next, end) = (code.CreateLabel(), code.CreateLabel(), code.CreateLabel());
        code.MarkLabel(top);
        var matches = RuntimeTest(witness, at);
        code.EmitBranchFalse(matches, next);
        Release(matches);
        var found = TypeOperation(OpCode.Cast, type, witness, at);
        code.EmitMove(result, found);
        Release(found);
        code.EmitBranch(end);
        code.MarkLabel(next);
        code.EmitLoadField(at, at, AsyncLowering.NextSlot);
        BranchIfNull(at, link, end);
        var isRound = Acquire(IrType.Boolean);
        code.EmitBinary(OpCode.I32Equal, isRound, at, source);
        code.EmitBranchFalse(isRound, top);
        Release(isRound);
        code.MarkLabel(end);
        Release(at);
        return result;
    }

    private Register EmitNewTaskView(IrExpression.NewTaskView create)
    {
        var source = TaskIn(create.Task);
        var view = EmitNewTaskView(source, create.Type);
        Release(source);
        return view;
    }

    private Register EmitNewTaskView(Register source, IrType type)
    {
        var link = context.TaskBase.OrNull();
        var view = NewObject(type, context.Reference(type));
        var held = TaskBaseOf(view);
        code.EmitTaskView(held, source);
        Release(held);
        var next = Acquire(link);
        code.EmitLoadField(next, source, AsyncLowering.NextSlot);
        var (alone, linked) = (code.CreateLabel(), code.CreateLabel());
        BranchIfNull(next, link, alone);
        code.EmitBranch(linked);
        code.MarkLabel(alone);
        code.EmitMove(next, source);
        code.MarkLabel(linked);
        code.EmitStoreField(view, AsyncLowering.NextSlot, next);
        Release(next);
        code.EmitStoreField(source, AsyncLowering.NextSlot, view);
        return view;
    }

    private Register EmitWeakKey(IrExpression.WeakKey weak)
    {
        var table = Value(weak.Table);
        var key = Value(weak.Key);
        var result = Acquire(IrType.Object);
        code.EmitMove(result, key);
        if (context.HasTasks)
        {
            var link = context.TaskBase.OrNull();
            var (top, next, end) = (code.CreateLabel(), code.CreateLabel(), code.CreateLabel());
            var isTask = RuntimeTest(context.MemberWitness(context.TaskBase), key);
            code.EmitBranchFalse(isTask, end);
            Release(isTask);
            var at = Acquire(link);
            code.EmitMove(at, key);
            code.MarkLabel(top);
            code.EmitMove(new Register(1), table);
            code.EmitMove(new Register(2), at);
            code.EmitCallIntrinsic(IntrinsicId.WeakTableHas, new CallFrameOperands(new Register(1), 2));
            var has = TakeResult(IrType.Boolean)!.Value;
            code.EmitBranchFalse(has, next);
            Release(has);
            code.EmitMove(result, at);
            code.EmitBranch(end);
            code.MarkLabel(next);
            code.EmitLoadField(at, at, AsyncLowering.NextSlot);
            BranchIfNull(at, link, end);
            var isRound = Acquire(IrType.Boolean);
            code.EmitBinary(OpCode.I32Equal, isRound, at, key);
            code.EmitBranchFalse(isRound, top);
            Release(isRound);
            code.MarkLabel(end);
            Release(at);
        }
        Release(key);
        Release(table);
        return result;
    }

    private Register? EmitTaskStore(IrExpression target, IrExpression stored, bool isResult)
    {
        var task = Value(target);
        var value = Value(stored);
        if (isResult)
            code.EmitStoreFieldWide(task, AsyncLowering.ResultSlot, value);
        else
            code.EmitStoreField(task, AsyncLowering.CompletionSlot, value);
        Release(value);
        Release(task);
        return null;
    }

    // Suspend(value): the value into its temporary, then FiberTurn (intrinsic
    // 243, no arguments), which puts this fiber behind the ready jobs with its
    // frames, temporaries included, and resumes it after them and before any
    // task (VM-FIBER-005(6)). The turn gives no result; the value is the one
    // evaluated before it.
    private Register? EmitSuspend(IrExpression.Suspend suspend)
    {
        var value = EmitExpression(suspend.Value);
        code.EmitCallIntrinsic(IntrinsicId.FiberTurn, new CallFrameOperands(new Register(1), 0));
        return value;
    }
}
