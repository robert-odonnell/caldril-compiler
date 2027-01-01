namespace Caldril.Backend.Ir;

// Generics completeness (phase-3/17-lowering-generics.md, section 9).
//
// `x instanceof Box` for any instantiation (VM-LAYOUT-008(4)): an
// IrExpression.InstanceOfGeneric whose Instance is the generic class itself, IrType.Of(class),
// rather than a constructed type, tests whether the value is an instance of any of the class's
// instantiations, or of a class derived from one. The backend passes the class template's
// generic definition to `@type_test` as the witness; the VM walks the value's base chain for a
// stamping of that template.
public static class GenericInstanceTests
{
    // An InstanceOfGeneric of every instantiation of the generic class.
    public static IrExpression.InstanceOfGeneric AnyInstantiation(IrExpression value, int genericClass) =>
        new(value, IrType.Of(genericClass));
}

// Virtual generic methods (VM-GEN-011). A method with type parameters of its own
// that is overridden, or overrides, takes a generic slot: IrClass.GenericSlots lists a class's
// generic slots, its base's first, each the template that implements it in the class (a method
// of the class with type parameters of its own) or IrClass.InheritedSlot. A call through one is
// IrCallee.GenericVirtualMethod: the template that introduces the slot (the topmost class that
// declares it), at that class's arguments and the call's own; the receiver is the first
// argument. The VM stamps, at load, every class's implementation the call can reach.
public sealed partial record IrClass
{
    public System.Collections.Immutable.ImmutableArray<int> GenericSlots { get; init; } = [];
}

public abstract partial record IrCallee
{
    public sealed record GenericVirtualMethod(int Template, int Slot, System.Collections.Immutable.ImmutableArray<IrType> TypeArguments) : IrCallee;
}
