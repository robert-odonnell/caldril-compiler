using Caldril.Bytecode;

namespace Caldril.Modules;

// Interface calls on a raw receiver (VM-VER-008(3)). A
// CALL_IFACE with flags 1 dispatches through the interface its evidence
// names, so that dispatch type must be an interface: an interface this module
// exports or lists in a local itable, a local nominal that nothing makes a
// class (the loader gives it runtime kind Reference, and every call through
// it traps), an imported nominal (the loader checks its kind against the
// exporter), an interface template, or a program-wide shape. The loader
// resolves and checks it again, natively and in WASM (VM-LOAD-015).
public static partial class ModuleVerifier
{
    private static void VerifyRawReceiverDispatchType(
        FunctionBodyImage body,
        ref HashSet<uint>? rawReceiverCalls,
        IndirectCallEvidence evidence,
        ModuleImage image,
        string context,
        System.Collections.Immutable.ImmutableArray<string>.Builder errors)
    {
        if (evidence.Kind != IndirectCallDispatchKind.Interface)
            return;
        // Decoded once for the body: it can hold hundreds of interface calls.
        rawReceiverCalls ??= BytecodeVerifier.RawReceiverCalls(body.Code);
        if (!rawReceiverCalls.Contains(evidence.Instruction.Value))
            return;
        if (!NamesAnInterface(evidence.DispatchType, image))
            errors.Add($"{context}: raw-receiver interface call does not name an interface.");
    }

    private static bool NamesAnInterface(ModuleTypeReference dispatchType, ModuleImage image)
    {
        switch (dispatchType)
        {
            case ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Nominal nominal }:
                return NominalCanBeAnInterface(nominal, image);
            case ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Constructed { Definition: ModuleTypeIdentity.Nominal definition } }:
                return GenericCanBeAnInterface(definition, image);
            case ModuleTypeReference.Constructed { Definition: ModuleTypeIdentity.Nominal definition }:
                return GenericCanBeAnInterface(definition, image);
            default:
                return IsShapeDispatchType(dispatchType);
        }
    }

    private static bool NominalCanBeAnInterface(ModuleTypeIdentity.Nominal nominal, ModuleImage image)
    {
        if (nominal.GenericArity != 0)
            return false;
        foreach (var exported in image.Contract.Types)
        {
            ChargeWork();
            if (ModuleTypeIdentityComparer.Instance.Equals(exported.Type, nominal))
                return exported.Descriptor.Kind == ExportedTypeKind.Interface;
        }
        if (nominal.Module != image.Identity)
            return true;
        if (FindTypeId(image.Types, nominal) is not { } typeId)
            return false;
        if (image.TypeLayouts.ContainsKey(typeId) || image.DispatchTables.ContainsKey(typeId))
            return false;
        return true;
    }

    private static bool GenericCanBeAnInterface(ModuleTypeIdentity.Nominal definition, ModuleImage image)
    {
        if (definition.GenericArity == 0)
            return false;
        if (definition.Module != image.Identity)
            return true;
        return image.TypeTemplates.Any(template =>
            template is TypeTemplateDefinition.Interface &&
            ModuleTypeIdentityComparer.Instance.Equals(template.Identity, definition));
    }

    // A program-wide shape is a runtime interface of its own.
    private static bool IsShapeDispatchType(ModuleTypeReference dispatchType) =>
        dispatchType is ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Shape };
}
