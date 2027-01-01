using System.Collections.Immutable;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Backend.Links;
using Caldril.Backend.Verification;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;
using static Caldril.Backend.Tests.BackendSmokeTests;

namespace Caldril.Backend.Tests;

// The program's error code, the throw of a catalog code, and the VM's Finally handler
// (Ir/Exceptions.cs; CMP-IR-026, CMP-IR-027), built in IR.
public sealed class CodedHandlerTests
{
    // A finally of the Handler kind runs for the program's own error and for a catalog code, which the
    // catch around it does not catch. A break and a return leave such a finally through a copy
    // bracketed by ENTER_FINALLY and END_FINALLY.
    // spec: CMP-IR-026(1)
    // spec: CMP-IR-026(3)
    // spec: CMP-IR-027(1)
    // spec: CMP-IR-027(4)
    [Fact]
    public async Task TheFinallyHandlerRunsForEveryCodeAndACatchSeesOnlyItsOwn()
    {
        var std = await Toolchain.StandardLibraryAsync();
        var image = ModuleEmitter.Emit(Build(std));

        var code = Assert.IsType<ErrorCodeEntry.Definition>(Assert.Single(image.ErrorCodes));
        Assert.Equal("Failure", code.Identity.Name);
        Assert.True(code.IsExported);
        Assert.Contains(image.Functions[2].Body.Handlers, static handler => handler.Kind == ExceptionHandlerKind.Finally);
        Assert.Contains(OpCode.EnterFinally, Decode(image.Functions[1].Body));

        var run = await Toolchain.RunImageAsync(image);
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains("DivByZero", run.StandardError, StringComparison.Ordinal);
        Assert.Equal("b\nr\nf\nc\nf\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // spec: CMP-IR-026(1)
    // spec: CMP-IR-027(1)
    [Fact]
    public void AMalformedErrorCodeAndThrowAreRefused()
    {
        Refused(new([], "Failure", 0), IrRules.ErrorCodes, 1, "not a closed class of the program");
        Refused(new([], "Failure", null) { Declare = true, Provider = new ModuleIdentity("other") }, IrRules.ErrorCodes, 1, "another module defines it");
        Refused(new([], "Failure", null), IrRules.CodedHandlers, 1, "other than None and ProgramCode",
            new IrStatement.ThrowCode(new IrExceptionCode.Catalog(TrapCode.ProgramCode)));
    }

    private static void Refused(IrErrorCode code, string rule, int clause, string message, params IrStatement[] body)
    {
        var program = new ExecutableProgram(new ModuleIdentity("program"), [], [], [Function("main", IrType.ExitCode, body)], [])
        {
            ErrorCode = code,
        };
        var result = IrVerifier.Verify(program);
        Assert.Contains(result.Errors, error => error.Rule == IrRules.Clause(rule, clause) && error.Message.Contains(message, StringComparison.Ordinal));
    }

    private static ExecutableProgram Build(LinkedModule std)
    {
        IrStatement Say(string text) => new IrStatement.Evaluate(Print(std, new IrExpression.String(text)));
        IrStatement Call(int function) =>
            new IrStatement.Evaluate(new IrExpression.Call(new IrCallee.Function(function), [], IrType.Void));
        IrStatement Finally(IrStatement body, string text) =>
            new IrStatement.Try([body], null, [Say(text)]) { FinallyKind = IrFinallyKind.Handler };
        IrFunction Caught(string name, IrStatement thrown) =>
            Function(name, IrType.Void, new IrStatement.Try([Finally(thrown, "f")], new IrCatch(null, [Say("c")]), null));

        var main = Function("main", IrType.ExitCode, Call(1), Call(2), Call(3));
        var leave = Function("leave", IrType.Void,
            new IrStatement.Loop(new IrExpression.Boolean(true), [Finally(new IrStatement.Break(), "b")], []),
            Finally(new IrStatement.Return(null), "r"));
        var own = Caught("own", new IrStatement.Throw(new IrExpression.String("lost")));
        var catalog = Caught("catalog", new IrStatement.ThrowCode(new IrExceptionCode.Catalog(TrapCode.DivByZero)));
        return Program(std, [], [main, leave, own, catalog], []) with { ErrorCode = new([], "Failure", null) { Declare = true } };
    }

    private static IrFunction Function(string name, IrType result, params IrStatement[] body) =>
        new(name, IrFunctionKind.Free, null, 0, [], result, [.. body]);

    private static IEnumerable<OpCode> Decode(FunctionBodyImage body) =>
        BytecodeVerifier.InstructionStarts(body.Code).Select(offset => (OpCode)body.Code[(int)offset.Value]);
}
