using Caldril.Backend.Ir;
using Caldril.Bytecode;

namespace Caldril.Backend.Emission;

// Type witnesses (Ir/Witnesses.cs; CMP-IR, unions, boxes and witnesses).
internal sealed partial class FunctionEmitter
{
    private Register EmitWitness(IrExpression.TypeWitness witness)
    {
        // CONST_TID of the type, which the loader resolves to its runtime id for the purpose.
        var target = Acquire(IrType.TypeId);
        var instruction = code.EmitConstTid(target);
        (witness.Purpose == RuntimeTypeIdPurpose.OuterWitness ? outerWitnessPatches : typePatches).Add((instruction, witness.Witnessed));
        return target;
    }
}
