using System.Buffers.Binary;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;
using static Caldril.Backend.Tests.BackendSmokeTests;

namespace Caldril.Backend.Tests;

// The backend's traps are true hard traps (VM-TRAP-002,
// VM-TRAP-013): unconditional traps lower to
// @trap_set_message and @trap_raise, not to a THROW of the code.
//
// A TypeScript catch catches only the error code, so the difference shows
// only to a handler of another language: a Caldril caller's `catch (NullDeref)`,
// or a Caldril `finally`, which runs for any throw (VM-TRAP-005(2)). The new
// backend cannot call into Caldril source with a handler around the call yet, so
// these tests give the emitted function the handler tables a Caldril compiler
// would: a region over the trap whose handler resumes at the function's
// normal return. The hard trap passes them by; a THROW in the same place (the
// control, an error under a catch of the error code) is caught there. The old
// compiler's CodePointAndTrapRaiseClauseConformanceTests show the same from
// Caldril source, a THROW of NullDeref included.
public sealed class HardTrapTests
{
    // spec: VM-TRAP-013(1)
    [Fact]
    public async Task ATrapLowersToTrapRaiseAndNeverToAThrowOfItsCode()
    {
        var std = await Toolchain.StandardLibraryAsync();
        var image = ModuleEmitter.Emit(Program(std, [], [
            Entry(CallTo(1)),
            Function("callee",
                new IrStatement.Trap(TrapCode.NullDeref, "value was null"),
                new IrStatement.Evaluate(new IrExpression.Conditional(new IrExpression.Boolean(false), new IrExpression.Number(1),
                    new IrExpression.Trap(IrType.Number, TrapCode.TypeMismatch, "value is not a Circle")))),
        ], []));

        var callee = FunctionContaining(image, IntrinsicId.TrapRaise);
        var instructions = Decode(callee.Body).ToArray();
        Assert.Single(instructions, static i => i.OpCode == OpCode.CallIntrinsic && i.First == (ushort)IntrinsicId.TrapRaise);
        Assert.Single(instructions, static i => i.OpCode == OpCode.CallIntrinsic && i.First == (ushort)IntrinsicId.TrapSetMessage);
        Assert.Single(instructions, static i => i.OpCode == OpCode.Guard);
        Assert.Contains(image.Sites, static site => site.Unpositioned && site.Code == TrapCode.TypeMismatch);
        Assert.DoesNotContain(instructions, static i => i.OpCode == OpCode.Throw);
    }

    // A catch of the trap's own code, as a Caldril caller's `catch (NullDeref)`
    // would have it, does not catch the trap; the run ends with the trap's
    // code and message. The control: the same patched catch, of the error
    // code, catches a THROW of it in the same place.
    // spec: VM-TRAP-002(6), VM-TRAP-013(2)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARillCatchOfTheTrapsCodeDoesNotCatchIt(bool trap)
    {
        var run = await RunGuardedAsync(trap, ExceptionHandlerKind.Catch);
        if (trap)
        {
            Assert.Equal(1, run.ExitCode);
            Assert.Equal("calling\n", run.StandardOutput);
            Assert.StartsWith("trap NullDeref: value was null", run.StandardError);
        }
        else
        {
            Assert.True(run.ExitCode == 0, run.StandardError);
            Assert.Equal("calling\nreturned\n", run.StandardOutput);
        }
    }

    // A finally region, as a Caldril `finally` has it, runs for a throw (the
    // control) and not for the trap.
    // spec: VM-TRAP-002(6), VM-TRAP-013(2)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARillFinallyDoesNotRunForIt(bool trap)
    {
        var run = await RunGuardedAsync(trap, ExceptionHandlerKind.Finally);
        if (trap)
        {
            Assert.Equal(1, run.ExitCode);
            Assert.Equal("calling\n", run.StandardOutput);
            Assert.StartsWith("trap NullDeref: value was null", run.StandardError);
        }
        else
        {
            Assert.True(run.ExitCode == 0, run.StandardError);
            Assert.Equal("calling\nreturned\n", run.StandardOutput);
        }
    }

    // main prints "calling", calls callee, then prints "returned". callee
    // raises NullDeref by the backend's trap inside a region whose handler is
    // its normal return: a catch of NullDeref, or a finally. The control
    // raises an error (a THROW) in the same place instead, under a catch of
    // the error code or the same finally, and the handler resumes there.
    private static async Task<ToolRun> RunGuardedAsync(bool trap, ExceptionHandlerKind kind, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var std = await Toolchain.StandardLibraryAsync();
        IrStatement raise = trap
            ? new IrStatement.Trap(TrapCode.NullDeref, "value was null")
            : new IrStatement.Throw(new IrExpression.String("value was null"));
        var image = ModuleEmitter.Emit(Program(std, [], [
            Entry(new IrStatement.Evaluate(Print(std, new IrExpression.String("calling"))), CallTo(1),
                new IrStatement.Evaluate(Print(std, new IrExpression.String("returned")))),
            // Give the patched handler a reachable return even when raise is a terminal THROW.
            Function("callee", IrCode.If(IrCode.True, raise)),
        ], []));
        var index = image.Functions.IndexOf(image.Functions.Single(f => f.Identity.Name == "callee"));
        var body = image.Functions[index].Body;
        var instructions = Decode(body).ToArray();
        Assert.Equal(trap, instructions.Any(static i => i.OpCode == OpCode.Guard));
        // The default return, I32_CONST then RET, ends the function; the
        // region covers everything before it.
        var resume = instructions[^2].Offset;
        // The control's THROW is the program's error code, ERROR_CODES entry 0.
        var code = trap ? CodeOperand.Catalogue(TrapCode.NullDeref) : CodeOperand.ErrorCode(new ErrorCodeIndex(0));
        var region = new TryRegion(new InstructionOffset(0), new InstructionOffset(resume), new TableRange(0, 1));
        var handler = new ExceptionHandler(kind, new InstructionOffset(resume), kind == ExceptionHandlerKind.Catch ? code : null);
        body = body with { TryRegions = [region], Handlers = [handler] };
        image = image with { Functions = image.Functions.SetItem(index, image.Functions[index] with { Body = body }) };
        return await Toolchain.RunImageAsync(image, test, expectedTrap: trap ? "NullDeref" : null);
    }

    private static IrFunction Entry(params IrStatement[] body) =>
        new("main", IrFunctionKind.Free, null, 0, [], IrType.ExitCode, [.. body]);

    private static IrFunction Function(string name, params IrStatement[] body) =>
        new(name, IrFunctionKind.Free, null, 0, [], IrType.Void, [.. body]);

    private static IrStatement.Evaluate CallTo(int function) =>
        new IrStatement.Evaluate(new IrExpression.Call(new IrCallee.Function(function), [], IrType.Void));

    private static CompiledFunction FunctionContaining(ModuleImage image, IntrinsicId intrinsic) =>
        image.Functions.Single(function => Decode(function.Body).Any(i => i.OpCode == OpCode.CallIntrinsic && i.First == (ushort)intrinsic));

    private readonly record struct Instruction(uint Offset, OpCode OpCode, ushort First);

    // Each instruction's opcode and, for CALL_INTRINSIC and THROW, its first
    // u16 operand (the intrinsic or the trap code).
    private static IEnumerable<Instruction> Decode(FunctionBodyImage body)
    {
        foreach (var offset in BytecodeVerifier.InstructionStarts(body.Code))
        {
            var at = (int)offset.Value;
            var opCode = (OpCode)body.Code[at];
            var first = opCode is OpCode.CallIntrinsic or OpCode.Throw
                ? BinaryPrimitives.ReadUInt16LittleEndian(body.Code.AsSpan(at + 1, 2))
                : (ushort)0;
            yield return new Instruction(offset.Value, opCode, first);
        }
    }
}
