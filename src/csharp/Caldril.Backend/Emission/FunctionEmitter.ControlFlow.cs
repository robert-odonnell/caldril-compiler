using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Bytecode;

namespace Caldril.Backend.Emission;

// Labelled statements, breakable bodies, labelled jumps and sequences
// (Ir/ControlFlow.cs).
//
// A Labelled or Breakable statement is a jump target on the loop stack, as
// a Loop is: its break label is the end of its body, and it has no continue
// label of its own. `blocks` marks which depths of the stack are such
// statements; every other depth is a Loop. Break and Continue skip the
// blocks they pass by, so with no block on the stack they jump exactly as
// the Loop arms always have. Jumps leave try statements through Leave
// (FunctionEmitter.Exceptions.cs), which runs the finally bodies they leave.
internal sealed partial class FunctionEmitter
{
    // The Labelled and Breakable statements being emitted, by their depth in
    // the loop stack (0 is the outermost target); Label is null for a
    // Breakable.
    private readonly Dictionary<int, int?> blocks = [];

    private void EmitLabelled(IrStatement.Labelled labelled)
    {
        if (blocks.ContainsValue(labelled.Label))
            throw new NotSupportedException($"The label {labelled.Label} is already used by an enclosing Labelled statement.");
        EmitJumpTarget(labelled.Label, labelled.Body);
    }

    private void EmitBreakable(IrStatement.Breakable breakable) => EmitJumpTarget(null, breakable.Body);

    private void EmitJumpTarget(int? label, ImmutableArray<IrStatement> body)
    {
        var end = code.CreateLabel();
        loops.Push((end, end));
        var depth = loops.Count - 1;
        blocks[depth] = label;
        EmitBlock(body);
        blocks.Remove(depth);
        loops.Pop();
        code.MarkLabel(end);
    }

    // CMP-IR-007(1)-(2). Both conditional and unconditional jumps use
    // the same target and the same depth for deciding which scopes they leave.
    private (int Depth, LabelId Label)? ResolveJump(IrStatement statement)
    {
        var depth = statement switch
        {
            IrStatement.Break => Innermost(static (blocks, depth) => !blocks.TryGetValue(depth, out var label) || label is null,
                "A break needs an enclosing loop or Breakable."),
            IrStatement.Continue => Innermost(static (blocks, depth) => !blocks.ContainsKey(depth), "A continue needs an enclosing loop."),
            IrStatement.BreakTo jump => LabelDepth(jump.Label),
            IrStatement.ContinueTo jump => ContinueDepth(jump.Label),
            _ => -1
        };
        if (depth < 0)
            return null;
        var target = loops.ElementAt(loops.Count - 1 - depth);
        return (depth, statement is IrStatement.Continue or IrStatement.ContinueTo ? target.Continue : target.Break);
    }

    // The outermost Loop inside the Labelled statement.
    private int ContinueDepth(int label)
    {
        for (var depth = LabelDepth(label) + 1; depth < loops.Count; depth++)
        {
            if (!blocks.ContainsKey(depth))
                return depth;
        }
        throw new NotSupportedException($"A continue to the label {label} needs a loop inside that Labelled statement.");
    }

    private int Innermost(Func<Dictionary<int, int?>, int, bool> matches, string error)
    {
        for (var depth = loops.Count - 1; depth >= 0; depth--)
        {
            if (matches(blocks, depth))
                return depth;
        }
        throw new NotSupportedException(error);
    }

    private int LabelDepth(int label)
    {
        foreach (var (depth, blockLabel) in blocks)
        {
            if (blockLabel == label)
                return depth;
        }
        throw new NotSupportedException($"A jump to the label {label} must be inside the Labelled statement with that label.");
    }

    private Flow EmitIf(IrStatement.If statement)
    {
        if (EmitGuard(statement) || EmitPresentField(statement))
            return Flow.CanFallThrough;
        if (statement.Then.IsEmpty && statement.Else.IsEmpty)
        {
            Release(Value(statement.Condition));
            return Flow.CanFallThrough;
        }

        // A switch case can branch straight to its section. Keep the jump
        // through Leave if it crosses any region, even a catch-only try.
        if (statement.Else.IsEmpty && statement.Then is [var jump] && ResolveJump(jump) is { } target &&
            (scopes.Count == 0 || scopes[^1].Loops <= target.Depth))
        {
            EmitJumpIfTrue(statement.Condition, target.Label);
            return Flow.CanFallThrough;
        }

        var otherwise = code.CreateLabel();
        if (statement.Then.IsEmpty)
        {
            EmitJumpIfTrue(statement.Condition, otherwise);
            EmitBlock(statement.Else);
            code.MarkLabel(otherwise);
            return Flow.CanFallThrough;
        }

        EmitJumpIfFalse(statement.Condition, otherwise);
        var thenFlow = EmitBlock(statement.Then);
        if (statement.Else.IsEmpty)
        {
            code.MarkLabel(otherwise);
            return Flow.CanFallThrough;
        }
        if (thenFlow == Flow.Terminates)
        {
            code.MarkLabel(otherwise);
            return EmitBlock(statement.Else);
        }

        var end = code.CreateLabel();
        code.EmitBranch(end);
        code.MarkLabel(otherwise);
        EmitBlock(statement.Else);
        code.MarkLabel(end);
        return Flow.CanFallThrough;
    }

    private void EmitJumpIfFalse(IrExpression condition, LabelId target) =>
        EmitConditionalJump(condition, target, whenTrue: false);

    private void EmitJumpIfTrue(IrExpression condition, LabelId target) =>
        EmitConditionalJump(condition, target, whenTrue: true);

    private void EmitConditionalJump(IrExpression condition, LabelId target, bool whenTrue)
    {
        // spec: CMP-IR-007. Invert the branch, keeping the exact absence.
        if (condition is IrExpression.Binary { Operator: IrBinaryOperator.NotEqual, Right: IrExpression.Null } comparison &&
            !IsGenericComparison(comparison))
        {
            condition = comparison with { Operator = IrBinaryOperator.Equal };
            whenTrue = !whenTrue;
        }
        if (JumpOnMissingNumber(condition, target, whenTrue)) return;
        if (condition is not (IrExpression.Logical or IrExpression.Unary { Operator: IrUnaryOperator.Not } or IrExpression.Sequence))
        {
            var value = Value(condition);
            if (whenTrue)
                code.EmitBranchTrue(value, target);
            else
                code.EmitBranchFalse(value, target);
            Release(value);
            return;
        }

        Caldril.Core.CompilationBudget.Checkpoint();
        using var span = EnterSpan(condition.Span);
        switch (condition)
        {
            case IrExpression.Logical { Operator: IrLogicalOperator.And } andAlso when !whenTrue:
                EmitJumpIfFalse(andAlso.Left, target);
                EmitJumpIfFalse(andAlso.Right, target);
                break;
            case IrExpression.Logical { Operator: IrLogicalOperator.Or } orElse when whenTrue:
                EmitJumpIfTrue(orElse.Left, target);
                EmitJumpIfTrue(orElse.Right, target);
                break;
            case IrExpression.Logical logical:
                // The left operand can decide the result in favour of fall-through.
                var skip = code.CreateLabel();
                EmitConditionalJump(logical.Left, skip, !whenTrue);
                EmitConditionalJump(logical.Right, target, whenTrue);
                code.MarkLabel(skip);
                break;
            case IrExpression.Unary unary:
                // Only reverse the branch: !(x < y) differs from x >= y for NaN.
                EmitConditionalJump(unary.Operand, target, !whenTrue);
                break;
            case IrExpression.Sequence sequence:
                EmitEffects(sequence);
                EmitConditionalJump(sequence.Value, target, whenTrue);
                break;
        }
    }

    private void EmitEffects(IrExpression.Sequence sequence)
    {
        foreach (var effect in sequence.Effects)
        {
            // An If, a Loop or a Try whose jumps stay inside it (CMP-IR-007(5)) completes or throws too.
            if (effect is not (IrStatement.Evaluate or IrStatement.Assign or IrStatement.SetField or IrStatement.ArraySet or IrStatement.ShapeSet or IrStatement.SetForeignField or
                IrStatement.If or IrStatement.Loop or IrStatement.Try))
                throw new NotSupportedException($"A sequence's effect cannot be {effect.GetType().Name}: only Evaluate, Assign, SetField, ArraySet, ShapeSet, SetForeignField, If, Loop and Try.");
            EmitStatement(effect);
        }
    }

    private static int WidestControlFlow(IrStatement statement) => statement switch
    {
        IrStatement.Labelled labelled => WidestCall(labelled.Body),
        IrStatement.Breakable breakable => WidestCall(breakable.Body),
        _ => 0
    };

    private static int WidestSequence(IrExpression.Sequence sequence) =>
        Math.Max(WidestCall(sequence.Effects), WidestCall(sequence.Value));
}
