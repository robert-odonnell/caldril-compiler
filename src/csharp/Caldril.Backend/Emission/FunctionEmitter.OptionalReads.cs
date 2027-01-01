using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Rmod;

namespace Caldril.Backend.Emission;

internal sealed partial class FunctionEmitter
{
    // spec: VM-VER-010(6). Define the destination on a miss before an
    // arbitrary continuation can reach it through a call window. Keep
    // that work off the hit path and inside the same exception scope.
    private readonly List<(LabelId Miss, Register Value, LabelId Target)> numberMisses = [];

    private bool JumpOnMissingNumber(IrExpression condition, LabelId target, bool whenTrue)
    {
        if (scopes.Count != 0 || condition is not IrExpression.Binary { Left: IrExpression.Conditional choice,
                Right: IrExpression.Number literal } comparison ||
            comparison.Operator != (whenTrue ? IrBinaryOperator.NotEqual : IrBinaryOperator.Equal) ||
            choice.WhenFalse is not IrExpression.Number fallback || !double.IsNaN(fallback.Value) ||
            choice.WhenTrue is not IrExpression.ArrayGet read || read.Type != IrType.Number ||
            !Bounds(choice.Condition, read.Array, read.Index, false)) return false;
        var receiver = Value(read.Array);
        var index = Value(read.Index);
        // spec: VM-VER-010(6). Only the hit defines this register.
        // Reusing a scratch register pins its unrelated values too.
        var value = AcquireForPaths(IrType.Number);
        var miss = code.CreateLabel();
        numberMisses.Add((miss, value, target));
        code.EmitTryElem(value, receiver, index, miss);
        Release(receiver);
        Release(index);
        var number = Value(literal);
        var matched = Acquire(IrType.Boolean);
        code.EmitBinary(OpCode.F64Equal, matched, value, number);
        Release(value);
        Release(number);
        code.EmitBranchFalse(matched, target);
        Release(matched);
        return true;
    }

    // spec: OPCODE-010(3). The hit keeps its exact type until the branch
    // that widens it. Only the miss supplies the absent alternative.
    private Register? OptionalElement(IrExpression.Conditional choice)
    {
        // spec: OPCODE-010(3). A numeric fallback keeps the hit in
        // its register. Define that register on the miss before joining.
        if (choice.WhenFalse is IrExpression.Number fallback && choice.Type == IrType.Number &&
            choice.WhenTrue is IrExpression.ArrayGet { Type: var item } read && item == IrType.Number &&
            Bounds(choice.Condition, read.Array, read.Index, false))
        {
            var result = AcquireForPaths(IrType.Number);
            var miss = code.CreateLabel();
            var done = code.CreateLabel();
            var receiver = Value(read.Array);
            var at = Value(read.Index);
            code.EmitTryElem(result, receiver, at, miss);
            Release(receiver);
            Release(at);
            code.EmitBranch(done);
            code.MarkLabel(miss);
            code.EmitF64Const(result, fallback.Value);
            code.MarkLabel(done);
            return result;
        }
        if (choice.WhenFalse is not IrExpression.Null missing || choice.Type != missing.Type)
            return null;
        var value = choice.WhenTrue is IrExpression.Inject inject ? inject.Value : choice.WhenTrue;
        if (value is not IrExpression.ArrayGet(var array, var key) ||
            !Bounds(choice.Condition, array, key, false) ||
            value.Type != choice.Type && !Widens(value.Type, choice.Type) &&
            !(value.Type.Kind is IrTypeKind.Boolean or IrTypeKind.Number && choice.Type.Kind == IrTypeKind.Object))
            return null;
        return OptionalRead(array, key, value.Type, missing);
    }

    private Register OptionalRead(IrExpression source, IrExpression key, IrType type, IrExpression.Null missing)
    {
        var target = AcquireForPaths(missing.Type);
        var miss = code.CreateLabel();
        var done = code.CreateLabel();
        var receiver = Value(source);
        var index = Value(key);
        var hit = AcquireForPaths(type);
        if (source.Type == IrType.String)
            code.EmitTryUnit(hit, receiver, index, miss);
        else
            code.EmitTryElem(hit, receiver, index, miss);
        Release(receiver);
        Release(index);
        if (type == IrType.Boolean || type == IrType.Number)
        {
            var witness = TypeIdOf(context.MemberWitness(type));
            var box = Runtime(type == IrType.Number ? IntrinsicId.BoxF64 : IntrinsicId.BoxBool, missing.Type, witness, hit);
            code.EmitMove(target, box);
            Release(witness);
            Release(box);
        }
        else
            code.EmitMove(target, hit);
        code.EmitBranch(done);
        code.MarkLabel(miss);
        // spec: VM-VER-010(6). End the kill before joining an arbitrary
        // continuation, including a finally or a call with an implicit window.
        if (type == IrType.Number)
            code.EmitF64Const(hit, 0);
        else if (type == IrType.Boolean)
            code.EmitBoolConst(hit, false);
        else
            code.EmitI32Const(hit, 0);
        code.EmitI32Const(target, Handle(missing.Which));
        code.MarkLabel(done);
        Release(hit);
        return target;
    }

    // spec: OPCODE-010(4), OPCODE-010(7). The enclosing helper has
    // already normalized the position or rejected a fractional key.
    private Register? UnitRead(IrExpression.Conditional choice)
    {
        if (choice.Condition is not IrExpression.Logical(IrLogicalOperator.Or,
                IrExpression.Binary(IrBinaryOperator.Less, IrExpression.Local key, IrExpression.Number(0), _),
                IrExpression.Binary(IrBinaryOperator.GreaterOrEqual, var position,
                    IrExpression.Convert(IrExpression.Intrinsic(IntrinsicId.StringUnitLength, [IrExpression.Local text], _), _), _)) ||
            key != position || key.Type != IrType.Number || text.Type != IrType.String ||
            !HasUnitPosition(choice, key, text))
            return null;
        if (choice.WhenTrue is IrExpression.Null missing && missing.Type == IrType.String.OrNull() &&
            choice.WhenFalse is IrExpression.Inject(IrExpression.Intrinsic(IntrinsicId.StringUnitSlice,
                [var receiver, IrExpression.Convert(var from, _), IrExpression.Convert(
                    IrExpression.Binary(IrBinaryOperator.Add, var last, IrExpression.Number(1), _), _)], _), _) &&
            receiver == text && from == key && last == key)
            return OptionalRead(text, key, IrType.String, missing);
        if (choice.WhenTrue is not IrExpression.Number(double.NaN) ||
            choice.WhenFalse is not IrExpression.Convert(IrExpression.Intrinsic(IntrinsicId.StringUnitAt,
                [var source, IrExpression.Convert(var at, _)], _), _) || source != text || at != key)
            return null;
        var held = Value(text);
        var index = Value(key);
        var result = Acquire(IrType.Number);
        code.EmitUnitCode(result, held, index);
        Release(index);
        Release(held);
        return result;
    }

    // A raw conversion truncates a fraction. Replacing it with a checked
    // read is sound only after rejecting fractions or normalizing the key.
    private bool HasUnitPosition(IrExpression.Conditional choice, IrExpression.Local key, IrExpression.Local text)
    {
        var body = function.Body;
        if (body is not [_, .., IrStatement.Return(var result)] || !ReferenceEquals(choice, result))
            return false;
        if (body[0] is IrStatement.If(IrExpression.Binary(IrBinaryOperator.NotEqual, var index,
                IrExpression.Intrinsic(IntrinsicId.F64Floor, [var floor], _), _), [IrStatement.Return], []))
            return body.Length == 2 && index == key && floor == key;
        if (body[0] is not IrStatement.Assign(var target, IrExpression.Conditional(
                IrExpression.Binary(IrBinaryOperator.NotEqual, var first, var second, _), IrExpression.Number(0),
                IrExpression.Binary(IrBinaryOperator.Add, IrExpression.Intrinsic(IntrinsicId.F64Trunc,
                    [var whole], _), IrExpression.Number(0), _))) ||
            target != key.Source || first != key || second != key || whole != key)
            return false;
        return body.Length == 2 || body.Length == 3 && body[1] is IrStatement.If(
            IrExpression.Binary(IrBinaryOperator.Less, var negative, IrExpression.Number(0), _),
            [IrStatement.Assign(var adjusted, IrExpression.Binary(IrBinaryOperator.Add, var offset,
                IrExpression.Convert(IrExpression.Intrinsic(IntrinsicId.StringUnitLength, [var source], _), _), _))], []) &&
            negative == key && adjusted == target && offset == key && source == text;
    }
}
