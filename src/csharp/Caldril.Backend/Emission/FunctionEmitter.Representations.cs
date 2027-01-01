using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Rmod;

namespace Caldril.Backend.Emission;

// A type parameter's value in a union carrier
// (engineering/typescript-evolution/phase-3/35-type-representations.html,
// section 2; 09-generics.md section 4): `T | undefined` inside a template is
// carried as `object?`, whatever T is instantiated at, so the template's code
// does not depend on T.
// - Into the carrier: @to_object<T> (IntrinsicId.ToObject), which boxes a
//   scalar argument and passes a reference through unchanged, so identity is
//   kept for every reference T.
// - Out of it: CAST against T's exact type, which unboxes a scalar's whole cell
//   and traps TypeMismatch on any other value (INTRINSIC-CORE-003). Where T is
//   instantiated at object (a union), the carrier already is the value and
//   the cast keeps it. Null passes through: T may itself be instantiated at a
//   nullable type, whose absent value is then the value read, so the frontend
//   tests absence before narrowing where the static type says it is absent.
internal sealed partial class FunctionEmitter
{
    private Register EmitInjectTypeParameter(IrExpression.Inject inject)
    {
        var source = inject.Value.Type;
        if (inject.Carrier.Kind != IrTypeKind.Object)
            throw new NotSupportedException($"A value of a type parameter enters a union as IrType.Object, not {inject.Carrier}.");
        var value = Value(inject.Value);
        var witness = TypeIdOf(context.Reference(source));
        var boxed = Runtime(IntrinsicId.ToObject, IrType.Object, witness, value);
        Release(witness);
        Release(value);
        if (inject.Carrier == IrType.Object)
            return boxed;
        var target = Acquire(inject.Carrier);
        code.EmitMove(target, boxed);
        Release(boxed);
        return target;
    }

    private Register EmitNarrowToTypeParameter(IrExpression.Narrow narrow)
    {
        var source = narrow.Value.Type;
        var target = narrow.Target;
        if (source.Kind != IrTypeKind.Object)
            throw new NotSupportedException($"Narrow takes a type parameter's value out of IrType.Object only, not {source}.");
        var value = Value(narrow.Value);
        var result = Acquire(target);
        typePatches.Add((code.EmitTypeOperation(OpCode.Cast, result, value), context.Reference(target)));
        Release(value);
        return result;
    }
}
