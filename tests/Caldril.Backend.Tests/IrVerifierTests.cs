using System.Collections.Immutable;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Backend.Verification;
using Caldril.Core;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.Backend.Tests;

// The IR verifier (Verification/IrVerifier.cs): each rule refuses one malformed program, naming
// its rule and clause, and accepts the well-formed forms around it. The jump-target and
// exception-scope refusals the emitter used to make are pinned in ControlFlowTests and
// ExceptionTests.
public sealed class IrVerifierTests
{
    private static readonly Caldril.Modules.ModuleIdentity Identity = new("program");

    private static ExecutableProgram Program(params IrFunction[] functions) => new(Identity, [], [], [.. functions], []);

    private static IrFunction Entry(ImmutableArray<IrLocal> locals, params IrStatement[] body) =>
        new("main", IrFunctionKind.Free, null, 0, locals, IrType.ExitCode, [.. body]);

    private static IrVerificationError Refused(ExecutableProgram program, string rule)
    {
        var result = IrVerifier.Verify(program);
        Assert.False(result.IsValid, "The program was accepted.");
        return Assert.Single(result.Errors, error => error.Rule == rule);
    }

    private static void Accepted(ExecutableProgram program)
    {
        var result = IrVerifier.Verify(program);
        Assert.True(result.IsValid, string.Join("\n", result.Errors));
    }

    // spec: CMP-PIPELINE-005(1), CMP-IR-002(1)
    // spec: CMP-IR-002(3)
    // spec: CMP-EMIT-001(2), CMP-EMIT-007(1), CMP-EMIT-007(2)
    [Fact]
    public void ARefusedProgramIsAnInternalCompilerErrorBeforeAnythingIsEmitted()
    {
        var x = new IrLocal(0, "x", IrType.Number);
        var program = Program(Entry([x], Set(x, Text("one"))));

        // Every violation is reported, with its rule and the function it is in, and the program
        // is left as it was.
        var before = program.Functions[0];
        var result = IrVerifier.Verify(program);
        var error = Assert.Single(result.Errors);
        Assert.Equal("main", error.Function);
        Assert.Equal(IrRules.Clause(IrRules.NodeTyping, 2), error.Rule);
        Assert.Same(before, program.Functions[0]);

        // The emitter raises it as a compiler defect, which no frontend turns into a diagnostic.
        var refused = Assert.Throws<CompilerInvariantException>(() => ModuleEmitter.Emit(program));
        Assert.StartsWith("The IR verifier refused the program: " + error, refused.Message, StringComparison.Ordinal);
    }

    // spec: CMP-IR-036(1), CMP-IR-036(2)
    // A field that may be unassigned: a read tests the flag of the same object or is marked as
    // proved, and a write is followed by the write of the flag.
    [Fact]
    public void AFieldThatMayBeUnassignedIsReadThroughItsFlag()
    {
        var type = IrType.Of(0);
        var c = new IrLocal(0, "c", type);
        var d = new IrLocal(1, "d", type);
        IrExpression Of(IrLocal local) => new IrExpression.Local(local);
        IrExpression.GetField Value(IrLocal local) => new(Of(local), 0, IrType.Number);
        IrExpression Tested(IrLocal flag, IrLocal value) => new IrExpression.Conditional(new IrExpression.GetField(Of(flag), 1, IrType.Boolean),
            Value(value), new IrExpression.Trap(IrType.Number, Caldril.Bytecode.TrapCode.NullDeref, "'C.x' is read before it is assigned"));
        IrStatement Write(IrLocal local) => new IrStatement.SetField(Of(local), 0, new IrExpression.Number(1));
        IrStatement Mark(IrLocal local) => new IrStatement.SetField(Of(local), 1, new IrExpression.Boolean(true));
        static IrExpression Absent(IrType type) => new IrExpression.Trap(type, Caldril.Bytecode.TrapCode.NullDeref, "absent");
        ExecutableProgram With(params IrStatement[] body) => new(Identity, [],
            [new IrClass("C", null, [new IrField("x", IrType.Number) { AssignedFlag = 1 }, new IrField("<>initialized:x", IrType.Boolean)], [])],
            [Entry([c, d], [Set(c, Absent(type)), Set(d, Absent(type)), .. body])], []);

        Accepted(With(Do(Tested(c, c)), Do(Value(c) with { IsAssigned = true }), Write(c), Mark(c)));
        Refused(With(Do(Value(c))), IrRules.Clause(IrRules.UnassignedFields, 1));
        Refused(With(Do(Tested(d, c))), IrRules.Clause(IrRules.UnassignedFields, 1));
        Refused(With(Write(c)), IrRules.Clause(IrRules.UnassignedFields, 2));
        Refused(With(Write(c), Mark(d)), IrRules.Clause(IrRules.UnassignedFields, 2));
    }

    // spec: CMP-IR-002(2)
    [Fact]
    public void TheVerifierStopsAtItsErrorBudget()
    {
        var x = new IrLocal(0, "x", IrType.Number);
        var program = Program(Entry([x], [.. Enumerable.Repeat(Set(x, Text("one")), 5)]));
        Assert.Equal(5, IrVerifier.Verify(program).Errors.Length);
        Assert.Equal(2, IrVerifier.Verify(program, maxErrors: 2).Errors.Length);
    }

    private sealed record Unknown() : IrExpression(IrType.Number);

    // spec: CMP-IR-003(1)
    // spec: CMP-IR-003(2)
    // spec: CMP-IR-001(5)
    [Fact]
    public void AnUnknownNodeKindOrTypeKindIsRefused()
    {
        var x = new IrLocal(0, "x", IrType.Number);
        Assert.Contains("Unknown", Refused(Program(Entry([x], Set(x, new Unknown()))), IrRules.Clause(IrRules.NodeKinds, 1)).Message, StringComparison.Ordinal);

        var strange = new IrLocal(0, "strange", new IrType((IrTypeKind)200));
        Refused(Program(Entry([strange])), IrRules.Clause(IrRules.NodeKinds, 2));
    }

    // spec: CMP-IR-003(3)
    [Fact]
    public void AnUnknownOperatorIsRefused()
    {
        var x = new IrLocal(0, "x", IrType.Number);
        var unknown = new IrExpression.Binary((IrBinaryOperator)99, Num(1), Num(2), IrType.Number);
        Refused(Program(Entry([x], Set(x, unknown))), IrRules.Clause(IrRules.NodeKinds, 3));
        // The emitter would lower an undefined logical operator as Or.
        var b = new IrLocal(0, "b", IrType.Boolean);
        Refused(Program(Entry([b], Set(b, new IrExpression.Logical((IrLogicalOperator)7, True, False)))), IrRules.Clause(IrRules.NodeKinds, 3));
        Accepted(Program(Entry([b], Set(b, Or(True, False)))));
        // Every other kind a node or a declaration carries is a defined one too.
        Refused(Program(Entry([b], Set(b, new IrExpression.TypeOf(Num(1), (IrTypeOfKind)9)))), IrRules.Clause(IrRules.NodeKinds, 3));
        Refused(Program(Entry([x with { Kind = (IrLocalKind)9 }])), IrRules.Clause(IrRules.NodeKinds, 3));
        Refused(Program(Entry([]) with { Kind = (IrFunctionKind)9 }), IrRules.Clause(IrRules.NodeKinds, 3));
    }

    // spec: CMP-IR-004(1)
    // spec: CMP-IR-004(2)
    // spec: CMP-IR-004(3)
    // spec: CMP-IR-004(4)
    // spec: CMP-IR-009(1)
    [Fact]
    public void WhatANodeNamesMustExist()
    {
        // A call of a function the program does not have.
        Refused(Program(Entry([], Do(Call(7, IrType.Void)))), IrRules.Clause(IrRules.ProgramStructure, 1));

        // A local that is not this function's local at that slot.
        var x = new IrLocal(0, "x", IrType.Number);
        var stranger = new IrLocal(0, "x", IrType.String);
        Refused(Program(Entry([x], Set(stranger, Text("s")))), IrRules.Clause(IrRules.ProgramStructure, 2));
        // A slot that holds another index, and a parameter that is not an argument.
        Refused(Program(Entry([new IrLocal(1, "y", IrType.Number)])), IrRules.Clause(IrRules.ProgramStructure, 2));
        Refused(Program(Entry([x with { Kind = IrLocalKind.Parameter }])), IrRules.Clause(IrRules.ProgramStructure, 2));

        // A class index out of range, and a nullable scalar, which no slot represents.
        Refused(Program(Entry([new IrLocal(0, "c", IrType.Of(3))])), IrRules.Clause(IrRules.ProgramStructure, 3));
        Refused(Program(Entry([new IrLocal(0, "n", IrType.Number.OrNull())])), IrRules.Clause(IrRules.ProgramStructure, 3));

        // A span names one of the program's source names.
        var spanned = new IrStatement.Evaluate(Num(1)) { Span = new IrSpan(1, 0, 1) };
        Refused(Program(Entry([], spanned)) with { SourceNames = ["src/a.caldril"] }, IrRules.Clause(IrRules.ProgramStructure, 4));
        Accepted(Program(Entry([], spanned)) with { SourceNames = ["src/a.caldril", "src/b.caldril"] });
    }

    // spec: CMP-IR-005(1)
    // spec: CMP-IR-005(2)
    // spec: CMP-IR-005(3)
    [Fact]
    public void OperandsValuesAndArgumentsHaveTheKindsTheirNodesTake()
    {
        var x = new IrLocal(0, "x", IrType.Number);
        // (1) A condition is a Boolean.
        Refused(Program(Entry([], If(Num(1)))), IrRules.Clause(IrRules.NodeTyping, 1));
        // (2) A value flows only into a place of its representation.
        Refused(Program(Entry([x], Set(x, True))), IrRules.Clause(IrRules.NodeTyping, 2));
        // (3) A call passes as many arguments as its callee takes.
        var square = new IrFunctionBuilder("square", IrType.Number);
        var n = square.Parameter("n", IrType.Number);
        Refused(Program(Entry([], Do(Call(1, IrType.Number))), square.Build(Return(Mul(Get(n), Get(n))))),
            IrRules.Clause(IrRules.NodeTyping, 3));
        Accepted(Program(Entry([], Do(Call(1, IrType.Number, Num(2)))), square.Build(Return(Mul(Get(n), Get(n))))));
    }

    // spec: CMP-IR-006(1)
    // spec: CMP-IR-006(2)
    // spec: CMP-IR-009(1), CMP-IR-009(2)
    [Fact]
    public void ALocalIsReadOnlyWhereEveryPathHasAssignedIt()
    {
        var x = new IrLocal(0, "x", IrType.Number);
        var c = new IrLocal(1, "c", IrType.Boolean);
        var read = Do(Add(Get(x), Num(1)));
        // Assigned on one arm only.
        var oneArm = Program(Entry([x, c], Set(c, True), If(Get(c), Set(x, Num(1))), read));
        Refused(oneArm, IrRules.Clause(IrRules.DefiniteAssignment, 1));
        // Assigned on both arms, and before every break of a `while (true)`.
        Accepted(Program(Entry([x, c], Set(c, True), IfElse(Get(c), [Set(x, Num(1))], [Set(x, Num(2))]), read)));
        Accepted(Program(Entry([x, c], new IrStatement.Loop(True, [Set(x, Num(1)), Break], []), read)));
        // A frontend that reads through the zeroed frame declares it, and is not held to the rule.
        Accepted(oneArm with { DefinitelyAssignsLocals = false });
    }

    // spec: CMP-IR-011(2)
    // spec: CMP-IR-001(3)
    [Fact]
    public void ACaptureCellNeedsOnlyItsLayoutMarker()
    {
        var cell = new IrClass("<>cell", null, [new IrField("value", IrType.Number)], [], IsCell: true);
        var program = new ExecutableProgram(Identity, [], [cell], [Entry([])], []);
        Accepted(program);
        Assert.True(program.Classes[0].IsCell);
    }
}
