using Caldril.Backend.Ir;

namespace Caldril.Backend.Verification;

// Erased references and type witnesses (CMP-IR, unions, boxes and witnesses; Ir/Witnesses.cs).
internal sealed partial class BodyVerifier
{
    // spec: CMP-IR-030(2)
    // CAST and TYPE_TEST name their type in the instruction, so the type is never a computed id.
    private void CheckTypeOperation(IrExpression.Intrinsic operation)
    {
        if (operation.Arguments is not [IrExpression.TypeWitness { Purpose: Caldril.Bytecode.RuntimeTypeIdPurpose.ExactType }, _])
            Error(IrRules.Witnesses, 2, $"{operation.Id} requires an exact type witness followed by the value.");
    }

    // (2) A witness names a type for a purpose the loader knows.
    private void Witness(IrExpression.TypeWitness witness)
    {
        if (!Enum.IsDefined(witness.Purpose))
            Error(IrRules.Witnesses, 2, $"A type witness has the purpose {witness.Purpose}, which is not one the loader knows.");
    }
}
