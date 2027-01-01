using System.Collections.Immutable;
using System.Text;

namespace Caldril.Backend.Ir;

// Structural object types, Phase A (engineering/typescript-evolution/phase-3/
// 13-structural-object-types.html; built as 20-structural-types-phase-a.md).
//
// A value whose static type is an interface or object type is the raw handle
// of its instance, in every position. Its IR type is a *shape*
// (IrType.ShapeOf): a view by index in ExecutableProgram.Shapes, which the
// frontend makes one per static type it distinguishes. The backend keys
// each view by its members' names and carriers (IrShape.Key) and emits it as
// a program-wide shape identity (TYPES kind 8) with its exact
// member types and flags; every identity of one key is one runtime interface
// in every module, so a conversion between views of one key needs nothing.
//
// - Members are reached through interface dispatch only: ShapeGet, ShapeSet
//   and ShapeCall call the interface's slots (CALL_IFACE on the raw
//   receiver). LD_FIELD and ST_FIELD never touch a value
//   whose class the VM has not fixed, so a wrong conformance traps
//   (CALL_IFACE's TypeMismatch), never reads one class's slots as another's.
// - A class conforms to a shape when its IrClass.Conformances lists one
//   IrConformance for the shape's key, with a function for every slot. The
//   frontend proves conformance (its conformance closure) and synthesizes the
//   slot functions (accessors, adapters); the backend emits them as ITABLES
//   entries and checks every ToShape against them, so an incomplete closure
//   is refused at emission, never run.
// - In RMOD slots a shape is `object` (`object?` when nullable): a shape is
//   never a VM type argument and has no layout. Equality is handle identity.
public sealed partial record ExecutableProgram
{
    // The views IrType.ShapeOf names, by index.
    public ImmutableArray<IrShape> Shapes { get; init; } = [];
}

public enum IrShapeMemberKind : byte
{
    // A property: a get slot, then a set slot, of its carrier.
    Property,

    // A method: one call slot.
    Method,
}

// One member of a shape. For a property, Type is its carrier; for a method,
// Type is its result's carrier (or Void) and Parameters are its parameters'.
// A carrier is Number, Boolean, String or IrType.Object.OrNull() (every other
// type, an optional member's included): the coarse carriers of note 13
// section 4, so that views of related static types share a key.
public sealed record IrShapeMember(string Name, IrShapeMemberKind Kind, IrType Type, ImmutableArray<IrType> Parameters)
{
    // The member's exact static types for the shape's contract identity:
    // a property's declared type, or a method's result
    // and parameters. Null and empty mean the carriers themselves.
    public string? SymbolKey { get; init; }
    public string? WellKnownKey { get; init; }
    public Modules.MemberKeyKind KeyKind => WellKnownKey is not null ? Modules.MemberKeyKind.WellKnownSymbol :
        SymbolKey is null ? Modules.MemberKeyKind.String : Modules.MemberKeyKind.SymbolDeclaration;
    public string ContractName => WellKnownKey ?? SymbolKey ?? Modules.ShapeMember.TextName(Name);

    // The member's key as the runtime form spells it: its kind's tag, its length and its name.
    public string RuntimeKey =>
        (WellKnownKey is not null ? "W" : SymbolKey is null ? "" : "S") + Encoding.UTF8.GetByteCount(ContractName) + ":" + ContractName;

    public IrType? Declared { get; init; }
    public ImmutableArray<IrType> DeclaredParameters { get; init; } = [];

    // A readonly property, and an optional member (its carrier is `object?`).
    public bool IsReadonly { get; init; }
    public bool IsOptional { get; init; }

    public static IrShapeMember Property(string name, IrType carrier) => new(name, IrShapeMemberKind.Property, carrier, []);

    public static IrShapeMember Method(string name, ImmutableArray<IrType> parameters, IrType result) =>
        new(name, IrShapeMemberKind.Method, result, parameters);
}

public enum IrShapeSlotKind : byte
{
    Has,
    Get,
    Set,
    Call,
}

// One slot of a shape interface: its member, its kind, and its signature
// without the receiver.
public sealed record IrShapeSlot(int Index, string Member, IrShapeSlotKind Kind, ImmutableArray<IrType> Parameters, IrType Result);

// A view: its members, in any order. DebugName is the frontend's text for
// the static type (shown in diagnostics); Key, the canonical structure, is
// what decides the interface.
public sealed record IrShape
{
    public IrShape(string debugName, ImmutableArray<IrShapeMember> members)
    {
        DebugName = debugName;
        var sorted = members.Sort(static (left, right) =>
            Modules.ShapeMember.CompareKeys(left.KeyKind, left.ContractName, right.KeyKind, right.ContractName));
        // Dispatch sites select slots by their compiler-local names; the wire
        // contract selects them by their tagged keys (RMOD-IDENTITY-005(1)).
        var localNames = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < sorted.Length; index++)
        {
            Validate(sorted[index]);
            if (!localNames.Add(sorted[index].Name))
                throw new ArgumentException($"A shape has two members named '{sorted[index].Name}'.", nameof(members));
            if (index > 0 && sorted[index - 1].KeyKind == sorted[index].KeyKind &&
                sorted[index - 1].ContractName == sorted[index].ContractName)
                throw new ArgumentException($"A shape has two members named '{sorted[index].Name}'.", nameof(members));
        }
        Members = sorted;
        // Quoted source names may contain delimiters of the compact key.
        // The VM's length-prefixed form is injective for those names as well.
        Key = sorted.Any(member => member.KeyKind != Modules.MemberKeyKind.String || string.IsNullOrWhiteSpace(member.Name) || member.Name.IndexOfAny(['{', '}', ';', ':', '(', ')', ',', '?', ' ']) >= 0)
            ? "#" + RuntimeForm() : "{" + string.Join(";", sorted.Select(KeyText)) + "}";
        var slots = ImmutableArray.CreateBuilder<IrShapeSlot>();
        foreach (var member in sorted)
        {
            if (member.Kind == IrShapeMemberKind.Property)
            {
                slots.Add(new IrShapeSlot(slots.Count, member.Name, IrShapeSlotKind.Get, [], member.Type));
                slots.Add(new IrShapeSlot(slots.Count, member.Name, IrShapeSlotKind.Set, [member.Type], IrType.Void));
            }
            else
            {
                if (member.IsOptional)
                    slots.Add(new IrShapeSlot(slots.Count, member.Name, IrShapeSlotKind.Has, [], IrType.Boolean));
                slots.Add(new IrShapeSlot(slots.Count, member.Name, IrShapeSlotKind.Call, member.Parameters, member.Type));
            }
        }
        Slots = slots.ToImmutable();
    }

    public string DebugName { get; }
    public Caldril.Core.SourceSpan SourceSpan { get; init; } = Caldril.Core.SourceSpan.None;

    // Sorted by name, UTF-8 ordinal.
    public ImmutableArray<IrShapeMember> Members { get; }

    // The canonical structure: `{name:carrier;method(p,q):r}`, members sorted
    // by name. Readonly-ness and literal types are not in it.
    public string Key { get; }

    // The interface's slots, in key order: a property's get then set, a
    // method's call.
    public ImmutableArray<IrShapeSlot> Slots { get; }

    // The VM's runtime form of a view's key (shape_identity.cpp), from its carriers.
    public string RuntimeForm()
    {
        static string Carrier(IrType carrier) =>
            carrier == IrType.Number ? "f64" :
            carrier == IrType.Boolean ? "bool" :
            carrier == IrType.String ? "string" :
            carrier == IrType.Void ? "void" : "object?";
        return "{" + string.Join(";", Members.Select(member =>
            member.RuntimeKey + (member.Kind == IrShapeMemberKind.Property
                ? "=" + Carrier(member.Type)
                : (member.IsOptional ? "?" : "") + "(" + string.Join(",", member.Parameters.Select(Carrier)) + ")" + Carrier(member.Type)))) + "}";
    }

    public IrShapeMember? Member(string name) => Members.FirstOrDefault(member => member.Name == name);

    public IrShapeSlot Slot(string member, IrShapeSlotKind kind) =>
        Slots.FirstOrDefault(slot => slot.Member == member && slot.Kind == kind) ??
        throw new InvalidOperationException($"Shape {Key} has no {kind} slot for '{member}'.");

    private static void Validate(IrShapeMember member)
    {
        if (member.WellKnownKey is not null && member.SymbolKey is not null)
            throw new ArgumentException("A shape member cannot have two symbol keys (RMOD-IDENTITY-005(1)).");
        if (member.Kind == IrShapeMemberKind.Property ? !IsCarrier(member.Type) : !IsCarrier(member.Type) && member.Type != IrType.Void)
            throw new ArgumentException($"Member '{member.Name}' has no shape carrier: {member.Type}.");
        if (member.Parameters.Any(static parameter => !IsCarrier(parameter)))
            throw new ArgumentException($"Method '{member.Name}' has a parameter that is not a shape carrier.");
        if (member.Kind == IrShapeMemberKind.Property && member.Parameters.Length != 0)
            throw new ArgumentException($"Property '{member.Name}' cannot have parameters.");
    }

    // number, boolean and string travel as themselves; everything else as
    // `object?`.
    public static bool IsCarrier(IrType type) =>
        type == IrType.Number || type == IrType.Boolean || type == IrType.String || type == IrType.Object.OrNull();

    private static string KeyText(IrShapeMember member) => member.Kind == IrShapeMemberKind.Property
        ? member.Name + ":" + CarrierText(member.Type)
        : member.Name + (member.IsOptional ? "?(" : "(") + string.Join(",", member.Parameters.Select(CarrierText)) + "):" + CarrierText(member.Type);

    private static string CarrierText(IrType carrier) =>
        carrier == IrType.Number ? "f64" :
        carrier == IrType.Boolean ? "bool" :
        carrier == IrType.String ? "string" :
        carrier == IrType.Void ? "void" : "object?";
}

public readonly partial record struct IrType
{
    // A view of ExecutableProgram.Shapes: the raw handle of an instance of a
    // class whose conformances include the view's key.
    public static IrType ShapeOf(int shape) => new(IrTypeKind.Shape, shape);

    public bool IsShape => Kind == IrTypeKind.Shape;
}

public sealed partial record IrClass
{
    // The shape interfaces the class implements, one per key; a derived class
    // repeats its base's (the VM reads only the exact class's itables,
    // VM-LAYOUT-008(2)).
    public ImmutableArray<IrConformance> Conformances { get; init; } = [];

    // A class the frontend synthesized for object literals: it has no
    // constructor, and New stores its written fields in order; the rest
    // (omitted optional members, hidden storage) stay zero, the absent value.
    public bool IsLiteral { get; init; }
}

// The class implements the interface of Shape's key: Slots are the functions
// (methods of the class or a base, receiver first) for the shape's slots, in
// IrShape.Slots order, each with exactly the slot's signature. Views are the
// views of that key (Shape among them) whose values the frontend has proven
// may be instances of the class; a conversion between views of different
// keys is checked against them (ModuleEmitterContext.CheckShapeConversion).
public sealed record IrConformance(int Shape, ImmutableArray<int> Slots)
{
    public ImmutableArray<int> Views { get; init; } = [];
    // In a generic class, these slot ordinals bind inherited closed functions.
    // Its other slots bind templates.
    public ImmutableArray<int> ClosedSlots { get; init; } = [];
}

public abstract partial record IrExpression
{
    // A structural conversion: the value, a class instance or another view
    // (nullable when Target is), as the view Target. It moves the handle; the
    // backend checks that the class (and every class derived from it), or
    // every class conforming to the source view, conforms to the target.
    public sealed record ToShape(IrExpression Value, IrType Target) : IrExpression(Target);

    // `s.member`: the member's get slot through interface dispatch. Result is
    // the member's carrier; a frontend narrows an `object?` carrier to the
    // member's static type (Narrow).
    public sealed record ShapeGet(IrExpression Target, string Member, IrType Result) : IrExpression(Result);

    // `s.method(arguments)`: the member's call slot. Arguments are in the
    // slot's carriers; Result is its result carrier.
    public sealed record ShapeCall(IrExpression Target, string Member, ImmutableArray<IrExpression> Arguments, IrType Result, bool TestsPresence = false)
        : IrExpression(Result);
}

public abstract partial record IrStatement
{
    // `s.member = value`: the member's set slot. Value is in the carrier.
    public sealed record ShapeSet(IrExpression Target, string Member, IrExpression Value) : IrStatement;
}
