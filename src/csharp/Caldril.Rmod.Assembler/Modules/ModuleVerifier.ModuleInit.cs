using System.Collections.Immutable;
using Caldril.Bytecode;

namespace Caldril.Modules;

// Module initialization: the producer's checks of
// MODULE_INIT, mirrored from the reader and the loader where one module shows them
// (RMOD-SECTIONS-008, VM-LOAD-018(1)). The
// initializer is a closed function with no parameters and a void result that no export and no
// closure names; the state type is a non-generic heap-object class of this module; the reason is
// given exactly for an effectful module; the dependencies are distinct module references, in
// ascending order, none this module. That each dependency is loaded and has an initializer, and
// the order itself, need the linked program and are the loader's.
public static partial class ModuleVerifier
{
    private static void VerifyModuleInitialization(ModuleImage image, ImmutableArray<string>.Builder errors)
    {
        if (image.Initialization is not { } init)
            return;
        ChargeWork();
        const string context = "MODULE_INIT";
        var f = init.Initializer.Value;
        if (f >= (uint)image.Functions.Length)
        {
            errors.Add($"{context} initializer {f} is out of range.");
        }
        else
        {
            var signature = image.Functions[(int)f].Signature;
            if (!signature.Parameters.IsDefaultOrEmpty)
                errors.Add($"{context} initializer takes parameters.");
            if (signature.ReturnType is not ModuleTypeReference.Closed
                {
                    Type.Identity: ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Void },
                })
            {
                errors.Add($"{context} initializer returns a value.");
            }
            if (image.Contract.Callables.Any(callable => callable.Body is ExportedCallableBody.Function body && body.Index.Value == f))
                errors.Add($"{context} initializer is exported.");
            if (image.Closures.Any(closure => closure.Body.Value == f))
                errors.Add($"{context} initializer is a closure body.");
        }

        if (!IsKnownType(init.StateType, image.Types.Count) ||
            image.Types[init.StateType] is not ModuleTypeIdentity.Nominal { GenericArity: 0 } nominal ||
            nominal.Module != image.Identity)
        {
            errors.Add($"{context} state type is not a non-generic class of this module.");
        }
        else if (!image.TypeLayouts.TryGetValue(init.StateType, out var layout) ||
                 layout.Kind != ModuleLayoutKind.HeapObject || layout.IsRecord || layout.IsCell ||
                 image.Closures.Any(closure => closure.EnvironmentType == init.StateType))
        {
            errors.Add($"{context} state type is not a heap-object class.");
        }

        if (!Enum.IsDefined(init.Effect))
            errors.Add($"{context} effect {(byte)init.Effect} is invalid.");
        else if (init.Reason is null || string.IsNullOrEmpty(init.Reason) != (init.Effect == ModuleInitializationEffect.Inert))
            errors.Add($"{context} gives a reason exactly when the module is effectful.");

        if (init.Dependencies.IsDefault)
        {
            errors.Add($"{context} dependencies are uninitialized.");
            return;
        }
        uint? previous = null;
        foreach (var dependency in init.Dependencies)
        {
            if (previous is { } last && dependency.Value <= last)
                errors.Add($"{context} dependency ordinals are not strictly ascending.");
            previous = dependency.Value;
            var reference = image.References.FirstOrDefault(candidate => candidate.Ordinal == dependency);
            if (reference is null)
                errors.Add($"{context} dependency {dependency.Value} names no module reference.");
            else if (reference.Identity == image.Identity)
                errors.Add($"{context} names its own module as a dependency.");
        }
    }
}
