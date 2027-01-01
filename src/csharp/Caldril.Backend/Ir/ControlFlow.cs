using System.Collections.Immutable;

namespace Caldril.Backend.Ir;

// Labelled statements, a switch's body and sequences (engineering/
// typescript-evolution/phase-3/15-lowering-exceptions-and-statements.html).
//
// Jump targets nest: every Loop, Labelled and Breakable statement encloses
// the jumps in its body, within one function.
// - Break leaves the innermost Loop or Breakable.
// - Continue continues the innermost Loop.
// - BreakTo and ContinueTo name a Labelled statement by its label. Break and
//   Continue pass a Labelled statement by.
//
// So a frontend lowers an unlabelled jump without counting the targets
// between it and its destination, and a target another lowering adds (a
// loop of its own) is handled alike. Every jump that leaves a try runs the
// finally bodies it leaves (Ir/Exceptions.cs), and none may leave a finally
// body.
public abstract partial record IrStatement
{
    // Runs Body. A BreakTo(Label) inside it continues after it; a
    // ContinueTo(Label) continues the outermost Loop of Body that encloses
    // the jump. A labelled loop is a Labelled whose body ends in its Loop
    // (`L: for (...)` is Labelled(L, [initializer, Loop])). Label is the
    // frontend's number, unique among the Labelled statements enclosing it.
    public sealed record Labelled(int Label, ImmutableArray<IrStatement> Body) : IrStatement;

    // Runs Body, which a Break inside it leaves (unless a Loop or Breakable
    // nested in Body encloses the Break): a switch's body. A Continue passes
    // it by, to the enclosing Loop.
    public sealed record Breakable(ImmutableArray<IrStatement> Body) : IrStatement;

    // Leaves the enclosing Labelled statement whose label is Label.
    public sealed record BreakTo(int Label) : IrStatement;

    // Continues the loop the enclosing Labelled statement whose label is
    // Label names: the outermost Loop of its body that encloses the jump.
    public sealed record ContinueTo(int Label) : IrStatement;
}

public abstract partial record IrExpression
{
    // Runs Effects, in order, then evaluates Value, whose value this is: the
    // comma operator, and an assignment used as a value. Effects are only
    // Evaluate, Assign, SetField, ArraySet, ShapeSet, SetForeignField and Store
    // statements, which complete or throw but never jump, and If, Loop and Try
    // statements whose jumps stay inside them (CMP-IR-007(5)).
    public sealed record Sequence(ImmutableArray<IrStatement> Effects, IrExpression Value) : IrExpression(Value.Type);
}
