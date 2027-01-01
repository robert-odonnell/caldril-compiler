using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.Backend.Emission;

// IrExpression.SameValueHash (Ir/Hashing.cs) over @hash_builtin<T> (INTRINSIC-CORE-009), which takes the
// exact type's id in r1 and the value's cell in r2 and returns an i32 in r0. The VM's hash of an
// f64 already maps -0 to 0 and every NaN to one NaN, and a string's hashes its bytes. An Object
// carrier is dispatched on what it holds: a boxed number or boolean hashes as the scalar (Binary
// Equal compares the payloads), a string by content, a task by its fiber, and anything else, the absent value
// included, by identity, which is `object`'s hash.
internal sealed partial class FunctionEmitter
{
    private Register EmitSameValueHash(IrExpression.SameValueHash hash)
    {
        var type = hash.Value.Type;
        if (type.IsTypeParameter)
            throw new NotSupportedException("SameValueHash does not take a value of a type parameter: its instantiation decides how it compares.");
        if (type.Kind is IrTypeKind.Void or IrTypeKind.ExitCode)
            throw new NotSupportedException($"A {type.Kind} value has no hash.");
        var value = Value(hash.Value);
        if (type.Kind != IrTypeKind.Object)
        {
            var direct = HashBuiltin(value, HashType(type));
            Release(value);
            return direct;
        }

        var result = Acquire(IrType.Number);
        var identity = code.CreateLabel();
        var end = code.CreateLabel();
        BranchIfNull(value, type, identity);
        foreach (var scalar in new[] { IrType.Number, IrType.Boolean })
        {
            var next = code.CreateLabel();
            var witness = context.MemberWitness(scalar);
            var holds = RuntimeTest(witness, value);
            code.EmitBranchFalse(holds, next);
            Release(holds);
            var payload = Unwrap(witness, value, scalar);
            var scalarHash = HashBuiltin(payload, context.Reference(scalar));
            Release(payload);
            code.EmitMove(result, scalarHash);
            Release(scalarHash);
            code.EmitBranch(end);
            code.MarkLabel(next);
        }
        var other = code.CreateLabel();
        var isString = RuntimeTest(context.MemberWitness(IrType.String), value);
        code.EmitBranchFalse(isString, other);
        Release(isString);
        var textHash = HashBuiltin(value, context.Reference(IrType.String));
        code.EmitMove(result, textHash);
        Release(textHash);
        code.EmitBranch(end);
        code.MarkLabel(other);
        if (context.HasTasks)
        {
            var isTask = RuntimeTest(context.MemberWitness(context.TaskBase), value);
            code.EmitBranchFalse(isTask, identity);
            Release(isTask);
            var fiber = FiberOf(value);
            code.EmitUnary(OpCode.I32ToF64, result, fiber);
            Release(fiber);
            code.EmitBranch(end);
        }
        code.MarkLabel(identity);
        var identityHash = HashBuiltin(value, context.Reference(IrType.Object));
        code.EmitMove(result, identityHash);
        Release(identityHash);
        code.MarkLabel(end);
        Release(value);
        return result;
    }

    // The exact type @hash_builtin hashes a value of this carrier as: a scalar or a string as
    // itself, nullable or not; every other reference as `object`, which hashes its identity.
    private ModuleTypeReference HashType(IrType type) => type.Kind switch
    {
        IrTypeKind.Number or IrTypeKind.Boolean => context.Reference(type),
        IrTypeKind.String => context.Reference(IrType.String),
        IrTypeKind.BigInt => context.Reference(IrType.BigInt),
        _ => context.Reference(IrType.Object),
    };

    // @hash_builtin<type>(value), as a Number.
    private Register HashBuiltin(Register value, ModuleTypeReference type)
    {
        var witness = TypeIdOf(type);
        code.EmitMove(new Register(1), witness);
        code.EmitMove(new Register(2), value);
        Release(witness);
        code.EmitCallIntrinsic(IntrinsicId.HashBuiltin, new CallFrameOperands(new Register(1), 2));
        var hash = TakeResult(Int32)!.Value;
        var number = Acquire(IrType.Number);
        code.EmitUnary(OpCode.I32ToF64, number, hash);
        Release(hash);
        return number;
    }
}
