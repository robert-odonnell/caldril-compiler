using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Backend.Ir;

// Types and members of linked modules (engineering/typescript-evolution/phase-3/27-modules.html
// section 10): what a frontend needs to use another module's classes, records and interfaces as
// that module's contract states them, and to cross the boundary with values whose VM form the
// frontend does not use itself.
//
// - A foreign type is a class, record or interface a linked module exports, closed, or one of its
//   class templates applied to type arguments of this program. IrType.ForeignOf names it by its
//   index in ExecutableProgram.ForeignTypes. Its values are references, laid out and dispatched by
//   the module that defines it: the backend imports the type, pinned by the contract fingerprint
//   that module exports (ModuleImport.Type), and never lays it out itself.
// - Construction allocates the exact type and calls its exported constructor on it.
// - A field is read or written at the slot the defining module's layout gives it, which the
//   contract fingerprint pins.
// - A virtual method is called through the slot the contract names (CALL_VIRT); an interface
//   method through the interface's slot (CALL_IFACE on a raw receiver); a
//   non-virtual one as the callable import it is (IrCallee.Imported).
// - The VM's i32 (IrType.Int32) crosses the boundary only through the checked conversion from a
//   Number and the exact widening back; an oblivious reference a linked module returns is checked
//   present (IrExpression.Present).
public sealed partial record ExecutableProgram
{
    // The linked modules' types this program names, by index (IrType.ForeignOf).
    public ImmutableArray<IrForeignType> ForeignTypes { get; init; } = [];
}

// A type a linked module exports: Export is its contract entry; Arguments are the type arguments
// of a class template, empty for a closed type or an instanceof witness for the definition.
public sealed record IrForeignType(ExportedType Export, ImmutableArray<IrType> Arguments)
{
    // Closed Caldril applications preserve the contract's nested nullability, which participates
    // in the identity of the stamped type even when its arguments share a TypeScript carrier.
    public ImmutableArray<ModuleTypeReference> ContractArguments { get; init; } = [];
    public ModuleTypeIdentity.Nominal Definition => Export.Type;

    // Native interface values are host handles,
    // not ordinary Caldril interface boxes. Their handle is their reference identity.
    public bool IsNativeInterface { get; init; }

    public bool IsInterface => Export.Descriptor.Kind == ExportedTypeKind.Interface;

    public bool Equals(IrForeignType? other) =>
        other is not null && IsNativeInterface == other.IsNativeInterface && Export.Type == other.Export.Type && Arguments.SequenceEqual(other.Arguments) && ContractArguments.SequenceEqual(other.ContractArguments);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Export.Type);
        hash.Add(IsNativeInterface);
        foreach (var argument in Arguments)
            hash.Add(argument);
        foreach (var argument in ContractArguments) hash.Add(argument);
        return hash.ToHashCode();
    }
}

public readonly partial record struct IrType
{
    // The VM's i32, as a value crossing into or out of a linked module's callable. The IR spells it
    // ExitCode, which is also what `main` returns.
    public static IrType Int32 => ExitCode;

    public static IrType ForeignOf(int foreignType) => new(IrTypeKind.Foreign, foreignType);

    public bool IsForeign => Kind == IrTypeKind.Foreign;
}

// A value supplied to a foreign instance, at its defining layout's 4-byte slot.
public readonly record struct IrForeignFieldValue(ushort Slot, bool Wide, IrExpression Value);

public abstract partial record IrExpression
{
    // Allocates an instance of the foreign class Instance and runs Constructor (its exported
    // constructor, an IrCallee.Imported, or IrCallee.ImportedGeneric for a template's) on it with
    // the arguments; the value is the instance. With no Constructor (and no arguments) it only
    // allocates a class. Records are built by InitializeForeign.
    public sealed record NewForeign(IrType Instance, IrCallee? Constructor, ImmutableArray<IrExpression> Arguments) : IrExpression(Instance);

    // Evaluates all values in order, allocates the foreign record or class, and stores
    // each value into the specified field before exposing the instance.
    public sealed record InitializeForeign(IrType Instance, ImmutableArray<IrForeignFieldValue> Values) : IrExpression(Instance);

    // The field of a foreign instance at Slot, the first 4-byte slot the defining module's layout
    // gives it; Wide for a field of two slots (a Number, or a template's type-parameter field).
    public sealed record GetForeignField(IrExpression Target, ushort Slot, bool Wide, IrType Result) : IrExpression(Result);

    // A Number as the VM's i32 it holds exactly, or a hard IntegerOverflow trap whose message is
    // Description followed by the value: a fractional, out-of-range, infinite or NaN number is
    // never truncated. With IsByte, the integer must also be 0 to 255 (u8).
    public sealed record CheckedInt32(IrExpression Value, string Description, bool IsByte) : IrExpression(IsByte ? IrType.U8 : IrType.Int32);

    // An i32 or u8 as the Number with the same value (exact).
    public sealed record Int32ToNumber(IrExpression Value) : IrExpression(IrType.Number);

    // The value, or a hard trap with Description when it is absent: a reference a linked
    // module returns without saying it may be absent is checked present at the boundary.
    public sealed record Present(IrExpression Value, string Description, TrapCode Code = TrapCode.NullDeref) : IrExpression(Value.Type with { IsNullable = false });
}

public abstract partial record IrStatement
{
    // Writes the field of a foreign instance at Slot (see GetForeignField).
    public sealed record SetForeignField(IrExpression Target, ushort Slot, bool Wide, IrExpression Value) : IrStatement;
}

public abstract partial record IrCallee
{
    // A virtual method of a foreign class, through the dispatch slot its contract names; the
    // receiver, of type Receiver, is the first argument. Signature is the contract's.
    public sealed record Native(ModuleImport.Native Contract) : IrCallee;

    public sealed record ForeignVirtual(IrType Receiver, uint Slot, FunctionSignature Signature) : IrCallee;

    // A method of a foreign interface, through the interface slot its contract names, called on
    // the receiver (the first argument) as it is: a foreign class instance or an interface value.
    public sealed record ForeignInterface(IrType Interface, uint Slot, FunctionSignature Signature) : IrCallee;
}
