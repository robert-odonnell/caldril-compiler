using System.Collections.Immutable;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;
using static Caldril.Backend.Tests.BackendSmokeTests;

namespace Caldril.Backend.Tests;

// The two absent values (IrAbsence) and the tests over them: undefined is the handle 0 and null
// the handle 4 (VM-VAL-003(1)).
public sealed class AbsenceEmissionTests
{
    private static readonly IrType Maybe = IrType.String.OrNull();
    private static readonly IrLocal Value = new(0, "value", Maybe);

    private static List<Instruction> Emit(IrExpression answer)
    {
        var function = new IrFunction("test", IrFunctionKind.Free, null, 1, [Value], IrType.Boolean, [Return(answer)]);
        var program = new ExecutableProgram(new ModuleIdentity("absence"), [], [], [function], []) { SourceNames = ["test.caldril"] };
        return Instructions.Of(ModuleEmitter.Emit(program).Functions[0].Body.Code);
    }

    // spec: VM-VER-007(5)
    [Fact]
    public void EitherAbsentValueIsOneInstruction()
    {
        var code = Emit(new IrExpression.IsNull(new IrExpression.Local(Value)));
        Assert.Single(code, static row => row.OpCode == OpCode.IsAbsent);
        Assert.DoesNotContain(code, static row => row.OpCode is OpCode.I32Const or OpCode.I32Equal);
    }

    // spec: VM-VER-015(2)
    [Theory]
    [InlineData(IrAbsence.Undefined, 0)]
    [InlineData(IrAbsence.Null, 4)]
    public void OneAbsentValueIsComparedWithItsHandle(IrAbsence which, long handle)
    {
        var code = Emit(new IrExpression.IsAbsence(new IrExpression.Local(Value), which));
        Assert.Equal(handle, Assert.Single(code, static row => row.OpCode == OpCode.I32Const).Operands[1]);
        Assert.Single(code, static row => row.OpCode == OpCode.I32Equal);
        Assert.DoesNotContain(code, static row => row.OpCode == OpCode.IsAbsent);
    }

    // Each test on undefined, on null and on a present value.
    [Fact]
    public async Task EachTestTellsTheAbsentValuesApart()
    {
        var std = await Toolchain.StandardLibraryAsync();
        IrExpression[] values = [new IrExpression.Null(Maybe), new IrExpression.Null(Maybe, IrAbsence.Null), new IrExpression.Inject(Text(""), Maybe)];
        var body = ImmutableArray.CreateBuilder<IrStatement>();
        foreach (var value in values)
        {
            body.Add(new IrStatement.Assign(Value, value));
            foreach (var test in new IrExpression[] { new IrExpression.IsNull(new IrExpression.Local(Value)),
                new IrExpression.IsAbsence(new IrExpression.Local(Value), IrAbsence.Undefined), new IrExpression.IsAbsence(new IrExpression.Local(Value), IrAbsence.Null) })
                body.Add(Do(Print(std, new IrExpression.Conditional(test, Text("yes"), Text("no")))));
        }
        var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [Value], IrType.ExitCode, body.ToImmutable());
        var run = await Toolchain.RunImageAsync(ModuleEmitter.Emit(Program(std, [], [main], [])));
        Assert.Equal("", run.StandardError);
        Assert.Equal("yes yes no yes no yes no no no", string.Join(' ', run.StandardOutput.Split((char[])['\n', '\r'], StringSplitOptions.RemoveEmptyEntries)));
    }
}
