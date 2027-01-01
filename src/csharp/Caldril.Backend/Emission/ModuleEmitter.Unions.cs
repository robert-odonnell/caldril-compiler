using Caldril.Backend.Ir;
using Caldril.Modules;

namespace Caldril.Backend.Emission;

// Nullable types and the witnesses of union members (Ir/Unions.cs).
internal sealed partial class ModuleEmitterContext
{
    // A nullable use of a reference-shaped type: the same slot, its type
    // marked nullable (CMP-IR-004(3)), with undefined's and null's handles as
    // its absent values (VM-VAL-003(1)). A nullable number or boolean has no such slot:
    // its carrier is a nullable Object holding the scalar's box.
    private ModuleTypeReference NullableReference(IrType type)
    {
        // `T?` in a template is the type given for T, and absent too: that type itself where it is nullable already.
        if (type.IsTypeParameter)
            return TypeParameterReference(type) with { Nullability = ModuleNullability.Nullable };
        if (!type.IsReference)
            throw new NotSupportedException(
                $"{type.Kind} cannot be nullable: a nullable number or boolean is carried as IrType.Object.OrNull(), holding its box.");
        // An array, a generic class instance or a function type over a type
        // parameter has an open reference, which carries its own nullability
        // (`Node<T>?` in a template: 35-type-representations.md, section 2).
        return Reference(type.NonNull()) switch
        {
            ModuleTypeReference.Closed closed => new ModuleTypeReference.Closed(closed.Type with { Nullability = ModuleNullability.Nullable }),
            ModuleTypeReference.Constructed constructed => constructed with { Nullability = ModuleNullability.Nullable },
            ModuleTypeReference.Array array => array with { Nullability = ModuleNullability.Nullable },
            ModuleTypeReference.Function function => function with { Nullability = ModuleNullability.Nullable },
            var other => throw new NotSupportedException($"A nullable {type.Kind} of the open type {other} is not supported."),
        };
    }

    // The exact type a runtime test or cast names for a union member: f64,
    // bool, string, the class, the function type, or an array type
    // (CONST_TID's ExactType). An array is that type only when it was
    // allocated with exactly that element type (VM-LAYOUT-009(1),
    // INTRINSIC-CORE-003(2)). An array whose element names a type parameter (`T[]`
    // in a template) is an open reference, which the VM resolves in each
    // stamped copy to the exact array type that copy allocates for `T[]`
    // (its @array_new element witness is the same patch), so the test is
    // exact there (39-type-representations-continued.md, section 2).
    public ModuleTypeReference MemberWitness(IrType member)
    {
        // A generic class instance, closed or over the template's type
        // parameters, and a type parameter itself: the exact type the VM
        // stamps for the instantiation (35-type-representations.md, section 2).
        if (member.Kind == IrTypeKind.Constructed)
            return ClassWitness(member);
        if (member.IsTypeParameter)
            return Reference(member);
        if (member.Kind is not (IrTypeKind.Number or IrTypeKind.Boolean or IrTypeKind.String or IrTypeKind.BigInt or IrTypeKind.Class or IrTypeKind.Function or
                IrTypeKind.Array or IrTypeKind.Task or IrTypeKind.Foreign) || member.IsByteArray)
            throw new NotSupportedException($"No runtime test names {member.Kind}.");
        var reference = Reference(member.NonNull());
        TypeTable.Intern(Builder, reference);
        return reference;
    }

    // A member type as a trap message names it, in TypeScript's terms.
    public string Describe(IrType type) => type.Kind switch
    {
        IrTypeKind.Number => "number",
        IrTypeKind.Boolean => "boolean",
        IrTypeKind.String => "string",
        IrTypeKind.BigInt => "bigint",
        IrTypeKind.Class => program.Classes[type.Class].Name,
        IrTypeKind.Function => "function",
        IrTypeKind.Object => "object",
        IrTypeKind.Shape => ShapeView(type.Index).DebugName,
        IrTypeKind.Array when !type.IsByteArray => Describe(type.ElementType()) is var element && element.Contains(' ') ? $"({element})[]" : element + "[]",
        _ => type.Kind.ToString()
    } + (type.IsNullable ? " | null" : "");

    // Whether the class is the base class or derives from it. A chain longer
    // than the program's classes is a cycle, which no class can be in.
    public bool DerivesFrom(int @class, int @base)
    {
        int? current = @class;
        for (var depth = 0; current is { } index && depth <= program.Classes.Length; depth++, current = program.Classes[index].Base)
        {
            if (index == @base)
                return true;
        }
        return false;
    }
}
