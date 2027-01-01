using System.Collections.Immutable;
using Caldril.Bytecode;

namespace Caldril.Modules;

// A closed class over a constructed base (VM-GEN-010(9)): a VTABLES entry
// whose base is a closed constructed class type, `class Numbers extends Box<number>`, and the
// Inherited dispatch target, which binds the base's implementation of the same slot. The
// loader's rules, mirrored where the base is local: an Inherited target needs a base that
// declares the slot (or lists the interface), and every slot the base declares keeps the
// base slot's signature, a constructed base's substituted at its arguments. A base in another
// module is checked at load.
public static partial class ModuleVerifier
{
    // Whether a closed class's base is admissible: a closed nominal class, or a closed
    // constructed class type over a class template, never a generic definition itself.
    private static bool IsLegalClosedClassBase(ModuleTypeIdentity baseIdentity) => baseIdentity switch
    {
        ModuleTypeIdentity.Nominal { GenericArity: > 0 } => false,
        ModuleTypeIdentity.Constructed { Definition: ModuleTypeIdentity.Nominal { GenericArity: > 0 } definition } constructed =>
            !constructed.Arguments.IsDefault && constructed.Arguments.Length == (int)definition.GenericArity,
        ModuleTypeIdentity.Constructed => false,
        _ => true,
    };

    // The slot signatures and interfaces of a closed class's base, where the module can know
    // them: a local closed class's table, or a local class template's at the constructed base's
    // arguments. Null for a base the module cannot see (imported), which the loader checks.
    private static (ImmutableArray<FunctionSignature> Slots, ImmutableArray<ModuleTypeReference> Interfaces)? ClosedClassBaseContract(
        ModuleImage image, ModuleTypeId baseType)
    {
        var identity = image.Types[baseType];
        if (identity is ModuleTypeIdentity.Constructed)
        {
            var reference = new ModuleTypeReference.Closed(new ClosedModuleTypeUse(identity, ModuleNullability.NonNullable));
            if (!TryGetConstructedBase(reference, out var definition, out var arguments) ||
                image.TypeTemplates.IsDefault ||
                image.TypeTemplates.FirstOrDefault(candidate => candidate is TypeTemplateDefinition.Class &&
                    ModuleTypeIdentityComparer.Instance.Equals(candidate.Identity, definition)) is not TypeTemplateDefinition.Class template ||
                template.VTable.IsDefault || template.Interfaces.IsDefault)
            {
                return null;
            }
            var slots = ImmutableArray.CreateBuilder<FunctionSignature>(template.VTable.Length);
            foreach (var entry in template.VTable)
            {
                ChargeWork();
                if (entry?.Signature is null || !TrySubstituteTypeParameters(entry.Signature, arguments, out var substituted))
                    return null;
                slots.Add(substituted);
            }
            var interfaces = ImmutableArray.CreateBuilder<ModuleTypeReference>(template.Interfaces.Length);
            foreach (var @interface in template.Interfaces)
            {
                ChargeWork();
                if (@interface is null || !TrySubstituteTypeParameters(@interface, arguments, 0, out var substituted))
                    return null;
                interfaces.Add(substituted);
            }
            return (slots.MoveToImmutable(), interfaces.MoveToImmutable());
        }
        if (image.DispatchTables.TryGetValue(baseType, out var baseDispatch) && baseDispatch is not null &&
            !baseDispatch.VTableSignatures.IsDefault && !baseDispatch.Interfaces.IsDefault)
        {
            return (baseDispatch.VTableSignatures,
                [.. baseDispatch.Interfaces.Where(static dispatch => dispatch is not null)
                    .Select(dispatch => (ModuleTypeReference)new ModuleTypeReference.Closed(
                        new ClosedModuleTypeUse(image.Types[dispatch.InterfaceType], ModuleNullability.NonNullable)))]);
        }
        return null;
    }

    // The checks of a closed class over a constructed base, and of every Inherited target.
    private static void VerifyClosedClassBaseContract(
        ModuleImage image,
        ModuleClassDispatchTable table,
        string context,
        ImmutableArray<string>.Builder errors)
    {
        var inherits = !table.VTable.IsDefault && table.VTable.Any(static target => target is ModuleDispatchTarget.Inherited) ||
            !table.Interfaces.IsDefault && table.Interfaces.Any(static dispatch => dispatch is not null && !dispatch.Methods.IsDefault &&
                dispatch.Methods.Any(static target => target is ModuleDispatchTarget.Inherited));
        if (table.BaseType is not { } baseType || !IsKnownType(baseType, image.Types.Count))
        {
            if (inherits)
                errors.Add($"{context} has an Inherited target, but no base.");
            return;
        }
        var constructedBase = image.Types[baseType] is ModuleTypeIdentity.Constructed;
        if (!constructedBase && !inherits)
            return;   // a closed base, verified as before
        if (ClosedClassBaseContract(image, baseType) is not { } contract)
            return;   // a base in another module: the loader checks it
        if (!table.VTable.IsDefault && !table.VTableSignatures.IsDefault)
        {
            if (table.VTable.Length < contract.Slots.Length)
                errors.Add($"{context} has fewer vtable slots than its base.");
            for (var slot = 0; slot < table.VTable.Length; slot++)
            {
                ChargeWork();
                if (slot >= contract.Slots.Length)
                {
                    if (table.VTable[slot] is ModuleDispatchTarget.Inherited)
                        errors.Add($"{context} vtable method {slot} is Inherited, but its base declares no such slot.");
                    continue;
                }
                if (constructedBase && slot < table.VTableSignatures.Length &&
                    !RuntimeSignaturesEqual(table.VTableSignatures[slot], contract.Slots[slot]))
                {
                    errors.Add($"{context} vtable signature {slot} does not match its base slot.");
                }
            }
        }
        if (table.Interfaces.IsDefault)
            return;
        foreach (var dispatch in table.Interfaces)
        {
            ChargeWork();
            if (dispatch is null || dispatch.Methods.IsDefault || !dispatch.Methods.Any(static target => target is ModuleDispatchTarget.Inherited) ||
                !IsKnownType(dispatch.InterfaceType, image.Types.Count))
            {
                continue;
            }
            var listed = new ModuleTypeReference.Closed(new ClosedModuleTypeUse(image.Types[dispatch.InterfaceType], ModuleNullability.NonNullable));
            if (!contract.Interfaces.Any(candidate => TypeReferencesEqual(CanonicalClosed(candidate), listed, 0)))
                errors.Add($"{context} interface {dispatch.InterfaceType.Value} has an Inherited target, but its base does not list the interface.");
        }
        if (constructedBase)
        {
            foreach (var @interface in contract.Interfaces)
            {
                ChargeWork();
                if (!table.Interfaces.Any(dispatch => dispatch is not null && IsKnownType(dispatch.InterfaceType, image.Types.Count) &&
                        TypeReferencesEqual(CanonicalClosed(@interface),
                            new ModuleTypeReference.Closed(new ClosedModuleTypeUse(image.Types[dispatch.InterfaceType], ModuleNullability.NonNullable)), 0)))
                {
                    errors.Add($"{context} does not repeat its base's interface.");
                    break;
                }
            }
        }
    }
}
