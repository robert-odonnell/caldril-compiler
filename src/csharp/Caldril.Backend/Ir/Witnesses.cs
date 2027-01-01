using System.Collections.Immutable;
using Caldril.Modules;
using Caldril.Bytecode;

namespace Caldril.Backend.Ir;

// spec: CMP-IR-030
// Erased references and type witnesses (C2 step F5).
//
// - IrType.Handle is the VM's erased reference (VM-VAL-005): a Handle slot holds any reference,
//   a scalar's box (VM-VAL-008) included. A frontend whose nullable scalars are boxes holds them
//   in IrType.Handle.OrNull(), and the null handle is their absent value.
// - IrType.TypeId is a runtime type id (VM-LAYOUT-008): the value a TypeWitness gives, which an
//   intrinsic that takes a type witness receives as an ordinary operand, and which a program may
//   hold, pass and compare like any other value.
// - TypeWitness is a public type-witness operand: CONST_TID of the type it names, which the loader
//   resolves to that type's runtime id for the purpose stated (an exact type, or the outer witness of
//   an array allocation).
// A program that uses none of these is emitted as before (CMP-IR-001(4)).
public readonly partial record struct IrType
{
    public static readonly IrType Handle = new(IrTypeKind.Handle);

    public static readonly IrType TypeId = new(IrTypeKind.TypeId);
}

public abstract partial record IrExpression
{
    // The runtime type id of Type, for Purpose: CONST_TID, patched by the loader.
    public sealed record TypeWitness(ModuleTypeReference Witnessed, RuntimeTypeIdPurpose Purpose) : IrExpression(IrType.TypeId);
}
