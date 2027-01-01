using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-FUNCTION-009(26). A rest signature does not say that
    // the implementation packs a rest array. Let a fixed implementation
    // read its positions from the argument list at the call.
    private readonly HashSet<int> restCalls = [];

    private bool FixedEntry(Function f, int signature)
    {
        if (restCalls.Count == 0 || f.Parameters.Any(p => p.IsRest) || f.IsGenerator ||
            f.Kind is not (FunctionKind.Function or FunctionKind.Arrow)) return false;
        var actual = signatures[signature];
        foreach (var site in restCalls)
        {
            var offered = signatures[site].Parameters;
            if (offered is not [.., { IsArray: true } tail]) continue;
            if (actual.Parameters.Select((p, i) =>
                p.NonNull() == (i < offered.Length - 1 ? offered[i] : tail.ElementType()).NonNull()).All(same => same))
                return true;
        }
        return false;
    }

    private sealed partial class FunctionLowering
    {
        private bool CallOpenRest(Op op)
        {
            if (op.Target is not Target.Value { Held: var source } ||
                source.TypeOf.Shape?.Value.Arms.OfType<HilShapes.Callable>().ToArray() is not [{ Rest: true } call] ||
                Value(source) is not { Type.Kind: IrTypeKind.Object } value) return false;
            var type = owner.TypeOf(call);
            if (!owner.rest.Contains(type.Index)) return false;
            owner.restCalls.Add(type.Index);
            owner.heldRest.Add(type.Index);
            var spread = SpreadArguments(op);
            var args = spread == null ? Arguments(op) : [];
            var fail = new IrExpression.Trap(Any, TrapCode.TypeMismatch, $"{here}: expected a callable value");
            var invoke = MemberCall(new IrExpression.Null(Any), value, args, fail, spread);
            Gives(op, Cond(Is(value, IrTypeOfKind.Function), invoke, fail));
            return true;
        }
    }
}
