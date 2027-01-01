using Caldril.Backend.Ir;

namespace Caldril.Backend.Verification;

// Records (CMP-IR, records; Ir/Records.cs).
internal sealed partial class ProgramVerifier
{
    // (CMP-IR, records (4)) What a frontend supplies about a class is one entry per field or slot.
    private void CheckSuppliedClassFacts(IrClass @class)
    {
        if (!@class.FieldTypes.IsDefaultOrEmpty && @class.FieldTypes.Length != @class.Fields.Length)
            errors.Add(IrRules.Records, 4, null, $"Class '{@class.Name}' supplies {@class.FieldTypes.Length} field types for its {@class.Fields.Length} fields.");
        if (@class.StructuralIdentity is not null && (@class.Base is not null || !@class.VTable.IsEmpty))
            errors.Add(IrRules.Records, 4, null, $"Class '{@class.Name}' has a structural identity, and a base or dispatch slots.");
    }
}

internal sealed partial class BodyVerifier
{
    // (CMP-IR, records (2)) A record's fields are written only by its construction: no field write,
    // store or writable address names a field of a record.
    private void RecordFieldWrite(IrType target, string what)
    {
        var owner = target.Kind switch
        {
            IrTypeKind.Class => target.Class,
            IrTypeKind.Constructed when (uint)target.Index < (uint)program.ConstructedTypes.Length => program.ConstructedTypes[target.Index].Class,
            _ => -1,
        };
        if ((uint)owner < (uint)program.Classes.Length && program.Classes[owner].IsRecord)
            Error(IrRules.Records, 2, $"{what} names a field of record '{program.Classes[owner].Name}': a record's fields are written only by its construction.");
    }

    // (CMP-IR, records (3)) InitializeObject: a closed class of the program, each field named once
    // and in range, each value fitting its field; the values are evaluated in order.
    private bool[]? InitializeObject(IrExpression.InitializeObject initialize, bool[]? state)
    {
        foreach (var value in initialize.Values)
            state = Expression(value.Value, state);
        if (!ClassIndex(initialize.Class, "An object initialization"))
            return state;
        var @class = program.Classes[initialize.Class];
        if (@class.TypeParameterCount != 0 || @class.ImportedDefinition is not null || @class.IsCell || @class.ClosureBody is not null)
            Error(IrRules.Records, 3, $"An object initialization constructs '{@class.Name}', which is not a closed class this program lays out.");
        var named = new HashSet<int>();
        foreach (var value in initialize.Values)
        {
            if ((uint)value.Field >= (uint)@class.Fields.Length)
            {
                Error(IrRules.Records, 3, $"An object initialization of '{@class.Name}' names field {value.Field}, which it does not have.");
                continue;
            }
            if (!named.Add(value.Field))
                Error(IrRules.Records, 3, $"An object initialization of '{@class.Name}' names field '{@class.Fields[value.Field].Name}' twice.");
            Fits(value.Value.Type, @class.Fields[value.Field].Type, $"The value of field '{@class.Fields[value.Field].Name}' of '{@class.Name}'");
        }
        return state;
    }
}
