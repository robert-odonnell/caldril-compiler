using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;
using static Caldril.Backend.Ir.IrScalars;
using static Caldril.Backend.Tests.BackendSmokeTests;

namespace Caldril.Backend.Tests;

public sealed class AllocationTests
{
    private static ExecutableProgram Example(params IrFunction[] functions) =>
        new(new ModuleIdentity("allocation"), [], [], [.. functions], []);

    private static IrExpression.ScalarBinary Sum(IrExpression left, IrExpression right) =>
        new IrExpression.ScalarBinary(IrScalarOperator.Add, left, right, IrType.I32);

    // spec: VM-VER-009(3), CMP-IR-015(1), VM-GC-005(1)
    [Fact]
    public async Task DirectStagingKeepsTheFirstArgumentAcrossMutationAndCalls()
    {
        var std = await Toolchain.StandardLibraryAsync();
        var f = new IrFunctionBuilder("show", IrType.Void);
        var x = f.Parameter("x", IrType.String);
        var change = new IrExpression.Sequence([Set(x, Concat(Get(x), Text("!")))], Get(x));
        var show = f.Build(Do(Floor(Num(2))), Do(Print(std, Concat(Get(x), Text("?")))),
            Do(Print(std, Concat(Get(x), change))),
            Do(Print(std, Concat(NumberText(Num(1)), NumberText(Num(2))))));
        var main = new IrFunctionBuilder("main", IrType.ExitCode);
        var program = Program(std, [], [main.Build(Do(Call(1, IrType.Void, Text("a")))), show], []);
        var image = ModuleEmitter.Emit(program);
        var body = image.Functions[1].Body;
        Assert.Equal(ValueSlotRole.Transport, body.Frame.Registers[1].Role);
        var code = Instructions.Of(body.Code);
        var first = code.FindIndex(i => i.OpCode == OpCode.CallIntrinsic && i.Operands[0] == (long)IntrinsicId.SourceNumberToString);
        Assert.True(first > 0);
        Assert.Equal(OpCode.Move, code[first + 1].OpCode);
        Assert.Equal(0, code[first + 1].Operands[1]);
        var debug = ModuleEmitter.Compile(program).Image;
        Assert.Single(debug.Functions[1].Body.Frame.Locals);
        Assert.Contains(Instructions.Of(debug.Functions[1].Body.Code), i => i.OpCode == OpCode.StoreLocal);
        foreach (var module in new[] { image, debug })
        {
            var run = await Toolchain.RunImageAsync(module);
            Assert.Equal("a?\naa!\n12\n", run.StandardOutput);
        }
    }

    // spec: CMP-IR-018(2), VM-VER-010(4)
    [Fact]
    public void DiscardedSumDropsBothProducersAcrossAJoin()
    {
        var f = new IrFunction("test", IrFunctionKind.Free, null, 0, [], IrType.I32,
            [Do(Sum(Cond(True, I32(1), I32(2)), I32(3))), Do(Not(False)), Return(I32(4))]);
        var body = ModuleEmitter.Emit(Example(f)).Functions[0].Body;
        var code = Instructions.Of(body.Code);
        Assert.Equal([OpCode.BoolConst, OpCode.BranchFalse, OpCode.I32Const, OpCode.Return],
            code.Select(row => row.OpCode));
        Assert.Equal(4, code[^2].Operands[1]);
    }

    // spec: OPCODE-006(4), CMP-IR-018(2)
    [Fact]
    public async Task AnUnusedSumDisappearsOnEitherSideOfACall()
    {
        var std = await Toolchain.StandardLibraryAsync();
        var effect = new IrFunction("effect", IrFunctionKind.Free, null, 0, [], IrType.I32,
            [Do(Print(std, Text("called"))), Return(I32(7))]);
        var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [], IrType.ExitCode,
            [Do(Sum(I32(-11), I32(3))), Do(Sum(Call(1, IrType.I32), I32(1)))]);
        var image = ModuleEmitter.Emit(Program(std, [], [main, effect], []));
        var code = Instructions.Of(image.Functions[0].Body.Code);
        Assert.Single(code, row => row.OpCode == OpCode.CallWindow);
        Assert.DoesNotContain(code, row => row.OpCode == OpCode.I32Add);
        Assert.DoesNotContain(code, row => row.OpCode == OpCode.I32Const && row.Operands[1] is -11 or 3 or 1);
        var run = await Toolchain.RunImageAsync(image);
        Assert.Equal("called\n", run.StandardOutput);
    }

    // spec: CMP-IR-015(1), VM-VAL-002
    [Fact]
    public void DebugLocalRetainsItsStoreAndSlot()
    {
        var x = new IrLocal(0, "x", IrType.I32);
        var f = new IrFunction("test", IrFunctionKind.Free, null, 0, [x], IrType.I32,
            [Set(x, Sum(I32(1), I32(2))), Return(I32(0))]);
        var program = Example(f);
        var plain = ModuleEmitter.Emit(program).Functions[0].Body;
        var debug = ModuleEmitter.Compile(program).Image.Functions[0].Body;
        Assert.DoesNotContain(Instructions.Of(plain.Code), row => row.OpCode == OpCode.I32Add);
        Assert.Equal(CompilerValueKind.I32, Assert.Single(debug.Frame.Locals).Kind);
        Assert.Single(Instructions.Of(debug.Code), row => row.OpCode == OpCode.StoreLocal);
        // Without the sidecar, the local, the sum and its operands leave the frame.
        Assert.Empty(plain.Frame.Locals);
        Assert.Equal(1u, plain.Frame.RegisterCount);
        Assert.Equal(2u, debug.Frame.RegisterCount);
    }

    // spec: VM-TRAP-005(2), VM-TRAP-006(2)
    [Fact]
    public async Task CatchSeesTheValueBeforeAThrowingAssignment()
    {
        var std = await Toolchain.StandardLibraryAsync();
        var x = new IrLocal(0, "x", IrType.I32);
        var fail = new IrFunction("fail", IrFunctionKind.Free, null, 0, [], IrType.I32,
            [new IrStatement.Throw(Text("error"))]);
        var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [x], IrType.ExitCode,
        [
            Set(x, I32(7)),
            new IrStatement.Try([Set(x, Call(1, IrType.I32))],
                new IrCatch(null, [Do(BackendSmokeTests.PrintInt32(Get(x)))]), null),
            Do(Sum(I32(2), I32(3))),
        ]);
        var image = ModuleEmitter.Emit(Program(std, [], [main, fail], []));
        var code = Instructions.Of(image.Functions[0].Body.Code);
        // The local is in a register, which the call that throws does not write.
        Assert.DoesNotContain(code, row => row.OpCode is OpCode.I32Add or OpCode.StoreLocal or OpCode.LoadLocal);
        Assert.Contains(code, row => row.OpCode == OpCode.I32Const && row.Operands[1] == 7);
        var run = await Toolchain.RunImageAsync(image);
        Assert.Equal("7\n", run.StandardOutput);
    }

    // spec: VM-TRAP-005(2), VM-TRAP-007(2)
    [Fact]
    public async Task AHandlerAssumesNothingThatItsRethrowKnows()
    {
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var n = new IrLocal(0, "n", IrType.Number);
            var message = new IrLocal(1, "message", IrType.String);
            var fail = new IrFunction("fail", IrFunctionKind.Free, null, 2, [n, message], IrType.Void,
            [
                new IrStatement.Try([new IrStatement.Throw(Get(message))],
                    new IrCatch(new IrLocal(2, "caught", IrType.String),
                    [
                        // The rethrow holds n and the text of 1 in registers that nothing filled on the way in.
                        Do(Print(std, NumberText(Add(Get(n), Num(1))))),
                        If(Lt(Get(n), Num(1)), new IrStatement.Return(null)),
                        new IrStatement.Rethrow(new IrLocal(2, "caught", IrType.String)),
                    ]), null),
            ]);
            fail = fail with { Locals = [n, message, new IrLocal(2, "caught", IrType.String)] };
            var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [new IrLocal(0, "m", IrType.String)], IrType.ExitCode,
            [
                new IrStatement.Try([Do(Call(1, IrType.Void, Num(41), Text("again")))],
                    new IrCatch(new IrLocal(0, "m", IrType.String), [Do(Print(std, Get(new IrLocal(0, "m", IrType.String))))]), null),
            ]);
            return Program(std, [], [main, fail], []);
        });
        Assert.Equal("42\nagain\n", run.StandardOutput);
    }

    // spec: CMP-IR-015(1), VM-VER-013, OPCODE-006(1)
    [Fact]
    public void RepeatedReadsShareARegisterWithoutPromotingTheDebugLocal()
    {
        var x = new IrLocal(0, "x", IrType.Number);
        var test = new IrFunction("test", IrFunctionKind.Free, null, 1, [x], IrType.Number,
            [Return(Add(Get(x), Get(x)))]);
        var body = ModuleEmitter.Compile(Example(test)).Image.Functions[0].Body;
        var code = Instructions.Of(body.Code);
        Assert.Single(body.Frame.Locals);
        var load = Assert.Single(code, row => row.OpCode == OpCode.LoadLocal);
        var add = Assert.Single(code, row => row.OpCode == OpCode.F64Add);
        Assert.Equal(load.Operands[0], add.Operands[1]);
        Assert.Equal(load.Operands[0], add.Operands[2]);
    }

    // spec: CMP-IR-015(1)
    [Fact]
    public void ReassignmentsEndLoadReuseAndAJoinOrACallDoesNot()
    {
        var x = new IrLocal(0, "x", IrType.Number);
        var y = new IrLocal(1, "y", IrType.Number);
        var other = new IrFunction("other", IrFunctionKind.Free, null, 0, [], IrType.Void, []);
        int Loads(params IrStatement[] middle)
        {
            var f = new IrFunction("test", IrFunctionKind.Free, null, 2, [x, y], IrType.Number,
                [Do(Floor(Get(x))), .. middle, Return(Get(x))]);
            var body = ModuleEmitter.Compile(Example(f, other)).Image.Functions[0].Body;
            return Instructions.Of(body.Code).Count(row => row.OpCode == OpCode.LoadLocal && row.Operands[1] == 0);
        }
        Assert.Equal(1, Loads(Do(True)));
        Assert.Equal(1, Loads(Do(Get(y))));
        // Both ways into the join still hold the first load.
        Assert.Equal(1, Loads(If(True, Do(False))));
        Assert.Equal(2, Loads(If(True, Set(x, Get(y)))));
        Assert.Equal(1, Loads(Do(Call(1, IrType.Void))));
        // Hold the first load live, so the assignment uses another temporary.
        var stored = new IrExpression.Sequence([Set(x, Get(y)), Do(True)], Get(x));
        var assigned = new IrFunction("test", IrFunctionKind.Free, null, 2, [x, y], IrType.Number, [Return(Add(Get(x), stored))]);
        var code = ModuleEmitter.Compile(Example(assigned)).Image.Functions[0].Body.Code;
        Assert.Equal(2, Instructions.Of(code).Count(row => row.OpCode == OpCode.LoadLocal && row.Operands[1] == 0));
    }

    // spec: VM-VER-008(4), VM-EXEC-004(3), VM-VER-013
    [Fact]
    public async Task AScalarLiteralGoesStraightToTheTupleAfterANestedCall()
    {
        var std = await Toolchain.StandardLibraryAsync();
        var x = new IrLocal(0, "x", IrType.I32);
        var y = new IrLocal(1, "y", IrType.Number);
        var b = new IrLocal(2, "b", IrType.Boolean);
        var consume = new IrFunction("consume", IrFunctionKind.Free, null, 3, [x, y, b], IrType.Void,
            [If(Get(b), Do(BackendSmokeTests.PrintInt32(Get(x))), Do(Print(std, NumberText(Get(y)))))]);
        var nested = new IrFunction("nested", IrFunctionKind.Free, null, 0, [], IrType.Number,
            [Do(Print(std, Text("first"))), Return(Num(8))]);
        var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [], IrType.ExitCode,
            [Do(False), Do(Call(1, IrType.Void, I32(7), Call(2, IrType.Number), True))]);
        var image = ModuleEmitter.Emit(Program(std, [], [main, consume, nested], []));
        var body = image.Functions[0].Body;
        var code = Instructions.Of(body.Code);
        var start = code.Last(row => row.OpCode == OpCode.CallWindow).Operands[1];
        Assert.Equal(start + 2, code.Last(row => row.OpCode == OpCode.BoolConst).Operands[0]);
        Assert.DoesNotContain(code, row => row.OpCode == OpCode.Move);
        Assert.Equal(ValueSlotRole.Ordinary, body.Frame.Registers[(int)start + 2].Role);
        var run = await Toolchain.RunImageAsync(image);
        Assert.Equal("first\n7\n8\n", run.StandardOutput);
    }

    // spec: OPCODE-006(4), VM-VER-008(4)
    [Fact]
    public void ALiteralGoesToItsWindowWhateverItsTemporaryHeld()
    {
        var consume = new IrFunction("consume", IrFunctionKind.Free, null, 2,
            [new(0, "b", IrType.Boolean), new(1, "n", IrType.I32)], IrType.Void, []);
        var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [], IrType.Void,
            [Do(I32(-1)), Do(Call(1, IrType.Void, True, I32(42)))]);
        var code = Instructions.Of(ModuleEmitter.Emit(Example(main, consume)).Functions[0].Body.Code);
        var start = code.Single(row => row.OpCode == OpCode.CallWindow).Operands[1];
        Assert.DoesNotContain(code, row => row.OpCode == OpCode.Move);
        Assert.Equal(42, Assert.Single(code, row => row.OpCode == OpCode.I32Const && row.Operands[0] == start + 1).Operands[1]);
    }

    // spec: VM-VER-008(4), VM-TRAP-005(2), VM-VER-013
    [Fact]
    public void ALiteralIsWrittenToItsWindowInAFunctionWithAHandlerAndForAnIntrinsic()
    {
        var consume = new IrFunction("consume", IrFunctionKind.Free, null, 2,
            [new(0, "b", IrType.Boolean), new(1, "n", IrType.I32)], IrType.Void, []);
        var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [], IrType.Void,
        [
            Do(I32(1)),
            Do(Call(1, IrType.Void, True, I32(2))),
            new IrStatement.Try([new IrStatement.Throw(Text("caught"))], new IrCatch(null, []), null),
        ]);
        var body = ModuleEmitter.Emit(Example(main, consume)).Functions[0].Body;
        var code = Instructions.Of(body.Code);
        var call = code.FindIndex(row => row.OpCode == OpCode.CallWindow);
        Assert.DoesNotContain(code.Take(call), row => row.OpCode == OpCode.Move);
        Assert.Equal([code[call].Operands[1] + 1, 2], code[call - 1].Operands);

        var print = main with { Body = [Do(Intrinsic(IntrinsicId.FiberCancel, IrType.Void, I32(7)))] };
        body = ModuleEmitter.Emit(Example(print)).Functions[0].Body;
        code = Instructions.Of(body.Code);
        Assert.Equal((ValueSlotRole.Ordinary, CompilerValueKind.I32), (body.Frame.Registers[1].Role, body.Frame.Registers[1].Kind));
        Assert.Equal(OpCode.I32Const, code[0].OpCode);
        Assert.Equal([1L, 7L], code[0].Operands);
        Assert.Equal(OpCode.CallIntrinsic, code[1].OpCode);
    }

    // spec: VM-VER-009(3), OPCODE-006(1)
    [Fact]
    public void AnIntrinsicsWindowHasTheTypeOfTheOnlyValuesItHolds()
    {
        var x = new IrLocal(0, "x", IrType.Number);
        IrExpression Root(IrExpression value) => Intrinsic(IntrinsicId.F64Sqrt, IrType.Number, value);
        var roots = new IrFunction("roots", IrFunctionKind.Free, null, 1, [x], IrType.Number,
            [Return(Add(Root(Add(Get(x), Num(1))), Root(Add(Get(x), Num(2)))))]);
        var body = ModuleEmitter.Emit(Example(roots)).Functions[0].Body;
        Assert.All(body.Frame.Registers.Take(2), slot => Assert.Equal((ValueSlotRole.Ordinary, CompilerValueKind.F64), (slot.Role, slot.Kind)));
        // Only the first root moves, out of the way of the second.
        Assert.Single(Instructions.Of(body.Code), row => row.OpCode == OpCode.Move);

        // A cell that holds a number and a string in one body stays untyped.
        var mixed = roots with { Body = [Do(Intrinsic(IntrinsicId.StringByteLength, IrType.I32, Text("ab"))), .. roots.Body] };
        body = ModuleEmitter.Emit(Example(mixed)).Functions[0].Body;
        Assert.Equal(ValueSlotRole.Transport, body.Frame.Registers[1].Role);

        // Entering a handler writes r0 and r1.
        var guarded = roots with { Body = [new IrStatement.Try([new IrStatement.Throw(Text("caught"))], new IrCatch(null, []), null), .. roots.Body] };
        body = ModuleEmitter.Emit(Example(guarded)).Functions[0].Body;
        Assert.All(body.Frame.Registers.Take(2), slot => Assert.Equal(ValueSlotRole.Transport, slot.Role));
    }

    // spec: OPCODE-006(1), VM-TRAP-005(2)
    [Fact]
    public async Task AnArgumentThatIsAssignedOrReadInALoopIsLoadedOnce()
    {
        IrLocal n = new(0, "n", IrType.Number), step = new(1, "step", IrType.Number), other = new(2, "other", IrType.Number);
        var count = new IrFunction("count", IrFunctionKind.Free, null, 3, [n, step, other], IrType.Number,
        [
            new IrStatement.Loop(Lt(Get(n), Num(10)), [new IrStatement.Assign(n, Add(Get(n), Get(step)))], []),
            new IrStatement.If(Lt(Get(n), Num(12)), [Return(Get(other))], []),
            Return(Get(n)),
        ]);
        var code = Instructions.Of(ModuleEmitter.Emit(Example(count)).Functions[0].Body.Code);
        Assert.DoesNotContain(code, row => row.OpCode == OpCode.StoreLocal);
        Assert.Equal([0L, 1L, 2L], code.Where(row => row.OpCode == OpCode.LoadLocal).Select(row => row.Operands[1]));
        // The last is read on one path only, and stays there.
        Assert.True(code.FindIndex(row => row.OpCode == OpCode.LoadLocal && row.Operands[1] == 2) >
            code.FindIndex(row => row.OpCode is OpCode.BranchFalse or OpCode.BranchTrue));

        // A handler reads what the guarded code last assigned.
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var guarded = new IrFunction("guarded", IrFunctionKind.Free, null, 1, [n], IrType.Number,
            [
                new IrStatement.Try([new IrStatement.Assign(n, Add(Get(n), Num(1))), new IrStatement.Throw(Text("caught"))],
                    new IrCatch(null, [new IrStatement.Assign(n, Add(Get(n), Num(20)))]), null),
                Return(Get(n)),
            ]);
            var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [], IrType.ExitCode,
            [
                Do(Print(std, NumberText(Call(1, IrType.Number, Num(1), Num(4), Num(7))))),
                Do(Print(std, NumberText(Call(1, IrType.Number, Num(1), Num(5), Num(7))))),
                Do(Print(std, NumberText(Call(2, IrType.Number, Num(300))))),
            ]);
            return Program(std, [], [main, count, guarded], []);
        });
        Assert.Equal("13\n7\n321\n", run.StandardOutput);
    }

    // spec: OPCODE-006(3), VM-VER-009(3)
    [Fact]
    public void AFrameHasNoCellsForAWindowThatNothingUses()
    {
        var x = new IrLocal(0, "x", IrType.Number);
        var twice = new IrFunction("twice", IrFunctionKind.Free, null, 1, [x], IrType.Number, [Return(Add(Get(x), Get(x)))]);
        Assert.Equal(1u, ModuleEmitter.Emit(Example(twice)).Functions[0].Body.Frame.RegisterCount);
        var root = twice with { Body = [Return(Intrinsic(IntrinsicId.F64Sqrt, IrType.Number, Get(x)))] };
        Assert.Equal(2u, ModuleEmitter.Emit(Example(root)).Functions[0].Body.Frame.RegisterCount);
    }

    // spec: OPCODE-006(1), VM-VAL-002
    [Fact]
    public void AConditionalIsWrittenToTheVariableItIsAssignedTo()
    {
        IrLocal x = new(0, "x", IrType.Number), y = new(1, "y", IrType.Number);
        var pick = new IrFunction("pick", IrFunctionKind.Free, null, 1, [x, y], IrType.Number,
        [
            Set(y, Add(Get(x), Num(3))),
            new IrStatement.Loop(Lt(Get(y), Num(10)),
                [Set(y, new IrExpression.Conditional(Lt(Get(y), Num(5)), Add(Get(y), Num(4)), Add(Get(y), Num(2))))], []),
            Return(Get(y)),
        ]);
        Assert.DoesNotContain(Instructions.Of(ModuleEmitter.Emit(Example(pick)).Functions[0].Body.Code), row => row.OpCode == OpCode.Move);
    }

    // spec: OPCODE-006(1), VM-LAYOUT-003
    [Fact]
    public async Task AFieldIsReadAgainOnlyAfterSomethingCanHaveChangedIt()
    {
        var box = IrType.Of(0);
        IrLocal a = new(0, "a", box), b = new(1, "b", box);
        IrExpression Field(IrLocal of) => new IrExpression.GetField(Get(of), 0, IrType.Number);
        IrExpression Sum(params IrExpression[] values) => values.Aggregate(Add);
        IrStatement Store(IrLocal to, IrExpression value) => new IrStatement.SetField(Get(to), 0, value);
        IrFunction Of(params IrStatement[] body) => new("read", IrFunctionKind.Free, null, 2, [a, b], IrType.Number, [.. body]);
        int Reads(IrFunction read) => Instructions.Of(ModuleEmitter.Emit(new ExecutableProgram(new ModuleIdentity("reads"), [],
            [new IrClass("Box", null, [new IrField("x", IrType.Number)], [])], [read], [])).Functions[0].Body.Code)
            .Count(row => row.OpCode == OpCode.LoadField64);

        Assert.Equal(1, Reads(Of(Return(Sum(Field(a), Field(a), Field(a))))));
        // The other parameter can be the same object.
        var stores = Of(Store(b, Sum(Field(a), Field(a), Num(1))), Return(Sum(Field(a), Num(100))));
        Assert.Equal(2, Reads(stores));
        // So can a call change it.
        var calls = Of(Set(b, Get(a)), Return(Sum(Field(a), Call(1, IrType.Number, Get(a), Get(b)), Field(a))));

        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var c = new IrLocal(0, "c", box);
            IrExpression New(double x) => new IrExpression.New(0, null, [Num(x)]);
            var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [c], IrType.ExitCode,
            [
                Set(c, New(3)),
                Do(Print(std, NumberText(Call(1, IrType.Number, Get(c), Get(c))))),
                Do(Print(std, NumberText(Call(2, IrType.Number, Get(c), Get(c))))),
            ]);
            return Program(std, [new IrClass("Box", null, [new IrField("x", IrType.Number)], [])], [main, stores with { Name = "stores" }, calls with { Name = "calls" }], []);
        });
        // 3 to 7; then 7, a call that makes it 15 and gives 115, and 15.
        Assert.Equal("107\n137\n", run.StandardOutput);
    }
}
