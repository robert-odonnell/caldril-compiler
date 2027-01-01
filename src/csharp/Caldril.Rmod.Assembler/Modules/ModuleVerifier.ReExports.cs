using System.Collections.Immutable;

namespace Caldril.Modules;

public static partial class ModuleVerifier
{
    private static void VerifyReExports(ModuleImage image, ImmutableArray<string>.Builder errors)
    {
        var publicTypes = new HashSet<(ModuleNamespace, string, uint)>();
        var collisions = new HashSet<(ModuleNamespace, string, uint)>();
        var forwardedNames = new HashSet<(ModuleNamespace, string, uint)>();
        var imports = image.Imports.OfType<ModuleImport.Type>().ToLookup(import => import.Target);
        var references = image.References.OfType<ModuleReference>().ToLookup(reference => reference.Identity);
        var pins = (image.DependencyDigests.IsDefault ? [] : image.DependencyDigests).OfType<ModuleDependencyDigest>().ToLookup(pin => pin.Ordinal);
        for (var index = 0; index < image.Contract.Types.Length; index++)
        {
            ChargeWork();
            var exported = image.Contract.Types[index];
            if (exported?.Type is null || exported.Identity is null) continue;
            var context = $"Exported type {index}";
            var name = (exported.Type.Namespace, exported.Type.Name, exported.Type.GenericArity);
            if (!publicTypes.Add(name)) collisions.Add(name);
            if (exported.Body is ExportedTypeBody.ReExport forwarded)
            {
                forwardedNames.Add(name);
                var provider = forwarded.Provider;
                var import = imports[exported.Identity].Take(2).ToArray();
                var reference = references[exported.Type.Module].Take(2).ToArray();
                if (provider is null || exported.Identity.Owner is not SymbolOwnerIdentity.Namespace || provider.Image.Identity == image.Identity ||
                    provider.Image.Identity != exported.Type.Module ||
                    reference.Length != 1 || pins[reference[0].Ordinal].Take(2).ToArray() is not [var pin] ||
                    !pin.Sha256.AsSpan().SequenceEqual(provider.Digest.AsSpan()))
                    errors.Add($"{context} re-export requires its defining module and exact dependency digest.");
                if (import.Length != 1 || !ModuleTypeIdentityComparer.Instance.Equals(import[0].ExpectedIdentity, exported.Type) ||
                    import[0].ExpectedContractFingerprint != exported.ContractFingerprint)
                    errors.Add($"{context} re-export requires a matching type import.");
                if (!forwarded.Type.IsValid || forwarded.Type.Value > image.Types.Count ||
                    !ModuleTypeIdentityComparer.Instance.Equals(image.Types[forwarded.Type], exported.Type))
                    errors.Add($"{context} re-export has an invalid nominal type.");
                if (provider is null || (uint)forwarded.ExportIndex >= provider.Image.Contract.Types.Length ||
                    provider.Image.Contract.Types[forwarded.ExportIndex] is not { Body: not ExportedTypeBody.ReExport } definition ||
                    definition.Identity != exported.Identity || !ModuleTypeIdentityComparer.Instance.Equals(definition.Type, exported.Type) ||
                    definition.Descriptor != exported.Descriptor || definition.IntrinsicRole != exported.IntrinsicRole ||
                    definition.ContractFingerprint != exported.ContractFingerprint)
                    errors.Add($"{context} re-export does not match the defining export.");
            }
        }
        if (collisions.Overlaps(forwardedNames))
            errors.Add("Re-export collides with another public type.");
    }
}
