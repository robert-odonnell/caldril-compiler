using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.Backend.Tests;

public sealed class CheckedAccessTests
{
    // spec: OPCODE-010(8), VM-EXEC-010(2), VM-TRAP-002(6)
    [Fact]
    public async Task MissingBitSourceStillTrapsAtTheReceiver()
    {
        var std = await Toolchain.StandardLibraryAsync();
        var main = new IrFunctionBuilder("main", IrType.ExitCode);
        var row = new IrClass("Flags", null, [new IrField("word", IrType.I32)], []);
        var type = IrType.Of(0);
        var receiver = new IrExpression.Narrow(new IrExpression.Null(type.OrNull()), type)
            { NullMessage = "bits.ts:7:3: missing flags", Span = new IrSpan(0, 20, 4) };
        var word = new IrExpression.GetField(receiver, 0, IrType.I32);
        var bits = new IrExpression.ScalarBinary(IrScalarOperator.BitwiseAnd, word, IrScalars.I32(3), IrType.I32);
        var test = new IrExpression.ScalarBinary(IrScalarOperator.NotEqual, bits, IrScalars.I32(0), IrType.Boolean);
        var unexpected = Do(BackendSmokeTests.Print(std, Text("continued")));
        var function = main.Build(new IrStatement.Try([If(test, unexpected)], new IrCatch(null, [unexpected]), [unexpected]));
        var image = ModuleEmitter.Emit(BackendSmokeTests.Program(std, [row], [function], []) with { SourceNames = ["bits.ts"] });
        var body = image.Functions[0].Body;
        var ops = Instructions.Of(body.Code);
        Assert.Single(ops, i => i.OpCode == OpCode.I32Test);
        var cast = Assert.Single(ops, i => i.OpCode == OpCode.CastNonNull);
        var span = Assert.Single(body.DebugSpans, s => s.Start.Value <= cast.Offset && cast.Offset < s.End.Value).Source;
        Assert.Equal((20u, 4u), (span.Start, span.Length));
        var run = await Toolchain.RunImageAsync(image, expectedTrap: "NullDeref");
        Assert.Empty(run.StandardOutput);
        Assert.Equal("trap NullDeref: bits.ts:7:3: missing flags", run.StandardError.Split('\n')[0]);
    }

    // spec: OPCODE-010(8)
    [Theory]
    [InlineData(1, 2, false)]
    [InlineData(0, -1, false)]
    [InlineData(1, -1, true)]
    [InlineData(-1, 0, false)]
    [InlineData(int.MinValue, int.MinValue, true)]
    public async Task BitTestKeepsTheComparisonSpan(int word, int mask, bool expected)
    {
        var std = await Toolchain.StandardLibraryAsync();
        var main = new IrFunctionBuilder("main", IrType.ExitCode);
        var bits = new IrExpression.ScalarBinary(IrScalarOperator.BitwiseAnd, IrScalars.I32(word), IrScalars.I32(mask), IrType.I32)
            { Span = new IrSpan(0, 27, 5) };
        var test = new IrExpression.ScalarBinary(IrScalarOperator.NotEqual, bits, IrScalars.I32(0), IrType.Boolean)
            { Span = new IrSpan(0, 27, 10) };
        var function = main.Build(Do(BackendSmokeTests.Print(std, Cond(test, Text("yes"), Text("no")))));
        var image = ModuleEmitter.Emit(BackendSmokeTests.Program(std, [], [function], []) with { SourceNames = ["bits.ts"] });
        var body = image.Functions[0].Body;
        var op = Assert.Single(Instructions.Of(body.Code), i => i.OpCode == OpCode.I32Test);
        var source = Assert.Single(Instructions.Of(body.Code), i => i.OpCode == OpCode.I32Const && i.Offset < op.Offset);
        var inherited = Assert.Single(body.DebugSpans, s => s.Start.Value <= source.Offset && source.Offset < s.End.Value).Source;
        Assert.Equal((27u, 5u), (inherited.Start, inherited.Length));
        var span = Assert.Single(body.DebugSpans, s => s.Start.Value <= op.Offset && op.Offset < s.End.Value).Source;
        Assert.Equal((27u, 10u), (span.Start, span.Length));
        var run = await Toolchain.RunImageAsync(image);
        Assert.Equal(expected ? "yes\n" : "no\n", run.StandardOutput);
    }

    // spec: CMP-HIL-005(5), VM-EXEC-010(2)
    [Fact]
    public async Task RepeatedPresenceChecksKeepTheFirstFailingReadAfterAWrite()
    {
        var main = new IrFunctionBuilder("main", IrType.ExitCode);
        var maybe = IrType.String.OrNull();
        var source = main.Local("s", maybe);
        var first = main.Local("first", IrType.String);
        var second = main.Local("second", IrType.String);
        IrExpression Read(int line)
        {
            var held = main.Local("held", maybe);
            return new IrExpression.Let(held, Get(source), Cond(Not(new IrExpression.IsNull(Get(held))),
                new IrExpression.Narrow(Get(held), IrType.String),
                new IrExpression.Trap(IrType.String, TrapCode.TypeMismatch, $"read.ts:{line}:1: expected String")));
        }
        var std = await Toolchain.StandardLibraryAsync();
        var function = main.Build(Do(BackendSmokeTests.Print(std, Text("before"))),
            Set(source, new IrExpression.Inject(Text("a"), maybe)), Set(first, Read(1)), Set(second, Read(2)),
            Set(source, new IrExpression.Null(maybe)), Set(first, Read(3)), Set(second, Read(4)));
        var image = ModuleEmitter.Emit(BackendSmokeTests.Program(std, [], [function], []));
        var ops = Instructions.Of(image.Functions[0].Body.Code);
        Assert.Equal(2, ops.Count(op => op.OpCode == OpCode.CastNonNull));
        Assert.Equal(2, ops.Count(op => op.OpCode == OpCode.IsAbsent));
        var run = await Toolchain.RunImageAsync(image, expectedTrap: "TypeMismatch");
        Assert.Equal("before\n", run.StandardOutput);
        Assert.Contains("read.ts:3:1: expected String", run.StandardError, StringComparison.Ordinal);
    }

    // spec: CMP-HIL-005(2), CMP-HIL-005(5). Even in the second half
    // of an &&, an intervening write or call can invalidate the read.
    [Theory]
    [InlineData("read")]
    [InlineData("write")]
    [InlineData("call")]
    public async Task OnlyAnUnchangedFieldKeepsItsPresenceCheck(string action)
    {
        var list = IrType.ArrayOf(IrType.String);
        var maybe = list.OrNull();
        var row = new IrClass("Row", null, [new IrField("names", maybe)], []);
        var main = new IrFunctionBuilder("main", IrType.ExitCode);
        var item = main.Local("item", IrType.Of(0));
        var clear = new IrFunctionBuilder("clear", IrType.Boolean);
        var other = clear.Parameter("other", item.Type);
        IrStatement Clear(IrLocal local) => new IrStatement.SetField(Get(local), 0, new IrExpression.Null(maybe));
        var read = new IrExpression.GetField(Get(item), 0, maybe);
        var present = Not(new IrExpression.IsNull(read));
        var test = action switch
        {
            "write" => And(present, new IrExpression.Sequence([Clear(item)], True)),
            "call" => And(present, new IrExpression.Call(new IrCallee.Function(1), [Get(item)], IrType.Boolean)),
            _ => present
        };
        var keep = new IrFunctionBuilder("keep", list);
        var names = keep.Parameter("names", list);
        var call = new IrExpression.Call(new IrCallee.Function(2), [new IrExpression.Narrow(read, list)], list);
        var function = main.Build(
            Set(item, new IrExpression.New(0, null, [new IrExpression.Inject(ArrayOf(IrType.String), maybe)])),
            If(test, new IrStatement.SetField(Get(item), 0, new IrExpression.Inject(call, maybe))));
        var std = await Toolchain.StandardLibraryAsync();
        var image = ModuleEmitter.Emit(BackendSmokeTests.Program(std, [row],
            [function, clear.Build(Clear(other), Return(True)), keep.Build(Return(Get(names)))], []));
        var ops = Instructions.Of(image.Functions[0].Body.Code);
        Assert.Equal(action == "read" ? 1 : 2, ops.Count(i => i.OpCode == OpCode.IsAbsent));
        Assert.Equal(action == "read" ? 1 : 2, ops.Count(i => i.OpCode == OpCode.LoadField));
        var run = await Toolchain.RunImageAsync(image, expectedTrap: action == "read" ? null : "NullDeref");
        if (action == "read")
            Assert.Equal(0, run.ExitCode);
        else
            Assert.Equal("trap NullDeref: null is not assignable to 'string[]'", run.StandardError.Split('\n')[0]);
    }

    // spec: OPCODE-010(2), CMP-IR-014(2), VM-TRAP-002(6)
    [Theory]
    [InlineData(TrapCode.TypeMismatch, false, "expected Object")]
    [InlineData(TrapCode.TypeMismatch, false, "expected Class")]
    [InlineData(TrapCode.TypeMismatch, false, "expected Array")]
    [InlineData(TrapCode.TypeMismatch, false, "expected String")]
    [InlineData(TrapCode.TypeMismatch, false, "expected Foreign")]
    [InlineData(TrapCode.TypeMismatch, true, "LibraryHolds, a group of the pattern took no part")]
    [InlineData(TrapCode.InvalidArray, false, "InRange")]
    [InlineData(TrapCode.NullDeref, true, "FirstValue of x: missing")]
    [InlineData(TrapCode.FellOffEnd, false, "the function ended without a value")]
    [InlineData(TrapCode.TypeMismatch, true, "expected object: missing", false)]
    [InlineData(TrapCode.NullDeref, false, "site.ts:0:0: keep the whole text", false)]
    public async Task ConditionalGuardKeepsHardTrapAndSpan(TrapCode code, bool failOnTrue, string reason, bool positioned = true)
    {
        var message = positioned ? $"check.ts:17:9: {reason}" : reason;
        var std = await Toolchain.StandardLibraryAsync();
        var main = new IrFunctionBuilder("main", IrType.ExitCode);
        var list = IrType.ArrayOf(IrType.String);
        var maybe = list.OrNull();
        var held = main.Local("held", maybe);
        var absent = new IrExpression.IsNull(Get(held));
        var failure = new IrExpression.Trap(list, code, message) { Span = new IrSpan(0, 71, 6) };
        var narrowed = new IrExpression.Narrow(Get(held), list);
        var value = failOnTrue ? Cond(absent, failure, narrowed) : Cond(Not(absent), narrowed, failure);
        var unexpected = Do(BackendSmokeTests.Print(std, Text("continued")));
        var function = main.Build(Set(held, new IrExpression.Null(maybe)),
            new IrStatement.Try([Do(value), unexpected], new IrCatch(null, [unexpected]), [unexpected]));
        var image = ModuleEmitter.Emit(BackendSmokeTests.Program(std, [], [function], []) with { SourceNames = ["body.ts"] });
        var body = image.Functions[0].Body;
        var ops = Instructions.Of(body.Code);
        Assert.Single(ops, i => i.OpCode == OpCode.IsAbsent);
        var guard = Assert.Single(ops, i => i.OpCode == OpCode.Guard);
        var span = Assert.Single(body.DebugSpans, s => s.Start.Value <= guard.Offset && guard.Offset < s.End.Value).Source;
        Assert.Equal((71u, 6u), (span.Start, span.Length));
        var run = await Toolchain.RunImageAsync(image, expectedTrap: code.ToString());
        Assert.Empty(run.StandardOutput);
        Assert.Equal($"trap {code}: {message}", run.StandardError.Split('\n')[0]);
    }

    // spec: OPCODE-010(2), RMOD-SECTIONS-012(2)
    [Theory]
    [InlineData(true, "check.ts:3:8: expected an array")]
    [InlineData(true, "check.ts:3:8: expected an entry pair")]
    [InlineData(false, "check.ts:5:2: value cannot be written as JSON")]
    public async Task ArrayAndJsonGuardsKeepTheOriginalReason(bool array, string message)
    {
        var main = new IrFunctionBuilder("main", IrType.ExitCode);
        var type = IrType.Object.OrNull();
        var held = main.Local("held", type);
        var failure = new IrExpression.Trap(type, TrapCode.TypeMismatch, message);
        var value = array
            ? Cond(Intrinsic(IntrinsicId.IsArray, IrType.Boolean, Get(held)), Get(held), failure)
            : Cond(new IrExpression.IsAbsence(Get(held), IrAbsence.Null), failure, Get(held));
        var function = main.Build(Set(held, new IrExpression.Null(type, IrAbsence.Null)), Do(value));
        var image = ModuleEmitter.Emit(BackendSmokeTests.Program(await Toolchain.StandardLibraryAsync(), [], [function], []));
        Assert.Single(Instructions.Of(image.Functions[0].Body.Code), i => i.OpCode == OpCode.Guard);
        var run = await Toolchain.RunImageAsync(image, expectedTrap: "TypeMismatch");
        Assert.Equal($"trap TypeMismatch: {message}", run.StandardError.Split('\n')[0]);
    }

    // spec: VM-LAYOUT-007(1)
    [Fact]
    public void WidenedStringLiteralOnlyTestsTheOtherCarriersStringKind()
    {
        var any = IrType.Object.OrNull();
        var compare = new IrFunctionBuilder("compare", IrType.Boolean);
        var input = compare.Parameter("input", any);
        var literal = new IrExpression.Inject(Text("key"), any);
        var function = compare.Build(Return(Eq(Get(input), literal)));
        var image = ModuleEmitter.Emit(new ExecutableProgram(new ModuleIdentity("Compare"), [], [], [function], []));
        var ops = Instructions.Of(image.Functions[0].Body.Code);
        Assert.Single(ops, op => op.OpCode == OpCode.TypeTest);
        Assert.Single(ops, op => op.OpCode == OpCode.StringEqual);
        Assert.DoesNotContain(ops, op => op.OpCode == OpCode.Cast);
    }

    // spec: OPCODE-010(2)
    [Fact]
    public void AValueWithAPresenceCheckHasOneContinuation()
    {
        var main = new IrFunctionBuilder("main", IrType.ExitCode);
        var flag = main.Local("assigned", IrType.Boolean);
        var value = main.Local("value", IrType.Number);
        var missing = new IrExpression.Trap(IrType.Number, TrapCode.NullDeref, "field.ts:11:5: FirstValue of x");
        var function = main.Build([Set(flag, True), Set(value, Cond(Get(flag), Num(8), missing))]);
        var program = new ExecutableProgram(new ModuleIdentity("Guard"), [], [], [function], []);
        var image = ModuleReader.Read(ModuleContentDigest.Serialize(ModuleEmitter.Emit(program)));
        var ops = Instructions.Of(image.Functions[0].Body.Code);
        Assert.Single(ops, op => op.OpCode == OpCode.Guard);
        Assert.DoesNotContain(ops, op => op.OpCode is OpCode.BranchFalse or OpCode.Branch);
        var site = Assert.Single(image.Sites);
        Assert.Equal(11u, site.Line);
        Assert.Equal(5u, site.Column);
    }

    // spec: OPCODE-010(2), OPCODE-010(3), OPCODE-010(5), OPCODE-010(6)
    [Fact]
    public void ChecksUseTheOriginalSiteAndStateChangesKeepTheirOrder()
    {
        var main = new IrFunctionBuilder("main", IrType.ExitCode);
        var a = main.Local("a", IrType.ArrayOf(IrType.Number));
        var k = main.Local("k", IrType.Number);
        var array = Get(a);
        var index = Get(k);
        var whole = And(Ge(index, Num(0)), Eq(Trunc(index), index));
        var trap = new IrStatement.Trap(TrapCode.InvalidArray, "check.ts:3:2: InRange");
        IrStatement[] arms = [.. Enumerable.Range(0, 6).Select(i => If(Eq(index, Num(i)), Set(k, Num(i + 1))))];
        var function = main.Build([
            Set(a, ArrayOf(IrType.Number, Num(1))),
            Set(k, Num(1)),
            If(Not(And(whole, Le(index, Length(array)))), trap),
            IfElse(Eq(index, Length(array)), [Do(new IrExpression.ArrayAppend(array, ArrayOf(IrType.Number, Num(2))))],
                [Store(array, index, Num(2))]),
            If(Not(And(whole, Lt(index, Length(array)))), trap),
            Set(k, At(array, index)),
            .. arms,
            If(Ne(index, Num(6)), trap)
        ]);
        var program = new ExecutableProgram(new ModuleIdentity("Access"), [], [], [function], []);
        var image = ModuleReader.Read(ModuleContentDigest.Serialize(ModuleEmitter.Emit(program)));
        var ops = Instructions.Of(image.Functions[0].Body.Code);
        foreach (var opcode in new[] { OpCode.Guard, OpCode.ElemAt, OpCode.SetOrAppend, OpCode.BranchTable })
            Assert.Single(ops, op => op.OpCode == opcode);
        Assert.All(image.Sites, site =>
        {
            Assert.Equal(3u, site.Line);
            Assert.Equal(2u, site.Column);
        });
    }
}
