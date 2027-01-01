using System.Collections.Immutable;

namespace Caldril.Modules;

// What a frontend declares to the finalizer. Every field is a declaration the frontend makes
// by its own rule; the finalizer applies it in its fixed order and decides nothing.
public sealed record ModuleFinalization
{
    // Rebuild every exported type's contract fingerprint from the image (TypeContractFingerprintBuilder).
    public bool StampFingerprints { get; init; }

    public ImmutableArray<ProvisionDeclaration> Provisions { get; init; } = [];

    // The modules whose exported types a foreign nominal type the image names may be imported from:
    // every reference.
    public ImmutableArray<ModuleImage> TypeProviders { get; init; } = [];

    // The content digest of each linked module's exact bytes, by module identity.
    public IReadOnlyDictionary<string, byte[]> Digests { get; init; } =
        new Dictionary<string, byte[]>(StringComparer.Ordinal);

    // Whether this image is the finished module, which the finalizer verifies. A frontend that
    // completes the image after finalization (the TypeScript compiler attaches composition
    // eligibility) declares it unfinished, and verifies the completed image itself.
    public bool Verify { get; init; } = true;
}

// The one finalization sequence of a compiled module image (CMP-IR-010), in this
// order:
//   1. stamp contract fingerprints;
//   2. write the provision rows of the module's `provide` declarations, each with its witness;
//   3. close type imports: every foreign nominal type the image names is imported, pinned to the
//      fingerprint its defining module exports;
//   4. pin the digests of the modules the image depends on (RMOD-DEPENDENCY-001);
//   5. verify the image (ModuleVerifier), which a compiler-produced image must pass (CMP-EMIT-008),
//      unless the frontend completes it after finalization and verifies it then.
// Without provisions the frontend can derive witnesses after finalization.
public static class ModuleFinalizer
{
    public static ModuleImage Finalize(ModuleImage image, ModuleFinalization finalization)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(finalization);
        if (finalization.StampFingerprints)
            image = TypeContractFingerprintBuilder.Stamp(image);
        if (!finalization.Provisions.IsEmpty)
        {
            // spec: CMP-IR-010(5)
            // Provision rows name witnesses by their final index.
            image = InterfaceConformanceWitness.Derive(image);
            image = image with { Provisions = [.. finalization.Provisions.Select(provision =>
                provision.FindRow(image) ?? throw new Caldril.Core.CompilerInvariantException("A checked provider has no witness."))
                .OrderBy(row => row.TokenReference).ThenBy(row => row.WitnessRow)] };
        }
        image = CloseTypeImports(image, finalization.TypeProviders);
        image = ModuleContentDigest.Pin(image, finalization.Digests);
        if (!finalization.Verify)
            return image;
        Caldril.Core.CompilationParts.Start("verify");
        var verification = ModuleVerifier.Verify(image);
        if (!verification.IsValid)
            throw new Caldril.Core.CompilerInvariantException(
                "Compiler-produced RMOD module failed verification: " + string.Join("; ", verification.Errors));
        return image;
    }

    // Compound signature types can introduce foreign nominal members even when no instruction names
    // those members directly (CMP-EMIT-008).
    private static ModuleImage CloseTypeImports(ModuleImage image, ImmutableArray<ModuleImage> providers)
    {
        var importedTypes = image.Imports.OfType<ModuleImport.Type>().Select(static i => i.ExpectedIdentity).ToHashSet();
        var missing = image.Types.Values.OfType<ModuleTypeIdentity.Nominal>()
            .Where(type => type.Module != image.Identity && !importedTypes.Contains(type)).ToArray();
        if (missing.Length == 0)
            return image;
        var definitions = providers.SelectMany(static provider => provider.Contract.Types)
            .Where(static type => type.Body is not ExportedTypeBody.ReExport).ToDictionary(static type => type.Type);
        var imports = image.Imports.ToBuilder();
        foreach (var type in missing)
        {
            if (!definitions.TryGetValue(type, out var definition))
                throw new NotSupportedException($"The defining module does not export '{type.Module.Value}/{type.Name}'.");
            imports.Add(new ModuleImport.Type(definition.Identity, type, definition.ContractFingerprint));
        }
        return image with { Imports = imports.ToImmutable() };
    }
}
