using Caldril.Backend.Ir;
using Caldril.Modules;

namespace Caldril.Backend.Emission;

// Array types: an array is a reference slot whose type is the structural
// array of its element (the VM's `array<T>`), so a raw
// array passes to and from a native function declared with `array<T>`.
//
// The array type is composed from the element's own reference, never by
// assuming that reference is closed: an element whose reference is open (a
// type parameter) makes an open array reference, and one that carries
// nullability keeps it. Inside a template such an array is operated on as
// any other: the VM stamps the template per closed argument vector, so each
// stamped copy's array operations have a closed element type (VM-GEN), and
// @array_new's element witness is a type patch the VM resolves there
// (35-type-representations.md, section 3). A runtime test or cast of such an
// array names it the same way, an open reference the VM resolves in each
// stamped copy (MemberWitness; 39-type-representations-continued.md,
// section 2).
internal sealed partial class ModuleEmitterContext
{
    private ModuleTypeReference ArrayReference(IrType array)
    {
        var element = ElementReference(array);
        return element is ModuleTypeReference.Closed closed
            ? new ModuleTypeReference.Closed(new ClosedModuleTypeUse(new ModuleTypeIdentity.Array(closed.Type), ModuleNullability.NonNullable))
            : new ModuleTypeReference.Array(element, ModuleNullability.NonNullable);
    }

    private ModuleTypeReference ElementReference(IrType array) =>
        array.IsByteArray ? BuiltIn(ModuleBuiltInType.UInt8)
            : Reference(array.ElementType()) is var element && array.IsContractArray && element is ModuleTypeReference.Closed { Type.Nullability: ModuleNullability.NonNullable } stated
                ? new ModuleTypeReference.Closed(stated.Type with { Nullability = ModuleNullability.Oblivious }) : element;

    // The element type @array_new takes as its type witness (CONST_TID),
    // interned as every type a patch names must be.
    public ModuleTypeReference ElementWitness(IrType array)
    {
        var element = ElementReference(array);
        TypeTable.Intern(Builder, element);
        return element;
    }

    // Whether an array's elements are references the collector traces
    // (@array_new's reference flag, VM-LAYOUT-003(4)): a type parameter's
    // elements are, as Caldril's own templates allocate them (a template's value
    // of a type parameter is one handle cell, VM-GEN-008(2)).
    public static bool ElementsAreReferences(IrType array) =>
        !array.IsByteArray && (array.ElementType().IsReference || array.ElementType().IsTypeParameter);
}
