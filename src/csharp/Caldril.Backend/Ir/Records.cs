using System.Collections.Immutable;
using Caldril.Modules;

namespace Caldril.Backend.Ir;

// spec: CMP-IR-028
// Records (C2 step F4).
//
// - A record is a class whose fields are written once, when it is constructed (IrClass.IsRecord):
//   its layout carries the VM's record flag, and the IR verifier refuses any later write of one of
//   its fields.
// - InitializeObject constructs a class instance in one step: every value is evaluated first, in
//   list order, then the instance is allocated and each value stored into its field; a field no
//   value names stays zero, its type's absent or zero value. It is how a record, an object
//   initializer and an object literal build their instance, so the instance is never seen with some
//   of its fields written.
// - A frontend may supply each class field's type as the layout writes it (IrClass.FieldTypes, its
//   own projection, as a struct's), and the name a debugger shows for the class
//   (IrClass.DisplayName), when the loader names the class by something else than its identity.
// A program that uses none of these constructs is emitted as before (CMP-IR-001(4)).
public sealed partial record IrClass
{
    // Whether the class is a record: its layout carries the record flag, and its fields are written
    // only by its construction (CMP-IR, records).
    public bool IsRecord { get; init; }

    // Each field's type as the class's layout writes it, in Fields order: the identity the
    // frontend's own type projection gives it. Empty, the backend writes each field's IR type.
    public ImmutableArray<ModuleTypeIdentity> FieldTypes { get; init; } = [];

    // The name a debugger shows for the class in the `.rdbg` sidecar, when it is not the class's
    // identity: a tuple's runtime name, say. Null, the identity's.
    public string? DisplayName { get; init; }

    // A class whose type is structural rather than nominal: a Caldril tuple's class, which the loader
    // names by its elements. It has no constructor, no methods and no base, so nothing names it by a
    // nominal identity.
    public ModuleTypeIdentity.Tuple? StructuralIdentity { get; init; }
}

public sealed partial record IrFunction
{
    // The name a debugger shows for the function in the `.rdbg` sidecar, when its frontend names it
    // otherwise than by its identity's path: Caldril names a member by its namespace path and its own
    // name, without its class. Null, the identity's path.
    public string? DebugName { get; init; }
}

// One field's value in an InitializeObject: the field's index in its class's layout order.
public readonly record struct IrFieldValue(int Field, IrExpression Value);

public abstract partial record IrExpression
{
    // Evaluates each value in order, then allocates an instance of Class, a closed class of the
    // program, and stores each value into its field; every other field stays zero. Its value is the
    // instance (CMP-IR, records).
    public sealed record InitializeObject(int Class, ImmutableArray<IrFieldValue> Values) : IrExpression(IrType.Of(Class));
}
