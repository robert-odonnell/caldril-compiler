using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Backend.Ir;
using Caldril.Modules;

namespace Caldril.Backend.Emission;

// Generics completeness (phase-3/17-lowering-generics.md, section 9): the witness for
// `instanceof` against any instantiation (VM-LAYOUT-008(4)).
internal sealed partial class ModuleEmitterContext
{
    // A generic class's definition as a type witness: the nominal identity with its arity, which
    // `@type_test` answers for any stamping of the class's template.
    public ModuleTypeReference ClassTemplateDefinition(int @class)
    {
        if (!IsGenericClass(@class))
            throw new NotSupportedException($"Class '{program.Classes[@class].Name}' is not generic: test its instances by the class itself.");
        if (program.Classes[@class].IsCell || program.Classes[@class].ClosureBody is not null)
            throw new NotSupportedException($"'{program.Classes[@class].Name}' is a capture cell or closure environment, never an 'instanceof' target.");
        var reference = new ModuleTypeReference.Closed(new ClosedModuleTypeUse(classIdentities[@class], ModuleNullability.NonNullable));
        TypeTable.Intern(Builder, reference);
        return reference;
    }
}

// A closed class over an instantiation (VM-GEN-010(9)): `class Numbers extends
// Box<number>`, or a closed class below one. It is a closed class, in CLASSES and VTABLES:
// - its layout begins with the stamped base's, each inherited field at the slots and access its
//   declaring class gives it (a type-parameter field a whole cell over two slots, the low one a
//   reference slot, VM-GEN-008(4)) and at its exact type there, then its own fields; the VM
//   checks that prefix against the stamped base and gives the class the runtime field table;
// - its base is the closed constructed type (an instantiation root), or the closed class it
//   derives from;
// - a slot it inherits without a closed function of its hierarchy implementing it is an
//   Inherited target, at the base slot's signature: the VM binds the base's implementation.
internal sealed partial class ModuleEmitterContext
{
    // Whether a closed class's base chain passes through a generic class.
    public bool HasGenericAncestor(int @class)
    {
        for (int? current = program.Classes[@class].Base, depth = 0; current is { } index && depth <= program.Classes.Length;
             current = program.Classes[index].Base, depth++)
        {
            if (IsGenericClass(index))
                return true;
        }
        return false;
    }

    public bool HasGenericAncestor(IrType type) =>
        type.Kind == IrTypeKind.Class && !type.IsNullable && (uint)type.Class < (uint)program.Classes.Length &&
        !IsGenericClass(type.Class) && HasGenericAncestor(type.Class);

    private void AddClosedClassOverInstantiation(int index)
    {
        var @class = program.Classes[index];
        if (@class.IsCell || @class.ClosureBody is not null)
            throw new NotSupportedException($"A capture cell or closure environment has no generic base ('{@class.Name}').");
        var baseIndex = @class.Base!.Value;
        ModuleTypeId baseType;
        if (IsGenericClass(baseIndex))
        {
            if (GenericBaseReference(@class) is not ModuleTypeReference.Closed closedBase)
                throw new NotSupportedException($"The base of closed class '{@class.Name}' is not a closed instantiation.");
            baseType = TypeTable.Intern(Builder, closedBase.Type.Identity);
        }
        else
        {
            baseType = classTypes[baseIndex];
        }

        var fields = ImmutableArray.CreateBuilder<ModuleFieldLayout>();
        var references = ImmutableArray.CreateBuilder<uint>();
        var offset = HeaderSize;
        for (var field = 0; field < @class.Fields.Length; field++)
        {
            var declared = DeclaredField(index, field).Type;
            var exact = @class.Fields[field].Type;
            if (IsOpenType(exact))
                throw new NotSupportedException($"Field '{@class.Fields[field].Name}' of closed class '{@class.Name}' is not closed.");
            var size = IsWideField(declared) ? 8u : 4u;
            var isReference = declared.Kind == IrTypeKind.ClassTypeParameter || declared.IsReference;
            var type = Reference(exact);
            TypeTable.Intern(Builder, type);
            fields.Add(new ModuleFieldLayout(offset, size, 4, isReference, declared.IsCapability,
                TypeTable.Intern(Builder, ((ModuleTypeReference.Closed)type).Type.Identity)));
            if (isReference)
                references.Add(offset);
            offset += size;
        }
        Builder.AddTypeLayout(classTypes[index], new ModuleTypeLayout(
            ModuleLayoutKind.HeapObject, HeaderSize, offset, 4, fields.ToImmutable(), references.ToImmutable()));

        var signatures = ImmutableArray.CreateBuilder<FunctionSignature>(@class.VTable.Length);
        var targets = ImmutableArray.CreateBuilder<ModuleDispatchTarget>(@class.VTable.Length);
        for (var slot = 0; slot < @class.VTable.Length; slot++)
        {
            var signature = SlotSignature(index, slot);
            if (@class.VTable[slot] == IrClass.InheritedSlot)
            {
                if (slot >= program.Classes[baseIndex].VTable.Length)
                    throw new NotSupportedException($"Slot {slot} of '{@class.Name}' inherits from a base that has no such slot.");
                targets.Add(ModuleDispatchTarget.Inherited.Instance);
            }
            else
            {
                RequireBaseSlotSignature(index, @class, slot, signature);
                targets.Add(new FunctionIndex((uint)@class.VTable[slot]));
            }
            TypeTable.Intern(Builder, signature);
            signatures.Add(signature);
        }
        Builder.AddDispatchTable(new ModuleClassDispatchTable(
            classTypes[index], baseType, signatures.MoveToImmutable(), targets.MoveToImmutable(),
            [.. ShapeDispatch(index), .. NominalDispatch(index)]));
    }

    private bool IsOpenType(IrType type) => type.Kind switch
    {
        IrTypeKind.ClassTypeParameter or IrTypeKind.FunctionTypeParameter => true,
        IrTypeKind.Constructed => program.ConstructedTypes[type.Index].Arguments.Any(IsOpenType),
        IrTypeKind.Function => program.FunctionTypes[type.Index].Parameters.Any(IsOpenType) || IsOpenType(program.FunctionTypes[type.Index].Result),
        _ => false,
    };
}

// Virtual generic methods (VM-GEN-011): GENERIC_DISPATCH rows, and the types a
// virtual generic call's evidence names.
internal sealed partial class ModuleEmitterContext
{
    // Each class's generic slots, closed classes and class templates alike.
    public void AddGenericDispatch()
    {
        for (var index = 0; index < program.Classes.Length; index++)
        {
            var @class = program.Classes[index];
            if (@class.GenericSlots.IsDefaultOrEmpty)
                continue;
            if (@class.Base is { } baseIndex && program.Classes[baseIndex].GenericSlots.Length > @class.GenericSlots.Length)
                throw new NotSupportedException($"Class '{@class.Name}' lists fewer generic slots than its base.");
            var slots = ImmutableArray.CreateBuilder<GenericSlotBinding>(@class.GenericSlots.Length);
            for (var slot = 0; slot < @class.GenericSlots.Length; slot++)
            {
                var entry = @class.GenericSlots[slot];
                if (entry == IrClass.InheritedSlot)
                {
                    if (@class.Base is not { } inheritedFrom || slot >= program.Classes[inheritedFrom].GenericSlots.Length)
                        throw new NotSupportedException($"Generic slot {slot} of '{@class.Name}' inherits from a base that has no such slot.");
                    slots.Add(GenericSlotBinding.Inherited.Instance);
                    continue;
                }
                if ((uint)entry >= (uint)program.Templates.Length || program.Templates[entry] is not
                    { Kind: IrFunctionKind.Method, TypeParameterCount: > 0 } method || method.Owner != index)
                {
                    throw new NotSupportedException($"Generic slot {slot} of '{@class.Name}' must name one of its methods with type parameters of its own.");
                }
                slots.Add(new GenericSlotBinding.Template(new TemplateIndex((uint)entry)));
            }
            Builder.AddGenericDispatch(classTypes[index], slots.MoveToImmutable());
        }
    }

    // A generic class at IR type arguments, as a receiver's type.
    public ModuleTypeReference ConstructedReceiver(int @class, ImmutableArray<IrType> arguments)
    {
        var references = arguments.Select(TypeArgument).ToImmutableArray();
        var nominal = classIdentities[@class];
        return references.All(static argument => argument is ModuleTypeReference.Closed)
            ? ClosedConstructed(nominal, references, ModuleNullability.NonNullable)
            : new ModuleTypeReference.Constructed(nominal, references, ModuleNullability.NonNullable);
    }

    // A template signature at its class's arguments and its own.
    public FunctionSignature SubstituteAll(FunctionSignature signature, ImmutableArray<ModuleTypeReference> classArguments,
        ImmutableArray<ModuleTypeReference> ownArguments) => new(
        [.. signature.Parameters.Select(parameter => parameter with { Type = SubstituteAll(parameter.Type, classArguments, ownArguments) })],
        SubstituteAll(signature.ReturnType, classArguments, ownArguments));

    private ModuleTypeReference SubstituteAll(ModuleTypeReference type, ImmutableArray<ModuleTypeReference> classArguments,
        ImmutableArray<ModuleTypeReference> ownArguments)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (type)
        {
            case ModuleTypeReference.GenericParameter { OwnerKind: GenericParameterOwnerKind.Function } parameter
                when parameter.Ordinal < (uint)ownArguments.Length:
                return ownArguments[(int)parameter.Ordinal];
            case ModuleTypeReference.GenericParameter:
                return Substitute(type, classArguments);
            case ModuleTypeReference.Constructed constructed:
            {
                var arguments = constructed.Arguments.Select(argument => SubstituteAll(argument, classArguments, ownArguments)).ToImmutableArray();
                return arguments.All(static argument => argument is ModuleTypeReference.Closed)
                    ? ClosedConstructed(constructed.Definition, arguments, constructed.Nullability)
                    : constructed with { Arguments = arguments };
            }
            case ModuleTypeReference.Function function:
            {
                var result = SubstituteAll(function.ReturnType, classArguments, ownArguments);
                var parameters = function.Parameters.Select(parameter => parameter with { Type = SubstituteAll(parameter.Type, classArguments, ownArguments) }).ToImmutableArray();
                if (result is not ModuleTypeReference.Closed closedResult ||
                    !parameters.All(static parameter => parameter.Type is ModuleTypeReference.Closed))
                    return new ModuleTypeReference.Function(result, parameters, function.Nullability);
                return new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
                    new ModuleTypeIdentity.Function(closedResult.Type,
                        [.. parameters.Select(static parameter => new ClosedModuleParameterType(
                            ((ModuleTypeReference.Closed)parameter.Type).Type, parameter.Passing, parameter.Mutability))]),
                    function.Nullability));
            }
            case ModuleTypeReference.Array array:
            {
                var element = SubstituteAll(array.Element, classArguments, ownArguments);
                return element is ModuleTypeReference.Closed closedElement
                    ? new ModuleTypeReference.Closed(new ClosedModuleTypeUse(new ModuleTypeIdentity.Array(closedElement.Type), array.Nullability))
                    : array with { Element = element };
            }
            default:
                return type;
        }
    }
}

