using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;
using static Caldril.Backend.Ir.IrCode;
using static Caldril.Backend.Tests.BackendSmokeTests;

namespace Caldril.Backend.Tests;

public sealed class LoopEmissionTests
{
    private static readonly IrType Numbers = IrType.ArrayOf(IrType.Number);

    // spec: VM-VER-010(4), VM-DIAG-014(3)
    [Fact]
    public async Task EmptyTrueLoopBranchesToItselfAndStopsOnBudget()
    {
        var main = new IrFunctionBuilder("main", IrType.ExitCode);
        var image = ModuleEmitter.Emit(new ExecutableProgram(new ModuleIdentity("loops"), [], [],
            [main.Build(While(True))], []));
        Assert.True(ModuleVerifier.Verify(image).IsValid);
        var code = Instructions.Of(image.Functions[0].Body.Code);
        Assert.Equal(OpCode.Branch, code[0].OpCode);
        Assert.Equal(0, code[1].Offset + code[0].Operands[^1]);

        var path = Path.Combine(TestDirectories.Shared("runs"), $"loop-{Guid.NewGuid():N}.rmod");
        try
        {
            await File.WriteAllBytesAsync(path, ModuleContentDigest.Serialize(image));
            var run = await Toolchain.RunProcessAsync(Toolchain.LocateRunTool(), path, ["--max-instructions", "64"], null);
            Assert.NotNull(run.BudgetDiagnostic(64));
        }
        finally
        {
            File.Delete(path);
        }
    }

    // spec: CMP-IR-007
    [Fact]
    public async Task ContinueInTrueLoopRunsStepBeforeNextTurn()
    {
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var main = new IrFunctionBuilder("main", IrType.ExitCode);
            var i = main.Local("i", IrType.Number);
            var loop = new IrStatement.Loop(True, [If(Lt(Get(i), Num(2)), Continue), Break],
                [Set(i, Add(Get(i), Num(1)))]);
            return Program(std, [], [main.Build(Set(i, Num(0)), loop, Do(Print(std, NumberText(Get(i)))))], []);
        });
        Assert.Equal("2\n", run.StandardOutput);
    }

    // spec: INTRINSIC-ARRAY-009, VM-FIBER-006
    [Theory]
    [InlineData("read", true)]
    [InlineData("truncate", false)]
    [InlineData("alias", false)]
    [InlineData("callback", false)]
    [InlineData("await", false)]
    [InlineData("replace", false)]
    [InlineData("store", false)]
    [InlineData("step", false)]
    public void OnlyInvariantLengthsPrecedeTheBackedgeTarget(string effect, bool reused)
    {
        var main = new IrFunctionBuilder("main", IrType.ExitCode);
        var f = new IrFunctionBuilder("scan", IrType.Void);
        var a = f.Parameter("a", Numbers);
        var alias = f.Parameter("alias", Numbers);
        var callback = f.Parameter("callback", IrType.FunctionOf(0));
        var task = f.Parameter("task", IrType.TaskOf(IrType.Number));
        var i = f.Parameter("i", IrType.Number);
        // As in grid-astar/heap.ts pop(), shrink by one in place.
        var shrink = Do(new IrExpression.ArrayTruncate(Get(a), Sub(Length(Get(a)), Num(1))));
        var body = effect switch
        {
            "truncate" => shrink,
            "alias" => Do(new IrExpression.ArrayTruncate(Get(alias), Num(0))),
            "callback" => Do(new IrExpression.CallValue(Get(callback), [], IrType.Void)),
            "await" => Do(new IrExpression.Await(Get(task))),
            "replace" => Set(a, Get(alias)),
            "store" => Store(Get(a), Get(i), Num(1)),
            _ => Do(At(Get(a), Get(i)))
        };
        var loop = new IrStatement.Loop(Lt(Get(i), Length(Get(a))), [body],
            [effect == "step" ? shrink : Set(i, Add(Get(i), Num(1)))]);
        var image = ModuleEmitter.Emit(new ExecutableProgram(new ModuleIdentity("loops"),
            [], [], [main.Build(), f.Build(loop)], [new IrFunctionType([], IrType.Void)]));
        var code = Instructions.Of(image.Functions[1].Body.Code);
        // The test at the foot of the loop reads the length again unless the first one's still holds.
        var edge = code.FindLastIndex(row => row.OpCode == OpCode.BranchTrue);
        var target = code.FindIndex(row => row.Offset == code[edge + 1].Offset + code[edge].Operands[^1]);
        Assert.True(target >= 0 && target < edge);
        Assert.Contains(code.Take(target), row => row.OpCode == OpCode.ArrLenF64);
        Assert.Equal(!reused, code[(edge - 2)..edge].Any(row => row.OpCode == OpCode.ArrLenF64));
    }

    // spec: OPCODE-010(3), INTRINSIC-ARRAY-009
    [Fact]
    public void LabelledCheckedReadKeepsItsSiteAndReusesTheBound()
    {
        var main = new IrFunctionBuilder("main", IrType.ExitCode);
        var a = main.Local("a", Numbers);
        var i = main.Local("i", IrType.Number);
        var n = main.Local("n", IrType.Number);
        var limit = Lt(Get(i), Length(Get(a)));
        var valid = And(And(Ge(Get(i), Num(0)), Eq(Trunc(Get(i)), Get(i))), limit);
        var trap = new IrStatement.Trap(TrapCode.InvalidArray, "loop.ts:2:7: InRange");
        var body = new IrStatement.Labelled(1, [If(Not(valid), trap), Set(n, At(Get(a), Get(i)))]);
        var loop = new IrStatement.Loop(limit, [body, Set(i, Add(Get(i), Num(1)))], []);
        var function = main.Build(Set(a, ArrayOf(IrType.Number, Num(1))), Set(i, Num(0)), loop);
        var image = ModuleEmitter.Emit(new ExecutableProgram(new ModuleIdentity("CheckedLoop"), [], [], [function], []));
        var ops = Instructions.Of(image.Functions[0].Body.Code);
        Assert.Single(ops, op => op.OpCode == OpCode.ArrLenF64);
        Assert.Single(ops, op => op.OpCode == OpCode.ElemAt);
        Assert.Equal(7u, Assert.Single(image.Sites).Column);
    }

    // spec: CMP-IR-007, INTRINSIC-ARRAY-007
    [Fact]
    public async Task SkippedLengthOperandAndZeroTripBodyDoNotTrap()
    {
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var main = new IrFunctionBuilder("main", IrType.ExitCode);
            var a = main.Local("a", Numbers);
            var i = main.Local("i", IrType.Number);
            var test = Lt(Get(i), Length(Get(a)));
            return Program(std, [], [main.Build(Set(i, Num(0)), While(And(False, Lt(Get(i), Length(At(ArrayOf(Numbers), Num(0))))), Break),
                Set(a, ArrayOf(IrType.Number)), While(test, Do(At(Get(a), Get(i))), Break))], []);
        });
        Assert.Equal(0, run.ExitCode);
    }

    // spec: VM-VER-014(8), VM-EXEC-010(2)
    [Theory]
    [InlineData("index", true)]
    [InlineData("nonzero", false)]
    [InlineData("fraction", false)]
    [InlineData("write", false)]
    [InlineData("number", false)]
    [InlineData("inclusive", false)]
    public void IntegerIndexRequiresAClosedUnitInduction(string variant, bool specialized)
    {
        var main = new IrFunctionBuilder("main", IrType.ExitCode);
        var a = main.Local("a", Numbers);
        var i = main.Local("i", IrType.Number);
        var n = main.Local("n", IrType.Number);
        var loop = new IrStatement.Loop(
            variant == "inclusive" ? Le(Get(i), Length(Get(a))) : Lt(Get(i), Length(Get(a))),
            [Set(n, At(Get(a), Get(i))), variant switch
            {
                "write" => Set(i, Num(0.5)),
                "number" => Set(n, Add(Get(n), Get(i))),
                _ => Continue
            }],
            [Set(i, Add(Get(i), Num(variant == "fraction" ? 0.5 : 1)))]);
        var f = main.Build(Set(a, ArrayOf(IrType.Number, Num(42))),
            Set(i, Num(variant == "nonzero" ? 1 : 0)), loop);
        var image = ModuleEmitter.Emit(new ExecutableProgram(new ModuleIdentity("loops"), [], [], [f], []));
        var code = Instructions.Of(image.Functions[0].Body.Code);
        Assert.Contains(code, row => row.OpCode == (specialized ? OpCode.ArrGetI32 : OpCode.ArrGetF64));
        if (specialized)
        {
            var top = code.FindIndex(row => row.OpCode == OpCode.I32LessThan);
            var edge = code.FindLastIndex(row => row.OpCode == OpCode.BranchTrue);
            Assert.True(top > 0 && edge > top);
            Assert.Single(code.Take(top), row => row.OpCode == OpCode.F64ToI32);
            Assert.DoesNotContain(code.GetRange(top, edge - top), row => row.OpCode is OpCode.I32ToF64 or OpCode.F64ToI32);
        }
    }

    // spec: VM-EXEC-010(2), CMP-IR-007
    [Fact]
    public async Task IntegerIndexRestoresNumberOnBreakAndPreservesBoundsChecks()
    {
        foreach (var shortArray in new[] { false, true })
        {
            var run = await Toolchain.EmitAndRunAsync(std =>
            {
                var main = new IrFunctionBuilder("main", IrType.ExitCode);
                var a = main.Local("a", Numbers);
                var b = main.Local("b", Numbers);
                var i = main.Local("i", IrType.Number);
                var n = main.Local("n", IrType.Number);
                var loop = new IrStatement.Loop(Lt(Get(i), Length(Get(a))),
                    [Set(n, At(Get(b), Get(i))), If(Eq(Get(n), Num(7)), Break)],
                    [Set(i, Add(Get(i), Num(1)))]);
                return Program(std, [], [main.Build(Set(a, ArrayOf(IrType.Number, Num(3), Num(7))),
                    Set(b, shortArray ? ArrayOf(IrType.Number, Num(3)) : Get(a)),
                    Set(i, Num(0)), loop, Do(Print(std, NumberText(Get(i)))))], []);
            }, expectedTrap: shortArray ? "InvalidArray" : null);
            if (!shortArray)
                Assert.Equal("1\n", run.StandardOutput);
        }
    }
}
