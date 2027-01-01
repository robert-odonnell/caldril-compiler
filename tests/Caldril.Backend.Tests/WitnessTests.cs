using System.Collections.Immutable;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Backend.Verification;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrScalars;
using static Caldril.Backend.Tests.BackendSmokeTests;

namespace Caldril.Backend.Tests;

// Erased references and type witnesses (Ir/Witnesses.cs; spec/40-compiler/
// 24-executable-ir.html, "Unions, boxes and witnesses"). One program built in IR, with no frontend: an
// i32 boxed by @to_object under a public type witness and held in a nullable handle, unboxed and tested
// by its witness; and a checked narrowing of null that traps with the frontend's message. Each printed
// value depends on one mechanism: a witness of another type or a box of another width prints a different line. The verifier's refusals follow.
public sealed class WitnessTests
{
    private static IrStatement.Evaluate Show(IrExpression value) =>
        new(BackendSmokeTests.PrintInt32(value));

    private static IrExpression.Local Get(IrLocal local) => new(local);

    private static IrExpression.TypeWitness Of(ModuleBuiltInType type) =>
        new(new ModuleTypeReference.Closed(new ClosedModuleTypeUse(new ModuleTypeIdentity.BuiltIn(type), ModuleNullability.NonNullable)),
            RuntimeTypeIdPurpose.ExactType);

    private static IrExpression.Conditional Bit(IrExpression condition) => new(condition, I32(1), I32(0));

    private static IrExpression.Intrinsic Box(int value) => new(IntrinsicId.ToObject, [Of(ModuleBuiltInType.Int32), I32(value)], IrType.Handle.OrNull());

    // spec: CMP-EMIT-005(10)
    // spec: CMP-IR-030(1)
    // spec: CMP-IR-030(2)
    // spec: CMP-IR-030(5)
    [Fact]
    public async Task AWitnessedBoxIsHeldInAHandleAndTestedByItsWitness()
    {
        var boxed = new IrLocal(0, "boxed", IrType.Handle.OrNull()) { Kind = IrLocalKind.Let };
        var none = new IrLocal(1, "none", IrType.Handle.OrNull()) { Kind = IrLocalKind.Let };
        var type = new IrLocal(2, "type", IrType.TypeId) { Kind = IrLocalKind.Let };
        var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [boxed, none, type], IrType.I32,
        [
            new IrStatement.Assign(boxed, Box(41)),
            new IrStatement.Assign(none, new IrExpression.Null(IrType.Handle.OrNull())),
            new IrStatement.Assign(type, Of(ModuleBuiltInType.Int32)),
            Show(new IrExpression.Intrinsic(IntrinsicId.Cast, [Of(ModuleBuiltInType.Int32), Get(boxed)], IrType.I32)),
            Show(Bit(new IrExpression.Intrinsic(IntrinsicId.TypeTest, [Of(ModuleBuiltInType.Int32), Get(boxed)], IrType.Boolean))),
            Show(Bit(new IrExpression.Intrinsic(IntrinsicId.TypeTest, [Of(ModuleBuiltInType.Float64), Get(boxed)], IrType.Boolean))),
            Show(Bit(new IrExpression.IsNull(Get(none)))),
            // A checked narrowing of null traps with the frontend's message.
            new IrStatement.Evaluate(new IrExpression.Narrow(Get(none), IrType.String) { NullMessage = "the frontend's message" }),
            new IrStatement.Return(I32(0)),
        ]);
        var std = await Toolchain.StandardLibraryAsync();
        var program = Program(std, [], [main], []);
        IrVerifier.Require(program);
        var image = ModuleEmitter.Emit(program);

        // The handle and the type id are written as the frontend spells them.
        var body = image.Functions.Single(static function => function.Identity.Name == "main").Body;
        var instructions = Instructions.Of(body.Code);
        var cast = Assert.Single(instructions, static i => i.OpCode == OpCode.CastNonNull);
        Assert.Equal("the frontend's message", image.Strings[new ModuleStringId(checked((int)cast.Operands[3] + 1))]);
        var tests = instructions.Where(static i => i.OpCode is OpCode.TypeTest or OpCode.Cast).ToArray();
        Assert.Equal(3, tests.Length);
        foreach (var typed in tests.Append(cast))
            Assert.Contains(body.Patches.OfType<BodyPatchSite.ConstTid>(), patch =>
                patch.Destination == new OperandLocation(new InstructionOffset(typed.Offset), 2) && patch.Purpose == RuntimeTypeIdPurpose.ExactType);
        // Each value may live in a register or a local (RegisterAllocation).
        var cells = body.Frame.Registers.AddRange(body.Frame.Locals)
            .Where(static slot => slot is { Role: ValueSlotRole.Ordinary, SemanticType: ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.BuiltIn } })
            .Select(Slot).ToArray();
        Assert.Contains((CompilerValueKind.Handle, ModuleBuiltInType.Handle, ModuleNullability.Nullable), cells);
        Assert.Contains((CompilerValueKind.TypeWitness, ModuleBuiltInType.RuntimeTypeId, ModuleNullability.NonNullable), cells);

        var run = await Toolchain.RunImageAsync(image, expectedTrap: "NullDeref");
        Assert.Equal("41\n1\n0\n1\n", run.StandardOutput);
        Assert.StartsWith("trap NullDeref: the frontend's message", run.StandardError, StringComparison.Ordinal);
    }

    private static (CompilerValueKind, ModuleBuiltInType, ModuleNullability) Slot(ValueSlotDescriptor slot)
    {
        var closed = Assert.IsType<ModuleTypeReference.Closed>(slot.SemanticType);
        return (slot.Kind, Assert.IsType<ModuleTypeIdentity.BuiltIn>(closed.Type.Identity).Kind, closed.Type.Nullability);
    }

    // ---- refusals -------------------------------------------------------------------------------

    private static ExecutableProgram Entry(params IrStatement[] body) =>
        new(new ModuleIdentity("program"), [], [], [new IrFunction("main", IrFunctionKind.Free, null, 0, [], IrType.I32, [.. body])], []);

    private static void Refused(ExecutableProgram program, string rule, int clause)
    {
        var result = IrVerifier.Verify(program);
        Assert.False(result.IsValid, "The program was accepted.");
        Assert.Contains(result.Errors, error => error.Rule == IrRules.Clause(rule, clause));
    }

    // spec: CMP-IR-030(2)
    [Theory]
    [InlineData(IntrinsicId.Cast)]
    [InlineData(IntrinsicId.TypeTest)]
    public void ACastOrTestOfAComputedTypeIsRefused(IntrinsicId id)
    {
        var type = new IrLocal(0, "type", IrType.TypeId) { Kind = IrLocalKind.Let };
        var program = new ExecutableProgram(new ModuleIdentity("program"), [], [], [new IrFunction("main", IrFunctionKind.Free, null, 0, [type], IrType.I32,
        [
            new IrStatement.Assign(type, Of(ModuleBuiltInType.Int32)),
            new IrStatement.Evaluate(new IrExpression.Intrinsic(id, [Get(type), new IrExpression.Null(IrType.Handle.OrNull())], IrType.Boolean)),
            new IrStatement.Return(I32(0)),
        ])], []);
        Refused(program, IrRules.Witnesses, 2);
    }

    // A witness names a purpose the loader knows.
    // spec: CMP-IR-030(2)
    [Fact]
    public void AWitnessOfAnUnknownPurposeIsRefused()
    {
        var done = new IrStatement.Return(I32(0));
        Refused(Entry(new IrStatement.Evaluate(Of(ModuleBuiltInType.Int32) with { Purpose = (RuntimeTypeIdPurpose)7 }), done), IrRules.Witnesses, 2);
    }
}
