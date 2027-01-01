using System.Collections.Immutable;

namespace Caldril.Backend.Ir;

// spec: CMP-IR-032
// Nominal interfaces (C2 step F7).
//
// - A nominal interface of the program (ExecutableProgram.Interfaces) is a type of the module, named
//   by its namespace and name, with its slots in order: each slot is its member's name and its
//   signature without the receiver, as a function's is (a by-reference parameter is an address, a
//   struct passes by value, and each parameter has its declared mutability). IrType.InterfaceOf
//   names it. A linked module's interface is a foreign type (Ir/Foreign.cs) whose contract states
//   its slots.
// - A value of a nominal interface is an interface box (the VM's IfaceBox): MakeInterface makes one
//   from a reference (MAKE_IFACE with the interface's exact witness), which the VM checks: a class
//   that does not implement the interface traps TypeMismatch, and null stays null. Its identity is the
//   object it addresses (INTRINSIC-CORE-009(2)), which the builtin equality compares.
// - A class implements an interface by an IrImplementation: one function per slot, in slot order,
//   each a method of the class or of a base with the slot's signature. The backend writes it as the
//   interface's itable in the class's dispatch table; a derived class lists its base's again, since
//   the VM reads only the exact class's (VM-LAYOUT-008(2)).
// - IrCallee.LocalInterface calls a slot of a local interface on a box (CALL_IFACE, flags 0); a linked
//   module's interface is called through IrCallee.ForeignInterface, which takes a box too.
// - The module writes nothing else for an interface: no layout, and its export kind is the
//   contract's (exports, F12).
public sealed partial record ExecutableProgram
{
    // The program's nominal interfaces, by index (IrType.InterfaceOf).
    public ImmutableArray<IrInterface> Interfaces { get; init; } = [];
}

// A nominal interface of the program: its name, and its slots in order.
public sealed record IrInterface(string Name, ImmutableArray<IrInterfaceSlot> Slots)
{
    public ImmutableArray<string> Namespace { get; init; } = [];
}

// A slot: its member's name, its parameters without the receiver and its result (Void for none).
public sealed record IrInterfaceSlot(string Name, ImmutableArray<IrType> Parameters, IrType Result)
{
    // An applied template's exact signature, including nullable scalar identities
    // which the executable parameter and result carriers do not retain.
    public Caldril.Modules.FunctionSignature? ContractSignature { get; init; }

    // The contract states the exact shape the slot returns, not its storage (object), so the interface's
    // fingerprint covers the shape's members.
    public bool StatesShape { get; init; }
}

// A class's implementation of a nominal interface, a local one (IrType.InterfaceOf) or a linked
// module's (a foreign interface): Slots are the functions for the interface's slots, in slot order.
public sealed record IrImplementation(IrType Interface, ImmutableArray<int> Slots)
{
    // In a generic class, these slot ordinals bind inherited closed functions.
    // Its other slots bind templates.
    public ImmutableArray<int> ClosedSlots { get; init; } = [];
}

public sealed partial record IrClass
{
    // The nominal interfaces the class implements, its base's included, at most one per interface.
    public ImmutableArray<IrImplementation> Implementations { get; init; } = [];
}

public readonly partial record struct IrType
{
    public static IrType InterfaceOf(int @interface) => new(IrTypeKind.Interface, @interface);

    public bool IsInterface => Kind == IrTypeKind.Interface;
}

public abstract partial record IrExpression
{
    // The reference as a value of the nominal interface Interface, a local or a linked module's
    // (MAKE_IFACE): a box of the object, or the box itself when the value is already one of that
    // interface; null stays null. The VM traps TypeMismatch when the object's class does not
    // implement the interface.
    public sealed record MakeInterface(IrExpression Value, IrType Interface) : IrExpression(Interface);
}

public abstract partial record IrCallee
{
    // A slot of a local nominal interface, called on an interface box, the first argument
    // (CALL_IFACE): the box's class's function for the slot runs on the object it addresses.
    public sealed record LocalInterface(int Index, int Slot) : IrCallee;
}
