using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.Backend.Emission;

// Throw, try, catch, finally and traps (engineering/typescript-evolution/
// phase-3/07-exceptions.html).
//
// An error is a VM exception of the program's own error code (ModuleEmitterContext.ErrorCode) carrying a message and, when the code has a
// payload class, the error object (VM-TRAP-003, VM-TRAP-012): THROW, after
// @trap_set_message and @trap_set_payload. Every handler this backend emits
// is a Catch of that code, the catch's and the finally's alike, so nothing
// else a program raises (a failed assertion, another module's code,
// the VM's hard traps) runs any of its handlers.
//
// A trap is a hard trap (VM-TRAP-002, VM-TRAP-013):
// @trap_set_message, then @trap_raise(code). No handler of any frame sees
// it, a Caldril catch of its code and a Caldril finally included, and it ends the
// run from any fiber.
//
// A try statement lays out as
//
//     [catch region and finally region open]  body
//     [catch region closes]                   br normal
//     catch handler:   binding = message;     catch body;   br normal
//     [finally region closes]
//     finally handler: finally body;          rethrow_handler (finally handler)
//     normal:          finally body
//
// The catch region covers the body; the finally region covers the body and
// the catch. A finally of the Handler kind is entered by the VM's Finally handler instead, and ends
// with END_FINALLY, which continues the error outward; a copy of it run on a
// normal exit is bracketed by ENTER_FINALLY and END_FINALLY unless it runs
// inside another finally body, as the old compiler's (CleanupPlan) are. A Break, Continue or Return that leaves a try with a finally
// runs a copy of the finally body inline, with every region it leaves
// suspended around the copy, so a copy is never protected by the try it
// belongs to. The finally body therefore appears once per exit, as in the old
// compiler (CleanupPlan), and no ENTER_FINALLY state is ever left behind.
internal sealed partial class FunctionEmitter
{
    // The try statements and finally bodies being emitted, outermost first. A
    // finally copy runs with this list cut back to its own try's context.
    private List<ExceptionScope> scopes = [];

    // Every catch-handled region, in the order the VM ranks equal ranges:
    // a try's own regions after those of the tries nested in it, and its
    // catch region before its finally region (VM-TRAP-004(2)).
    private readonly List<Protection> protections = [];

    // How many finally bodies are being emitted around the current code.
    private int finallyDepth;

    private void EmitThrow(IrStatement.Throw @throw)
    {
        RequireString(@throw.Message.Type, "A thrown message");
        Register? payload = null;
        if (context.ErrorPayloadClass is { } payloadClass)
        {
            if (@throw.Payload is not { } thrown)
                throw new NotSupportedException("An error of this program carries its error object: a throw needs a payload.");
            RequirePayload(thrown.Type, payloadClass, "A thrown payload");
            payload = Value(thrown);
        }
        else if (@throw.Payload is not null)
        {
            throw new NotSupportedException("This program's error code has no payload class: a throw carries no payload.");
        }
        var message = Value(@throw.Message);
        EmitRaise(message, payload);
    }

    // A payload is an instance of the code's payload class, or of a class
    // derived from it (the VM checks which at the THROW, VM-TRAP-015), or the
    // object carrier, which the VM checks the same way.
    private void RequirePayload(IrType type, int payloadClass, string what)
    {
        if (type.IsNullable || type.Kind is not (IrTypeKind.Class or IrTypeKind.Object))
            throw new NotSupportedException($"{what} must be a non-null instance of class {payloadClass}, not {type}.");
        if (type.Kind == IrTypeKind.Class && !DerivesFrom(type.Class, payloadClass))
            throw new NotSupportedException($"{what} must be an instance of class {payloadClass}, not of class {type.Class}.");
    }

    private bool DerivesFrom(int @class, int @base)
    {
        for (int? current = @class; current is { } index; current = program.Classes[index].Base)
        {
            if (index == @base)
                return true;
        }
        return false;
    }

    private void EmitRethrow(IrStatement.Rethrow rethrow)
    {
        var scope = scopes.OfType<TryScope>().LastOrDefault(scope =>
                scope.InCatch && scope.Binding is { } binding && binding.Index == rethrow.Caught.Index) ??
            throw new NotSupportedException(
                $"A rethrow of '{rethrow.Caught.Name}' must be inside the catch that binds it.");
        // The error that handler caught, even after a nested catch caught
        // another (VM-TRAP-007(2)).
        code.EmitRethrowHandler(scope.CatchHandler);
    }

    // A catalog code's throw (CMP-IR-027). The message is the one @trap_set_message left pending.
    private void EmitThrowCode(IrStatement.ThrowCode @throw)
    {
        if (@throw.Code is not IrExceptionCode.Catalog { Code: var thrown } || !IsThrowableCatalogCode(thrown))
            throw new NotSupportedException($"A catalog code thrown is not None or ProgramCode: {@throw.Code}.");
        code.EmitThrow(CodeOperand.Catalogue(thrown));
    }

    internal static bool IsThrowableCatalogCode(TrapCode trapCode) =>
        CodeOperand.IsThrowable(trapCode);

    // A hard trap with the message as its reason (VM-TRAP-013): the message
    // is attached first (VM-TRAP-012(2)), and @trap_raise consumes it.
    // Control never comes back, so nothing after it runs.
    private void EmitTrap(TrapCode trapCode, string message)
    {
        if (trapCode == TrapCode.AssertFail || !CodeOperand.IsThrowable(trapCode))
            throw new NotSupportedException($"A trap cannot raise {trapCode}: it must be a catalog code other than None, AssertFail (Caldril's assert) and ProgramCode.");
        // spec: VM-EXEC-005. The message is already the complete argument
        // of this non-returning sequence. Nothing else needs its register.
        code.EmitStringConst(new Register(1), context.Builder.InternString(message));
        code.EmitCallIntrinsic(IntrinsicId.TrapSetMessage, new CallFrameOperands(new Register(1), 1));
        code.EmitI32Const(new Register(1), (int)trapCode);
        code.EmitCallIntrinsic(IntrinsicId.TrapRaise, new CallFrameOperands(new Register(1), 1));
    }

    private Register? EmitTrapExpression(IrExpression.Trap trap)
    {
        EmitTrap(trap.Code, trap.Message);
        // Never written: control does not come back from the trap.
        return trap.Type == IrType.Void ? null : Acquire(trap.Type);
    }

    // Attaches the message and the payload to the next throw, then throws the
    // program's error code (VM-TRAP-012(2)). r1 is a call
    // register, a Handle slot, which the VM verifier accepts for a payload.
    private void EmitRaise(Register message, Register? payload)
    {
        code.EmitMove(new Register(1), message);
        Release(message);
        code.EmitCallIntrinsic(IntrinsicId.TrapSetMessage, new CallFrameOperands(new Register(1), 1));
        if (payload is { } value)
        {
            code.EmitMove(new Register(1), value);
            Release(value);
            code.EmitCallIntrinsic(IntrinsicId.TrapSetPayload, new CallFrameOperands(new Register(1), 1));
        }
        code.EmitThrow(context.ErrorCode);
    }

    private void EmitTry(IrStatement.Try @try)
    {
        if (@try.Catch is null && @try.Finally is null)
            throw new NotSupportedException("A try needs a catch, a finally, or both.");
        if (!Enum.IsDefined(@try.FinallyKind))
            throw new NotSupportedException($"The finally kind {@try.FinallyKind} is not one the backend knows.");
        if (@try.Catch?.Message is { } message)
            RequireString(message.Type, "A catch binding");
        if (@try.Catch?.Payload is { } caught)
        {
            if (context.ErrorPayloadClass is not { } payloadClass)
                throw new NotSupportedException("This program's error code has no payload class: a catch binds no payload.");
            // The code's contract makes the payload a non-null instance of the
            // payload class (VM-TRAP-015): a catch may bind it as that class or
            // as the object carrier.
            if (caught.Type.IsNullable || !(caught.Type == IrType.Of(payloadClass) || caught.Type.Kind == IrTypeKind.Object))
                throw new NotSupportedException($"A caught payload is bound as class {payloadClass} or the object carrier, not {caught.Type}.");
        }

        var scope = new TryScope(loops.Count, @try.Finally, @try.FinallyKind, @try.Catch?.Message ?? @try.Catch?.Payload,
            @try.Catch is null ? default : code.CreateLabel());
        if (@try.Catch is not null)
            scope.CatchRegion = new Protection(ExceptionHandlerKind.Catch, scope.CatchHandler);
        if (@try.Finally is not null)
            scope.FinallyRegion = @try.FinallyKind == IrFinallyKind.Handler
                ? new Protection(ExceptionHandlerKind.Finally, code.CreateLabel())
                : new Protection(ExceptionHandlerKind.Catch, code.CreateLabel());
        var normal = code.CreateLabel();

        scopes.Add(scope);
        Open(scope.CatchRegion);
        Open(scope.FinallyRegion);
        EmitBlock(@try.Body);
        Close(scope.CatchRegion);
        code.EmitBranch(normal);
        if (@try.Catch is { } @catch)
        {
            scope.InCatch = true;
            code.MarkLabel(scope.CatchHandler);
            if (@catch.Message is { } binding)
                EmitCaughtMessage(binding);
            if (@catch.Payload is { } caughtPayload)
                EmitCaughtPayload(caughtPayload);
            EmitBlock(@catch.Body);
            code.EmitBranch(normal);
            scope.InCatch = false;
        }
        Close(scope.FinallyRegion);
        scopes.RemoveAt(scopes.Count - 1);

        if (@try.Finally is { } finallyBody)
        {
            // An error leaving the body or the catch: run the finally, then
            // let the same error continue outward from here.
            code.MarkLabel(scope.FinallyRegion!.Handler);
            if (@try.FinallyKind == IrFinallyKind.Handler)
            {
                // The VM takes a Finally handler's pc as the boundary of the finally it enters, and
                // abandons that finally when a later match is in a region containing the boundary
                // (VM-TRAP-006(2)). A try at the very start of the body would contain it, so its catch
                // or finally would abandon this one, and END_FINALLY would trap. The entry is a branch
                // of its own, as the MIR back half's handler block is.
                var entered = code.CreateLabel();
                code.EmitBranch(entered);
                code.MarkLabel(entered);
            }
            EmitFinallyBody(finallyBody);
            if (@try.FinallyKind == IrFinallyKind.Handler)
                code.EmitEndFinally();
            else
                code.EmitRethrowHandler(scope.FinallyRegion.Handler);
        }
        code.MarkLabel(normal);
        if (@try.Finally is { } completed)
            EmitFinallyCopy(completed, @try.FinallyKind);

        if (scope.CatchRegion is { } catchRegion)
            protections.Add(catchRegion);
        if (scope.FinallyRegion is { } finallyRegion)
            protections.Add(finallyRegion);
    }

    // A finally run where its try completes or is left by a jump. The Handler kind runs it
    // bracketed by ENTER_FINALLY and END_FINALLY, as a finally the VM entered, unless it is already
    // inside a finally body (the old compiler's rule, CleanupPlan).
    private void EmitFinallyCopy(ImmutableArray<IrStatement> body, IrFinallyKind kind)
    {
        if (kind != IrFinallyKind.Handler || finallyDepth != 0)
        {
            EmitFinallyBody(body);
            return;
        }
        var resume = code.CreateLabel();
        code.EmitEnterFinally(resume);
        EmitFinallyBody(body);
        code.EmitEndFinally();
        code.MarkLabel(resume);
    }

    // The caught error's message, or "" when it carries none (VM-TRAP-012(3)).
    private void EmitCaughtMessage(IrLocal binding)
    {
        code.EmitCallIntrinsic(IntrinsicId.TrapMessage, new CallFrameOperands(new Register(1), 0));
        var message = Acquire(IrType.String);
        code.EmitMove(message, new Register(0));
        var none = Acquire(IrType.String);
        code.EmitI32Const(none, 0);
        var absent = Acquire(IrType.Boolean);
        code.EmitBinary(OpCode.I32Equal, absent, message, none);
        var present = code.CreateLabel();
        code.EmitBranchFalse(absent, present);
        code.EmitStringConst(message, context.Builder.InternString(""));
        code.MarkLabel(present);
        code.EmitStoreLocal(Slot(binding), message);
        Release(absent);
        Release(none);
        Release(message);
    }

    // The caught error object (VM-TRAP-012(3)).
    private void EmitCaughtPayload(IrLocal binding)
    {
        code.EmitCallIntrinsic(IntrinsicId.TrapPayload, new CallFrameOperands(new Register(1), 0));
        var payload = Acquire(binding.Type);
        code.EmitMove(payload, new Register(0));
        code.EmitStoreLocal(Slot(binding), payload);
        Release(payload);
    }

    private void EmitFinallyBody(ImmutableArray<IrStatement> body)
    {
        scopes.Add(new FinallyScope(loops.Count));
        finallyDepth++;
        EmitBlock(body);
        finallyDepth--;
        scopes.RemoveAt(scopes.Count - 1);
    }

    // Before a Break or Continue to the loop at depth `loop` (its index in
    // the loop stack), or a Return (`loop` -1), jumps: runs the finally of
    // every try the jump leaves, innermost first. The returned scope resumes,
    // after the jump, the regions suspended around those copies.
    private ExitScope Leave(int loop)
    {
        var first = scopes.FindIndex(scope => scope.Loops > loop);
        if (first < 0)
            return default;
        if (scopes.Skip(first).Any(static scope => scope is FinallyScope))
            throw new NotSupportedException(
                "A break, continue or return cannot leave a finally body: it would override the completion that ran it.");
        if (!scopes.Skip(first).Any(static scope => scope is TryScope { Finally: not null }))
            return default;

        var suspended = new List<Protection>();
        for (var index = scopes.Count - 1; index >= first; index--)
        {
            var scope = (TryScope)scopes[index];
            foreach (var region in new[] { scope.CatchRegion, scope.FinallyRegion })
            {
                if (region is { IsOpen: true })
                {
                    Close(region);
                    suspended.Add(region);
                }
            }
            if (scope.Finally is { } body)
            {
                var all = scopes;
                scopes = [.. all.Take(index)];
                EmitFinallyCopy(body, scope.FinallyKind);
                scopes = all;
            }
        }
        return new ExitScope(this, suspended);
    }

    private void Open(Protection? region)
    {
        if (region is null)
            return;
        var start = code.CreateLabel();
        code.MarkLabel(start);
        region.Start = start;
    }

    private void Close(Protection? region)
    {
        if (region?.Start is not { } start)
            return;
        var end = code.CreateLabel();
        code.MarkLabel(end);
        region.Ranges.Add((start, end));
        region.Start = null;
    }

    // The function's try regions and handlers: one Catch handler per region,
    // and one try region per run of code it protects. Empty runs are dropped.
    private (ImmutableArray<TryRegion> Regions, ImmutableArray<ExceptionHandler> Handlers) ExceptionTables(AssembledBytecode assembled)
    {
        if (scopes.Count != 0 || protections.Any(static region => region.IsOpen))
            throw new InvalidOperationException("A try region was left open.");
        var handlers = ImmutableArray.CreateBuilder<ExceptionHandler>();
        var regions = ImmutableArray.CreateBuilder<TryRegion>();
        foreach (var region in protections)
        {
            var handler = (uint)handlers.Count;
            handlers.Add(new ExceptionHandler(region.Kind, assembled.OffsetOf(region.Handler),
                region.Kind == ExceptionHandlerKind.Finally ? null : context.ErrorCode));
            foreach (var (start, end) in region.Ranges)
            {
                var from = assembled.OffsetOf(start);
                var to = assembled.OffsetOf(end);
                if (from.Value < to.Value)
                    regions.Add(new TryRegion(from, to, new TableRange(handler, 1)));
            }
        }
        return (regions.ToImmutable(), handlers.ToImmutable());
    }

    // Each run of protected instructions, and the handler an error raised in it enters.
    private List<RegisterAllocation.ProtectedRun> ProtectedCode() =>
        [.. from region in protections
            from range in region.Ranges
            select new RegisterAllocation.ProtectedRun(code.InstructionIndexOf(range.Start), code.InstructionIndexOf(range.End),
                code.InstructionIndexOf(region.Handler))];

    private static void RequireString(IrType type, string what)
    {
        if (type != IrType.String)
            throw new NotSupportedException($"{what} must be a String, not {type.Kind}.");
    }

    private static int WidestExceptionCall(IrStatement statement) => statement switch
    {
        // @trap_set_message takes its message in r1, @trap_set_payload its
        // payload, and @trap_raise its code.
        IrStatement.Throw @throw => Math.Max(1, Math.Max(WidestCall(@throw.Message),
            @throw.Payload is { } payload ? WidestCall(payload) : 0)),
        IrStatement.Trap => 1,
        IrStatement.Try @try => Math.Max(WidestCall(@try.Body), Math.Max(
            @try.Catch is { } @catch ? WidestCall(@catch.Body) : 0,
            @try.Finally is { } body ? WidestCall(body) : 0)),
        _ => 0
    };

    // Loops is the loop stack's depth where the scope begins: a jump to a
    // loop at a smaller depth leaves the scope.
    private abstract class ExceptionScope(int loops)
    {
        public int Loops { get; } = loops;
    }

    private sealed class TryScope(int loops, ImmutableArray<IrStatement>? @finally, IrFinallyKind finallyKind, IrLocal? binding,
        LabelId catchHandler)
        : ExceptionScope(loops)
    {
        public ImmutableArray<IrStatement>? Finally { get; } = @finally;

        public IrFinallyKind FinallyKind { get; } = finallyKind;

        public IrLocal? Binding { get; } = binding;

        public LabelId CatchHandler { get; } = catchHandler;

        public Protection? CatchRegion { get; set; }

        public Protection? FinallyRegion { get; set; }

        // Whether the catch body is being emitted, where a Rethrow of the
        // binding is valid.
        public bool InCatch { get; set; }
    }

    private sealed class FinallyScope(int loops) : ExceptionScope(loops);

    // Code protected by one handler, as runs between pairs of labels: a Catch of the program's own
    // code, or a Finally handler.
    private sealed class Protection(ExceptionHandlerKind kind, LabelId handler)
    {
        public ExceptionHandlerKind Kind { get; } = kind;

        public LabelId Handler { get; } = handler;

        public LabelId? Start { get; set; }

        public bool IsOpen => Start is not null;

        public List<(LabelId Start, LabelId End)> Ranges { get; } = [];
    }

    private readonly struct ExitScope(FunctionEmitter emitter, List<Protection>? suspended) : IDisposable
    {
        public void Dispose()
        {
            if (suspended is null)
                return;
            foreach (var region in suspended)
                emitter.Open(region);
        }
    }
}
