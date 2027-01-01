using Caldril.Backend.Ir;

namespace Caldril.Backend.Verification;

// Fields that may be read before they are assigned (IrField.AssignedFlag). A read is the first arm
// of a Conditional that tests the flag of the same object, or one the frontend has shown to be
// after a write (GetField.IsAssigned). A write is followed in its block by the write of the flag.
// So no path reads the field and forgets the test.
internal sealed partial class BodyVerifier
{
    // The flag tests whose first arm is being checked.
    private readonly Stack<IrExpression.GetField> assignedTests = [];

    private int? AssignedFlag(IrType target, int field)
    {
        var index = target.Kind switch
        {
            IrTypeKind.Class => target.Class,
            IrTypeKind.Constructed when (uint)target.Index < (uint)program.ConstructedTypes.Length => program.ConstructedTypes[target.Index].Class,
            _ => -1,
        };
        return (uint)index < (uint)program.Classes.Length && program.Classes[index].Fields is var fields && (uint)field < (uint)fields.Length
            ? fields[field].AssignedFlag : null;
    }

    private void CheckAssignedRead(IrExpression.GetField read)
    {
        if (!read.IsAssigned && AssignedFlag(read.Target.Type, read.Field) is { } flag &&
            !assignedTests.Any(test => test.Field == flag && test.Target == read.Target))
            Error(IrRules.UnassignedFields, 1, $"A read of field {read.Field}, which may be unassigned, does not test its flag, field {flag}.");
    }

    private void CheckAssignedWrite(IrStatement.SetField write, IrStatement? next)
    {
        if (AssignedFlag(write.Target.Type, write.Field) is { } flag &&
            !(next is IrStatement.SetField { Value: IrExpression.Boolean { Value: true } } set && set.Field == flag && set.Target == write.Target))
            Error(IrRules.UnassignedFields, 2, $"A write of field {write.Field}, which may be unassigned, is not followed by the write of its flag, field {flag}.");
    }
}
