using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Modules;

namespace Caldril.Backend.Emission;

// Types of linked modules (Ir/Foreign.cs): their references, and the type imports that pin each
// to the contract fingerprint its module exports.
internal sealed partial class ModuleEmitterContext
{
    // A foreign type's reference: the defining module's nominal type, or its template applied to
    // this program's type arguments. A closed application is an instantiation root, as every
    // closed constructed type the module names is (CMP-GENERICS-013(2)).
    private ModuleTypeReference ForeignReference(IrType type)
    {
        if ((uint)type.Index >= (uint)program.ForeignTypes.Length)
            throw new NotSupportedException($"There is no foreign type {type.Index}.");
        var foreign = program.ForeignTypes[type.Index];
        var definition = foreign.Definition;
        // The host lays out a native interface, so this module may declare one itself.
        if (definition.Module == program.Identity && !foreign.IsNativeInterface)
            throw new NotSupportedException($"Foreign type '{definition.Name}' is this module's own.");
        if (foreign.Arguments.Length != (int)definition.GenericArity)
            throw new NotSupportedException(
                $"Foreign type '{definition.Name}' takes {definition.GenericArity} type arguments, not {foreign.Arguments.Length}.");
        ImportType(definition);
        if (foreign.Arguments.IsEmpty)
            return new ModuleTypeReference.Closed(new ClosedModuleTypeUse(definition, ModuleNullability.NonNullable));
        var arguments = foreign.ContractArguments.IsEmpty ? foreign.Arguments.Select(TypeArgument).ToImmutableArray() : foreign.ContractArguments;
        if (!arguments.All(static argument => argument is ModuleTypeReference.Closed))
            return new ModuleTypeReference.Constructed(definition, arguments, ModuleNullability.NonNullable);
        return ClosedConstructed(definition, arguments, ModuleNullability.NonNullable);
    }

    // The right operand of instanceof names the exported class itself. For a template the
    // nominal definition tests every instantiation, exactly as a local class witness does.
    // A native interface and another project's object type have no instantiations: each is tested by its own reference.
    public ModuleTypeReference ForeignClassWitness(IrType type)
    {
        var foreign = ForeignType(type);
        if (foreign.IsNativeInterface || foreign.Export.Descriptor.Kind != ExportedTypeKind.Class || !foreign.Arguments.IsEmpty)
            return ForeignReference(type);
        ImportType(foreign.Definition);
        var reference = new ModuleTypeReference.Closed(new ClosedModuleTypeUse(foreign.Definition, ModuleNullability.NonNullable));
        TypeTable.Intern(Builder, reference);
        return reference;
    }

    // Prove an upcast from the provider's exported ancestry, preserving each type
    // argument when a generic base is reached through another instantiation.
    public bool ForeignDerivesFrom(IrType derived, IrType ancestor)
    {
        var source = ForeignType(derived);
        var target = ForeignType(ancestor);
        if (source.Export.Descriptor.Kind != ExportedTypeKind.Class || target.Export.Descriptor.Kind != ExportedTypeKind.Class)
            return false;
        var export = source.Export;
        var arguments = source.ContractArguments.IsEmpty ? source.Arguments.Select(TypeArgument).ToImmutableArray() : source.ContractArguments;
        var seen = new HashSet<ModuleTypeIdentity.Nominal>();
        while (seen.Add(export.Type) && export.Descriptor.BaseType is { } parent)
        {
            var reference = Substitute(parent, arguments);
            ModuleTypeIdentity.Nominal definition;
            switch (reference)
            {
                case ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Nominal nominal }:
                    definition = nominal;
                    arguments = [];
                    break;
                case ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Constructed { Definition: ModuleTypeIdentity.Nominal nominal } application }:
                    definition = nominal;
                    arguments = [.. application.Arguments.Select(static arg => (ModuleTypeReference)new ModuleTypeReference.Closed(arg))];
                    break;
                case ModuleTypeReference.Constructed { Definition: ModuleTypeIdentity.Nominal nominal } application:
                    definition = nominal;
                    arguments = application.Arguments;
                    break;
                default:
                    return false;
            }
            if (definition == target.Definition)
            {
                var targetArguments = target.ContractArguments.IsEmpty ? target.Arguments.Select(TypeArgument).ToImmutableArray() : target.ContractArguments;
                return arguments.Length == targetArguments.Length && arguments.Zip(targetArguments).All(pair => SameReference(pair.First, pair.Second));
            }
            if (program.References.FirstOrDefault(module => module.Identity == definition.Module)?.Image.Contract.Types
                .FirstOrDefault(type => type.Type == definition && type.Descriptor.Kind == ExportedTypeKind.Class) is not { } next)
                return false;
            export = next;
        }
        return false;
    }

    public IrForeignType ForeignType(IrType type) =>
        type.Kind == IrTypeKind.Foreign && (uint)type.Index < (uint)program.ForeignTypes.Length
            ? program.ForeignTypes[type.Index]
            : throw new NotSupportedException($"{type} is not a foreign type.");
}
