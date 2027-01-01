using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.Backend.Emission;

// A source body can fail after the frontend has finished lowering it.
public sealed class FunctionEmissionException(string name, Caldril.Core.SourceSpan declaration, NotSupportedException cause)
    : NotSupportedException($"In {name}: {cause.Message}", cause)
{
    public Caldril.Core.SourceSpan Declaration { get; } = declaration;
}

// Lowers one IR function to an RMOD function body.
//
// Fixed-window instructions use the leading transport slots. Ordinary direct
// and imported calls address a contiguous typed argument tuple and a typed
// result register. Parameters arrive as the first locals.
internal sealed partial class FunctionEmitter
{
    private readonly ExecutableProgram program;
    private readonly IrFunction function;
    private readonly ModuleEmitterContext context;
    private readonly BytecodeAssembler code = new();
    private readonly List<IrType> temporaries = [];
    private readonly Dictionary<IrType, SortedSet<int>> free = [];
    private readonly Stack<(LabelId Break, LabelId Continue)> loops = new();
    private readonly List<(InstructionId Instruction, ModuleTypeReference Type)> typePatches = [];
    private readonly List<(InstructionId Instruction, int Class, int Slot, int Method)> virtualCalls = [];
    private readonly int window;
    private readonly bool preserveDebugLocals;

    // A temporary that holds a runtime type id (CONST_TID's destination).
    private static readonly IrType Witness = new((IrTypeKind)255);

    public FunctionEmitter(ExecutableProgram program, IrFunction function, ModuleEmitterContext context, bool preserveDebugLocals = false)
    {
        this.program = program;
        this.function = function;
        this.context = context;
        this.preserveDebugLocals = preserveDebugLocals;
        window = WidestCall(function.Body) + 2;
    }

    // A load of each argument that the allocator can keep in a register. It drops those it does not.
    private void EmitArgumentLoads()
    {
        if (!AllocatorDropsInstructions)
            return;
        foreach (var argument in function.Locals.Take(function.ArgumentCount))
        {
            if (!RegisterAllocation.IsMovable(context.Slot(argument.Type)))
                continue;
            var register = Acquire(argument.Type);
            code.EmitLoadLocal(register, Slot(argument));
            Release(register);
            argumentLoads++;
        }
    }

    // spec: INTRINSIC-015, VM-EXEC-005. An entire optional setter is
    // two reference arguments and a field ordinal. Load the call window
    // directly, with no speculative argument loads or staging moves.
    private bool EmitOptionalSetter()
    {
        if (function.Body is not [IrStatement.Evaluate(IrExpression.Intrinsic(IntrinsicId.LayoutWrite,
                [IrExpression.Inject(IrExpression.Local self, _), IrExpression.ScalarConstant(_, var ordinal),
                 IrExpression.Local value], _))] ||
            self.Type.Kind != IrTypeKind.Class || value.Type != IrType.Object.OrNull() ||
            function.ReturnType != IrType.Void || preserveDebugLocals)
            return false;
        code.EmitLoadLocal(new Register(1), Slot(self.Source));
        code.EmitI32Const(new Register(2), ordinal);
        code.EmitLoadLocal(new Register(3), Slot(value.Source));
        code.EmitCallIntrinsic(IntrinsicId.LayoutWrite, new CallFrameOperands(new Register(1), 3));
        EmitDefaultReturn();
        return true;
    }

    private int argumentLoads;

    // It leaves a body with a finally the VM enters alone.
    private bool AllocatorDropsInstructions =>
        !preserveDebugLocals && !(entersFinally ??= EntersFinally(function.Body));

    public CompiledFunction Emit()
    {
        try { return EmitBody(); }
        // Keep specialized failures (in particular resource limits) intact.
        catch (NotSupportedException error) when (function.DeclarationSpan.IsValid && error.GetType() == typeof(NotSupportedException))
        {
            throw new FunctionEmissionException(function.Name, function.DeclarationSpan, error);
        }
    }

    private CompiledFunction EmitBody()
    {
        using (EnterSpan(function.Span))
        {
            if (!EmitOptionalSetter())
            {
                EmitArgumentLoads();
                if (EmitBlock(function.Body) == Flow.CanFallThrough)
                    EmitDefaultReturn();
            }
            foreach (var (miss, value, target) in numberMisses)
            {
                code.MarkLabel(miss);
                code.EmitF64Const(value, double.NaN);
                code.EmitBranch(target);
            }
        }

        var registers = Enumerable.Repeat(context.TransportSlot, window)
            .Concat(temporaries.Select(RegisterSlot))
            .ToImmutableArray();
        var locals = function.Locals.Select(local => context.Slot(local.Type)).ToImmutableArray();
        var name = function.DebugName ?? function.Name;
        // The .rdbg names slots. Keep their values available to
        // the debugger in compilations that publish that sidecar.
        var promotion = preserveDebugLocals ? null : Enumerable.Repeat(true, function.Locals.Length).ToArray();
        var allocation = RegisterAllocation.Assemble(code, registers, locals, function.ArgumentCount,
            promotion, name, callWindows, literalCopies, ProtectedCode(), argumentLoads);
        var assembled = allocation.Code;
        registers = allocation.Registers;
        if (allocation.RetainedLocals.Length != locals.Length)
            locals = [.. allocation.RetainedLocals.Select(index => locals[index])];
        var (tryRegions, handlers) = ExceptionTables(assembled);
        // Witness loads and immediate type operations name their type through a patch the loader resolves to the
        // exact runtime type id; a virtual call carries evidence of its
        // dispatch type, slot and signature. Every type a patch names is in
        // the module's type table (`object` as a Map's or Set's element
        // witness included), whichever path emitted it.
        foreach (var (_, type) in typePatches)
            TypeTable.Intern(context.Builder, type);
        var patches = typePatches.Select(patch =>
        {
            var offset = assembled.OffsetOf(patch.Instruction);
            var opCode = (OpCode)assembled.Code[checked((int)offset.Value)];
            var ordinal = RmodV6Catalog.TypeOperandOrdinal(opCode);
            return (BodyPatchSite)new BodyPatchSite.ConstTid(new OperandLocation(offset, ordinal), patch.Type, RuntimeTypeIdPurpose.ExactType);
        }).Concat(GenericPatches(assembled))
            .Concat(OuterWitnessPatches(assembled))   // FunctionEmitter.Scalars.cs
            .ToImmutableArray();
        var evidence = virtualCalls.Select(call => new IndirectCallEvidence(
            assembled.OffsetOf(call.Instruction),
            IndirectCallDispatchKind.Virtual,
            context.ClassReference(call.Class),
            (uint)call.Slot,
            call.Method == IrClass.InheritedSlot ? context.SlotSignature(call.Class, call.Slot) : context.Signature(program.Functions[call.Method]))).Concat(GenericEvidence(assembled)).Concat(ShapeEvidence(assembled))
            .Concat(ForeignEvidence(assembled))   // FunctionEmitter.Foreign.cs
            .Concat(ClosureEvidence(assembled)).ToImmutableArray();   // FunctionEmitter.ClosureSites.cs
        var signature = context.Signature(function);
        TypeTable.Intern(context.Builder, signature);
        PlaceVariables(assembled, tryRegions, handlers);   // FunctionEmitter.Variables.cs
        return new CompiledFunction(
            context.FunctionIdentity(function),
            signature,
            new FunctionBodyImage(
                new FunctionFrame(
                    RegisterCount: (uint)registers.Length,
                    LocalCount: (uint)locals.Length,
                    ArgumentCount: (uint)function.ArgumentCount,
                    LocalMemorySize: 0,
                    ReturnMemorySize: 0,
                    Registers: registers,
                    Locals: locals,
                    LocalStorage: [.. locals.Select(static _ => new LocalStorage(LocalStorageKind.Slot, 0, 0, default))],
                    LocalMemoryReferenceOffsets: []),
                assembled.Code,
                TryRegions: tryRegions,
                Handlers: handlers,
                DebugSpans: DebugSpans(assembled),   // FunctionEmitter.Spans.cs
                Patches: patches,
                Relocations: [.. tokenRelocations.Select(site => (BodyRelocationSite)new BodyRelocationSite.TokenIndex(
                    new OperandLocation(assembled.OffsetOf(site.Instruction), RmodV6Catalog.ProviderTokenOperand.OperandOrdinal), site.Token))])
            { IndirectCalls = evidence });
    }

    // ---- statements ---------------------------------------------------------

    // Compute fall-through while emitting, so nested arms are visited only once.
    private enum Flow { CanFallThrough, Terminates }

    private Flow EmitStatement(IrStatement statement)
    {
        Caldril.Core.CompilationBudget.Checkpoint();
        using var span = EnterSpan(statement.Span);   // FunctionEmitter.Spans.cs
        switch (statement)
        {
            case IrStatement.Evaluate evaluate:
                Release(EmitExpression(evaluate.Expression));
                break;
            case IrStatement.Assign assign:
            {
                var value = Value(assign.Value);
                code.EmitStoreLocal(Slot(assign.Target), value);
                Release(value);
                break;
            }
            case IrStatement.SetForeignField setForeignField:
                EmitSetForeignField(setForeignField);   // FunctionEmitter.Foreign.cs
                break;
            case IrStatement.SetField setField when setField.Target.Type.Kind == IrTypeKind.Constructed:
                EmitGenericSetField(setField);
                break;
            case IrStatement.SetField setField when context.HasGenericAncestor(setField.Target.Type):
                EmitInheritedSetField(setField);   // FunctionEmitter.GenericsCompleteness.cs
                break;
            case IrStatement.SetField setField:
            {
                var target = Value(setField.Target);
                var value = StoredValue(setField.Value);
                var slot = context.FieldSlot(setField.Target.Type.Class, setField.Field);
                // A number or an i64 is a 64-bit field: two slots, written by ST_FIELD64.
                if (setField.Value.Type.IsWide)
                    code.EmitStoreField64(target, slot, value);
                else
                    code.EmitStoreField(target, slot, value);
                Release(value);
                Release(target);
                break;
            }
            case IrStatement.If @if:
                return EmitIf(@if);
            case IrStatement.Loop loop:
            {
                var top = code.CreateLabel();
                var step = code.CreateLabel();
                var end = code.CreateLabel();
                var again = EmitLoopTest(loop, top, end, out var bound);
                loops.Push((end, step));
                EmitBlock(loop.Body);
                loops.Pop();
                code.MarkLabel(step);
                EmitBlock(loop.Step);
                again();
                code.MarkLabel(end);
                if (bound is { } length)
                    Release(length);
                break;
            }
            case IrStatement.Return { Value: null }:
                using (Leave(-1))
                    EmitDefaultReturn();
                return Flow.Terminates;
            case IrStatement.Return @return:
            {
                var value = StoredValue(@return.Value);
                using (Leave(-1))
                    code.EmitReturn(value);
                Release(value);
                return Flow.Terminates;
            }
            case IrStatement.Throw @throw:
                EmitThrow(@throw);
                return Flow.Terminates;
            case IrStatement.Rethrow rethrow:
                EmitRethrow(rethrow);
                return Flow.Terminates;
            case IrStatement.ThrowCode throwCode:
                EmitThrowCode(throwCode);   // FunctionEmitter.Exceptions.cs
                return Flow.Terminates;
            case IrStatement.Try @try:
                EmitTry(@try);
                break;
            case IrStatement.Trap trap:
                EmitTrap(trap.Code, trap.Message);
                break;
            case IrStatement.ArraySet arraySet:
                EmitArraySet(arraySet);
                break;
            case IrStatement.Labelled labelled:
                EmitLabelled(labelled);
                break;
            case IrStatement.Breakable breakable:
                EmitBreakable(breakable);
                break;
            case var jump when ResolveJump(jump) is { } target:
                using (Leave(target.Depth))
                    code.EmitBranch(target.Label);
                break;
            case IrStatement.ShapeSet shapeSet:
                EmitShapeSet(shapeSet);
                break;
            default:
                throw new NotSupportedException($"The backend cannot lower {statement.GetType().Name}.");
        }
        NoteCellStore(statement);   // FunctionEmitter.Variables.cs
        return Flow.CanFallThrough;
    }

    private Flow EmitBlock(ImmutableArray<IrStatement> statements)
    {
        (IrLocal Source, IrLocal Result)? checkedLocal = null;
        // No jump enters the middle of a block (CMP-IR-007). Stop at a terminal
        // statement so an unreachable suffix cannot introduce targets at EOF
        // when the default return is omitted (VM-VER-010(4)).
        for (var i = 0; i < statements.Length; i++)
        {
            var statement = statements[i];
            if (!preserveDebugLocals && statement is IrStatement.Assign assignment)
                statement = ReuseNarrowing(assignment, ref checkedLocal);
            else
                checkedLocal = null;
            var arms = EmitStateTable(statements, i);
            if (arms > 0)
            {
                i += arms - 1;
                continue;
            }
            if (i + 1 < statements.Length && EmitCheckedPair(statements[i], statements[i + 1]))
            {
                i++;
                continue;
            }
            if (statements == function.Body && i + 1 < statements.Length &&
                statements[i] is IrStatement.Assign init && statements[i + 1] is IrStatement.Loop loop &&
                TryEmitInduction(init, loop))
            {
                checkedLocal = null;
                i++;
                continue;
            }
            if (EmitStatement(statement) == Flow.Terminates)
                return Flow.Terminates;
        }
        return Flow.CanFallThrough;
    }

    // A bare return or fall-through needs a value matching the signature
    // (VM-VER-017(1)). For a void function the zero is unused, and for an
    // entry point it is the exit code.
    private void EmitDefaultReturn()
    {
        var type = function.ReturnType;
        // No value stands for an absent capability, an i64 has no constant, and a checked
        // function never gets here.
        if (type.Kind is IrTypeKind.Capability or IrTypeKind.I64)
        {
            EmitTrap(TrapCode.FellOffEnd, $"{function.Name} ended without its result.");
            var unwritten = Acquire(type);
            code.EmitReturn(unwritten);
            Release(unwritten);
            return;
        }
        var zero = Acquire(type.Kind is IrTypeKind.Void or IrTypeKind.ExitCode ? IrType.ExitCode : type);
        if (type is { Kind: IrTypeKind.Number, IsNullable: false })
            code.EmitF64Const(zero, 0);
        else if (type is { Kind: IrTypeKind.Boolean, IsNullable: false })
            code.EmitBoolConst(zero, false);
        else
            code.EmitI32Const(zero, 0);
        code.EmitReturn(zero);
        Release(zero);
    }

    // ---- expressions --------------------------------------------------------

    private Register Value(IrExpression expression) =>
        EmitExpression(expression) ?? throw new InvalidOperationException("A void expression was used as a value.");

    // Emits the expression into a fresh temporary and returns it, or null for
    // a call that returns nothing. The caller releases the temporary.
    private Register? EmitExpression(IrExpression expression)
    {
        Caldril.Core.CompilationBudget.Checkpoint();
        using var span = EnterSpan(expression.Span);   // FunctionEmitter.Spans.cs
        switch (expression)
        {
            case PresentField held:
            {
                var result = Acquire(held.Type);
                code.EmitMove(result, held.Source);
                return result;
            }
            case IrExpression.Number number:
            {
                var target = Acquire(IrType.Number);
                code.EmitF64Const(target, number.Value);
                return target;
            }
            case IrExpression.Boolean boolean:
            {
                var target = Acquire(IrType.Boolean);
                code.EmitBoolConst(target, boolean.Value);
                return target;
            }
            case IrExpression.String text:
            {
                var target = Acquire(IrType.String);
                code.EmitStringConst(target, context.Builder.InternString(text.Text));
                return target;
            }
            case IrExpression.Local local:
            {
                var target = Acquire(local.Type);
                code.EmitLoadLocal(target, Slot(local.Source));
                return target;
            }
            case IrExpression.Unary(IrUnaryOperator.Not, IrExpression.IsAbsence test):
                using (EnterSpan(test.Span))
                    return EmitIsAbsence(test, negate: true);
            case IrExpression.Unary unary:
            {
                var operand = Value(unary.Operand);
                var target = Acquire(unary.Type);
                code.EmitUnary(unary.Operator switch
                {
                    IrUnaryOperator.Negate => OpCode.F64Negate,
                    IrUnaryOperator.Not => OpCode.BoolNot,
                    _ => throw new NotSupportedException(unary.Operator.ToString())
                }, target, operand);
                Release(operand);
                return target;
            }
            case IrExpression.Binary binary when IsGenericComparison(binary):
                return EmitGenericComparison(binary);
            case IrExpression.Binary binary:
                return EmitBinary(binary);
            case IrExpression.Logical logical:
            {
                // target = left; if it already decides the result, skip right.
                var target = AcquireForPaths(IrType.Boolean);
                var end = code.CreateLabel();
                var left = Value(logical.Left);
                code.EmitMove(target, left);
                Release(left);
                if (logical.Operator == IrLogicalOperator.And)
                    code.EmitBranchFalse(target, end);
                else
                    code.EmitBranchTrue(target, end);
                var right = Value(logical.Right);
                code.EmitMove(target, right);
                Release(right);
                code.MarkLabel(end);
                return target;
            }
            // One of two calls that return nothing.
            case IrExpression.Conditional { Type: var none } effects when none == IrType.Void:
            {
                var otherwise = code.CreateLabel();
                var end = code.CreateLabel();
                EmitJumpIfFalse(effects.Condition, otherwise);
                if (EmitExpression(effects.WhenTrue) is { } first)
                    Release(first);
                code.EmitBranch(end);
                code.MarkLabel(otherwise);
                if (EmitExpression(effects.WhenFalse) is { } second)
                    Release(second);
                code.MarkLabel(end);
                return null;
            }
            case IrExpression.Conditional conditional:
            {
                if (GuardedValue(conditional) is { } guarded)
                    return guarded;
                if (FieldOrDefault(conditional) is { } field)
                    return field;
                // spec: CMP-HIL-005(5). The failure never returns. Branch
                // over it so a successful read needs no jump around a join.
                if (!preserveDebugLocals && conditional.WhenFalse is IrExpression.Trap trap)
                {
                    var present = code.CreateLabel();
                    EmitJumpIfTrue(conditional.Condition, present);
                    using (EnterSpan(trap.Span))
                        EmitTrap(trap.Code, trap.Message);
                    code.MarkLabel(present);
                    return Value(conditional.WhenTrue);
                }
                if ((OptionalElement(conditional) ?? UnitRead(conditional)) is { } read)
                    return read;
                var target = AcquireForPaths(conditional.Type);
                var otherwise = code.CreateLabel();
                var end = code.CreateLabel();
                EmitJumpIfFalse(conditional.Condition, otherwise);
                var whenTrue = Value(conditional.WhenTrue);
                code.EmitMove(target, whenTrue);
                Release(whenTrue);
                code.EmitBranch(end);
                code.MarkLabel(otherwise);
                var whenFalse = Value(conditional.WhenFalse);
                code.EmitMove(target, whenFalse);
                Release(whenFalse);
                code.MarkLabel(end);
                return target;
            }
            case IrExpression.Call { Callee: IrCallee.Native or IrCallee.Generic or IrCallee.ImportedGeneric } call:
                StageArguments(call.Arguments);
                var frame = new CallFrameOperands(new Register(1), (uint)call.Arguments.Length);
                if (call.Callee is IrCallee.Native native)
                    code.EmitCallNative(context.NativeImport(native.Contract), frame);
                else
                    EmitGenericCall(call.Callee, frame, call.Arguments);
                return TakeResult(call.Type);
            case IrExpression.Call call:
                return EmitWindowCall(call.Callee, call.Arguments, call.Type);
            case IrExpression.New { Constructor: null } record:
                return Allocate(record.Class, record.Arguments, record.Type);
            case IrExpression.InitializeObject initialize:
                return EmitInitializeObject(initialize);   // FunctionEmitter.Records.cs
            case IrExpression.Closure closure:
            {
                var environment = Allocate(closure.Environment, closure.Captures, IrType.Of(closure.Environment));
                var value = Acquire(closure.Type);
                code.EmitMove(value, environment);
                Release(environment);
                return value;
            }
            case IrExpression.CallValue callValue:
            {
                var closureFrame = PrepareCallWindow([callValue.Callee, .. callValue.Arguments], callValue.Type);
                closureCalls.Add((code.EmitCallAdapted(closureFrame), callValue.Callee.Type));
                return closureFrame.Result;
            }
            case IrExpression.New @new:
            {
                var instance = NewObject(@new.Type, context.ClassReference(@new.Class));
                EmitWindowCall(new IrCallee.Function(@new.Constructor!.Value), @new.Arguments, IrType.Void, instance);
                return instance;
            }
            case IrExpression.GetField getField when getField.Target.Type.Kind == IrTypeKind.Constructed:
                return EmitGenericGetField(getField);
            case IrExpression.GetField getField when context.HasGenericAncestor(getField.Target.Type):
                return EmitInheritedGetField(getField);   // FunctionEmitter.GenericsCompleteness.cs
            case IrExpression.NewGeneric or IrExpression.GenericClosure or IrExpression.InstanceOfGeneric or IrExpression.Reinterpret:
                return EmitGeneric(expression);
            case IrExpression.GetField getField:
            {
                var target = Value(getField.Target);
                var value = Acquire(getField.Type);
                var slot = context.FieldSlot(getField.Target.Type.Class, getField.Field);
                if (getField.Type.IsWide)
                    code.EmitLoadField64(value, target, slot);
                else
                    code.EmitLoadField(value, target, slot);
                Release(target);
                return value;
            }
            case IrExpression.InstanceOf instanceOf:
                return EmitTypeTest(instanceOf.Value, context.ClassReference(instanceOf.Class));
            case IrExpression.Await awaiting:
                return EmitAwait(awaiting);
            case IrExpression.Suspend suspend:
                return EmitSuspend(suspend);
            case IrExpression.ProviderData providers:
                return EmitProviders(providers.Token, providers.Type);
            case IrExpression.PendingTask create:
                return EmitPendingTask(create);
            case IrExpression.ForwardFault forward:
                return EmitTaskSettlement(forward.Task, forward.Capability, OpCode.FiberForwardFault, alreadyClaimed: forward.Claimed);
            case IrExpression.ClaimTask claim:
                return EmitTaskSettlement(claim.Task, claim.Capability, OpCode.FiberClaim);
            case IrExpression.SettleTask settle:
                return EmitTaskSettlement(settle.Task, settle.Capability, settle.Rejected ? OpCode.FiberReject : OpCode.FiberFulfill, settle.Value);
            case IrExpression.AwaitAny any:
                return EmitAwaitAny(any);
            case IrExpression.FindTaskView find:
                return EmitFindTaskView(find);
            case IrExpression.NewTaskView create:
                return EmitNewTaskView(create);
            case IrExpression.WeakKey weak:
                return EmitWeakKey(weak);
            case IrExpression.SetTaskCompletion set:
                return EmitTaskStore(set.Task, set.Completion, isResult: false);
            case IrExpression.SetTaskResult set:
                return EmitTaskStore(set.Task, set.Value, isResult: true);
            case IrExpression.StartTask start:
                return StartTask(start);
            case IrExpression.TaskFiber taskFiber:
            {
                var task = TaskIn(taskFiber.Task);
                var fiber = Acquire(IrType.I32);
                code.EmitTaskId(fiber, task);
                Release(task);
                return fiber;
            }
            case IrExpression.Reaction:
                throw new NotSupportedException("A reaction needs a fresh task for its result.");
            case IrExpression.Intrinsic { Id: IntrinsicId.ProviderCreate } create:
            {
                var providers = Value(create.Arguments[0]);
                var index = Value(create.Arguments[1]);
                var result = Acquire(create.Type);
                code.EmitProviderCreate(result, providers, index);
                Release(index);
                Release(providers);
                return result;
            }
            case IrExpression.Intrinsic { Id: IntrinsicId.IsolateSpawnGranted } spawn:
                StageArguments(spawn.Arguments);
                code.EmitIsolateSpawn();
                return TakeResult(spawn.Type);
            case IrExpression.Intrinsic { Id: IntrinsicId.F64Remainder } remainder:
            {
                var left = Value(remainder.Arguments[0]);
                var right = Value(remainder.Arguments[1]);
                var result = Acquire(IrType.Number);
                code.EmitBinary(OpCode.F64Remainder, result, left, right);
                Release(right);
                Release(left);
                return result;
            }
            case IrExpression.Intrinsic { Id: IntrinsicId.TypeTest or IntrinsicId.Cast,
                Arguments: [IrExpression.TypeWitness { Purpose: RuntimeTypeIdPurpose.ExactType } witness, var operand] } operation:
            {
                var value = Value(operand);
                var opCode = operation.Id == IntrinsicId.TypeTest ? OpCode.TypeTest : OpCode.Cast;
                var result = TypeOperation(opCode, operation.Type, witness.Witnessed, value);
                Release(value);
                return result;
            }
            case IrExpression.Intrinsic intrinsic:
                StageArguments(intrinsic.Arguments);
                code.EmitCallIntrinsic(intrinsic.Id, new CallFrameOperands(new Register(1), (uint)intrinsic.Arguments.Length));
                return TakeResult(intrinsic.Type);
            case IrExpression.Trap trap:
                return EmitTrapExpression(trap);
            case IrExpression.NewForeign or IrExpression.InitializeForeign or IrExpression.GetForeignField or IrExpression.CheckedInt32 or IrExpression.Int32ToNumber or
                IrExpression.Present:
                return EmitForeign(expression);   // FunctionEmitter.Foreign.cs
            case IrExpression.MakeInterface makeInterface:
                return EmitMakeInterface(makeInterface);   // FunctionEmitter.Interfaces.cs
            case IrExpression.Null @null:
                return EmitNull(@null);
            case IrExpression.IsNull isNull:
                return EmitIsNull(isNull);
            case IrExpression.IsAbsence isAbsence:
                return EmitIsAbsence(isAbsence);
            case IrExpression.AbsentAs absentAs:
                return EmitAbsentAs(absentAs);
            case IrExpression.HasType { Member.Kind: IrTypeKind.Shape } shapeTest:
                return EmitShapeTest(shapeTest);
            case IrExpression.HasType hasType:
                return EmitHasType(hasType);
            case IrExpression.TypeOf typeOf:
                return EmitTypeOf(typeOf);
            case IrExpression.Inject inject:
                return EmitInject(inject);
            case IrExpression.Narrow { Target.Kind: IrTypeKind.Shape } shapeNarrow:
                return EmitShapeNarrow(shapeNarrow);
            case IrExpression.Narrow narrow:
                return EmitNarrow(narrow);
            case IrExpression.Let let:
                return EmitLet(let);
            case IrExpression.ArrayOperation array:
                return EmitArray(array);
            case IrExpression.StringOperation text:
                return EmitString(text);
            case IrExpression.Sequence sequence:
                EmitEffects(sequence);
                return EmitExpression(sequence.Value);
            case IrExpression.ToShape or IrExpression.ShapeGet or IrExpression.ShapeCall:
                return EmitShape(expression);
            case IrExpression.SameValueHash hash:
                return EmitSameValueHash(hash);   // FunctionEmitter.Hashing.cs
            case IrExpression.ScalarConstant or IrExpression.ScalarBinary or IrExpression.Convert or
                IrExpression.AllocateArray:
                return EmitScalar(expression);   // FunctionEmitter.Scalars.cs
            case IrExpression.TypeWitness witness:
                return EmitWitness(witness);   // FunctionEmitter.Witnesses.cs
            default:
                throw new NotSupportedException($"The backend cannot lower {expression.GetType().Name}.");
        }
    }

    // NEW_OBJ of the exact type, which the loader resolves in the instruction.
    private Register NewObject(IrType type, ModuleTypeReference exact)
    {
        var instance = Acquire(type);
        typePatches.Add((code.EmitNewObject(instance), exact));
        return instance;
    }

    // An instance of a class with no constructor, its fields stored from the
    // values in order: a closure environment or a capture cell.
    private Register Allocate(int @class, ImmutableArray<IrExpression> values, IrType type)
    {
        var instance = NewObject(IrType.Of(@class), context.ClassReference(@class));
        for (var index = 0; index < values.Length; index++)
        {
            var value = StoredValue(values[index]);
            var slot = context.FieldSlot(@class, index);
            if (values[index].Type.IsWide)
                code.EmitStoreField64(instance, slot, value);
            else
                code.EmitStoreField(instance, slot, value);
            Release(value);
        }
        if (type == IrType.Of(@class))
            return instance;
        var typed = Acquire(type);
        code.EmitMove(typed, instance);
        Release(instance);
        return typed;
    }

    private Register EmitBinary(IrExpression.Binary binary)
    {
        if (binary is { Operator: IrBinaryOperator.NotEqual, Right: IrExpression.Number(0),
                Left: IrExpression.Binary(IrBinaryOperator.BitwiseAnd, var word, IrExpression.Number(var mask), _) } &&
            mask is >= int.MinValue and <= uint.MaxValue && mask == Math.Truncate(mask))
        {
            Register source;
            using (EnterSpan(binary.Left.Span))
                source = ToInt32(word);
            return EmitBitTest(source, unchecked((int)(long)mask));
        }
        if (binary.Operator is >= IrBinaryOperator.BitwiseAnd and <= IrBinaryOperator.UnsignedShiftRight)
            return EmitBitwise(binary);
        if (ComparesAcrossRepresentations(binary))
            return EmitEqualityAcrossRepresentations(binary);
        var left = Value(binary.Left);
        var right = Value(binary.Right);
        var target = Acquire(binary.Type);
        var operands = binary.Left.Type;
        if (operands == IrType.Boolean && binary.Operator is IrBinaryOperator.Equal or IrBinaryOperator.NotEqual)
        {
            // (a && b) || (!a && !b), with no boolean equality opcode.
            var both = Acquire(IrType.Boolean);
            var notLeft = Acquire(IrType.Boolean);
            var notRight = Acquire(IrType.Boolean);
            code.EmitBinary(OpCode.BoolAnd, both, left, right);
            code.EmitUnary(OpCode.BoolNot, notLeft, left);
            code.EmitUnary(OpCode.BoolNot, notRight, right);
            code.EmitBinary(OpCode.BoolAnd, notLeft, notLeft, notRight);
            code.EmitBinary(OpCode.BoolOr, target, both, notLeft);
            if (binary.Operator == IrBinaryOperator.NotEqual)
                code.EmitUnary(OpCode.BoolNot, target, target);
            Release(notRight);
            Release(notLeft);
            Release(both);
        }
        else if (operands.Kind is IrTypeKind.Class or IrTypeKind.Function or IrTypeKind.Array or IrTypeKind.Task or IrTypeKind.Shape ||
                 operands.Kind == IrTypeKind.Foreign && (context.ForeignType(operands).IsNativeInterface ||
                     !context.ForeignType(operands).IsInterface && context.ForeignType(operands).Export.Descriptor.Kind == ExportedTypeKind.Class))
        {
            // Identity: handles compare by value. A linked module's class instances too; its
            // native interface handles too. Ordinary interface boxes and records are not identity handles.
            // CMP-EMIT-005: the equality opcode compares the two identity handles directly.
            code.EmitBinary(binary.Operator == IrBinaryOperator.Equal ? OpCode.I32Equal : OpCode.I32NotEqual,
                target, left, right);
        }
        else if (operands == IrType.String)
        {
            code.EmitBinary(OpCode.StringEqual, target, left, right);
            if (binary.Operator == IrBinaryOperator.NotEqual)
                code.EmitUnary(OpCode.BoolNot, target, target);
            else if (binary.Operator != IrBinaryOperator.Equal)
                throw new NotSupportedException($"Strings have no {binary.Operator}.");
        }
        else
        {
            code.EmitBinary(binary.Operator switch
            {
                IrBinaryOperator.Add => OpCode.F64Add,
                IrBinaryOperator.Subtract => OpCode.F64Subtract,
                IrBinaryOperator.Multiply => OpCode.F64Multiply,
                IrBinaryOperator.Divide => OpCode.F64Divide,
                IrBinaryOperator.Equal => OpCode.F64Equal,
                IrBinaryOperator.NotEqual => OpCode.F64NotEqual,
                IrBinaryOperator.Less => OpCode.F64LessThan,
                IrBinaryOperator.LessOrEqual => OpCode.F64LessThanOrEqual,
                IrBinaryOperator.Greater => OpCode.F64GreaterThan,
                IrBinaryOperator.GreaterOrEqual => OpCode.F64GreaterThanOrEqual,
                _ => throw new NotSupportedException(binary.Operator.ToString())
            }, target, left, right);
        }
        Release(right);
        Release(left);
        return target;
    }

    // Evaluates every argument before staging any, so a nested call cannot
    // overwrite the window, then moves them into registers 1 to n.
    private void StageArguments(ImmutableArray<IrExpression> arguments)
    {
        var values = arguments.Select(Value).ToArray();
        for (var index = 0; index < values.Length; index++)
            code.EmitMove(new Register((uint)index + 1), values[index]);
        for (var index = values.Length - 1; index >= 0; index--)
            Release(values[index]);
    }

    private Register? TakeResult(IrType type)
    {
        if (type == IrType.Void)
            return null;
        var target = Acquire(type);
        code.EmitMove(target, new Register(0));
        return target;
    }

    // ---- registers and slots ------------------------------------------------

    private Register Acquire(IrType type)
    {
        if (free.TryGetValue(type, out var slots) && slots.Count > 0)
        {
            var index = slots.Min;
            slots.Remove(index);
            return new Register((uint)(window + index));
        }
        temporaries.Add(type);
        return new Register((uint)(window + temporaries.Count - 1));
    }

    // A register that several paths write. The allocator takes what one register holds from block to
    // block as one value, so nothing else may use it.
    private Register AcquireForPaths(IrType type)
    {
        if (!AllocatorDropsInstructions)
            return Acquire(type);
        temporaries.Add(type);
        writtenByPaths.Add(temporaries.Count - 1);
        return new Register((uint)(window + temporaries.Count - 1));
    }

    private readonly HashSet<int> writtenByPaths = [];

    private void Release(Register? register)
    {
        if (register is not { } value || value.Value < window)
            return;
        var index = (int)value.Value - window;
        if (writtenByPaths.Contains(index))
            return;
        var type = temporaries[index];
        if (!free.TryGetValue(type, out var slots))
            free[type] = slots = [];
        slots.Add(index);
    }

    private ValueSlotDescriptor RegisterSlot(IrType type) =>
        type == Witness ? context.WitnessSlot
        : context.Slot(type);

    private static LocalSlot Slot(IrLocal local) => new((uint)local.Index);

    private static int WidestCall(IEnumerable<IrStatement> statements) =>
        statements.Select(WidestCall).DefaultIfEmpty(0).Max();

    private static int WidestCall(IrStatement statement) => statement switch
    {
        IrStatement.Evaluate evaluate => WidestCall(evaluate.Expression),
        IrStatement.Assign assign => WidestCall(assign.Value),
        IrStatement.SetField setField => Math.Max(WidestCall(setField.Target), WidestCall(setField.Value)),
        IrStatement.If @if => Math.Max(WidestCall(@if.Condition), Math.Max(WidestCall(@if.Then), WidestCall(@if.Else))),
        IrStatement.Loop loop => Math.Max(WidestCall(loop.Condition), Math.Max(WidestCall(loop.Body), WidestCall(loop.Step))),
        IrStatement.Return { Value: { } value } => WidestCall(value),
        IrStatement.Throw or IrStatement.Trap or IrStatement.Try => WidestExceptionCall(statement),
        IrStatement.ArraySet arraySet => WidestArraySet(arraySet),
        IrStatement.Labelled or IrStatement.Breakable => WidestControlFlow(statement),
        IrStatement.ShapeSet shapeSet => WidestShapeSet(shapeSet),
        IrStatement.SetForeignField set => Math.Max(WidestCall(set.Target), WidestCall(set.Value)),
        _ => 0
    };

    private static int WidestCall(IrExpression expression) => expression switch
    {
        IrExpression.Unary unary => WidestCall(unary.Operand),
        // In the order EmitExpression dispatches them.
        IrExpression.Binary binary when IsGenericComparison(binary) => WidestGenericCall(binary),
        IrExpression.Binary binary when ComparesAcrossRepresentations(binary) => WidestUnion(binary),
        IrExpression.Binary binary => Math.Max(WidestCall(binary.Left), WidestCall(binary.Right)),
        IrExpression.Logical logical => Math.Max(WidestCall(logical.Left), WidestCall(logical.Right)),
        IrExpression.Conditional conditional => new[] { conditional.Condition, conditional.WhenTrue, conditional.WhenFalse }.Max(WidestCall),
        IrExpression.Call { Callee: IrCallee.Native or IrCallee.Generic or IrCallee.ImportedGeneric } call => Math.Max(call.Arguments.Length, call.Arguments.Select(WidestCall).DefaultIfEmpty(0).Max()),
        IrExpression.Call call => call.Arguments.Select(WidestCall).DefaultIfEmpty(0).Max(),
        IrExpression.Intrinsic { Id: IntrinsicId.F64Remainder } remainder => remainder.Arguments.Max(WidestCall),
        IrExpression.Intrinsic { Id: IntrinsicId.TypeTest or IntrinsicId.Cast,
            Arguments: [IrExpression.TypeWitness { Purpose: RuntimeTypeIdPurpose.ExactType }, var operand] } => WidestCall(operand),
        IrExpression.Intrinsic intrinsic => Math.Max(intrinsic.Arguments.Length, intrinsic.Arguments.Select(WidestCall).DefaultIfEmpty(0).Max()),
        IrExpression.New @new => @new.Arguments.Select(WidestCall).DefaultIfEmpty(0).Max(),
        IrExpression.Closure closure => closure.Captures.Select(WidestCall).DefaultIfEmpty(0).Max(),
        IrExpression.CallValue callValue => callValue.Arguments.Append(callValue.Callee).Select(WidestCall).Max(),
        IrExpression.GetField getField => WidestCall(getField.Target),
        IrExpression.InstanceOf instanceOf => TypeTestWindow(instanceOf.Value),
        IrExpression.Trap => 1,
        IrExpression.Narrow { Target.Kind: IrTypeKind.Task, Value: { Type.Kind: IrTypeKind.Object } held } => Math.Max(2, WidestCall(held)),
        IrExpression.IsNull or IrExpression.IsAbsence or IrExpression.AbsentAs or IrExpression.HasType or IrExpression.TypeOf or IrExpression.Inject or IrExpression.Narrow or IrExpression.Let => WidestUnion(expression),
        IrExpression.SettleTask settle => Math.Max(Math.Max(WidestCall(settle.Task), WidestCall(settle.Capability)),
            settle.Value is null ? 0 : WidestCall(settle.Value)),
        IrExpression.ForwardFault forward => Math.Max(WidestCall(forward.Task), WidestCall(forward.Capability)),
        IrExpression.ClaimTask claim => Math.Max(WidestCall(claim.Task), WidestCall(claim.Capability)),
        IrExpression.StartTask start => WidestCall(start.Worker),
        IrExpression.Await awaiting => Math.Max(1, WidestCall(awaiting.Task)),
        IrExpression.AwaitAny any => Math.Max(1, WidestCall(any.Value)),
        IrExpression.FindTaskView find => WidestCall(find.Task),
        IrExpression.NewTaskView create => WidestCall(create.Task),
        IrExpression.WeakKey weak => Math.Max(2, Math.Max(WidestCall(weak.Table), WidestCall(weak.Key))),   // TYPE_TEST and the table's lookup take two
        IrExpression.SetTaskCompletion set => Math.Max(WidestCall(set.Task), WidestCall(set.Completion)),
        IrExpression.SetTaskResult set => Math.Max(WidestCall(set.Task), WidestCall(set.Value)),
        IrExpression.Suspend suspend => Math.Max(1, WidestCall(suspend.Value)),
        IrExpression.NewGeneric or IrExpression.GenericClosure or IrExpression.InstanceOfGeneric or IrExpression.Reinterpret => WidestGenericCall(expression),
        IrExpression.ArrayOperation array => Math.Max(ArrayWindow(array), array.Operands.Select(WidestCall).DefaultIfEmpty(0).Max()),
        IrExpression.StringOperation text => Math.Max(StringWindow(text), text.Operands.Select(WidestCall).DefaultIfEmpty(0).Max()),
        IrExpression.Sequence sequence => WidestSequence(sequence),
        IrExpression.ToShape or IrExpression.ShapeGet or IrExpression.ShapeCall => WidestShape(expression),
        IrExpression.SameValueHash hash => Math.Max(2, WidestCall(hash.Value)),   // @hash_builtin, TYPE_TEST and CAST take two
        IrExpression.NewForeign or IrExpression.InitializeForeign or IrExpression.GetForeignField or IrExpression.CheckedInt32 or IrExpression.Int32ToNumber or
            IrExpression.Present => WidestForeign(expression),
        IrExpression.MakeInterface makeInterface => WidestCall(makeInterface.Value),
        IrExpression.ScalarConstant or IrExpression.ScalarBinary or IrExpression.Convert or
            IrExpression.AllocateArray => WidestScalar(expression),   // FunctionEmitter.Scalars.cs
        IrExpression.InitializeObject initialize => WidestInitializeObject(initialize),   // FunctionEmitter.Records.cs
        _ => 0
    };
}
