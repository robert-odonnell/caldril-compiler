using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Rmod;

namespace Caldril.Backend.Emission;

internal sealed partial class FunctionEmitter
{
    // Emits what runs before the first turn, and returns what ends each one. A short condition is
    // tested again at the foot of the loop, so a turn takes one branch and not two.
    private Action EmitLoopTest(IrStatement.Loop loop, LabelId top, LabelId end, out Register? bound)
    {
        bound = null;
        var isShort = !preserveDebugLocals && IsShort(loop.Condition);
        if (!preserveDebugLocals && loop.Condition is IrExpression.Binary
            {
                Operator: IrBinaryOperator.Less,
                Left: IrExpression.Local index,
                Right: IrExpression.ArrayLength { Array: IrExpression.Local array } length
            } && index.Type == IrType.Number &&
            PreservesLength(loop.Body, array.Source) && PreservesLength(loop.Step, array.Source))
        {
            // Only a plain numeric local precedes the read. It cannot trap or
            // affect the array. The first test still executes ARR_LEN_F64, even
            // for zero trips. Keep its register reserved through the backedge.
            using var span = EnterSpan(loop.Condition.Span);
            // Reserve in source order so the bound does not displace a
            // promoted counter and force a copy of its initializer.
            var current = Acquire(index.Type);
            var size = Value(length);
            bound = size;
            Compare(current, whenTrue: false, end);
            Release(current);
            EmitLoopConstants(loop);
            code.MarkLabel(top);
            return () =>
            {
                using var again = EnterSpan(loop.Condition.Span);
                var next = Acquire(index.Type);
                Compare(next, whenTrue: true, top);
                Release(next);
            };

            void Compare(Register counter, bool whenTrue, LabelId target)
            {
                using (EnterSpan(index.Span))
                    code.EmitLoadLocal(counter, Slot(index.Source));
                var more = Acquire(IrType.Boolean);
                code.EmitBinary(OpCode.F64LessThan, more, counter, size);
                if (whenTrue)
                    code.EmitBranchTrue(more, target);
                else
                    code.EmitBranchFalse(more, target);
                Release(more);
            }
        }

        // CMP-IR-007, VM-VER-010(4). An empty true loop still dispatches the backedge.
        if (loop.Condition is IrExpression.Boolean { Value: true })
        {
            EmitLoopConstants(loop);
            code.MarkLabel(top);
            return () => code.EmitBranch(top);
        }
        if (isShort)
        {
            EmitJumpIfFalse(loop.Condition, end);
            EmitLoopConstants(loop);
            code.MarkLabel(top);
            return () => EmitJumpIfTrue(loop.Condition, top);
        }
        EmitLoopConstants(loop, testsFirst: true);
        code.MarkLabel(top);
        EmitJumpIfFalse(loop.Condition, end);
        return () => code.EmitBranch(top);
    }

    // Whether a condition is small enough to be written twice.
    private static bool IsShort(IrExpression condition)
    {
        const int MaximumNodes = 12;
        var nodes = 0;
        return Short(condition);

        bool Short(IrExpression expression) => ++nodes <= MaximumNodes && expression switch
        {
            IrExpression.Local or IrExpression.Number or IrExpression.Boolean or IrExpression.String or IrExpression.Null => true,
            IrExpression.Unary unary => Short(unary.Operand),
            IrExpression.Binary binary => !IsGenericComparison(binary) && Short(binary.Left) && Short(binary.Right),
            IrExpression.Logical logical => Short(logical.Left) && Short(logical.Right),
            IrExpression.ArrayLength length => Short(length.Array),
            IrExpression.GetField field => Short(field.Target),
            IrExpression.IsNull test => Short(test.Value),
            IrExpression.IsAbsence test => Short(test.Value),
            _ => false
        };
    }

    // The numbers that a whole turn uses, loaded once before the first. The allocator
    // reads them from there while they are held, and drops those nothing reads. One that only a
    // later part of the turn uses is loaded for nothing when the first turn leaves the loop before it.
    private void EmitLoopConstants(IrStatement.Loop loop, bool testsFirst = false)
    {
        if (!AllocatorDropsInstructions)
            return;
        const int MaximumConstants = 8;
        var constants = new List<(double Value, bool IsIndex)>();
        if (testsFirst)
            Read(loop.Condition);
        if (loop.Body.All(Collect))
            loop.Step.All(Collect);
        foreach (var (value, isIndex) in constants)
        {
            if (isIndex)
            {
                Release(Int32Operand(new IrExpression.Number(value)));
                continue;
            }
            var register = Acquire(IrType.Number);
            code.EmitF64Const(register, value);
            Release(register);
        }

        // False at a statement after which nothing of the turn runs.
        bool Collect(IrStatement statement)
        {
            switch (statement)
            {
                case IrStatement.Assign assign:
                    Read(assign.Value);
                    return true;
                case IrStatement.Evaluate evaluate:
                    Read(evaluate.Expression);
                    return true;
                case IrStatement.SetField set:
                    Read(set.Target);
                    Read(set.Value);
                    return true;
                case IrStatement.ArraySet set:
                    Read(set.Array);
                    Read(set.Index);
                    Read(set.Value);
                    return true;
                case IrStatement.If test:
                    Read(test.Condition);
                    return test.Then.All(Continues) || test.Else.All(Continues);
                // spec: CMP-IR-007(1). A label around the body is
                // the destination of continue. Its first steps still run.
                case IrStatement.Labelled labelled:
                    return labelled.Body.All(Collect);
                case IrStatement.Loop inner:
                    Read(inner.Condition);
                    return true;
                default:
                    return Continues(statement);
            }
        }

        static bool Continues(IrStatement statement) => statement switch
        {
            IrStatement.Assign or IrStatement.Evaluate or IrStatement.SetField or IrStatement.ArraySet or IrStatement.ShapeSet => true,
            IrStatement.If test => test.Then.All(Continues) && test.Else.All(Continues),
            _ => false
        };

        void Keep(double value, bool isIndex)
        {
            if (constants.Count < MaximumConstants && !constants.Exists(held => held.IsIndex == isIndex &&
                BitConverter.DoubleToInt64Bits(held.Value) == BitConverter.DoubleToInt64Bits(value)))
                constants.Add((value, isIndex));
        }

        // What the expression always evaluates.
        void Read(IrExpression expression)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            switch (expression)
            {
                case IrExpression.Number number:
                    Keep(number.Value, isIndex: false);
                    break;
                case IrExpression.ArrayLength length:
                    Read(length.Array);
                    break;
                case IrExpression.Unary unary:
                    Read(unary.Operand);
                    break;
                case IrExpression.Binary binary:
                    Read(binary.Left);
                    Read(binary.Right);
                    break;
                case IrExpression.Logical logical:
                    Read(logical.Left);
                    break;
                case IrExpression.Conditional conditional:
                    Read(conditional.Condition);
                    break;
                case IrExpression.ArrayGet get:
                    Read(get.Array);
                    if (get.Index is IrExpression.Number { Value: var position })
                        Keep(position, isIndex: true);
                    else
                        Read(get.Index);
                    break;
                case IrExpression.GetField field:
                    Read(field.Target);
                    break;
                case IrExpression.Call call:
                    foreach (var argument in call.Arguments)
                        if (argument is not IrExpression.Number)
                            Read(argument);
                    break;
                case IrExpression.Intrinsic intrinsic:
                    foreach (var argument in intrinsic.Arguments)
                        if (argument is not IrExpression.Number || intrinsic.Id == IntrinsicId.F64Remainder)
                            Read(argument);
                    break;
            }
        }
    }

    private bool? entersFinally;

    private static bool EntersFinally(ImmutableArray<IrStatement> block) => block.Any(static statement => statement switch
    {
        IrStatement.Try @try => @try is { Finally: not null, FinallyKind: IrFinallyKind.Handler } || EntersFinally(@try.Body) ||
            @try.Catch is { } @catch && EntersFinally(@catch.Body) || @try.Finally is { } body && EntersFinally(body),
        IrStatement.If test => EntersFinally(test.Then) || EntersFinally(test.Else),
        IrStatement.Loop loop => EntersFinally(loop.Body) || EntersFinally(loop.Step),
        IrStatement.Labelled labelled => EntersFinally(labelled.Body),
        IrStatement.Breakable breakable => EntersFinally(breakable.Body),
        _ => false
    });

    // VM-FIBER-006, INTRINSIC-ARRAY-009. Aliases may already exist. Reject mutation
    // through ANY receiver, calls (including implicit dispatch), suspension,
    // and stores. Only plain local writes can pass, never to the receiver.
    // With a counter, also require at least one indexed read and reject
    // every other use of that local (including a write or capture).
    private static bool PreservesLength(ImmutableArray<IrStatement> block, IrLocal array, IrLocal? counter = null)
    {
        var indexed = false;

        bool ReadOnly(IrExpression expression)
        {
            if (counter is not null && expression is IrExpression.ArrayGet { Index: IrExpression.Local i } get &&
                i.Source == counter)
            {
                indexed = true;
                return ReadOnly(get.Array);
            }
            return expression switch
            {
                IrExpression.Local l => l.Source.Index != counter?.Index,
                IrExpression.Number or IrExpression.Boolean or IrExpression.String => true,
                IrExpression.ArrayLength l => ReadOnly(l.Array),
                // spec: OPCODE-010(3). An integer bounds test and its failure
                // path leave the array alone. The access still checks its site.
                IrExpression.Intrinsic(IntrinsicId.F64Trunc, [var input], _) => ReadOnly(input),
                IrExpression.ArrayGet g => ReadOnly(g.Array) && ReadOnly(g.Index),
                IrExpression.Binary b => b.Left.Type == IrType.Number && b.Right.Type == IrType.Number &&
                    ReadOnly(b.Left) && ReadOnly(b.Right),
                IrExpression.Logical l => ReadOnly(l.Left) && ReadOnly(l.Right),
                IrExpression.Unary u => ReadOnly(u.Operand),
                _ => false
            };
        }

        bool Safe(IrStatement statement) => statement switch
        {
            IrStatement.Assign a => a.Target.Index != array.Index && a.Target.Index != counter?.Index &&
                !a.Target.Type.IsArray && ReadOnly(a.Value),
            IrStatement.Evaluate e => ReadOnly(e.Expression),
            IrStatement.If i => ReadOnly(i.Condition) && i.Then.All(Safe) && i.Else.All(Safe),
            IrStatement.Labelled l => l.Body.All(Safe),
            IrStatement.Trap or IrStatement.Break or IrStatement.Continue => true,
            _ => false
        };
        return block.All(Safe) && (counter is null || indexed);
    }

    private (IrLocal Local, Register Index)? induction;

    // Only adjacent initialization and loop at function scope. No surrounding
    // handler can observe a stale counter on a trap. Restore the source number
    // once on normal exit, including break. No conversions on the backedge.
    private bool TryEmitInduction(IrStatement.Assign init, IrStatement.Loop loop)
    {
        var counter = init.Target;
        if (preserveDebugLocals || counter.Type != IrType.Number ||
            init.Value is not IrExpression.Number zero || BitConverter.DoubleToInt64Bits(zero.Value) != 0 ||
            loop.Condition is not IrExpression.Binary(IrBinaryOperator.Less, IrExpression.Local test,
                IrExpression.ArrayLength { Array: IrExpression.Local array } length, _) ||
            test.Source != counter ||
            loop.Step is not [IrStatement.Assign(var target, IrExpression.Binary(IrBinaryOperator.Add,
                IrExpression.Local previous, IrExpression.Number(1), _))] ||
            target != counter || previous.Source != counter ||
            !PreservesLength(loop.Body, array.Source, counter))
            return false;

        Caldril.Core.CompilationBudget.Checkpoint();
        var index = Acquire(Int32);
        using (EnterSpan(init.Span))
            code.EmitI32Const(index, 0);
        using var span = EnterSpan(loop.Span);
        // INTRINSIC-ARRAY-004. Array lengths are nonnegative i32. The strict test guarantees
        // index + 1 <= length, even for a maximal array.
        var bound = Acquire(Int32);
        using (EnterSpan(loop.Condition.Span))
        {
            var size = Value(length);
            code.EmitUnary(OpCode.F64ToI32, bound, size);
            Release(size);
        }
        var one = Acquire(Int32);
        code.EmitI32Const(one, 1);
        var top = code.CreateLabel();
        var step = code.CreateLabel();
        var end = code.CreateLabel();
        var more = Acquire(IrType.Boolean);
        code.EmitI32LessThan(more, index, bound);
        code.EmitBranchFalse(more, end);
        Release(more);
        EmitLoopConstants(loop with { Step = [] });
        code.MarkLabel(top);
        loops.Push((end, step));
        induction = (counter, index);
        EmitBlock(loop.Body);
        induction = null;
        loops.Pop();
        code.MarkLabel(step);
        using (EnterSpan(loop.Step[0].Span))
            code.EmitI32Add(index, index, one);
        more = Acquire(IrType.Boolean);
        code.EmitI32LessThan(more, index, bound);
        code.EmitBranchTrue(more, top);
        Release(more);
        code.MarkLabel(end);
        var number = Acquire(IrType.Number);
        code.EmitUnary(OpCode.I32ToF64, number, index);
        code.EmitStoreLocal(Slot(counter), number);
        Release(number);
        Release(index);
        Release(one);
        Release(bound);
        return true;
    }
}
