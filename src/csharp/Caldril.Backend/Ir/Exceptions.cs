using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Backend.Ir;

// Exceptions (engineering/typescript-evolution/phase-3/07-exceptions.html).
//
// Two kinds of failure, as the profile's rule has it: bugs trap, bad input
// throws.
//
// - An *error* is catchable. It is a VM exception (VM-TRAP-003) of the
//   program's selected error code (ExecutableProgram.ErrorCode, a module-scoped
//   code: VM-TRAP-014), carrying a message string and, when
//   the program names a payload class, the error object itself
//   (VM-TRAP-012). A catch catches errors of this code and nothing else: not
//   a failed assertion (AssertFail) or another module's codes.
// - A *trap* is a program bug. Nothing a program writes intercepts it: no
//   catch catches it and no finally runs for it, in any language's frame. It
//   is a hard trap (@trap_raise, VM-TRAP-013), as the VM's own
//   are (VM-TRAP-002): it ends the run from any fiber, and the host receives
//   its code and message.
// The module defines Namespace.Name locally when Provider is null and imports it
// otherwise. Its payload is an instance of PayloadClass or a derived class,
// or absent when PayloadClass is null. Its display
// name is the module identity, the namespace and the name joined by '.'.
public sealed record IrErrorCode(ImmutableArray<string> Namespace, string Name, int? PayloadClass)
{
    public Modules.ModuleIdentity? Provider { get; init; }

    // A library can export its code even if no instruction in the library throws it. A declared
    // code is entered in ERROR_CODES before any function is emitted; any other on the first throw
    // or handler that names it (CMP-IR-026).
    public bool Declare { get; init; }

    // A program that names no error class: errors are their messages.
    public static IrErrorCode Default { get; } = new([], "Error", null);
}

public sealed partial record ExecutableProgram
{
    // The program's error code (CMP-IR-026), which it defines or imports: a Throw and a catch name it.
    public IrErrorCode ErrorCode { get; init; } = IrErrorCode.Default;
}

// A code a ThrowCode raises (CMP-IR-027).
public abstract record IrExceptionCode
{
    private IrExceptionCode()
    {
    }

    // A catalog code (VM-TRAP-001): any but None and ProgramCode. Thrown, it is a soft throw: a
    // finally runs for it, unlike a Trap, and no catch of this backend catches it.
    public sealed record Catalog(TrapCode Code) : IrExceptionCode;
}

// How a try's finally is entered when an error leaves its body or a catch
// (CMP-IR-027).
public enum IrFinallyKind : byte
{
    // A catch of the program's own error code, which rethrows the error once the finally has run:
    // the finally runs for no other code (TypeScript's errors are its one code).
    CatchOwnCode,

    // The VM's Finally handler, ended by END_FINALLY: the finally runs for every code that is
    // thrown, catalog and program codes alike, and for isolate cancellation. A copy run on a
    // normal exit is bracketed by ENTER_FINALLY and END_FINALLY, unless it runs inside another
    // finally body.
    Handler,
}

public sealed partial record IrClass
{
    // The namespace of the class's identity in the module, empty for a class of
    // the program's own: a runtime library's classes keep theirs, so that no
    // class of the program can collide with them.
    public ImmutableArray<string> Namespace { get; init; } = [];
}

public abstract partial record IrStatement
{
    // Throws an error whose message is Message, a String, and whose payload
    // is Payload: an instance of the error code's payload class, required
    // when the code has one and refused when it has none (VM-TRAP-015). The
    // payload is evaluated first, then the message; if either fails, nothing
    // is thrown.
    public sealed record Throw(IrExpression Message, IrExpression? Payload = null) : IrStatement;

    // Throws again, unchanged, the error the enclosing catch whose binding (its
    // message local, or its payload local when it binds no message) is Caught
    // caught: its message, and its original raise site for the host's
    // report (VM-TRAP-007, VM-TRAP-008). Valid only lexically inside that
    // catch's body, including inside a try or finally nested in it, and only
    // while the binding is unassigned.
    public sealed record Rethrow(IrLocal Caught) : IrStatement;

    // try { Body } catch (binding) { Catch.Body } finally { Finally }, with a
    // catch, a finally, or both.
    //
    // - An error raised in Body runs the catch. An error raised in the catch
    //   body is not caught again by it, but the finally still runs
    //   (CMP-IR-027(1)).
    // - The finally runs when the try or catch completes normally, when a
    //   Break, Continue or Return leaves it, and when an error leaves it; the
    //   error then continues outward, unless the finally raises another, which
    //   replaces it. A Return's value is evaluated before the finally runs.
    // - The finally does not run for a trap.
    // - A finally body cannot itself be left by Break, Continue or Return
    //   (the backend refuses it): it never overrides the completion that ran
    //   it.
    public sealed record Try(ImmutableArray<IrStatement> Body, IrCatch? Catch, ImmutableArray<IrStatement>? Finally) : IrStatement
    {
        // How the finally is entered when an error leaves the body or a catch.
        public IrFinallyKind FinallyKind { get; init; } = IrFinallyKind.CatchOwnCode;
    }

    // Throws Code, a catalog code, as a soft throw (CMP-IR-027). The message is whatever @trap_set_message left pending (VM-TRAP-012(2)).
    public sealed record ThrowCode(IrExceptionCode Code) : IrStatement;

    // A program bug: a hard trap that ends the run with Code and Message.
    // Code is any catalog code (VM-TRAP-001) other than None, AssertFail
    // (Caldril's assert) and ProgramCode.
    public sealed record Trap(TrapCode Code, string Message) : IrStatement;
}

// A catch clause. Message, when present, is a String local that receives the
// caught error's message ("" when the error carries none). Payload, when
// present, is a local that receives the caught error object, of the payload
// class's type or the object carrier: never null, by the code's contract
// (VM-TRAP-015, @trap_payload).
public sealed record IrCatch(IrLocal? Message, IrLocal? Payload, ImmutableArray<IrStatement> Body)
{
    public IrCatch(IrLocal? Message, ImmutableArray<IrStatement> Body)
        : this(Message, null, Body)
    {
    }
}

public abstract partial record IrExpression
{
    // A trap in expression position: it never produces its value, so it
    // fits any Result type, as in `cond ? value : trap` for a checked `x!`.
    public sealed record Trap(IrType Result, TrapCode Code, string Message) : IrExpression(Result);
}
