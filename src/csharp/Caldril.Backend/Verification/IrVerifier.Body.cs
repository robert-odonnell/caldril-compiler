using System.Collections.Immutable;
using Caldril.Backend.Ir;

namespace Caldril.Backend.Verification;

// One function body: known node kinds (CMP-IR-003), node typing
// (CMP-IR-005), definite assignment (CMP-IR-006), jump targets
// (CMP-IR-007) and exception scopes (CMP-IR-008), in one walk.
//
// Definite assignment follows the structured control flow forward. A state is the set of local
// slots assigned on every path to a point, or null where no path reaches. A body's arguments are
// assigned on entry; Assign, Let and a catch's bindings assign. Paths join by intersection: the
// arms of an If, a Conditional and a Logical's skipped right operand; the exits of a Loop (its
// condition, unless it is the constant true, and every Break of it) and of a Labelled or Breakable
// statement (falling through, and every jump to it). A loop's body is entered from its condition
// only, so its first iteration decides. An error can be raised anywhere in a try body, so a catch
// and a finally start from the state before the try. Code no path reaches is not checked.
internal sealed partial class BodyVerifier
{
    private readonly ExecutableProgram program;
    private readonly IrFunction function;
    private readonly ErrorSink errors;
    private readonly List<Target> targets = [];

    public BodyVerifier(ProgramVerifier owner, IrFunction function)
    {
        program = owner.Program;
        errors = owner.Errors;
        this.function = function;
    }

    public void Run()
    {
        Span(function.Span);
        // A program that does not declare definite assignment keeps no states: every other rule
        // is checked the same without them.
        if (!program.DefinitelyAssignsLocals)
        {
            Block(function.Body, null);
            return;
        }
        var state = new bool[function.Locals.Length];
        for (var slot = 0; slot < Math.Min(function.ArgumentCount, state.Length); slot++)
            state[slot] = true;
        Block(function.Body, state);
    }

    // ---- reporting ------------------------------------------------------------------------------

    private void Error(string rule, int clause, string message) => errors.Add(rule, clause, function.Name, message);

    private static string Describe(IrType type) => ProgramVerifier.Describe(type);

    private void Span(IrSpan? span)
    {
        if (span is { } value && (uint)value.Source >= (uint)program.SourceNames.Length)
            Error(IrRules.ProgramStructure, 4, $"A span names source {value.Source}, which is not in the program's {program.SourceNames.Length} source names.");
    }

    // ---- statements -----------------------------------------------------------------------------

    private bool[]? Block(ImmutableArray<IrStatement> statements, bool[]? state)
    {
        for (var index = 0; index < statements.Length; index++)
        {
            if (errors.Full)
                return null;
            state = Statement(statements[index], state);
            if (statements[index] is IrStatement.SetField write)
                CheckAssignedWrite(write, index + 1 < statements.Length ? statements[index + 1] : null);   // IrVerifier.Unset.cs
        }
        return state;
    }

    private bool[]? Statement(IrStatement statement, bool[]? state)
    {
        Span(statement.Span);
        switch (statement)
        {
            case IrStatement.Evaluate evaluate:
                return Expression(evaluate.Expression, state);
            case IrStatement.Assign assign:
                state = Expression(assign.Value, state);
                if (Local(assign.Target, "An assignment's target"))
                    Fits(assign.Value.Type, assign.Target.Type, $"A value assigned to local '{assign.Target.Name}'");
                return Assign(state, assign.Target);
            case IrStatement.SetField setField:
                state = Expression(setField.Target, state);
                state = Expression(setField.Value, state);
                if (FieldType(setField.Target.Type, setField.Field, "A field write") is { } field)
                    Fits(setField.Value.Type, field, "A value written to a field");
                RecordFieldWrite(setField.Target.Type, "A field write");   // IrVerifier.Records.cs
                return state;
            case IrStatement.If @if:
            {
                state = Expression(@if.Condition, state);
                RequireBoolean(@if.Condition, "An if's condition");
                var constant = (@if.Condition as IrExpression.Boolean)?.Value;
                var then = Block(@if.Then, constant == false ? null : Copy(state));
                var otherwise = Block(@if.Else, constant == true ? null : Copy(state));
                return Join(then, otherwise);
            }
            case IrStatement.Loop loop:
            {
                var target = new LoopTarget();
                state = Expression(loop.Condition, state);
                RequireBoolean(loop.Condition, "A loop's condition");
                var always = loop.Condition is IrExpression.Boolean { Value: true };
                targets.Add(target);
                var end = Block(loop.Body, Copy(state));
                targets.RemoveAt(targets.Count - 1);
                target.Continues.Add(end);
                // The step runs after the body and on continue, outside the loop's own targets.
                Block(loop.Step, target.Continues.State);
                if (!always)
                    target.Breaks.Add(state);
                return target.Breaks.State;
            }
            case IrStatement.Break:
                return Jump(static target => target is LoopTarget or BreakableTarget, toContinue: false, "A break needs an enclosing loop or Breakable", state);
            case IrStatement.Continue:
                return Jump(static target => target is LoopTarget, toContinue: true, "A continue needs an enclosing loop", state);
            case IrStatement.Labelled labelled:
            {
                if (targets.OfType<LabelledTarget>().Any(target => target.Label == labelled.Label))
                    Error(IrRules.JumpTargets, 3, $"The label {labelled.Label} is already used by an enclosing Labelled statement.");
                var target = new LabelledTarget(labelled.Label);
                targets.Add(target);
                var end = Block(labelled.Body, state);
                targets.RemoveAt(targets.Count - 1);
                target.Breaks.Add(end);
                return target.Breaks.State;
            }
            case IrStatement.Breakable breakable:
            {
                var target = new BreakableTarget();
                targets.Add(target);
                var end = Block(breakable.Body, state);
                targets.RemoveAt(targets.Count - 1);
                target.Breaks.Add(end);
                return target.Breaks.State;
            }
            case IrStatement.BreakTo breakTo:
                return LabelledJump(breakTo.Label, toContinue: false, state);
            case IrStatement.ContinueTo continueTo:
                return LabelledJump(continueTo.Label, toContinue: true, state);
            case IrStatement.Return @return:
                return Return(@return, state);
            case IrStatement.Throw @throw:
                return Throw(@throw, state);
            case IrStatement.Rethrow rethrow:
                Local(rethrow.Caught, "A rethrow's binding");
                Read(rethrow.Caught, state);
                if (!targets.OfType<CatchTarget>().Any(target => target.Binding.Index == rethrow.Caught.Index))
                    Error(IrRules.ExceptionScopes, 4, $"A rethrow of '{rethrow.Caught.Name}' must be inside the catch that binds it.");
                return null;
            case IrStatement.Try @try:
                return Try(@try, state);
            case IrStatement.ThrowCode throwCode:
                ThrowCode(throwCode);   // IrVerifier.Errors.cs
                return null;
            case IrStatement.Trap trap:
                if (!ProgramVerifier.IsAllowedTrap(trap.Code))
                    Error(IrRules.ExceptionScopes, 5, $"A trap cannot raise {trap.Code}: it must be a catalog code other than None, AssertFail and ProgramCode.");
                return null;
            case IrStatement.ArraySet arraySet:
                state = Expression(arraySet.Array, state);
                state = Expression(arraySet.Index, state);
                state = Expression(arraySet.Value, state);
                if (RequireArray(arraySet.Array, "An element write's array"))
                    Fits(arraySet.Value.Type, arraySet.Array.Type.ElementType(), "A value written to an array element");
                RequireNumber(arraySet.Index, "An element write's index");
                return state;
            case IrStatement.ShapeSet shapeSet:
                state = Expression(shapeSet.Target, state);
                return Expression(shapeSet.Value, state);
            case IrStatement.SetForeignField setForeignField:
                ForeignRecordWrite(setForeignField.Target.Type);
                state = Expression(setForeignField.Target, state);
                return Expression(setForeignField.Value, state);
            default:
                Error(IrRules.NodeKinds, 1, $"The statement kind {statement.GetType().Name} is not one the backend knows.");
                return state;
        }
    }

    private bool[]? Return(IrStatement.Return @return, bool[]? state)
    {
        if (@return.Value is { } value)
            state = Expression(value, state);
        if (targets.Any(static target => target is FinallyTarget))
            Error(IrRules.JumpTargets, 4, "A return cannot leave a finally body.");
        if (targets.Any(static target => target is SequenceTarget))
            Error(IrRules.JumpTargets, 5, "A return cannot leave a sequence's effect.");
        var returns = function.IsAsync && function.ReturnType.Kind == IrTypeKind.Task ? function.ReturnType.TaskResult() : function.ReturnType;
        var empty = returns.Kind == IrTypeKind.Void;
        if (@return.Value is null && !empty)
            Error(IrRules.NodeTyping, 2, $"A return without a value in a function that returns {Describe(returns)}.");
        else if (@return.Value is { } given && empty)
            Error(IrRules.NodeTyping, 2, $"A return of {Describe(given.Type)} in a function that returns nothing.");
        else if (@return.Value is { } returned)
            Fits(returned.Type, returns, "A returned value");
        return null;
    }

    private bool[]? Throw(IrStatement.Throw @throw, bool[]? state)
    {
        if (@throw.Payload is { } payload)
            state = Expression(payload, state);
        state = Expression(@throw.Message, state);
        RequireString(@throw.Message.Type, IrRules.ExceptionScopes, 3, "A thrown message");
        var payloadClass = program.ErrorCode.PayloadClass;
        if (payloadClass is { } required && @throw.Payload is not { } thrown)
            Error(IrRules.ExceptionScopes, 3, "This program's error code carries its error object: a throw needs a payload.");
        else if (payloadClass is null && @throw.Payload is not null)
            Error(IrRules.ExceptionScopes, 3, "This program's error code has no payload class: a throw carries no payload.");
        else if (payloadClass is { } @class && @throw.Payload is { } given && !IsPayload(given.Type, @class, derived: true))
            Error(IrRules.ExceptionScopes, 3, $"A thrown payload is a non-null instance of class {@class}, or the object carrier, not {Describe(given.Type)}.");
        return null;
    }

    private bool[]? Try(IrStatement.Try @try, bool[]? state)
    {
        if (@try.Catch is null && @try.Finally is null)
            Error(IrRules.ExceptionScopes, 1, "A try needs a catch, a finally, or both.");
        if (!Enum.IsDefined(@try.FinallyKind))
            Error(IrRules.CodedHandlers, 2, $"The finally kind {@try.FinallyKind} is not one the backend knows.");
        var before = Copy(state);
        var normal = Block(@try.Body, Copy(state));
        if (@try.Catch is { } @catch)
        {
            var entry = Copy(before);
            if (@catch.Message is { } message)
            {
                Local(message, "A catch's message binding");
                RequireString(message.Type, IrRules.ExceptionScopes, 2, "A catch's message binding");
                entry = Assign(entry, message);
            }
            if (@catch.Payload is { } caught)
            {
                Local(caught, "A catch's payload binding");
                if (program.ErrorCode.PayloadClass is not { } payloadClass)
                    Error(IrRules.ExceptionScopes, 2, "This program's error code has no payload class: a catch binds no payload.");
                else if (!IsPayload(caught.Type, payloadClass, derived: false))
                    Error(IrRules.ExceptionScopes, 2, $"A caught payload is bound as class {payloadClass} or the object carrier, not {Describe(caught.Type)}.");
                entry = Assign(entry, caught);
            }
            if ((@catch.Message ?? @catch.Payload) is { } binding)
                targets.Add(new CatchTarget(binding));
            var handled = Block(@catch.Body, entry);
            if ((@catch.Message ?? @catch.Payload) is not null)
                targets.RemoveAt(targets.Count - 1);
            normal = Join(normal, handled);
        }
        if (@try.Finally is { } @finally)
        {
            targets.Add(new FinallyTarget());
            var cleaned = Block(@finally, Copy(before));
            targets.RemoveAt(targets.Count - 1);
            // What the finally assigns on its own is assigned after it, on every path through it.
            normal = cleaned is null ? null : Union(normal, cleaned);
        }
        return normal;
    }

    private bool[]? Jump(Func<Target, bool> matches, bool toContinue, string missing, bool[]? state)
    {
        for (var index = targets.Count - 1; index >= 0; index--)
        {
            var target = targets[index];
            if (target is FinallyTarget)
            {
                Error(IrRules.JumpTargets, 4, $"A {(toContinue ? "continue" : "break")} cannot leave a finally body.");
                return null;
            }
            if (target is SequenceTarget)
            {
                Error(IrRules.JumpTargets, 5, $"A {(toContinue ? "continue" : "break")} cannot leave a sequence's effect.");
                return null;
            }
            if (!matches(target))
                continue;
            Accumulate(target, toContinue, state);
            return null;
        }
        Error(IrRules.JumpTargets, 1, missing + ".");
        return null;
    }

    private bool[]? LabelledJump(int label, bool toContinue, bool[]? state)
    {
        var labelled = targets.FindLastIndex(target => target is LabelledTarget named && named.Label == label);
        if (labelled < 0)
        {
            Error(IrRules.JumpTargets, 2, $"A jump to the label {label} must be inside the Labelled statement with that label.");
            return null;
        }
        if (targets.Skip(labelled + 1).Any(static target => target is FinallyTarget))
        {
            Error(IrRules.JumpTargets, 4, $"A jump to the label {label} cannot leave a finally body.");
            return null;
        }
        if (targets.Skip(labelled + 1).Any(static target => target is SequenceTarget))
        {
            Error(IrRules.JumpTargets, 5, $"A jump to the label {label} cannot leave a sequence's effect.");
            return null;
        }
        if (!toContinue)
        {
            Accumulate(targets[labelled], toContinue: false, state);
            return null;
        }
        // The outermost loop of the Labelled statement's body that encloses the jump.
        var loop = targets.Skip(labelled + 1).OfType<LoopTarget>().FirstOrDefault();
        if (loop is null)
            Error(IrRules.JumpTargets, 2, $"A continue to the label {label} needs a loop inside that Labelled statement.");
        else
            loop.Continues.Add(state);
        return null;
    }

    private static void Accumulate(Target target, bool toContinue, bool[]? state)
    {
        switch (target)
        {
            case LoopTarget loop when toContinue:
                loop.Continues.Add(state);
                break;
            case LoopTarget loop:
                loop.Breaks.Add(state);
                break;
            case BreakableTarget breakable:
                breakable.Breaks.Add(state);
                break;
            case LabelledTarget labelled:
                labelled.Breaks.Add(state);
                break;
        }
    }

    // ---- expressions ----------------------------------------------------------------------------

    private bool[]? Expressions(ImmutableArray<IrExpression> expressions, bool[]? state)
    {
        foreach (var expression in expressions)
            state = Expression(expression, state);
        return state;
    }

    private bool[]? Expression(IrExpression expression, bool[]? state)
    {
        Span(expression.Span);
        if (errors.Full)
            return state;
        CheckAuthorityExpression(expression);
        switch (expression)
        {
            case IrExpression.ProviderData providers:
                if (providers.Token.Kind != Caldril.Modules.TokenKind.Provision)
                    Error("CMP-TOKEN-003", 1, "Provider discovery requires a provision token.");
                CheckProviderToken(providers.Token);
                return state;
            case IrExpression.Number or IrExpression.Boolean or IrExpression.String:
                return state;
            case IrExpression.Null absent:
                if (!Enum.IsDefined(absent.Which))
                    Error(IrRules.NodeKinds, 3, $"The absent value {absent.Which} is not one the backend knows.");
                return state;
            case IrExpression.Local local:
                Local(local.Source, "A local read");
                Read(local.Source, state);
                return state;
            case IrExpression.Binary binary:
                state = Expression(binary.Right, Expression(binary.Left, state));
                Binary(binary);
                return state;
            case IrExpression.Unary unary:
                state = Expression(unary.Operand, state);
                if (unary.Operator == IrUnaryOperator.Not)
                    RequireBoolean(unary.Operand, "A not's operand");
                else if (unary.Operator == IrUnaryOperator.Negate)
                    RequireNumber(unary.Operand, "A negation's operand");
                else
                    Error(IrRules.NodeKinds, 3, $"The unary operator {unary.Operator} is not one the backend knows.");
                return state;
            case IrExpression.Logical logical:
            {
                state = Expression(logical.Left, state);
                // The emitter lowers every operator that is not And as Or, so an undefined one is
                // refused here rather than run as Or.
                if (!Enum.IsDefined(logical.Operator))
                    Error(IrRules.NodeKinds, 3, $"The logical operator {logical.Operator} is not one the backend knows.");
                RequireBoolean(logical.Left, "A logical operator's left operand");
                Expression(logical.Right, Copy(state));
                RequireBoolean(logical.Right, "A logical operator's right operand");
                return state;
            }
            case IrExpression.Conditional conditional:
            {
                state = Expression(conditional.Condition, state);
                RequireBoolean(conditional.Condition, "A conditional's condition");
                var test = conditional.Condition as IrExpression.GetField;
                if (test is not null)
                    assignedTests.Push(test);
                var whenTrue = Expression(conditional.WhenTrue, Copy(state));
                if (test is not null)
                    assignedTests.Pop();
                var whenFalse = Expression(conditional.WhenFalse, Copy(state));
                Fits(conditional.WhenFalse.Type, conditional.WhenTrue.Type, "A conditional's second arm");
                return Join(whenTrue, whenFalse);
            }
            case IrExpression.Call call:
                state = Expressions(call.Arguments, state);
                Call(call);
                return state;
            case IrExpression.Intrinsic intrinsic:
                if (intrinsic.Id is Caldril.Rmod.IntrinsicId.Cast or Caldril.Rmod.IntrinsicId.TypeTest)
                    CheckTypeOperation(intrinsic);
                return Expressions(intrinsic.Arguments, state);
            case IrExpression.New @new:
                state = Expressions(@new.Arguments, state);
                New(@new);
                return state;
            case IrExpression.Closure closure:
                state = Expressions(closure.Captures, state);
                Closure(closure);
                return state;
            case IrExpression.CallValue callValue:
                state = Expressions(callValue.Arguments, Expression(callValue.Callee, state));
                CallValue(callValue);
                return state;
            case IrExpression.GetField getField:
                state = Expression(getField.Target, state);
                if (FieldType(getField.Target.Type, getField.Field, "A field read") is { } field)
                    Fits(field, getField.Type, "A field read's result");
                CheckAssignedRead(getField);   // IrVerifier.Unset.cs
                return state;
            case IrExpression.InstanceOf instanceOf:
                state = Expression(instanceOf.Value, state);
                ClassIndex(instanceOf.Class, "An instanceof test");
                return state;
            case IrExpression.PendingTask create:
                if (Local(create.Capability, "A pending task's settlement capability") &&
                    (create.Capability.Type != IrType.Settlement || create.Type.Kind != IrTypeKind.Task || create.Type.IsNullable))
                    Error(IrRules.ProgramStructure, 2, "A pending task requires a task type and a capability local.");
                return Assign(state, create.Capability);
            case IrExpression.ForwardFault forward:
                CheckSettlementOperands(forward.Task, forward.Capability);
                return Expression(forward.Capability, Expression(forward.Task, state));
            case IrExpression.ClaimTask claim:
                CheckSettlementOperands(claim.Task, claim.Capability);
                return Expression(claim.Capability, Expression(claim.Task, state));
            case IrExpression.SettleTask settle:
                CheckSettlementOperands(settle.Task, settle.Capability);
                if (settle.Task.Type.Kind != IrTypeKind.Task)
                    return state;
                if ((settle.Value is null) != (settle.Rejected || settle.Task.Type.TaskResult() == IrType.Void))
                    Error(IrRules.ProgramStructure, 2, "Task settlement requires its fulfillment value exactly on non-void success.");
                state = Expression(settle.Capability, Expression(settle.Task, state));
                if (settle.Value is { } valueToPublish)
                {
                    Fits(valueToPublish.Type, settle.Task.Type.TaskResult(), "A task's fulfillment");
                    state = Expression(valueToPublish, state);
                }
                return state;
            case IrExpression.AwaitAny any:
                if (any.Value.Type.Kind != IrTypeKind.Object || any.Value.Type.IsNullable)
                    Error(IrRules.ProgramStructure, 2, "A task of an unnamed result type is awaited in a present Object.");
                return Expression(any.Value, state);
            case IrExpression.FindTaskView find:
                CheckTask(find.Task, find.TaskType);
                return Expression(find.Task, state);
            case IrExpression.NewTaskView create:
                CheckTask(create.Task, create.TaskType);
                return Expression(create.Task, state);
            case IrExpression.WeakKey weak:
                if (weak.Table.Type != IrType.Object || weak.Key.Type != IrType.Object)
                    Error(IrRules.ProgramStructure, 2, "A weak table and its key are present Objects.");
                return Expression(weak.Key, Expression(weak.Table, state));
            case IrExpression.SetTaskCompletion set:
                if (set.Task.Type.Kind != IrTypeKind.Task || set.Completion.Type.Kind != IrTypeKind.Function || set.Completion.Type.IsNullable)
                    Error(IrRules.ProgramStructure, 2, "A completion is a closure given to a task.");
                return Expression(set.Completion, Expression(set.Task, state));
            case IrExpression.SetTaskResult set:
                if (set.Task.Type.Kind != IrTypeKind.Task)
                    Error(IrRules.ProgramStructure, 2, "Only a task has a result to be stored.");
                else
                    Fits(set.Value.Type, set.Task.Type.TaskResult(), "A task's result");
                return Expression(set.Value, Expression(set.Task, state));
            case IrExpression.TaskFiber fiber:
                return Expression(fiber.Task, state);
            case IrExpression.Reaction reaction:
                return Expression(reaction.Worker, Expression(reaction.Source, state));
            case IrExpression.Await awaiting:
                return Expression(awaiting.Task, state);
            case IrExpression.Suspend suspend:
                return Expression(suspend.Value, state);
            case IrExpression.Trap trap:
                if (!ProgramVerifier.IsAllowedTrap(trap.Code))
                    Error(IrRules.ExceptionScopes, 5, $"A trap cannot raise {trap.Code}: it must be a catalog code other than None, AssertFail and ProgramCode.");
                return null;
            case IrExpression.InitializeForeign initialize:
                return InitializeForeign(initialize, state);
            case IrExpression.NewForeign newForeign:
                if (ForeignExport(newForeign.Instance) is { Export.Descriptor.Kind: Caldril.Modules.ExportedTypeKind.Record })
                    Error(IrRules.Records, 5, "A foreign record is allocated and initialized in a single InitializeForeign.");
                return Expressions(newForeign.Arguments, state);
            case IrExpression.GetForeignField getForeignField:
                return Expression(getForeignField.Target, state);
            case IrExpression.CheckedInt32 checkedInt32:
                state = Expression(checkedInt32.Value, state);
                RequireNumber(checkedInt32.Value, "A checked i32 conversion's operand");
                return state;
            case IrExpression.Int32ToNumber int32ToNumber:
                state = Expression(int32ToNumber.Value, state);
                if (int32ToNumber.Value.Type != IrType.Int32 && int32ToNumber.Value.Type != IrType.U8)
                    Error(IrRules.NodeTyping, 1, $"An integer widening's operand is an i32 or u8, not {Describe(int32ToNumber.Value.Type)}.");
                return state;
            case IrExpression.Present present:
                return Expression(present.Value, state);
            case IrExpression.MakeInterface makeInterface:
                state = Expression(makeInterface.Value, state);
                MakeInterface(makeInterface);   // IrVerifier.Interfaces.cs
                return state;
            case IrExpression.IsNull isNull:
                return Expression(isNull.Value, state);
            case IrExpression.IsAbsence isAbsence:
                if (!Enum.IsDefined(isAbsence.Which))
                    Error(IrRules.NodeKinds, 3, $"The absent value {isAbsence.Which} is not one the backend knows.");
                return Expression(isAbsence.Value, state);
            case IrExpression.AbsentAs absentAs:
                if (!absentAs.Value.Type.IsReference || !absentAs.Carrier.IsNullable)
                    Error(IrRules.NodeTyping, 1, $"An absent value of {Describe(absentAs.Value.Type)} cannot be one of {Describe(absentAs.Carrier)}: both are references, and the second is nullable.");
                return Expression(absentAs.Value, state);
            case IrExpression.HasType hasType:
                return Expression(hasType.Value, state);
            case IrExpression.TypeOf typeOf:
                if (!Enum.IsDefined(typeOf.Kind))
                    Error(IrRules.NodeKinds, 3, $"The typeof kind {typeOf.Kind} is not one the backend knows.");
                return Expression(typeOf.Value, state);
            case IrExpression.Inject inject:
                return Expression(inject.Value, state);
            case IrExpression.Narrow narrow:
                return Expression(narrow.Value, state);
            case IrExpression.Let let:
                state = Expression(let.Value, state);
                if (Local(let.Target, "A let's target"))
                    Fits(let.Value.Type, let.Target.Type, $"A value bound to local '{let.Target.Name}'");
                return Expression(let.Body, Assign(state, let.Target));
            case IrExpression.ArrayOperation array:
                state = Expressions(array.Operands, state);
                Array(array);
                return state;
            case IrExpression.StringOperation text:
                state = Expressions(text.Operands, state);
                String(text);
                return state;
            case IrExpression.Sequence sequence:
            {
                // An effect's jumps stay inside it: the barrier refuses a jump or return that
                // would leave the sequence (CMP-IR-007(5)).
                targets.Add(new SequenceTarget());
                for (var index = 0; index < sequence.Effects.Length; index++)
                {
                    var effect = sequence.Effects[index];
                    if (effect is IrStatement.SetField write)
                        CheckAssignedWrite(write, index + 1 < sequence.Effects.Length ? sequence.Effects[index + 1] : null);   // IrVerifier.Unset.cs
                    if (effect is not (IrStatement.Evaluate or IrStatement.Assign or IrStatement.SetField or IrStatement.ArraySet or IrStatement.ShapeSet or IrStatement.SetForeignField or
                        IrStatement.If or IrStatement.Loop or IrStatement.Try))
                        Error(IrRules.JumpTargets, 5, $"A sequence's effect cannot be {effect.GetType().Name}: only Evaluate, Assign, SetField, ArraySet, ShapeSet, SetForeignField, If, Loop and Try.");
                    state = Statement(effect, state);
                }
                targets.RemoveAt(targets.Count - 1);
                return Expression(sequence.Value, state);
            }
            case IrExpression.ScalarConstant or IrExpression.ScalarBinary or IrExpression.Convert or
                IrExpression.AllocateArray:
                state = Expressions(IrExpression.ScalarOperands(expression), state);
                Scalar(expression);
                return state;
            case IrExpression.ToShape toShape:
                return Expression(toShape.Value, state);
            case IrExpression.ShapeGet shapeGet:
                return Expression(shapeGet.Target, state);
            case IrExpression.ShapeCall shapeCall:
                return Expressions(shapeCall.Arguments, Expression(shapeCall.Target, state));
            case IrExpression.SameValueHash hash:
                return Expression(hash.Value, state);
            case IrExpression.NewGeneric newGeneric:
                state = Expressions(newGeneric.Arguments, state);
                if (newGeneric.Constructor is { } constructor && (uint)constructor >= (uint)program.Templates.Length)
                    Error(IrRules.ProgramStructure, 1, $"A generic construction names template {constructor}, which does not exist.");
                return state;
            case IrExpression.GenericClosure genericClosure:
                state = Expressions(genericClosure.Captures, state);
                FunctionTypeIndex(genericClosure.FunctionType, "A generic closure");
                return state;
            case IrExpression.InstanceOfGeneric instanceOfGeneric:
                return Expression(instanceOfGeneric.Value, state);
            case IrExpression.Reinterpret reinterpret:
                return Expression(reinterpret.Value, state);
            case IrExpression.InitializeObject initialize:
                return InitializeObject(initialize, state);   // IrVerifier.Records.cs
            case IrExpression.TypeWitness witness:
                Witness(witness);   // IrVerifier.Witnesses.cs
                return state;
            default:
                Error(IrRules.NodeKinds, 1, $"The expression kind {expression.GetType().Name} is not one the backend knows.");
                return state;
        }
    }

    private void Binary(IrExpression.Binary binary)
    {
        switch (binary.Operator)
        {
            case IrBinaryOperator.Add or IrBinaryOperator.Subtract or IrBinaryOperator.Multiply or IrBinaryOperator.Divide or
                IrBinaryOperator.BitwiseAnd or IrBinaryOperator.BitwiseOr or IrBinaryOperator.BitwiseXor or
                IrBinaryOperator.ShiftLeft or IrBinaryOperator.ShiftRight or IrBinaryOperator.UnsignedShiftRight:
                RequireNumber(binary.Left, $"The left operand of {binary.Operator}");
                RequireNumber(binary.Right, $"The right operand of {binary.Operator}");
                if (binary.Type != IrType.Number)
                    Error(IrRules.NodeTyping, 1, $"{binary.Operator} gives a Number, not {Describe(binary.Type)}.");
                break;
            case IrBinaryOperator.Less or IrBinaryOperator.LessOrEqual or IrBinaryOperator.Greater or IrBinaryOperator.GreaterOrEqual:
                if (binary.Left.Type != IrType.Number || binary.Right.Type != IrType.Number)
                    Error(IrRules.NodeTyping, 1,
                        $"{binary.Operator} takes Numbers, not {Describe(binary.Left.Type)} and {Describe(binary.Right.Type)}: narrow the operands first.");
                RequireBooleanResult(binary);
                break;
            case IrBinaryOperator.Equal or IrBinaryOperator.NotEqual:
                RequireBooleanResult(binary);
                break;
            default:
                Error(IrRules.NodeKinds, 3, $"The binary operator {binary.Operator} is not one the backend knows.");
                break;
        }
    }

    // The scalar kinds' operations (CMP-IR-018) and the array allocation's
    // declared reference flag (CMP-IR-019).
    private void Scalar(IrExpression expression)
    {
        switch (expression)
        {
            case IrExpression.ScalarConstant constant:
                if (constant.Type.Kind is not (IrTypeKind.I32 or IrTypeKind.U8))
                    Error(IrRules.ScalarKinds, 1, $"A scalar constant is an i32 or u8, not {Describe(constant.Type)}.");
                else if (constant.Type.Kind == IrTypeKind.U8 && constant.Value is < 0 or > 255)
                    Error(IrRules.ScalarKinds, 1, $"The constant {constant.Value} is not a value of {Describe(constant.Type)}.");
                break;
            case IrExpression.ScalarBinary binary:
            {
                var operands = binary.Left.Type;
                if (binary.Right.Type != operands)
                {
                    Error(IrRules.ScalarKinds, 2, $"{binary.Operator} takes two operands of one kind, not {Describe(operands)} and {Describe(binary.Right.Type)}.");
                    break;
                }
                var comparison = binary.Operator is IrScalarOperator.Equal or IrScalarOperator.NotEqual or IrScalarOperator.Less;
                var bitwise = binary.Operator is IrScalarOperator.BitwiseAnd or IrScalarOperator.BitwiseOr or IrScalarOperator.BitwiseXor;
                var allowed = operands.Kind switch
                {
                    IrTypeKind.I32 or IrTypeKind.U8 => Enum.IsDefined(binary.Operator),
                    IrTypeKind.Boolean => bitwise,
                    _ => false,
                };
                if (!allowed)
                    Error(IrRules.ScalarKinds, 2, $"The scalar operator {binary.Operator} does not take {Describe(operands)}.");
                else if (binary.Type != (comparison ? IrType.Boolean : operands))
                    Error(IrRules.ScalarKinds, 2, $"{binary.Operator} of {Describe(operands)} gives {Describe(comparison ? IrType.Boolean : operands)}, not {Describe(binary.Type)}.");
                break;
            }
            case IrExpression.Convert convert:
                if ((convert.Value.Type.Kind, convert.Target.Kind) is not (
                        (IrTypeKind.I32 or IrTypeKind.U8, IrTypeKind.I32 or IrTypeKind.U8 or IrTypeKind.Number) or
                        (IrTypeKind.I64, IrTypeKind.Number) or (IrTypeKind.Number, IrTypeKind.I32 or IrTypeKind.Number)))
                    Error(IrRules.ScalarKinds, 3, $"There is no numeric conversion from {Describe(convert.Value.Type)} to {Describe(convert.Target)}.");
                break;
            case IrExpression.AllocateArray allocate:
                if (!allocate.ArrayType.IsArray)
                {
                    Error(IrRules.ArrayAllocation, 1, $"An array allocation's type is an array, not {Describe(allocate.ArrayType)}.");
                    break;
                }
                if (allocate.Length.Type != IrType.I32)
                    Error(IrRules.ArrayAllocation, 1, $"An array allocation's length is an i32, not {Describe(allocate.Length.Type)}.");
                // A wrong flag would let the collector miss references or trace scalars.
                if (allocate.ElementsAreReferences != IrScalars.ElementsAreTraced(allocate.ArrayType))
                    Error(IrRules.ArrayAllocation, 2,
                        $"An allocation of {Describe(allocate.ArrayType)} states that its elements {(allocate.ElementsAreReferences ? "are" : "are not")} traced references, and they {(allocate.ElementsAreReferences ? "are not" : "are")}.");
                break;
        }
    }

    private void RequireBooleanResult(IrExpression.Binary binary)
    {
        if (binary.Type != IrType.Boolean)
            Error(IrRules.NodeTyping, 1, $"{binary.Operator} gives a Boolean, not {Describe(binary.Type)}.");
    }

    private void Call(IrExpression.Call call)
    {
        switch (call.Callee)
        {
            case IrCallee.Function callee:
                if ((uint)callee.Index >= (uint)program.Functions.Length)
                {
                    Error(IrRules.ProgramStructure, 1, $"A call names function {callee.Index}, which does not exist.");
                    return;
                }
                var target = program.Functions[callee.Index];
                Arity(call.Arguments.Length, target.ArgumentCount, $"A call of '{target.Name}'");
                for (var index = 0; index < call.Arguments.Length; index++)
                {
                    if (index < Math.Min(target.ArgumentCount, target.Locals.Length))
                        Fits(call.Arguments[index].Type, target.Locals[index].Type, $"Argument {index} of a call of '{target.Name}'");
                }
                Fits(target.ReturnType, call.Type, $"The result of a call of '{target.Name}'");
                break;
            case IrCallee.Virtual @virtual:
                if (ClassIndex(@virtual.Class, "A virtual call") && (uint)@virtual.Slot >= (uint)program.Classes[@virtual.Class].VTable.Length)
                    Error(IrRules.ProgramStructure, 1, $"A virtual call names slot {@virtual.Slot} of class '{program.Classes[@virtual.Class].Name}', which has {program.Classes[@virtual.Class].VTable.Length}.");
                if ((uint)@virtual.Method >= (uint)program.Functions.Length)
                    Error(IrRules.ProgramStructure, 1, $"A virtual call names method {@virtual.Method}, which does not exist.");
                else
                {
                    var method = program.Functions[@virtual.Method];
                    Arity(call.Arguments.Length, method.ArgumentCount, $"A virtual call of '{method.Name}'");
                }
                break;
            case IrCallee.Imported imported:
                PassedByValue(imported.Identity, imported.Signature);
                break;
            case IrCallee.Generic generic:
                TypeArguments(generic.TypeArguments, "a generic call");
                if ((uint)generic.Template >= (uint)program.Templates.Length)
                    Error(IrRules.ProgramStructure, 1, $"A call names template {generic.Template}, which does not exist.");
                else
                    TemplateArity(program.Templates[generic.Template], call);
                break;
            case IrCallee.GenericVirtual genericVirtual:
                if ((uint)genericVirtual.Method >= (uint)program.Templates.Length)
                    Error(IrRules.ProgramStructure, 1, $"A generic virtual call names template {genericVirtual.Method}, which does not exist.");
                else if (genericVirtual.Receiver.Kind == IrTypeKind.Constructed && (uint)genericVirtual.Receiver.Index < (uint)program.ConstructedTypes.Length)
                    TemplateArity(program.Templates[genericVirtual.Method], call);
                else
                    Error(IrRules.ProgramStructure, 3, "A generic virtual call requires a constructed receiver of the program.");
                break;
            case IrCallee.GenericVirtualMethod genericVirtualMethod:
                TypeArguments(genericVirtualMethod.TypeArguments, "a generic virtual method call");
                if ((uint)genericVirtualMethod.Template >= (uint)program.Templates.Length)
                    Error(IrRules.ProgramStructure, 1, $"A generic virtual method call names template {genericVirtualMethod.Template}, which does not exist.");
                else
                    TemplateArity(program.Templates[genericVirtualMethod.Template], call);
                break;
            case IrCallee.LocalInterface @interface:
                InterfaceCall(call, @interface);   // IrVerifier.Interfaces.cs
                break;
            case IrCallee.ImportedGeneric importedGeneric:
                PassedByValue(importedGeneric.Identity, importedGeneric.Signature);
                TypeArguments(importedGeneric.TypeArguments, "a call of a linked template");
                break;
            case IrCallee.Native or IrCallee.ForeignVirtual or IrCallee.ForeignInterface:
                break;
            default:
                Error(IrRules.NodeKinds, 1, $"The callee kind {call.Callee.GetType().Name} is not one the backend knows.");
                break;
        }
    }

    // A linked module's callable takes every argument by value. Passing by reference went with the
    // instructions that took a place's address.
    private void PassedByValue(Caldril.Modules.SymbolIdentity identity, Caldril.Modules.FunctionSignature signature)
    {
        foreach (var parameter in signature.Parameters)
            if (parameter.Passing != Caldril.Modules.ModulePassStyle.Value)
                Error(IrRules.NodeTyping, 3, $"'{identity.Name}' takes a parameter by reference, which modules no longer use.");
    }

    private void TemplateArity(IrFunction template, IrExpression.Call call) =>
        Arity(call.Arguments.Length, template.ArgumentCount, $"A call of template '{template.Name}'");

    private void TypeArguments(System.Collections.Immutable.ImmutableArray<IrType> arguments, string what)
    {
        foreach (var argument in arguments)
        {
            if (argument.Kind == IrTypeKind.Capability)
                Error(IrRules.Authority, 1, $"A {argument.Kind} cannot be a type argument of {what}.");
        }
    }

    private void New(IrExpression.New @new)
    {
        if (!ClassIndex(@new.Class, "A construction"))
            return;
        var @class = program.Classes[@new.Class];
        if (@new.Constructor is not { } index)
        {
            if (@new.Arguments.Length > @class.Fields.Length)
                Error(IrRules.NodeTyping, 3, $"A construction of '{@class.Name}' with no constructor stores {@new.Arguments.Length} values into its {@class.Fields.Length} fields.");
            for (var field = 0; field < Math.Min(@new.Arguments.Length, @class.Fields.Length); field++)
                Fits(@new.Arguments[field].Type, @class.Fields[field].Type, $"The value of field '{@class.Fields[field].Name}' of '{@class.Name}'");
            return;
        }
        if ((uint)index >= (uint)program.Functions.Length)
        {
            Error(IrRules.ProgramStructure, 1, $"A construction names constructor {index}, which does not exist.");
            return;
        }
        var constructor = program.Functions[index];
        if (constructor.Kind != IrFunctionKind.Constructor || constructor.Owner != @new.Class)
            Error(IrRules.NodeTyping, 3, $"A construction of '{@class.Name}' runs '{constructor.Name}', which is not a constructor of that class.");
        Arity(@new.Arguments.Length, constructor.ParameterCount, $"A construction of '{@class.Name}'");
    }

    private void Closure(IrExpression.Closure closure)
    {
        FunctionTypeIndex(closure.FunctionType, "A closure");
        if (!ClassIndex(closure.Environment, "A closure"))
            return;
        var environment = program.Classes[closure.Environment];
        if (environment.ClosureBody is null)
            Error(IrRules.NodeTyping, 3, $"A closure's environment '{environment.Name}' names no closure body.");
        if (closure.Captures.Length != environment.Fields.Length)
            Error(IrRules.NodeTyping, 3, $"A closure stores {closure.Captures.Length} captures into its environment's {environment.Fields.Length} fields.");
    }

    private void CallValue(IrExpression.CallValue callValue)
    {
        if (callValue.Callee.Type.Kind != IrTypeKind.Function || (uint)callValue.Callee.Type.Index >= (uint)program.FunctionTypes.Length)
            return;
        var type = program.FunctionTypes[callValue.Callee.Type.Index];
        Arity(callValue.Arguments.Length, type.Parameters.Length, "A call of a function value");
    }

    private void Array(IrExpression.ArrayOperation array)
    {
        switch (array)
        {
            case IrExpression.NewArray newArray:
                if (!newArray.ArrayType.IsArray)
                {
                    Error(IrRules.NodeTyping, 1, $"A new array is of an array type, not {Describe(newArray.ArrayType)}.");
                    return;
                }
                RequireNumber(newArray.Length, "A new array's length");
                Fits(newArray.Fill.Type, newArray.ArrayType.ElementType(), "A new array's fill");
                break;
            case IrExpression.ArrayLiteral literal:
                if (!literal.ArrayType.IsArray)
                {
                    Error(IrRules.NodeTyping, 1, $"An array literal is of an array type, not {Describe(literal.ArrayType)}.");
                    return;
                }
                foreach (var element in literal.Elements)
                    Fits(element.Type, literal.ArrayType.ElementType(), "An array literal's element");
                break;
            case IrExpression.ArrayLength length:
                if (length.Array.Type != IrType.Object)
                    RequireArray(length.Array, "An array length's operand");
                break;
            case IrExpression.ArrayGetObject get:
                if (get.Array.Type != IrType.Object)
                    Error(IrRules.NodeTyping, 1, $"A boxed element read's array is an Object, not {Describe(get.Array.Type)}.");
                RequireNumber(get.Index, "A boxed element read's index");
                break;
            case IrExpression.ArrayGet get:
                RequireNumber(get.Index, "An element read's index");
                break;
            case IrExpression.ArrayView view:
                if (view.Array.Type.Kind != IrTypeKind.Object)
                    RequireArray(view.Array, "An array view's operand");
                if (!view.As.IsArray && !(view.As.IsTypeParameter && view.Array.Type.Kind == IrTypeKind.Object))
                    Error(IrRules.NodeTyping, 1, $"An array is viewed as an array type, not {Describe(view.As)}.");
                break;
            case IrExpression.ArraySlice slice:
                RequireArray(slice.Array, "A slice's array");
                RequireNumber(slice.Start, "A slice's start");
                RequireNumber(slice.Count, "A slice's count");
                break;
            case IrExpression.ArrayAppend append:
                if (RequireArray(append.Target, "An append's target") && append.Values.Type.NonNull() != append.Target.Type.NonNull())
                    Error(IrRules.NodeTyping, 1, $"An append's values are of the target's array type {Describe(append.Target.Type)}, not {Describe(append.Values.Type)}.");
                break;
            case IrExpression.ArrayTruncate truncate:
                RequireArray(truncate.Target, "A truncation's target");
                RequireNumber(truncate.Length, "A truncation's length");
                break;
            default:
                Error(IrRules.NodeKinds, 1, $"The array operation {array.GetType().Name} is not one the backend knows.");
                break;
        }
    }

    private void String(IrExpression.StringOperation text)
    {
        switch (text)
        {
            case IrExpression.StringByteLength or IrExpression.StringToBytes:
                RequireString(text.Operands[0].Type, IrRules.NodeTyping, 1, $"The text of {text.GetType().Name}");
                break;
            case IrExpression.StringByteAt or IrExpression.StringCodePoints or IrExpression.StringAdvance or IrExpression.StringCut:
                RequireString(text.Operands[0].Type, IrRules.NodeTyping, 1, $"The text of {text.GetType().Name}");
                foreach (var operand in text.Operands.Skip(1))
                    RequirePosition(operand, $"A position of {text.GetType().Name}");
                break;
            case IrExpression.StringStartsWithAt or IrExpression.StringIndexOf:
                RequireString(text.Operands[0].Type, IrRules.NodeTyping, 1, $"The text of {text.GetType().Name}");
                RequireString(text.Operands[1].Type, IrRules.NodeTyping, 1, $"The second text of {text.GetType().Name}");
                RequirePosition(text.Operands[2], $"The position of {text.GetType().Name}");
                break;
            case IrExpression.StringCompare:
                RequireString(text.Operands[0].Type, IrRules.NodeTyping, 1, "The left text of a comparison");
                RequireString(text.Operands[1].Type, IrRules.NodeTyping, 1, "The right text of a comparison");
                break;
            case IrExpression.StringFromBytes fromBytes:
                if (!fromBytes.Bytes.Type.IsByteArray)
                    Error(IrRules.NodeTyping, 1, $"A UTF-8 decoding's operand is a byte array, not {Describe(fromBytes.Bytes.Type)}.");
                break;
            default:
                Error(IrRules.NodeKinds, 1, $"The string operation {text.GetType().Name} is not one the backend knows.");
                break;
        }
    }

    // ---- typing helpers -------------------------------------------------------------------------

    // (2) Where a value flows into a place (a local, a field, an argument, a result, an element),
    // the two have one representation: the VM value kind of their slots. Which classes, nullable
    // forms and instantiations may stand for which is the frontend's typing, which the backend
    // trusts; a value whose representation differs needs an explicit conversion node (Inject,
    // Reinterpret, a checked conversion).
    private void Fits(IrType value, IrType expected, string what)
    {
        if (value.Kind == IrTypeKind.Void && expected.Kind == IrTypeKind.Void)
            return;
        if ((value.IsCapability || expected.IsCapability) && value != expected)
            Error(IrRules.NodeTyping, 2, $"{what} is {Describe(value)}, where {Describe(expected)} is expected.");
        else if (Representation(value) is not { } given || given != Representation(expected))
            Error(IrRules.NodeTyping, 2, $"{what} is {Describe(value)}, where {Describe(expected)} is expected.");
    }

    // The VM value kind of a slot of the type, as the emitter gives it (ModuleEmitterContext.Slot);
    // null for Void, which no slot holds.
    internal static Caldril.Bytecode.CompilerValueKind? Representation(IrType type) => type.Kind switch
    {
        IrTypeKind.Number => Caldril.Bytecode.CompilerValueKind.F64,
        IrTypeKind.Boolean => Caldril.Bytecode.CompilerValueKind.Bool,
        IrTypeKind.ExitCode or IrTypeKind.I32 => Caldril.Bytecode.CompilerValueKind.I32,
        IrTypeKind.U8 => Caldril.Bytecode.CompilerValueKind.U8,
        IrTypeKind.I64 => Caldril.Bytecode.CompilerValueKind.I64,
        IrTypeKind.Function => Caldril.Bytecode.CompilerValueKind.Handle,
        IrTypeKind.ClassTypeParameter or IrTypeKind.FunctionTypeParameter => Caldril.Bytecode.CompilerValueKind.Handle,
        IrTypeKind.String or IrTypeKind.BigInt or IrTypeKind.Class or IrTypeKind.Array or IrTypeKind.Task or IrTypeKind.Object or
            IrTypeKind.Constructed or IrTypeKind.Shape or IrTypeKind.Foreign or IrTypeKind.Interface => Caldril.Bytecode.CompilerValueKind.Reference,
        IrTypeKind.Handle => Caldril.Bytecode.CompilerValueKind.Handle,
        IrTypeKind.Capability => Caldril.Bytecode.CompilerValueKind.Capability,
        IrTypeKind.TypeId => Caldril.Bytecode.CompilerValueKind.TypeWitness,
        _ => null,
    };

    private IrType? FieldType(IrType target, int field, string what)
    {
        if (target.Kind == IrTypeKind.Constructed)
        {
            if ((uint)target.Index < (uint)program.ConstructedTypes.Length &&
                program.ConstructedTypes[target.Index].Class is var generic && (uint)generic < (uint)program.Classes.Length &&
                (uint)field >= (uint)program.Classes[generic].Fields.Length)
                Error(IrRules.NodeTyping, 3, $"{what} names field {field} of '{program.Classes[generic].Name}', which has {program.Classes[generic].Fields.Length}.");
            return null;
        }
        if (target.Kind != IrTypeKind.Class)
        {
            Error(IrRules.NodeTyping, 3, $"{what}'s target is a class instance, not {Describe(target)}.");
            return null;
        }
        if (!ClassIndex(target.Class, what))
            return null;
        var @class = program.Classes[target.Class];
        if ((uint)field >= (uint)@class.Fields.Length)
        {
            Error(IrRules.NodeTyping, 3, $"{what} names field {field} of '{@class.Name}', which has {@class.Fields.Length}.");
            return null;
        }
        // A field inherited from a generic base is laid out, and typed, by the class that declares it
        // (Ir/GenericBases.cs).
        return HasGenericAncestor(target.Class) ? null : @class.Fields[field].Type;
    }

    private bool HasGenericAncestor(int @class)
    {
        var seen = new HashSet<int>();
        for (var current = program.Classes[@class].Base; current is { } index && (uint)index < (uint)program.Classes.Length && seen.Add(index);
             current = program.Classes[index].Base)
        {
            if (program.Classes[index].TypeParameterCount > 0)
                return true;
        }
        return false;
    }

    private bool ClassIndex(int @class, string what)
    {
        if ((uint)@class < (uint)program.Classes.Length)
            return true;
        Error(IrRules.ProgramStructure, 1, $"{what} names class {@class}, which does not exist.");
        return false;
    }

    private void FunctionTypeIndex(int type, string what)
    {
        if ((uint)type >= (uint)program.FunctionTypes.Length)
            Error(IrRules.ProgramStructure, 1, $"{what} names function type {type}, which does not exist.");
    }

    private void Arity(int given, int expected, string what)
    {
        if (given != expected)
            Error(IrRules.NodeTyping, 3, $"{what} passes {given} arguments, not {expected}.");
    }

    private void RequireBoolean(IrExpression expression, string what)
    {
        if (expression.Type != IrType.Boolean)
            Error(IrRules.NodeTyping, 1, $"{what} is a Boolean, not {Describe(expression.Type)}.");
    }

    private void RequireNumber(IrExpression expression, string what)
    {
        if (expression.Type != IrType.Number)
            Error(IrRules.NodeTyping, 1, $"{what} is a Number, not {Describe(expression.Type)}.");
    }

    // A string position is a Number, or an i32 a frontend has already checked at an i32 boundary.
    private void RequirePosition(IrExpression expression, string what)
    {
        if (expression.Type != IrType.Number && expression.Type != IrType.Int32)
            Error(IrRules.NodeTyping, 1, $"{what} is a Number or an i32, not {Describe(expression.Type)}.");
    }

    private void RequireString(IrType type, string rule, int clause, string what)
    {
        if (type != IrType.String)
            Error(rule, clause, $"{what} must be a String, not {Describe(type)}.");
    }

    private bool RequireArray(IrExpression expression, string what)
    {
        if (expression.Type.IsArray)
            return true;
        Error(IrRules.NodeTyping, 1, $"{what} is an array, not {Describe(expression.Type)}.");
        return false;
    }

    // A payload is a non-null instance of the code's payload class (or, for a throw, of a class
    // derived from it), or the object carrier (VM-TRAP-015).
    private bool IsPayload(IrType type, int payloadClass, bool derived)
    {
        if (type.IsNullable)
            return false;
        if (type.Kind == IrTypeKind.Object)
            return true;
        if (type.Kind != IrTypeKind.Class)
            return false;
        if (!derived)
            return type.Class == payloadClass;
        var seen = new HashSet<int>();
        for (int? current = type.Class; current is { } index && (uint)index < (uint)program.Classes.Length && seen.Add(index); current = program.Classes[index].Base)
        {
            if (index == payloadClass)
                return true;
        }
        return false;
    }

    // ---- locals and definite assignment ---------------------------------------------------------

    // (2) A local a node names is the function's own local of that slot, of the same type.
    private bool Local(IrLocal local, string what)
    {
        if ((uint)local.Index < (uint)function.Locals.Length && function.Locals[local.Index].Type == local.Type)
            return true;
        Error(IrRules.ProgramStructure, 2, $"{what} names local '{local.Name}' at slot {local.Index}, which is not a local of this function of type {Describe(local.Type)}.");
        return false;
    }

    private void CheckTask(IrExpression task, IrType type)
    {
        if (task.Type.Kind is not (IrTypeKind.Task or IrTypeKind.Object) || task.Type.IsNullable || type.Kind != IrTypeKind.Task || type.IsNullable)
            Error(IrRules.ProgramStructure, 2, "A view of a task requires a present task and a task type.");
    }

    private void CheckSettlementOperands(IrExpression task, IrExpression authority)
    {
        if (task.Type.Kind != IrTypeKind.Task || task.Type.IsNullable || authority.Type != IrType.Settlement)
            Error(IrRules.ProgramStructure, 2, "Task settlement requires a present task and its private capability.");
    }

    private void Read(IrLocal local, bool[]? state)
    {
        if (state is not null && (uint)local.Index < (uint)state.Length && !state[local.Index])
            Error(IrRules.DefiniteAssignment, 1, $"Local '{local.Name}' (slot {local.Index}) is read where it is not assigned on every path.");
    }

    private static bool[]? Assign(bool[]? state, IrLocal local)
    {
        if (state is not null && (uint)local.Index < (uint)state.Length)
            state[local.Index] = true;
        return state;
    }

    private static bool[]? Copy(bool[]? state) => state is null ? null : (bool[])state.Clone();

    private static bool[]? Join(bool[]? left, bool[]? right)
    {
        if (left is null)
            return right;
        if (right is null)
            return left;
        var joined = new bool[left.Length];
        for (var index = 0; index < joined.Length; index++)
            joined[index] = left[index] && right[index];
        return joined;
    }

    private static bool[]? Union(bool[]? left, bool[] right)
    {
        if (left is null)
            return null;
        var union = new bool[left.Length];
        for (var index = 0; index < union.Length; index++)
            union[index] = left[index] || right[index];
        return union;
    }

    // The states of the paths that reach one point.
    private sealed class Paths
    {
        private bool any;

        public bool[]? State { get; private set; }

        public void Add(bool[]? state)
        {
            if (state is null)
                return;
            State = any ? Join(State, state) : (bool[])state.Clone();
            any = true;
        }
    }

    private abstract class Target;

    private sealed class LoopTarget : Target
    {
        public Paths Breaks { get; } = new();

        public Paths Continues { get; } = new();
    }

    private sealed class BreakableTarget : Target
    {
        public Paths Breaks { get; } = new();
    }

    private sealed class LabelledTarget(int label) : Target
    {
        public int Label { get; } = label;

        public Paths Breaks { get; } = new();
    }

    private sealed class CatchTarget(IrLocal binding) : Target
    {
        public IrLocal Binding { get; } = binding;
    }

    // A finally body: no jump leaves it.
    private sealed class FinallyTarget : Target;

    // A sequence's effects: no jump leaves them.
    private sealed class SequenceTarget : Target;
}
