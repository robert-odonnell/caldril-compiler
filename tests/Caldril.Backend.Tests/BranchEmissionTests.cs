using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;
using static Caldril.Backend.Tests.BackendSmokeTests;

namespace Caldril.Backend.Tests;

public sealed class BranchEmissionTests
{
    private static FunctionBodyImage Emit(params IrStatement[] statements)
    {
        var function = new IrFunction("test", IrFunctionKind.Free, null, 0, [], IrType.Boolean, [.. statements]);
        var program = new ExecutableProgram(new ModuleIdentity("branches"), [], [], [function], [])
        {
            SourceNames = ["test.caldril"],
        };
        return ModuleEmitter.Emit(program).Functions[0].Body;
    }

    // VM-VER-010(4). Compare destinations by instruction index, decoding
    // offsets independently of the assembler's label and block tables.
    private static void Edges(List<Instruction> code, params (OpCode Op, int Destination)[] expected)
    {
        var actual = new List<(OpCode, int)>();
        for (var i = 0; i < code.Count; i++)
        {
            var instruction = code[i];
            if (instruction.OpCode is not (OpCode.Branch or OpCode.BranchFalse or OpCode.BranchTrue or OpCode.EnterFinally or OpCode.RethrowHandler))
                continue;
            var pc = code[i + 1].Offset + instruction.Operands[^1];
            var target = code.FindIndex(row => row.Offset == pc);
            Assert.True(target >= 0, $"Target {pc} of {instruction.OpCode} at {instruction.Offset} is not an instruction.");
            actual.Add((instruction.OpCode, target));
        }
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void OneEmptyArmNeedsOnlyOneBranch()
    {
        Edges(Instructions.Of(Emit(If(True, Return(True))).Code), (OpCode.BranchFalse, 3));
        Edges(Instructions.Of(Emit(IfElse(False, [], [Return(True)])).Code), (OpCode.BranchTrue, 4));
    }

    [Fact]
    public async Task TwoEmptyArmsStillCallTheConditionOnce()
    {
        var std = await Toolchain.StandardLibraryAsync();
        var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [], IrType.ExitCode,
            [If(Call(1, IrType.Boolean))]);
        var test = new IrFunction("test", IrFunctionKind.Free, null, 0, [], IrType.Boolean,
            [Do(Print(std, Text("called"))), Return(False)]);
        var image = ModuleEmitter.Emit(Program(std, [], [main, test], []));
        var code = Instructions.Of(image.Functions[0].Body.Code);
        Edges(code);
        Assert.Single(code, row => row.OpCode == OpCode.CallWindow);
        var run = await Toolchain.RunImageAsync(image);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("called\n", run.StandardOutput);
    }

    [Fact]
    public void TerminalArmsNeedNeitherAJumpOverElseNorAnUnreachableDefaultReturn()
    {
        var one = Instructions.Of(Emit(IfElse(True, [Return(True)], [Do(False)])).Code);
        Edges(one, (OpCode.BranchFalse, 3));
        Assert.Equal(2, one.Count(row => row.OpCode == OpCode.Return));

        var both = Instructions.Of(Emit(IfElse(True, [Return(True)], [Return(False)])).Code);
        Edges(both, (OpCode.BranchFalse, 3));
        Assert.Equal(5, both.Count);
        Assert.Equal(OpCode.Return, both[^1].OpCode);

        var nested = IfElse(False, [Return(False)], [new IrStatement.Throw(Text("error"))]);
        var tail = Instructions.Of(Emit(IfElse(True, [nested], [Return(True)]), While(False)).Code);
        Edges(tail, (OpCode.BranchFalse, tail.Count - 1), (OpCode.BranchFalse, 5));
        Assert.Equal(2, tail.Count(row => row.OpCode == OpCode.Return));
        Assert.Equal(OpCode.Throw, tail[^2].OpCode);
    }

    [Fact]
    public void LogicalGuardsShortCircuitDirectlyInEitherPolarity()
    {
        static List<Instruction> Guard(IrExpression condition, bool invert = false)
        {
            var code = Instructions.Of(Emit(invert ? IfElse(condition, [], [Return(True)]) : If(condition, Return(True))).Code);
            Assert.DoesNotContain(code, row => row.OpCode is OpCode.Move or OpCode.BoolNot);
            return code;
        }

        Edges(Guard(And(True, False)), (OpCode.BranchFalse, 5), (OpCode.BranchFalse, 5));
        Edges(Guard(Or(True, False)), (OpCode.BranchTrue, 4), (OpCode.BranchFalse, 5));
        Edges(Guard(And(True, False), invert: true), (OpCode.BranchFalse, 4), (OpCode.BranchTrue, 5));
        Edges(Guard(Or(True, False), invert: true), (OpCode.BranchTrue, 5), (OpCode.BranchTrue, 5));
        Edges(Guard(And(True, Or(False, Not(True)))), (OpCode.BranchFalse, 6), (OpCode.BranchTrue, 5), (OpCode.BranchTrue, 6));

        var negated = Guard(Not(Not(Not(Lt(Num(double.NaN), Num(1))))));
        Edges(negated, (OpCode.BranchTrue, 6));
        Assert.Equal(OpCode.F64LessThan, negated[2].OpCode);
    }

    [Fact]
    public async Task ShortCircuitSkipsTrapsAndNegatedNaNComparisonTakesTheTrueArm()
    {
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var trap = new IrExpression.Trap(IrType.Boolean, TrapCode.TypeMismatch, "unexpected operand");
            var test = Not(Lt(Num(double.NaN), Num(1)));
            var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [], IrType.ExitCode,
            [
                If(And(False, trap), Do(Print(std, Text("wrong")))),
                If(And(test, Or(True, trap)), Do(Print(std, Text("taken")))),
                IfElse(Or(True, trap), [], [Do(Print(std, Text("wrong")))]),
            ]);
            return Program(std, [], [main], []);
        });
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("taken\n", run.StandardOutput);
    }

    // CMP-IR-007(5), CMP-IR-014(1)
    [Fact]
    public void SequenceEffectsRetainTheirOrderAndSpansBeforeTheGuard()
    {
        static IrStatement Effect(int value, uint start) =>
            Do(Intrinsic(IntrinsicId.FiberCancel, IrType.Void, IrScalars.I32(value))) with { Span = new IrSpan(0, start, 2) };
        var sequence = new IrExpression.Sequence(
            [Effect(1, 1), Effect(2, 5)],
            And(True, False)) { Span = new IrSpan(0, 0, 15) };
        var body = Emit(If(sequence, Return(True)));
        var code = Instructions.Of(body.Code);
        Edges(code, (OpCode.BranchFalse, 9), (OpCode.BranchFalse, 9));
        Assert.Equal([1L, 2L], code.Where(row => row.OpCode == OpCode.I32Const).Select(row => row.Operands[1]));
        Assert.Equal(2, code.Take(6).Count(row => row.OpCode == OpCode.CallIntrinsic));
        Assert.Equal([1u, 5u, 0u], body.DebugSpans.Select(span => span.Source.Start));
    }

    // An operand that is already evaluated outlives the region of a later operand's sequence.
    // CMP-IR-007(5)
    [Fact]
    public async Task ATryInASequenceRunsItsFinallyBeforeTheValue()
    {
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var n = new IrLocal(0, "n", IrType.Number);
            var guarded = new IrStatement.Try([Do(Print(std, Text("body")))], null, [Do(Print(std, Text("finally")))]) { FinallyKind = IrFinallyKind.Handler };
            var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [n], IrType.ExitCode,
            [
                Set(n, Num(2)),
                If(Eq(Add(Mul(Get(n), Num(3)), new IrExpression.Sequence([guarded, Set(n, Num(4))], Get(n))), Num(10)), Do(Print(std, Text("ten")))),
            ]);
            return Program(std, [], [main], []);
        });
        Assert.Equal("", run.StandardError);
        Assert.Equal("body\nfinally\nten\n", run.StandardOutput);
    }

    [Fact]
    public void LoopAndConditionalBranchOnOperandsButReturnedConjunctionProducesAValue()
    {
        var loop = Instructions.Of(Emit(While(And(True, False))).Code);
        Edges(loop, (OpCode.BranchFalse, 6), (OpCode.BranchFalse, 6), (OpCode.BranchFalse, 6), (OpCode.BranchTrue, 4));

        var conditional = Instructions.Of(Emit(Return(Cond(Or(False, True), True, False))).Code);
        Edges(conditional, (OpCode.BranchTrue, 4), (OpCode.BranchFalse, 5));
        var value = Instructions.Of(Emit(Return(And(True, False))).Code);
        Edges(value, (OpCode.BranchFalse, value.Count - 1));
        Assert.Equal(OpCode.Return, value[^1].OpCode);
        Assert.Equal(value.Single(row => row.OpCode == OpCode.BranchFalse).Operands[0], value[^1].Operands[0]);
    }

    // CMP-IR-007(2), VM-VER-010(4)
    [Fact]
    public async Task SwitchEdgesAreDirectOnlyWhenTheyStayInsideTheRegion()
    {
        var std = await Toolchain.StandardLibraryAsync();
        var dispatch = If(Eq(Num(1), Num(1)), new IrStatement.BreakTo(7));
        var direct = Instructions.Of(Emit(new IrStatement.Labelled(7, [dispatch, Return(False)]), Return(True)).Code);
        Edges(direct, (OpCode.BranchTrue, 5));

        var guarded = new IrStatement.Try([dispatch], null, [Do(Print(std, Text("cleanup")))])
        {
            FinallyKind = IrFinallyKind.Handler,
        };
        var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [], IrType.ExitCode,
            [new IrStatement.Labelled(7, [guarded, Do(Print(std, Text("wrong case")))]), Do(Print(std, Text("case")))]);
        var image = ModuleEmitter.Emit(Program(std, [], [main], []));
        var body = image.Functions[0].Body;
        var code = Instructions.Of(body.Code);
        Assert.Equal(OpCode.BranchFalse, code[3].OpCode);
        Assert.Equal(OpCode.EnterFinally, code[4].OpCode);
        Assert.DoesNotContain(code, row => row.OpCode == OpCode.BranchTrue);
        var handler = Assert.Single(body.Handlers);
        Assert.Contains(code, row => row.Offset == handler.Handler.Value);
        var run = await Toolchain.RunImageAsync(image);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("cleanup\ncase\n", run.StandardOutput);
    }
}
