using System.Collections.Immutable;

namespace Caldril.Backend.Ir;

// Generic class bases (phase-3/17-lowering-generics.md, "Generic bases"). A
// generic class may derive from a generic class at type arguments: `class Leaf<T> extends
// Node<T>`, `extends Node<Box<T>>` or `extends Node<number>`. Base names the base's class
// and BaseArguments its type arguments, in the derived class's own parameters
// (IrType.ClassParameter). The VM stamps the base first and lays the derived class out after
// it, so the derived class's Fields still list the base's fields first, and its VTable the
// base's slots first: IrClass.InheritedSlot for a slot it inherits unchanged, which the
// backend binds to the base's implementation (an Inherited recipe).
//
// A field the class inherits keeps the layout its declaring class gives it: the backend
// finds the declaring class by the base chain, so the type the derived class lists for an
// inherited field is not used to lay it out.
//
// A closed class cannot derive from an instantiation (`class Numbers extends Box<number>`):
// the backend refuses it.
public sealed partial record IrClass
{
    // The base's type arguments when Base is a generic class; empty otherwise.
    public ImmutableArray<IrType> BaseArguments { get; init; } = [];
}
