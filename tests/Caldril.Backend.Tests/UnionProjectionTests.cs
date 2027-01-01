using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.Backend.Tests;

// spec: VM-VAL-008(3)
public sealed class UnionProjectionTests
{
    private static ExecutableProgram Projection(bool changed, double inputNumber = -0.0)
    {
        var input = new IrLocal(0, "input", IrType.Object);
        var number = new IrExpression.Narrow(Get(input), IrType.Number);
        var result = Cond(new IrExpression.HasType(Get(input), IrType.Number),
            changed ? Add(number, Num(1)) : number, Num(0));
        var project = new IrFunction("project", IrFunctionKind.Free, null, 1, [input], IrType.Number,
            [new IrStatement.Return(result)]);
        var value = new IrExpression.Inject(Num(inputNumber), IrType.Object);
        var call = new IrExpression.Call(new IrCallee.Function(1), [value], IrType.Number);
        var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [], IrType.Number,
            [new IrStatement.Return(call)]);
        return new ExecutableProgram(new ModuleIdentity("projection"), [], [], [main, project], [])
        {
            SourceNames = ["test.ts"],
        };
    }

    [Theory]
    [InlineData(long.MinValue, long.MinValue)]
    [InlineData(0L, 0L)]
    [InlineData(0x7ff8000000000001L, 0x7ff8000000000000L)]
    [InlineData(-1L, 0x7ff8000000000000L)]
    public void AProvenProjectionPreservesTheEmittedConstant(long bits, long expected)
    {
        var body = ModuleEmitter.Emit(Projection(false, BitConverter.Int64BitsToDouble(bits))).Functions[0].Body;
        var code = Instructions.Of(body.Code);
        Assert.DoesNotContain(code, row => row.OpCode is OpCode.CallWindow or OpCode.CallIntrinsic or OpCode.CastNonNull);
        var constant = Assert.Single(code, row => row.OpCode == OpCode.F64Const);
        Assert.Equal(expected, constant.Operands[1]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DebuggingOrChangingThePayloadKeepsTheCall(bool debug)
    {
        var program = Projection(!debug);
        var image = debug ? ModuleEmitter.Compile(program).Image : ModuleEmitter.Emit(program);
        var code = Instructions.Of(image.Functions[0].Body.Code);
        Assert.Contains(code, row => row.OpCode == OpCode.CallWindow);
        Assert.Contains(code, row => row.OpCode == OpCode.CallIntrinsic && row.Operands[0] == (ushort)IntrinsicId.BoxF64);
    }
}
