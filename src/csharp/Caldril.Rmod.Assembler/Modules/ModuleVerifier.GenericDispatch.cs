using System.Collections.Immutable;
using Caldril.Bytecode;

namespace Caldril.Modules;

// Virtual generic methods (VM-GEN-011): the producer's checks of GENERIC_DISPATCH,
// mirrored from the loader where the module can see them. Each row is a local closed class with
// a dispatch table, or a local class type template; a Template binding names a method template of
// that class with type parameters of its own; an Inherited binding needs a base; a class lists at
// least the generic slots its local base lists. An exported root describes every slot in its contract.
public static partial class ModuleVerifier
{
    private static void VerifyGenericDispatch(ModuleImage image, ImmutableArray<string>.Builder errors)
    {
        if (image.GenericDispatch is null)
        {
            errors.Add("Generic dispatch is uninitialized.");
            return;
        }
        if (image.GenericDispatch.Count != 0 && !image.Contract.Types.IsDefault)
        {
            foreach (var exported in image.Contract.Types)
            {
                if (exported?.Descriptor is not { Methods.IsDefault: false } descriptor)
                    continue;
                var nominal = exported.Body is ExportedTypeBody.Closed closed ? closed.Type : FindTypeId(image.Types, exported.Type);
                if (nominal is not { } id || !image.GenericDispatch.TryGetValue(id, out var bindings) || bindings.IsDefaultOrEmpty)
                    continue;
                var count = bindings.Length;
                var declared = new HashSet<uint>();
                foreach (var method in descriptor.Methods)
                {
                    if (method?.Identity is not { Kind: SymbolDeclarationKind.InstanceMethod, DeclaredGenericArity: > 0 } ||
                        method.VirtualSlot is not { } slot)
                        continue;
                    if (!declared.Add(slot) || slot >= count || bindings[(int)slot] is not GenericSlotBinding.Template binding ||
                        binding.Index.Value >= image.Templates.Length || image.Templates[(int)binding.Index.Value] is not { } target ||
                        target.Identity != method.Identity || !SignaturesEqual(target.Signature, method.Signature) ||
                        !GenericParameterArraysEqual(target.Parameters, method.Parameters))
                        errors.Add($"Exported generic slot {slot} of '{exported.Type.Name}' differs from its method template.");
                }
                if (declared.Count != count || exported.Type.GenericArity != 0 || descriptor.BaseType is not null ||
                    exported.Body is not ExportedTypeBody.Closed || descriptor.Kind != ExportedTypeKind.Class ||
                    !image.DispatchTables.TryGetValue(id, out var table) || table.BaseType is not null)
                    errors.Add($"Exported generic slots of '{exported.Type.Name}' must describe every slot of a closed root class.");
            }
        }
        foreach (var (classType, slots) in image.GenericDispatch)
        {
            ChargeWork();
            var context = $"Generic dispatch of type {classType.Value}";
            if (!IsKnownType(classType, image.Types.Count) || image.Types[classType] is not ModuleTypeIdentity.Nominal nominal ||
                nominal.Module != image.Identity)
            {
                errors.Add($"{context} is not a class of this module.");
                continue;
            }
            if (slots.IsDefaultOrEmpty)
            {
                errors.Add($"{context} has no generic slots.");
                continue;
            }
            TypeTemplateDefinition.Class? template = null;
            if (nominal.GenericArity > 0)
            {
                template = image.TypeTemplates.IsDefault ? null : image.TypeTemplates.OfType<TypeTemplateDefinition.Class>()
                    .FirstOrDefault(candidate => ModuleTypeIdentityComparer.Instance.Equals(candidate.Identity, nominal));
                if (template is null)
                {
                    errors.Add($"{context} is not a class type template.");
                    continue;
                }
            }
            else if (!image.DispatchTables.ContainsKey(classType))
            {
                errors.Add($"{context} is not a class with a dispatch table.");
                continue;
            }
            var baseType = template is not null ? GenericDispatchBase(image, template) : image.DispatchTables[classType].BaseType;
            for (var slot = 0; slot < slots.Length; slot++)
            {
                switch (slots[slot])
                {
                    case GenericSlotBinding.Template bound:
                        if (bound.Index.Value >= (uint)image.Templates.Length)
                        {
                            errors.Add($"{context} slot {slot} names template {bound.Index.Value}, which is out of range.");
                            break;
                        }
                        var identity = image.Templates[checked((int)bound.Index.Value)].Identity;
                        if (identity.Owner is not SymbolOwnerIdentity.Type { Definition: var owner } ||
                            !ModuleTypeIdentityComparer.Instance.Equals(owner, nominal) ||
                            identity.Kind != SymbolDeclarationKind.InstanceMethod || identity.DeclaredGenericArity == 0)
                        {
                            errors.Add($"{context} slot {slot} is not bound to a method of the class with type parameters of its own.");
                        }
                        break;
                    case GenericSlotBinding.Inherited:
                        if (baseType is null)
                            errors.Add($"{context} slot {slot} is Inherited, but the class has no base.");
                        break;
                    default:
                        errors.Add($"{context} slot {slot} has an unknown binding.");
                        break;
                }
            }
            if (baseType is { } local && image.GenericDispatch.TryGetValue(local, out var baseSlots) && baseSlots.Length > slots.Length)
                errors.Add($"{context} lists fewer generic slots than its base.");
        }
    }

    // A class template's base, when it is a local class or a local class type template's
    // instantiation, as the TYPES identity a generic dispatch row names.
    private static ModuleTypeId? GenericDispatchBase(ModuleImage image, TypeTemplateDefinition.Class template) => template.BaseType switch
    {
        ModuleTypeReference.Constructed { Definition: var definition } => FindTypeId(image.Types, definition),
        ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Constructed { Definition: var definition } } => FindTypeId(image.Types, definition),
        ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Nominal { GenericArity: 0 } closed } when closed.Module == image.Identity =>
            FindTypeId(image.Types, closed),
        _ => null,
    };

    // The authority for a virtual generic call's evidence: the introducing
    // template's signature at the VirtualTemplate request's arguments, its class's and its own.
    // Null when the evidence's call has no VirtualTemplate patch; an empty signature list when
    // the request does not name a local method template the module can see.
    private static ImmutableArray<FunctionSignature>? VirtualTemplateAuthority(
        FunctionBodyImage body, IndirectCallEvidence evidence, ModuleImage image)
    {
        if (body.Patches.IsDefault || evidence.Kind != IndirectCallDispatchKind.Virtual ||
            body.Patches.OfType<BodyPatchSite.VirtualTemplate>().FirstOrDefault(patch => patch.Instruction.Value == evidence.Instruction.Value)
                is not { } patch)
        {
            return null;
        }
        if (!patch.Request.IsValid || patch.Request.Value > image.Instantiations.Count ||
            image.Instantiations[patch.Request] is not { Template: TemplateTargetIdentity.Callable callable } request ||
            image.Templates.IsDefault ||
            image.Templates.FirstOrDefault(template => template is not null && template.Identity == callable.Identity) is not { } introducing ||
            introducing.Parameters.Length != request.TypeArguments.Length ||
            !TrySubstituteDeclared(introducing.Signature, introducing.Parameters, request.TypeArguments, out var signature))
        {
            return [];
        }
        return [signature];
    }

    private static bool TrySubstituteDeclared(FunctionSignature signature, ImmutableArray<GenericParameterDeclaration> declarations,
        ImmutableArray<ModuleTypeReference> arguments, out FunctionSignature substituted)
    {
        substituted = null!;
        if (signature?.Parameters.IsDefault != false)
            return false;
        var parameters = ImmutableArray.CreateBuilder<ModuleParameterType>(signature.Parameters.Length);
        foreach (var parameter in signature.Parameters)
        {
            if (parameter is null || SubstituteDeclared(parameter.Type, declarations, arguments, 0) is not { } type)
                return false;
            parameters.Add(parameter with { Type = type });
        }
        if (SubstituteDeclared(signature.ReturnType, declarations, arguments, 0) is not { } result)
            return false;
        substituted = new FunctionSignature(parameters.MoveToImmutable(), result);
        return true;
    }

    private static ModuleTypeReference? SubstituteDeclared(ModuleTypeReference reference, ImmutableArray<GenericParameterDeclaration> declarations,
        ImmutableArray<ModuleTypeReference> arguments, int depth)
    {
        ChargeWork();
        if (reference is null || depth > 512)
            return null;
        switch (reference)
        {
            case ModuleTypeReference.GenericParameter parameter:
            {
                var position = declarations.IndexOf(new GenericParameterDeclaration(parameter.OwnerKind, parameter.Ordinal));
                return position >= 0 && position < arguments.Length ? arguments[position] : null;
            }
            case ModuleTypeReference.Constructed constructed:
            {
                var values = ImmutableArray.CreateBuilder<ModuleTypeReference>(constructed.Arguments.Length);
                foreach (var argument in constructed.Arguments)
                {
                    if (SubstituteDeclared(argument, declarations, arguments, depth + 1) is not { } value)
                        return null;
                    values.Add(value);
                }
                return CanonicalClosed(constructed with { Arguments = values.MoveToImmutable() });
            }
            case ModuleTypeReference.Array array:
                return SubstituteDeclared(array.Element, declarations, arguments, depth + 1) is { } element
                    ? CanonicalClosed(array with { Element = element })
                    : null;
            case ModuleTypeReference.Function function:
            {
                if (SubstituteDeclared(function.ReturnType, declarations, arguments, depth + 1) is not { } result)
                    return null;
                var parameters = ImmutableArray.CreateBuilder<ModuleParameterType>(function.Parameters.Length);
                foreach (var parameter in function.Parameters)
                {
                    if (SubstituteDeclared(parameter.Type, declarations, arguments, depth + 1) is not { } type)
                        return null;
                    parameters.Add(parameter with { Type = type });
                }
                return CanonicalClosed(function with { ReturnType = result, Parameters = parameters.MoveToImmutable() });
            }
            default:
                return reference;
        }
    }
}
