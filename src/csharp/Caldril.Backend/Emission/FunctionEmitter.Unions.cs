using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.Backend.Emission;

// Unions, nullability and narrowing (Ir/Unions.cs). Every runtime test and
// conversion is the VM's own: TYPE_TEST answers whether a value holds a
// member, CAST converts it and traps TypeMismatch when it does not
// (VM-LAYOUT-008(3)), and BOX_F64 and BOX_BOOL put a scalar in the box the
// union carrier holds (VM-VAL-008, VM-LAYOUT-007(1)). No narrowing is
// trusted: a register's declared type is not checked by the verifiers when a
// value is moved (VM-VAL-007(1)), so a narrowing done by a move alone could
// read one class's fields as another's.
internal sealed partial class FunctionEmitter
{
    private Register EmitNull(IrExpression.Null @null)
    {
        if (!@null.Absent.IsNullable)
            throw new NotSupportedException($"Null needs a nullable type, not {@null.Absent}.");
        var target = Acquire(@null.Absent);
        code.EmitI32Const(target, Handle(@null.Which));
        return target;
    }

    // The reserved handle that is this absent value, in every reference type (VM-VAL-003(1)).
    private static int Handle(IrAbsence which) => which == IrAbsence.Null ? RmodV6Catalog.NullHandle : RmodV6Catalog.UndefinedHandle;

    private Register EmitIsNull(IrExpression.IsNull isNull)
    {
        var value = Value(isNull.Value);
        if (!isNull.Value.Type.IsReference)
            return Known(value, false);
        var target = TestNull(value);
        Release(value);
        return target;
    }

    private Register EmitIsAbsence(IrExpression.IsAbsence test, bool negate = false)
    {
        var value = Value(test.Value);
        if (!test.Value.Type.IsReference)
            return Known(value, negate);
        var absent = Acquire(test.Value.Type.OrNull());
        code.EmitI32Const(absent, Handle(test.Which));
        var target = Acquire(IrType.Boolean);
        code.EmitBinary(negate ? OpCode.I32NotEqual : OpCode.I32Equal, target, value, absent);
        Release(absent);
        Release(value);
        return target;
    }

    // The same handle in a register of the other type. The verifier refuses a move between two
    // types that hold no value in common (VM-VER-014(3)), so those go through Object, which holds any.
    private Register EmitAbsentAs(IrExpression.AbsentAs absent)
    {
        if (!absent.Value.Type.IsReference || !absent.Carrier.IsNullable)
            throw new NotSupportedException($"An absent value of {absent.Value.Type} cannot be one of {absent.Carrier}.");
        var value = Value(absent.Value);
        if (absent.Value.Type == absent.Carrier)
            return value;
        if (!Widens(absent.Value.Type, absent.Carrier))
        {
            var any = Acquire(IrType.Object.OrNull());
            code.EmitMove(any, value);
            Release(value);
            value = any;
        }
        var target = Acquire(absent.Carrier);
        code.EmitMove(target, value);
        Release(value);
        return target;
    }

    // spec: VM-VAL-008(3). Evaluate the scalar even when its tag
    // gives the answer. Its producer may call, throw or suspend.
    private IrExpression? ScalarPayload(IrExpression expression) =>
        !preserveDebugLocals && expression is IrExpression.Inject { Carrier.Kind: IrTypeKind.Object } inject &&
        (inject.Value.Type == IrType.Number || inject.Value.Type == IrType.Boolean) ? inject.Value : null;

    private Register EmitHasType(IrExpression.HasType test)
    {
        if (ScalarPayload(test.Value) is { } scalar &&
            test.Member.Kind is IrTypeKind.Number or IrTypeKind.Boolean or IrTypeKind.String)
            return Known(Value(scalar), test.Member.NonNull() == scalar.Type);
        var source = test.Value.Type;
        var member = test.Member;
        var witness = context.MemberWitness(member.Kind == IrTypeKind.Task && source.Kind == IrTypeKind.Object ? context.TaskBase : member);
        var value = Value(test.Value);
        // A number or boolean outside a carrier is its own type and no other;
        // its bits are not a handle, so TYPE_TEST must not see them.
        if (!source.IsReference)
            return Known(value, member.NonNull() == source);
        var result = RuntimeTest(witness, value);
        if (member.IsNullable)
        {
            var isNull = TestNull(value);
            code.EmitBinary(OpCode.BoolOr, result, result, isNull);
            Release(isNull);
        }
        Release(value);
        return result;
    }

    private Register EmitTypeOf(IrExpression.TypeOf test)
    {
        if (ScalarPayload(test.Value) is { } scalar)
            return Known(Value(scalar), test.Kind == (scalar.Type == IrType.Number ? IrTypeOfKind.Number : IrTypeOfKind.Boolean));
        var source = test.Value.Type;
        var value = Value(test.Value);
        if (!source.IsReference)
            return Known(value, test.Kind == (source.Kind == IrTypeKind.Number ? IrTypeOfKind.Number : IrTypeOfKind.Boolean));
        Register result;
        if (source.Kind != IrTypeKind.Object)
        {
            // A string, class or function type gives the kind statically;
            // only absence remains to test.
            var kind = source.Kind switch
            {
                IrTypeKind.String => IrTypeOfKind.String,
                IrTypeKind.BigInt => IrTypeOfKind.BigInt,
                IrTypeKind.Function => IrTypeOfKind.Function,
                _ => IrTypeOfKind.Object,
            };
            if (kind != test.Kind)
                return Known(value, false);
            result = TestNull(value);
            code.EmitUnary(OpCode.BoolNot, result, result);
        }
        else if (test.Kind is IrTypeOfKind.Number or IrTypeOfKind.String or IrTypeOfKind.Boolean or IrTypeOfKind.BigInt)
        {
            result = RuntimeTest(context.MemberWitness(test.Kind switch
            {
                IrTypeOfKind.Number => IrType.Number,
                IrTypeOfKind.String => IrType.String,
                IrTypeOfKind.BigInt => IrType.BigInt,
                _ => IrType.Boolean,
            }), value);
        }
        else if (test.Kind == IrTypeOfKind.Function)
        {
            result = IsFunction(value);
        }
        else
        {
            // TYPE_TEST against `object` holds for every reference but null
            // and a boxed scalar (VM-LAYOUT-007(1)); strings and closures are
            // their own kinds.
            var objectType = context.Reference(IrType.Object);
            TypeTable.Intern(context.Builder, objectType);
            result = RuntimeTest(objectType, value);
            var isString = RuntimeTest(context.MemberWitness(IrType.String), value);
            code.EmitUnary(OpCode.BoolNot, isString, isString);
            code.EmitBinary(OpCode.BoolAnd, result, result, isString);
            Release(isString);
            var isBigInt = RuntimeTest(context.MemberWitness(IrType.BigInt), value);
            code.EmitUnary(OpCode.BoolNot, isBigInt, isBigInt);
            code.EmitBinary(OpCode.BoolAnd, result, result, isBigInt);
            Release(isBigInt);
            var isFunction = IsFunction(value);
            code.EmitUnary(OpCode.BoolNot, isFunction, isFunction);
            code.EmitBinary(OpCode.BoolAnd, result, result, isFunction);
            Release(isFunction);
        }
        Release(value);
        return result;
    }

    // Whether the value is a closure of any function type, the program's own
    // or one only another module declares: @is_closure, Caldril's
    // Object.is_closure (IntrinsicId.IsClosure). It is false for null.
    private Register IsFunction(Register value) =>
        Runtime(IntrinsicId.IsClosure, IrType.Boolean, value);

    // spec: VM-VER-016(2), VM-VER-017(1). A field or return accepts the
    // original ordinary reference for a nullable or Object widening. Keep
    // the conversion checks and any boxing, even when the copy can go.
    private Register StoredValue(IrExpression expression)
    {
        if (expression is not IrExpression.Inject inject)
            return Value(expression);
        Caldril.Core.CompilationBudget.Checkpoint();
        using var span = EnterSpan(inject.Span);
        return EmitInject(inject, storing: true);
    }

    private Register EmitInject(IrExpression.Inject inject, bool storing = false)
    {
        var source = inject.Value.Type;
        var carrier = inject.Carrier;
        if (!context.NativeCarrierAccepts(source, carrier))
            throw new NotSupportedException("A native interface conversion requires a declared base interface.");
        if (source.IsTypeParameter)
            return EmitInjectTypeParameter(inject);   // FunctionEmitter.Representations.cs
        if (source.Kind is IrTypeKind.Number or IrTypeKind.Boolean && source == source.NonNull())
        {
            if (carrier.Kind != IrTypeKind.Object)
                throw new NotSupportedException($"A {source.Kind} enters a union as IrType.Object (its box), not {carrier}.");
            var witness = TypeIdOf(context.MemberWitness(source));
            var scalar = Value(inject.Value);
            var box = Runtime(source.Kind == IrTypeKind.Number ? IntrinsicId.BoxF64 : IntrinsicId.BoxBool, carrier, witness, scalar);
            Release(scalar);
            Release(witness);
            return box;
        }
        if (!Widens(source, carrier))
            throw new NotSupportedException($"Inject cannot carry {source} as {carrier}: it is not a widening (Narrow narrows).");
        var value = Value(inject.Value);
        if (source == carrier || storing && (carrier.Kind == IrTypeKind.Object || source.NonNull() == carrier.NonNull()))
            return value;
        var target = Acquire(carrier);
        code.EmitMove(target, value);
        Release(value);
        return target;
    }

    private Register EmitNarrow(IrExpression.Narrow narrow, bool knownPresent = false)
    {
        // spec: VM-VAL-008(3). The injection already proves this exact arm.
        if (ScalarPayload(narrow.Value) is { } scalar && scalar.Type == narrow.Target)
            return Value(scalar);
        var source = narrow.Value.Type;
        var target = narrow.Target;
        if (target.IsTypeParameter)
            return EmitNarrowToTypeParameter(narrow);   // FunctionEmitter.Representations.cs
        if (source.Kind == IrTypeKind.Object && target.Kind == IrTypeKind.Task)
            return EmitTaskSeenAs(narrow);   // FunctionEmitter.Async.cs
        var cast = source == target ? null : NarrowingWitness(source, target);
        var value = Value(narrow.Value);
        if (source == target)
            return value;
        // A non-null target never receives null, even from a carrier typed
        // non-null: a field reads null before its constructor stores it.
        Register result;
        if (cast is { } type)
        {
            result = CheckedCast(narrow, type, value);
        }
        else
        {
            if (!knownPresent && !target.IsNullable)
                TrapIfNull(value, source, target, narrow.NullMessage);
            result = Acquire(target);
            code.EmitMove(result, value);
        }
        Release(value);
        return result;
    }

    private Register? EmitLet(IrExpression.Let let)
    {
        var value = Value(let.Value);
        code.EmitStoreLocal(Slot(let.Target), value);
        Release(value);
        return EmitExpression(let.Body);
    }

    // ---- equality across representations -----------------------------------

    // Whether a Binary is `===` or `!==` across representations: an operand
    // that is nullable or a union, or operands of different kinds. Any other
    // operator on such operands is refused.
    private static bool ComparesAcrossRepresentations(IrExpression.Binary binary)
    {
        var left = binary.Left.Type;
        var right = binary.Right.Type;
        var across = left.IsNullable || right.IsNullable ||
            left.Kind is IrTypeKind.Object or IrTypeKind.BigInt || right.Kind is IrTypeKind.Object or IrTypeKind.BigInt || left.Kind != right.Kind ||
            left.Kind == IrTypeKind.Task && left != right;
        if (across && binary.Operator is not (IrBinaryOperator.Equal or IrBinaryOperator.NotEqual))
            throw new NotSupportedException($"{binary.Operator} cannot take {left} and {right}: narrow the operands first.");
        return across;
    }

    // TypeScript's `===` and `!==` (profile section 5): each absent value
    // equals only itself, numbers compare as IEEE binary64 (NaN is unequal to itself),
    // booleans and strings by value, and every other reference by identity,
    // whichever carrier holds them.
    private Register EmitEqualityAcrossRepresentations(IrExpression.Binary binary)
    {
        var equal = binary.Operator == IrBinaryOperator.Equal;
        Register result;
        if ((binary.Right as IrExpression.Null ?? binary.Left as IrExpression.Null) is { } absent)
        {
            // `x === null`: the literal decides which absent value the test is for.
            result = EmitIsAbsence(new IrExpression.IsAbsence(binary.Right == absent ? binary.Left : binary.Right, absent.Which));
        }
        else
        {
            var left = Value(binary.Left);
            var right = Value(binary.Right);
            result = Acquire(IrType.Boolean);
            var end = code.CreateLabel();
            // spec: VM-LAYOUT-007(1). Widening a string literal cannot
            // change its kind. Evaluate both sides before testing the other
            // carrier and skip the unrelated scalar and task comparisons.
            if (binary.Left.Type.Kind == IrTypeKind.Object && binary.Right.Type.Kind == IrTypeKind.Object &&
                (binary.Left is IrExpression.Inject { Value: IrExpression.String } ||
                 binary.Right is IrExpression.Inject { Value: IrExpression.String }))
            {
                var other = binary.Left is IrExpression.Inject { Value: IrExpression.String } ? right : left;
                typePatches.Add((code.EmitTypeOperation(OpCode.TypeTest, result, other), context.MemberWitness(IrType.String)));
                code.EmitBranchFalse(result, end);
                code.EmitBinary(OpCode.StringEqual, result, left, right);
            }
            else
                EmitSame(result, left, binary.Left.Type, right, binary.Right.Type, end);
            code.MarkLabel(end);
            Release(right);
            Release(left);
        }
        if (!equal)
            code.EmitUnary(OpCode.BoolNot, result, result);
        return result;
    }

    // Sets result to left === right; every path either falls through or
    // branches to end with result decided.
    private void EmitSame(Register result, Register left, IrType leftType, Register right, IrType rightType, LabelId end)
    {
        // A number or boolean against a carrier: equal when the carrier holds
        // the same scalar.
        if (!leftType.IsReference || !rightType.IsReference)
        {
            var (scalar, scalarType, carrier, carrierType) = leftType.IsReference
                ? (right, rightType, left, leftType)
                : (left, leftType, right, rightType);
            code.EmitBoolConst(result, false);
            if (carrierType.Kind != IrTypeKind.Object)
                return;
            BranchIfNull(carrier, carrierType, end);
            var witness = context.MemberWitness(scalarType);
            var holds = RuntimeTest(witness, carrier);
            code.EmitBranchFalse(holds, end);
            Release(holds);
            var payload = Unwrap(witness, carrier, scalarType);
            CompareScalars(result, payload, scalar, scalarType);
            Release(payload);
            return;
        }

        // Two references: identity decides null, and every pair but scalars
        // in boxes and strings.
        code.EmitBinary(OpCode.I32Equal, result, left, right);
        BranchIfNull(left, leftType, end);
        BranchIfNull(right, rightType, end);
        foreach (var scalarType in new[] { IrType.Number, IrType.Boolean })
        {
            if (leftType.Kind != IrTypeKind.Object || rightType.Kind != IrTypeKind.Object)
                break;
            var witness = context.MemberWitness(scalarType);
            var next = code.CreateLabel();
            var leftHolds = RuntimeTest(witness, left);
            code.EmitBranchFalse(leftHolds, next);
            Release(leftHolds);
            var rightHolds = RuntimeTest(witness, right);
            code.EmitBoolConst(result, false);
            code.EmitBranchFalse(rightHolds, end);
            Release(rightHolds);
            var leftValue = Unwrap(witness, left, scalarType);
            var rightValue = Unwrap(witness, right, scalarType);
            CompareScalars(result, leftValue, rightValue, scalarType);
            Release(rightValue);
            Release(leftValue);
            code.EmitBranch(end);
            code.MarkLabel(next);
        }
        if (MayHoldBigInt(leftType) && MayHoldBigInt(rightType))
        {
            var witness = context.MemberWitness(IrType.BigInt);
            var next = code.CreateLabel();
            if (leftType.Kind == IrTypeKind.Object)
            {
                var holds = RuntimeTest(witness, left);
                code.EmitBranchFalse(holds, next);
                Release(holds);
            }
            if (rightType.Kind == IrTypeKind.Object)
            {
                var holds = RuntimeTest(witness, right);
                code.EmitBoolConst(result, false);
                code.EmitBranchFalse(holds, end);
                Release(holds);
            }
            var exact = TypeIdOf(context.Reference(IrType.BigInt));
            var equal = Runtime(IntrinsicId.EqualsBuiltin, IrType.Boolean, exact, left, right);
            Release(exact);
            code.EmitMove(result, equal);
            Release(equal);
            code.EmitBranch(end);
            code.MarkLabel(next);
        }
        if (MayHoldString(leftType) && MayHoldString(rightType))
        {
            var witness = context.MemberWitness(IrType.String);
            var next = code.CreateLabel();
            if (leftType.Kind == IrTypeKind.Object)
            {
                var leftHolds = RuntimeTest(witness, left);
                code.EmitBranchFalse(leftHolds, next);
                Release(leftHolds);
            }
            if (rightType.Kind == IrTypeKind.Object)
            {
                var rightHolds = RuntimeTest(witness, right);
                code.EmitBoolConst(result, false);
                code.EmitBranchFalse(rightHolds, end);
                Release(rightHolds);
            }
            code.EmitBinary(OpCode.StringEqual, result, left, right);
            code.EmitBranch(end);
            code.MarkLabel(next);
        }
        // One task seen as two types is two objects with one fiber (Ir/Async.cs).
        if (MayHoldTask(leftType) && MayHoldTask(rightType) && context.HasTasks &&
            (leftType.Kind == IrTypeKind.Object || leftType.NonNull() != rightType.NonNull()))
        {
            var next = code.CreateLabel();
            code.EmitBranchFalse(result, next);
            code.EmitBranch(end);
            code.MarkLabel(next);
            var witness = context.MemberWitness(context.TaskBase);
            foreach (var (side, type) in new[] { (left, leftType), (right, rightType) })
            {
                if (type.Kind != IrTypeKind.Object)
                    continue;
                var holds = RuntimeTest(witness, side);
                code.EmitBranchFalse(holds, end);
                Release(holds);
            }
            var (leftFiber, rightFiber) = (FiberOf(left), FiberOf(right));
            code.EmitBinary(OpCode.I32Equal, result, leftFiber, rightFiber);
            Release(rightFiber);
            Release(leftFiber);
        }
    }

    private static bool MayHoldTask(IrType type) => type.Kind is IrTypeKind.Task or IrTypeKind.Object;

    // The fiber of the task that the register holds, whatever the register's type is.
    private Register FiberOf(Register task)
    {
        var held = Acquire(context.TaskBase);
        code.EmitMove(held, task);
        var fiber = Acquire(IrType.I32);
        code.EmitTaskId(fiber, held);
        Release(held);
        return fiber;
    }

    private static bool MayHoldBigInt(IrType type) => type.Kind is IrTypeKind.BigInt or IrTypeKind.Object;

    private static bool MayHoldString(IrType type) => type.Kind is IrTypeKind.String or IrTypeKind.Object;

    private void CompareScalars(Register result, Register left, Register right, IrType type) =>
        code.EmitBinary(type.Kind == IrTypeKind.Number ? OpCode.F64Equal : OpCode.I32Equal, result, left, right);

    // ---- runtime operations -------------------------------------------------

    // Whether every value of the reference source is a value of the carrier,
    // with the same bits.
    private bool Widens(IrType source, IrType carrier) =>
        source.IsReference && carrier.IsReference && (carrier.IsNullable || !source.IsNullable) && (
            carrier.Kind == IrTypeKind.Object ||
            carrier.Kind == IrTypeKind.Foreign && context.IsNativeCarrier(carrier) ||
            source.IsForeign && carrier.IsForeign && (context.ForeignDerivesFrom(source, carrier) ||
                context.ForeignType(source).Export.IntrinsicRole == ExportedIntrinsicTypeRole.TypedResult &&
                context.ForeignType(carrier).Export.IntrinsicRole == ExportedIntrinsicTypeRole.ResultCarrier) ||
            carrier.Kind == IrTypeKind.Handle ||   // the erased reference holds any (Ir/Witnesses.cs)
            source.NonNull() == carrier.NonNull() ||   // the whole type: arrays differ by their element only
            source.Kind == IrTypeKind.Class && carrier.Kind == IrTypeKind.Class && context.DerivesFrom(source.Class, carrier.Class) ||
            (source.Kind == IrTypeKind.Constructed || carrier.Kind == IrTypeKind.Constructed) && context.InstanceDerivesFrom(source, carrier) ||
            // a function value as a function type it is callable through (ModuleEmitter.FunctionVariance.cs)
            source.Kind == IrTypeKind.Function && carrier.Kind == IrTypeKind.Function && context.CallableThrough(source.Index, carrier.Index));

    // The type CAST checks to narrow source to target, or null when the two
    // need a presence check that keeps their original representation.
    private ModuleTypeReference? NarrowingWitness(IrType source, IrType target)
    {
        if (source.IsReference && source.NonNull() == target.NonNull() && !(target.IsNullable && !source.IsNullable))
        {
            // These targets retain the same handle under an exact cast. Other
            // carriers can contain scalar boxes or interface views that a cast
            // would reject or change while checking their nullability, and an array can
            // be one of a narrower element type, read through an ArrayView.
            return !target.IsNullable && !(target.IsArray && target.ElementType().IsReference) && target.Kind is IrTypeKind.String or IrTypeKind.Class or IrTypeKind.Array
                ? context.Reference(target)
                : null;
        }
        // An array as its host's contract spells it, and back: one object at run time.
        if (source.IsArray && target.IsArray && source.IsContractArray != target.IsContractArray && source.ElementType() == target.ElementType())
            return context.Reference(target);
        if (source.IsReference && context.IsNativeCarrier(target))
            return context.Reference(target);
        // The erased reference (Ir/Witnesses.cs) narrows to any other reference by its witness.
        if (source.Kind == IrTypeKind.Handle && target.Kind != IrTypeKind.Handle && target.Kind != IrTypeKind.Object)
            return context.MemberWitness(target);
        if (source.Kind is IrTypeKind.Object or IrTypeKind.Shape && target.Kind != IrTypeKind.Object && !target.IsShape ||
            source.Kind == IrTypeKind.Class && target.Kind == IrTypeKind.Class && context.DerivesFrom(target.Class, source.Class))
            return context.MemberWitness(target);
        if (target.Kind == IrTypeKind.Constructed && context.InstanceDerivesFrom(target, source))
            return context.ClassWitness(target); // an instantiation of a generic class (ModuleEmitter.GenericBases.cs)
        if (source.Kind == IrTypeKind.Constructed && target.Kind == IrTypeKind.Class && context.InstanceDerivesFrom(target, source))
            return context.ClassWitness(target); // a closed class over an instantiation (ModuleEmitter.GenericsCompleteness.cs)
        throw new NotSupportedException($"Narrow cannot narrow {source} to {target}: it is not a narrowing (Inject widens).");
    }

    // A union member's payload, read by CAST after a test has shown it is
    // there.
    private Register Unwrap(ModuleTypeReference witness, Register carrier, IrType member) =>
        TypeOperation(OpCode.Cast, member, witness, carrier);

    private Register RuntimeTest(ModuleTypeReference witness, Register value) =>
        TypeOperation(OpCode.TypeTest, IrType.Boolean, witness, value);

    private Register TypeOperation(OpCode opCode, IrType resultType, ModuleTypeReference type, Register value)
    {
        var result = Acquire(resultType);
        typePatches.Add((code.EmitTypeOperation(opCode, result, value), type));
        return result;
    }

    private Register CheckedCast(IrExpression.Narrow narrow, ModuleTypeReference type, Register value)
    {
        if (narrow.Target.IsNullable)
            return TypeOperation(OpCode.Cast, narrow.Target, type, value);
        var result = Acquire(narrow.Target);
        var message = NullMessage(narrow.Target, narrow.NullMessage);
        typePatches.Add((code.EmitCastNonNull(result, value, context.Builder.InternString(message)), type));
        return result;
    }

    private Register TypeIdOf(ModuleTypeReference type)
    {
        var typeId = Acquire(Witness);
        typePatches.Add((code.EmitConstTid(typeId), type));
        return typeId;
    }

    // Calls an intrinsic with the arguments staged in r1 to rn and takes its
    // result from r0 (VM-EXEC-005).
    private Register Runtime(IntrinsicId intrinsic, IrType result, params Register[] arguments)
    {
        RuntimeCall(intrinsic, arguments);
        return TakeResult(result)!.Value;
    }

    private void RuntimeCall(IntrinsicId intrinsic, params Register[] arguments)
    {
        for (var index = 0; index < arguments.Length; index++)
            code.EmitMove(new Register((uint)index + 1), arguments[index]);
        code.EmitCallIntrinsic(intrinsic, new CallFrameOperands(new Register(1), (uint)arguments.Length));
    }

    // Whether the value is absent, null or undefined, in a new Boolean temporary.
    private Register TestNull(Register value)
    {
        var target = Acquire(IrType.Boolean);
        code.EmitUnary(OpCode.IsAbsent, target, value);
        return target;
    }

    private void BranchIfNull(Register value, IrType type, LabelId target)
    {
        if (!type.IsNullable && type.Kind != IrTypeKind.Object)
            return;
        var isNull = TestNull(value);
        code.EmitBranchTrue(isNull, target);
        Release(isNull);
    }

    private string NullMessage(IrType target, string? message) =>
        message ?? $"null is not assignable to '{context.Describe(target)}'";

    private void TrapIfNull(Register value, IrType source, IrType target, string? message = null)
    {
        GuardPresent(value, TrapCode.NullDeref, NullMessage(target, message));
    }

    // A test whose answer the static type already gives: the operand is
    // still evaluated, for its effects.
    private Register Known(Register operand, bool answer)
    {
        Release(operand);
        var target = Acquire(IrType.Boolean);
        code.EmitBoolConst(target, answer);
        return target;
    }

    // Type tests and casts use direct operands. Boxing and generic extraction still stage two arguments.
    private static int WidestUnion(IrExpression expression) => expression switch
    {
        IrExpression.IsNull isNull => WidestCall(isNull.Value),
        IrExpression.IsAbsence isAbsence => WidestCall(isAbsence.Value),
        IrExpression.AbsentAs absentAs => WidestCall(absentAs.Value),
        IrExpression.HasType hasType => WidestCall(hasType.Value),
        IrExpression.TypeOf typeOf => Math.Max(1, WidestCall(typeOf.Value)),
        IrExpression.Inject inject => Math.Max(2, WidestCall(inject.Value)),
        IrExpression.Narrow narrow => Math.Max(narrow.Target.IsTypeParameter ? 2 : 1, WidestCall(narrow.Value)),
        IrExpression.Let let => Math.Max(WidestCall(let.Value), WidestCall(let.Body)),
        IrExpression.Binary binary => Math.Max(
            MayHoldBigInt(binary.Left.Type) && MayHoldBigInt(binary.Right.Type) ? 3 : 2,
            Math.Max(WidestCall(binary.Left), WidestCall(binary.Right))),
        _ => 0
    };
}
