using System.Collections.Immutable;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Backend.Verification;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrScalars;
using static Caldril.Backend.Tests.BackendSmokeTests;

namespace Caldril.Backend.Tests;

// The scalar kinds i32 and u8, their operations and conversions, and the array allocation
// with a declared reference flag (Ir/Scalars.cs; spec/40-compiler/24-executable-ir.html, "Scalars and
// numeric operations"). One program built in IR, with no frontend, whose printed values each depend
// on one operation's kind: a wrong opcode, a missing u8 wrap or a conversion through f64 prints a
// different line. The verifier's refusals follow.
public sealed class ScalarTests
{
    private static IrExpression Print(IrExpression value) => PrintInt32(value);

    private static IrStatement.Evaluate Show(IrExpression value) => new IrStatement.Evaluate(Print(value));

    private static IrExpression.ScalarBinary Op(IrScalarOperator op, IrExpression left, IrExpression right) =>
        new IrExpression.ScalarBinary(op, left, right, op is >= IrScalarOperator.Equal ? IrType.Boolean : left.Type);

    private static IrExpression.Convert To(IrType type, IrExpression value) => new IrExpression.Convert(value, type);

    // spec: CMP-IR-018(1)
    // spec: CMP-IR-018(2)
    // spec: CMP-IR-018(3)
    // spec: CMP-IR-019(1)
    // spec: CMP-IR-007(5)
    [Fact]
    public async Task EachScalarKindHasItsOwnOperationsConversionsAndArrays()
    {
        var max = new IrLocal(0, "max", IrType.I32);
        var b = new IrLocal(1, "b", IrType.U8);
        var bytes = new IrLocal(2, "bytes", IrType.ArrayOf(IrType.U8));
        var index = new IrLocal(3, "index", IrType.I32);
        var sum = new IrLocal(4, "sum", IrType.I32);
        var run = await Toolchain.EmitAndRunAsync(std =>
        {
            var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [max, b, bytes, index, sum], IrType.I32,
            [
                new IrStatement.Assign(max, I32(int.MaxValue)),
                Show(Op(IrScalarOperator.Add, new IrExpression.Local(max), I32(1))),                 // wraps: -2147483648
                Show(Op(IrScalarOperator.ShiftLeft, I32(1), I32(33))),                             // masked count: 2
                Show(Op(IrScalarOperator.ShiftRight, I32(-8), I32(1))),                            // keeps the sign: -4
                Show(Op(IrScalarOperator.BitwiseXor, I32(5), I32(-1))),                            // -6
                new IrStatement.Assign(b, U8(250)),
                Show(To(IrType.I32, Op(IrScalarOperator.Add, new IrExpression.Local(b), U8(10)))), // u8 wraps: 4
                Show(To(IrType.I32, To(IrType.Number, I32(-3)))),                                  // -3
                Show(To(IrType.I32, new IrExpression.Conditional(Op(IrScalarOperator.Less, I32(-1), I32(0)), I32(1), I32(0)))),
                // An array of u8 allocated with its declared flag, filled by a loop inside a sequence.
                new IrStatement.Assign(bytes, new IrExpression.AllocateArray(IrType.ArrayOf(IrType.U8), false, I32(3))),
                new IrStatement.Assign(sum, new IrExpression.Sequence(
                [
                    new IrStatement.Assign(index, I32(0)),
                    new IrStatement.Loop(Op(IrScalarOperator.Less, new IrExpression.Local(index), I32(3)),
                    [
                        new IrStatement.Evaluate(new IrExpression.Intrinsic(IntrinsicId.ArraySet,
                            [new IrExpression.Local(bytes), new IrExpression.Local(index), To(IrType.U8, Op(IrScalarOperator.ShiftLeft, new IrExpression.Local(index), I32(6)))],
                            IrType.Void)),
                        new IrStatement.Assign(index, Op(IrScalarOperator.Add, new IrExpression.Local(index), I32(1))),
                    ], []),
                ], To(IrType.I32, new IrExpression.Intrinsic(IntrinsicId.ArrayGet, [new IrExpression.Local(bytes), I32(2)], IrType.U8)))),
                Show(new IrExpression.Local(sum)),                                                 // 128
                new IrStatement.Return(I32(3)),
            ]);
            return Program(std, [], [main], []);
        });

        Assert.Equal(3, run.ExitCode);
        Assert.Equal(string.Concat(Expected.Select(static line => line + "\n")), run.StandardOutput);
    }

    private static readonly string[] Expected = ["-2147483648", "2", "-4", "-6", "4", "-3", "1", "128"];

    private static ExecutableProgram Verified(params IrStatement[] body) =>
        new(new Caldril.Modules.ModuleIdentity("program"), [], [],
            [new IrFunction("main", IrFunctionKind.Free, null, 0, [new IrLocal(0, "x", IrType.I32)], IrType.I32, [.. body])], []);

    private static IrVerificationError Refused(ExecutableProgram program, string rule, int clause)
    {
        var result = IrVerifier.Verify(program);
        Assert.False(result.IsValid, "The program was accepted.");
        return Assert.Single(result.Errors, error => error.Rule == IrRules.Clause(rule, clause));
    }

    // spec: CMP-IR-019(2)
    [Fact]
    public void AnAllocationWhoseReferenceFlagIsNotItsElementsTracednessIsRefused()
    {
        static IrStatement Allocate(IrType element, bool flag) =>
            new IrStatement.Evaluate(new IrExpression.AllocateArray(IrType.ArrayOf(element), flag, I32(1)));

        // A string array whose flag says scalars would let the collector miss its references; an
        // i32 array whose flag says references would have it trace scalars.
        Refused(Verified(Allocate(IrType.String, false), new IrStatement.Return(I32(0))), IrRules.ArrayAllocation, 2);
        Refused(Verified(Allocate(IrType.I32, true), new IrStatement.Return(I32(0))), IrRules.ArrayAllocation, 2);
        Assert.True(IrVerifier.Verify(Verified(Allocate(IrType.String, true), Allocate(IrType.I32, false), new IrStatement.Return(I32(0)))).IsValid);
    }

    // spec: CMP-IR-018(2)
    // spec: CMP-IR-007(5)
    [Fact]
    public void MixedScalarKindsAndAJumpOutOfASequenceAreRefused()
    {
        Refused(Verified(new IrStatement.Return(Op(IrScalarOperator.Add, I32(1), U8(1)))), IrRules.ScalarKinds, 2);
        // A 64-bit integer has no operations: its bits only move.
        var wide = new IrLocal(1, "wide", IrType.I64);
        var sum = new IrExpression.ScalarBinary(IrScalarOperator.Add, new IrExpression.Local(wide), new IrExpression.Local(wide), IrType.I64);
        var program = Verified(new IrStatement.Evaluate(sum), new IrStatement.Return(I32(0)));
        Refused(program with { Functions = [program.Functions[0] with { Locals = [.. program.Functions[0].Locals, wide] }] }, IrRules.ScalarKinds, 2);
        // A break inside an effect that leaves the sequence for an enclosing loop.
        Refused(Verified(
            new IrStatement.Loop(new IrExpression.Boolean(true),
                [new IrStatement.Evaluate(new IrExpression.Sequence([new IrStatement.If(new IrExpression.Boolean(true), [new IrStatement.Break()], [])], I32(0)))], []),
            new IrStatement.Return(I32(0))), IrRules.JumpTargets, 5);
    }
}
