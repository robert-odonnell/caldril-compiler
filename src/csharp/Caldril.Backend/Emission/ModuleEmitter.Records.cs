using Caldril.Backend.Ir;
using Caldril.Modules;

namespace Caldril.Backend.Emission;

// Records (Ir/Records.cs): a class field's layout type, the frontend's own spelling when it supplies
// one.
internal sealed partial class ModuleEmitterContext
{
    // The type a class's layout writes for its field: the frontend's projection when it supplies one,
    // otherwise the field's IR type.
    private ModuleTypeIdentity FieldTypeIdentity(IrClass @class, int ordinal)
    {
        if (!@class.FieldTypes.IsDefaultOrEmpty)
            return @class.FieldTypes[ordinal];
        var type = Reference(@class.Fields[ordinal].Type);
        TypeTable.Intern(Builder, type);
        return ((ModuleTypeReference.Closed)type).Type.Identity;
    }
}
