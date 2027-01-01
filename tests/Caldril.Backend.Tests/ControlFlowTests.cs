using System.Collections.Immutable;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Core;
using static Caldril.Backend.Tests.BackendSmokeTests;

namespace Caldril.Backend.Tests;

// Labelled statements, breakable bodies, labelled jumps and sequences in the backend
// (Ir/ControlFlow.cs; phase-3/15-lowering-exceptions-and-statements.md). What they run is
// tested from TypeScript source (StatementTests, ExceptionLoweringTests); these pin the
// IR verifier's refusals of IR no frontend should build, before any module is written.
public sealed class ControlFlowTests
{
    // spec: CMP-IR-007(1)
    // spec: CMP-IR-007(2)
    // spec: CMP-IR-007(3)
    // spec: CMP-IR-007(4)
    // spec: CMP-IR-007(5)
    [Fact]
    public async Task MisplacedJumpsAndEffectsAreRefusedByTheVerifier()
    {
        var std = await Toolchain.StandardLibraryAsync();
        var n = new IrLocal(0, "n", IrType.Number);

        void Refused(string expected, ImmutableArray<IrStatement> body)
        {
            var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [n], IrType.ExitCode, body);
            var error = Assert.Throws<CompilerInvariantException>(() => ModuleEmitter.Emit(Program(std, [], [main], [])));
            Assert.Contains(expected, error.Message, StringComparison.Ordinal);
        }

        // A Continue passes a Breakable by, and here finds no loop.
        Refused("A continue needs an enclosing loop", [new IrStatement.Breakable([new IrStatement.Continue()])]);
        // A Break passes a Labelled statement by.
        Refused("A break needs an enclosing loop or Breakable", [new IrStatement.Labelled(0, [new IrStatement.Break()])]);
        Refused("must be inside the Labelled statement with that label", [new IrStatement.BreakTo(3)]);
        Refused("must be inside the Labelled statement with that label",
            [new IrStatement.Labelled(0, []), new IrStatement.Labelled(1, [new IrStatement.BreakTo(0)])]);
        Refused("needs a loop inside that Labelled statement",
            [new IrStatement.Labelled(0, [new IrStatement.Breakable([new IrStatement.ContinueTo(0)])])]);
        Refused("is already used by an enclosing Labelled statement",
            [new IrStatement.Labelled(0, [new IrStatement.Labelled(0, [])])]);
        Refused("A sequence's effect cannot be Break",
        [
            new IrStatement.Loop(new IrExpression.Boolean(true),
                [new IrStatement.Assign(n, new IrExpression.Sequence([new IrStatement.Break()], new IrExpression.Number(1)))], []),
        ]);
        Refused("cannot leave a sequence's effect",
        [
            new IrStatement.Loop(new IrExpression.Boolean(true),
                [new IrStatement.Assign(n, new IrExpression.Sequence([new IrStatement.Try([new IrStatement.Break()], null, [])], new IrExpression.Number(1)))], []),
        ]);
        Refused("cannot leave a finally body",
            [new IrStatement.Labelled(0, [new IrStatement.Try([], null, [new IrStatement.BreakTo(0)])])]);
    }
}
