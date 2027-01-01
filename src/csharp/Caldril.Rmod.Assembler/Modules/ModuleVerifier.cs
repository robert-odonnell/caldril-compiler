using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Rmod;

namespace Caldril.Modules;

public sealed record ModuleVerificationResult(ImmutableArray<string> Errors)
{
    public bool IsValid => Errors.IsEmpty;
}

public static partial class ModuleVerifier
{
    // The images found valid. Nothing in an image can change, and a changed copy is another image,
    // so the one a compiler verified is not verified again when it is written.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ModuleImage, ModuleVerificationResult> valid = [];

    public static ModuleVerificationResult Verify(ModuleImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (valid.TryGetValue(image, out var known))
            return known;
        var result = VerifyOnce(image);
        if (result.IsValid)
            valid.AddOrUpdate(image, result);
        return result;
    }

    private static ModuleVerificationResult VerifyOnce(ModuleImage image)
    {
        var previousBudget = currentBudget;
        currentBudget = new VerificationBudget { Limit = WorkLimitFor(image) };
        try
        {
            if (image.Instantiations is not null && image.Instantiations.Values.Length > 100_000)
                throw new Caldril.Core.ResourceLimitException("Module instantiation budget exceeds 100000 requests.");
            if (image.Types is not null) ModuleTypeBudget.Validate(image.Types.Values);
            return VerifyCore(image);
        }
        catch (InsufficientExecutionStackException) when (!Caldril.Core.CompilationBudget.IsActive)
        {
            return new ModuleVerificationResult(["Module nesting exceeds the execution stack budget."]);
        }
        catch (Exception error) when (error is InvalidDataException ||
            error is Caldril.Core.ResourceLimitException && !Caldril.Core.CompilationBudget.IsActive)
        {
            return new ModuleVerificationResult([error.Message]);
        }
        finally { currentBudget = previousBudget; }
    }

    // Verify is synchronous. Preserve a caller's budget across nested verification
    // and keep concurrent verifier calls independent.
    [ThreadStatic] private static VerificationBudget? currentBudget;
    private sealed class VerificationBudget
    {
        internal long Work;
        internal long Limit;

        // The set BuildTypeSet made of this arena, when it reported nothing. Nothing changes one.
        internal FrozenArena<ModuleTypeId, ModuleTypeIdentity>? TypeArena;
        internal HashSet<ModuleTypeIdentity>? Types;
    }
    private static void ChargeWork(int count = 1)
    {
        Caldril.Core.CompilationBudget.Checkpoint();
        if (currentBudget is { } budget && (budget.Work += count) > budget.Limit)
            throw new Caldril.Core.ResourceLimitException($"Module verifier work budget exceeds {budget.Limit} steps.");
    }

    // The verifier's work is bounded by its input, as a parse's is (RDPG-RECOVERY-020:
    // 1,000,000 steps and 256 for each token): 1,000,000 steps, plus 16 for each byte of
    // function code and each table entry. Work that grows faster than the module
    // still exhausts the budget. (The VM's loader is bounded differently: its linear checks
    // are not counted, and only passes that can grow faster draw on a fixed allowance,
    // VM-LOAD-019(3).)
    internal const long BaseWork = 1_000_000;
    internal const long WorkPerInputUnit = 16;
    internal static long WorkLimitFor(ModuleImage image)
    {
        long units = 0;
        static long Body(FunctionBodyImage? body) => body is null ? 0 : body.Code.Length +
            body.TryRegions.Length + body.Handlers.Length + body.Patches.Length + body.Relocations.Length + body.IndirectCalls.Length;
        if (!image.Functions.IsDefault) foreach (var function in image.Functions) units += 1 + Body(function?.Body);
        if (!image.Templates.IsDefault) foreach (var template in image.Templates) units += 1 + Body(template?.Body);
        units += Length(image.References) + Length(image.TypeTemplates) + Length(image.InstantiationRoots) + Length(image.Imports) +
            Length(image.Closures) + Length(image.InterfaceConformances) + Length(image.Provisions) +
            Length(image.DependencyDigests) + (image.DispatchTables?.Count ?? 0) + (image.GenericDispatch?.Count ?? 0) +
            (image.Types?.Values.Length ?? 0) + (image.Instantiations?.Values.Length ?? 0) + (image.Strings?.Values.Length ?? 0);
        return BaseWork + WorkPerInputUnit * units;
    }
    private static long Length<T>(System.Collections.Immutable.ImmutableArray<T> values) => values.IsDefault ? 0 : values.Length;

    private static ModuleVerificationResult VerifyCore(ModuleImage image)
    {
        ChargeWork();
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        ArgumentNullException.ThrowIfNull(image);
        var errors = ImmutableArray.CreateBuilder<string>();
        if (!image.Identity.IsValid)
            errors.Add("Module identity is missing.");

        VerifyInitialized(image.References, "Module reference", errors);
        VerifyInitialized(image.Functions, "Function", errors);
        VerifyInitialized(image.Templates, "Template", errors);
        VerifyInitialized(image.TypeTemplates, "Type template", errors);
        VerifyInitialized(image.InstantiationRoots, "Instantiation root", errors);
        VerifyInitialized(image.Imports, "Import", errors);
        VerifyInitialized(image.Closures, "Closure", errors);

        if (image.Strings is null)
            errors.Add("String table is uninitialized.");
        if (image.Types is null)
            errors.Add("Type table is uninitialized.");
        if (image.Instantiations is null)
            errors.Add("Instantiation request table is uninitialized.");
        if (image.Tokens is null)
            errors.Add("Token table is uninitialized.");
        if (image.TypeLayouts is null)
            errors.Add("Type-layout table is uninitialized.");
        if (image.DispatchTables is null)
            errors.Add("Dispatch table is uninitialized.");
        if (image.Contract is null)
            errors.Add("Module contract is missing.");

        if (image.Strings is null || image.Types is null || image.Instantiations is null ||
            image.Tokens is null || image.TypeLayouts is null || image.DispatchTables is null ||
            image.Contract is null || image.References.IsDefault || image.Imports.IsDefault ||
            image.Functions.IsDefault || image.Templates.IsDefault || image.TypeTemplates.IsDefault ||
            image.InstantiationRoots.IsDefault || image.Closures.IsDefault)
        {
            return new ModuleVerificationResult(errors.ToImmutable());
        }

        for (var i = 0; i < image.Strings.Values.Length; i++)
        {
            ChargeWork();
            if (image.Strings.Values[i] is null)
                errors.Add($"String {i} is null.");
        }

        try { InterfaceConformanceWitness.Verify(image); }
        catch (InvalidDataException error) { errors.Add(error.Message); }
        try { ProvisionSection.Verify(image, OriginSection.Index(image)); }
        catch (InvalidDataException error) { errors.Add(error.Message); }

        VerifyReferenceOrdinals(image.References, errors);
        var nonInterfaces = ProvisionSection.NonInterfaceTypes(image);
        VerifyImports(image, nonInterfaces, errors);
        VerifyNativeTypes(image, errors);
        VerifyNativeInterfaceBases(image, errors);
        VerifyTokens(image, nonInterfaces, errors);
        VerifyErrorCodes(image, errors);
        VerifyContract(image, errors);
        var bodyTypes = BuildTypeSet(image.Types, errors);
        VerifyContractIdentities(image.Types, errors);
        var closedBodyScope = new HashSet<GenericParameterDeclaration>();

        const int maximumFunctionCount = ushort.MaxValue + 1;
        if (image.Functions.Length > maximumFunctionCount)
        {
            errors.Add(
                $"Function table has {image.Functions.Length} entries; RMOD supports at most " +
                $"{maximumFunctionCount} addressable functions.");
            return new ModuleVerificationResult(errors.ToImmutable());
        }

        // Ordinary bodies are looked up by symbol alone at load time.
        // Different signatures or parameter names cannot distinguish them.
        var functionIndexes = new Dictionary<SymbolIdentity, int>(image.Functions.Length);
        for (var i = 0; i < image.Functions.Length; i++)
        {
            ChargeWork();
            var function = image.Functions[i];
            if (string.IsNullOrWhiteSpace(function.Identity.Name))
                errors.Add($"Function {i} has no name.");
            if (!functionIndexes.TryAdd(function.Identity, i))
                errors.Add($"Function {i} duplicates ordinary function identity '{function.Identity.Name}' " +
                    $"of function {functionIndexes[function.Identity]}.");
            if (!TryGetTotalTemplateArity(function.Identity, out var functionArity) ||
                functionArity != 0)
                errors.Add($"Function {i} has template parameters and must be emitted as a template.");
            var physicalArgumentCount = !function.Signature.Parameters.IsDefault
                ? PhysicalArgumentCount(
                    function.Identity.Kind,
                    function.Signature.Parameters.Length)
                : 0u;
            if (!function.Signature.Parameters.IsDefault &&
                physicalArgumentCount != function.Body.Frame.ArgumentCount)
            {
                errors.Add(
                    $"Function {i} signature has {function.Signature.Parameters.Length} named parameters " +
                    $"and requires {physicalArgumentCount} physical arguments; " +
                    $"its frame has {function.Body.Frame.ArgumentCount} arguments.");
            }

            VerifyBodyTypes(
                image,
                function.Body,
                bodyTypes,
                closedBodyScope,
                $"Function {i}",
                errors);
            BytecodeVerifier.Verify(image, i, function, errors);
        }

        VerifyTemplatesAndInstantiations(image, errors);
        VerifyIndirectCallEvidence(image, bodyTypes, errors);

        foreach (var pair in image.TypeLayouts)
        {
            ChargeWork();
            if (!pair.Key.IsValid || pair.Key.Value > image.Types.Count)
                errors.Add($"Type layout key {pair.Key.Value} is out of range.");
            if (pair.Value is null)
            {
                errors.Add($"Type layout {pair.Key.Value} is missing.");
            }
            else
            {
                VerifyTypeLayout(image, pair.Key, pair.Value, errors);
            }
        }
        VerifyEnumLayoutCoverage(image, errors);

        foreach (var pair in image.DispatchTables)
        {
            ChargeWork();
            if (!pair.Key.IsValid || pair.Key.Value > image.Types.Count)
                errors.Add($"Dispatch table key {pair.Key.Value} is out of range.");
            if (pair.Value is null)
            {
                errors.Add($"Dispatch table {pair.Key.Value} is missing.");
            }
            else
                VerifyDispatchTable(image, pair.Key, pair.Value, errors);
        }

        VerifyClosures(image, bodyTypes, errors);
        VerifyTypeContractFingerprints(image, errors);
        VerifyShapes(image, errors);
        VerifyGenericDispatch(image, errors);   // ModuleVerifier.GenericDispatch.cs
        VerifyModuleInitialization(image, errors);   // ModuleVerifier.ModuleInit.cs
        CheckSites.Verify(image, errors);
        VerifyDeclarations(image, errors);   // ModuleDeclarations.cs

        return new ModuleVerificationResult(errors.ToImmutable());
    }

    private static void VerifyTypeContractFingerprints(
        ModuleImage image,
        ImmutableArray<string>.Builder errors)
    {
        if (image.Contract.Types.IsDefault)
            return;
        for (var index = 0; index < image.Contract.Types.Length; index++)
        {
            ChargeWork();
            var exported = image.Contract.Types[index];
            if (exported is null)
                continue;
            try
            {
                var rebuilt = TypeContractFingerprintBuilder.Rebuild(image, exported);
                if (rebuilt != exported.ContractFingerprint)
                {
                    errors.Add(
                        $"Exported type {index} fingerprint does not match its rebuilt contract evidence.");
                }
            }
            catch (Exception error) when (error is InvalidOperationException or
                ArgumentException or
                IndexOutOfRangeException or
                NullReferenceException or
                OverflowException)
            {
                errors.Add($"Exported type {index} fingerprint could not be rebuilt: {error.Message}");
            }
        }
    }

    private static void VerifyTemplatesAndInstantiations(
        ModuleImage image,
        ImmutableArray<string>.Builder errors)
    {
        var types = BuildTypeSet(image.Types, errors);
        var callableTemplates = VerifyCallableTemplates(image, types, errors);
        var uses = new InstantiationUse[image.Instantiations.Count];
        for (var index = 0; index < uses.Length; index++)
            uses[index] = new InstantiationUse();

        var closedScope = new HashSet<GenericParameterDeclaration>();
        for (var index = 0; index < image.Functions.Length; index++)
        {
            ChargeWork();
            CollectBodyInstantiationUses(
                image.Functions[index].Body,
                closedScope,
                $"Function {index}",
                image,
                uses,
                errors);
        }
        for (var index = 0; index < image.Templates.Length; index++)
        {
            ChargeWork();
            var template = image.Templates[index];
            if (template is null)
                continue;
            CollectBodyInstantiationUses(
                template.Body,
                ScopeOf(template.Parameters),
                $"Template {index}",
                image,
                uses,
                errors);
        }

        var typeTemplates = VerifyTypeTemplates(
            image,
            types,
            callableTemplates,
            uses,
            errors);

        for (var index = 0; index < image.InstantiationRoots.Length; index++)
        {
            ChargeWork();
            var root = image.InstantiationRoots[index];
            if (!root.IsValid || root.Value > image.Instantiations.Count)
            {
                errors.Add($"Instantiation root {root.Value} is out of range.");
                continue;
            }
            var use = uses[root.Value - 1];
            use.Scopes.Add(new HashSet<GenericParameterDeclaration>());
            use.IsRoot = true;
        }

        VerifyInstantiationRequests(
            image,
            types,
            typeTemplates,
            callableTemplates,
            uses,
            errors);
    }

    private static Dictionary<SymbolIdentity, List<TemplateBody>> VerifyCallableTemplates(
        ModuleImage image,
        HashSet<ModuleTypeIdentity> types,
        ImmutableArray<string>.Builder errors)
    {
        var definitions = new Dictionary<SymbolIdentity, List<TemplateBody>>();
        for (var index = 0; index < image.Templates.Length; index++)
        {
            ChargeWork();
            var template = image.Templates[index];
            if (template is null)
            {
                errors.Add($"Template {index} is missing.");
                continue;
            }
            var context = $"Template {index}";
            VerifyCurrentSymbol(template.Identity, image.Identity, types, context, errors);
            if (template.Identity is null)
                continue;
            if (!IsCallable(template.Identity.Kind))
                errors.Add($"{context} does not have a callable declaration kind.");
            if (!definitions.TryGetValue(template.Identity, out var matches))
            {
                matches = [];
                definitions.Add(template.Identity, matches);
            }
            matches.Add(template);
            if (matches.Count > 1)
                errors.Add($"{context} duplicates an earlier callable template identity.");

            if (!TryGetTotalTemplateArity(template.Identity, out var templateArity))
            {
                errors.Add($"{context} total template arity overflows the module domain.");
            }
            else if (templateArity == 0)
            {
                errors.Add($"{context} has no template parameters.");
            }
            if (template.Identity.Kind == SymbolDeclarationKind.StaticMethod && templateArity != 0)
            {
                errors.Add($"{context} is a static method with non-zero total template arity.");
            }

            var parameters = VerifyGenericParameters(
                template.Parameters,
                template.Identity.TypeOwnerArity,
                template.Identity.DeclaredGenericArity,
                context,
                errors);
            VerifySignature(template.Signature, types, parameters, $"{context} signature", errors);
            if (template.Body is null)
            {
                errors.Add($"{context} body is missing.");
                continue;
            }
            if (!template.Signature.Parameters.IsDefault)
            {
                var physicalArgumentCount = PhysicalArgumentCount(
                    template.Identity.Kind,
                    template.Signature.Parameters.Length);
                if (physicalArgumentCount != template.Body.Frame.ArgumentCount)
                {
                    errors.Add(
                        $"{context} signature has {template.Signature.Parameters.Length} named " +
                        $"parameters and requires {physicalArgumentCount} physical arguments; " +
                        $"its frame has {template.Body.Frame.ArgumentCount} arguments.");
                }
            }
            VerifyBodyTypes(
                image,
                template.Body,
                types,
                parameters,
                context,
                errors);
            BytecodeVerifier.Verify(image, index, template, errors);
        }
        return definitions;
    }

    private static void VerifyIndirectCallEvidence(
        ModuleImage image,
        HashSet<ModuleTypeIdentity> types,
        ImmutableArray<string>.Builder errors)
    {
        for (var index = 0; index < image.Functions.Length; index++)
        {
            ChargeWork();
            VerifyBodyIndirectCallEvidence(
                image.Functions[index].Body,
                [],
                $"Function {index}",
                image,
                types,
                errors);
        }
        for (var index = 0; index < image.Templates.Length; index++)
        {
            ChargeWork();
            var template = image.Templates[index];
            if (template is null)
                continue;
            VerifyBodyIndirectCallEvidence(
                template.Body,
                ScopeOf(template.Parameters),
                $"Template {index}",
                image,
                types,
                errors);
        }
    }

    private static void VerifyBodyIndirectCallEvidence(
        FunctionBodyImage body,
        HashSet<GenericParameterDeclaration> scope,
        string context,
        ModuleImage image,
        HashSet<ModuleTypeIdentity> types,
        ImmutableArray<string>.Builder errors)
    {
        if (body is null || body.IndirectCalls.IsDefault)
            return;
        HashSet<uint>? rawReceiverCalls = null;
        for (var index = 0; index < body.IndirectCalls.Length; index++)
        {
            ChargeWork();
            var evidence = body.IndirectCalls[index];
            if (evidence is null)
                continue;
            var evidenceContext = $"{context} indirect-call evidence {index}";
            VerifyTypeReference(
                evidence.DispatchType,
                types,
                scope,
                $"{evidenceContext} dispatch type",
                0,
                errors);
            VerifySignature(
                evidence.Signature,
                types,
                scope,
                $"{evidenceContext} signature",
                errors);
            if (evidence.Kind == IndirectCallDispatchKind.Closure)
            {
                VerifyClosureSiteSignature(evidence, evidenceContext, errors);   // ModuleVerifier.ClosureSites.cs
                continue;
            }

            VerifyRawReceiverDispatchType(body, ref rawReceiverCalls, evidence, image, evidenceContext, errors);
            // A virtual generic call's slot is a generic slot (ModuleVerifier.GenericDispatch.cs).
            var authority = VirtualTemplateAuthority(body, evidence, image) is { } generic
                ? (IsLocal: false, Signatures: generic)
                : ResolveIndirectCallAuthority(evidence, image);
            // A local interface that no local class implements and the module
            // does not export has no signature to contradict; no call through
            // it can reach an object.
            if (authority.IsLocal && authority.Signatures.IsEmpty &&
                evidence.Kind != IndirectCallDispatchKind.Interface)
            {
                errors.Add($"{evidenceContext} has no authoritative local dispatch slot.");
                continue;
            }
            if (!authority.Signatures.IsEmpty &&
                authority.Signatures.Any(signature =>
                    !RuntimeSignaturesEqual(signature, evidence.Signature)))
            {
                errors.Add(
                    $"{evidenceContext} signature does not match its authoritative dispatch slot.");
            }
        }
    }

    private static (bool IsLocal, ImmutableArray<FunctionSignature> Signatures)
        ResolveIndirectCallAuthority(IndirectCallEvidence evidence, ModuleImage image)
    {
        if (!TryGetDispatchReference(
                evidence.DispatchType,
                out var definition,
                out var arguments) ||
            definition is not ModuleTypeIdentity.Nominal nominal)
        {
            return (true, []);
        }

        var isLocal = nominal.Module == image.Identity;
        if (nominal.GenericArity != 0)
        {
            var template = image.TypeTemplates.FirstOrDefault(candidate =>
                candidate is not null &&
                ModuleTypeIdentityComparer.Instance.Equals(candidate.Identity, nominal));
            FunctionSignature? signature = (template, evidence.Kind) switch
            {
                (TypeTemplateDefinition.Class @class, IndirectCallDispatchKind.Virtual) when
                    evidence.Slot < (uint)@class.VTable.Length =>
                    @class.VTable[checked((int)evidence.Slot)]?.Signature,
                (TypeTemplateDefinition.Interface @interface,
                    IndirectCallDispatchKind.Interface) when
                    evidence.Slot < (uint)@interface.Members.Length =>
                    @interface.Members[checked((int)evidence.Slot)]?.Signature,
                _ => null
            };
            return signature is null || !TrySubstituteTypeParameters(signature, arguments, out var closed)
                ? (isLocal, [])
                : (isLocal, [closed]);
        }

        var typeId = FindTypeId(image.Types, nominal);
        if (evidence.Kind == IndirectCallDispatchKind.Virtual)
        {
            if (typeId is not { } classType ||
                !image.DispatchTables.TryGetValue(classType, out var dispatch) ||
                dispatch is null ||
                dispatch.VTableSignatures.IsDefault ||
                evidence.Slot >= (uint)dispatch.VTableSignatures.Length)
            {
                return (isLocal, []);
            }
            return (isLocal, [dispatch.VTableSignatures[checked((int)evidence.Slot)]]);
        }

        if (evidence.Kind != IndirectCallDispatchKind.Interface || typeId is not { } interfaceType)
            return (isLocal, []);
        var signatures = ImmutableArray.CreateBuilder<FunctionSignature>();
        // An exported interface declares its own member signatures.
        foreach (var exported in image.Contract.Types)
        {
            ChargeWork();
            if (!ModuleTypeIdentityComparer.Instance.Equals(exported.Type, nominal))
                continue;
            foreach (var method in exported.Descriptor.Methods)
            {
                ChargeWork();
                if (method.InterfaceSlot == evidence.Slot)
                    signatures.Add(method.Signature);
            }
        }
        foreach (var table in image.DispatchTables.Values)
        {
            ChargeWork();
            if (table?.Interfaces.IsDefault != false)
                continue;
            foreach (var dispatch in table.Interfaces)
            {
                ChargeWork();
                if (dispatch is null || dispatch.InterfaceType != interfaceType ||
                    dispatch.Signatures.IsDefault ||
                    evidence.Slot >= (uint)dispatch.Signatures.Length)
                {
                    continue;
                }
                signatures.Add(dispatch.Signatures[checked((int)evidence.Slot)]);
            }
        }
        return (isLocal, signatures.ToImmutable());
    }

    private static ModuleTypeId? FindTypeId(
        FrozenArena<ModuleTypeId, ModuleTypeIdentity> types,
        ModuleTypeIdentity identity)
    {
        for (var index = 0; index < types.Values.Length; index++)
        {
            ChargeWork();
            if (ModuleTypeIdentityComparer.Instance.Equals(types.Values[index], identity))
                return ModuleTypeId.FromValue(index + 1);
        }
        return null;
    }

    private static bool TryGetDispatchReference(
        ModuleTypeReference reference,
        out ModuleTypeIdentity definition,
        out ImmutableArray<ModuleTypeReference> arguments)
    {
        switch (reference)
        {
            case ModuleTypeReference.Closed
            {
                Type.Identity: ModuleTypeIdentity.Constructed constructed
            }:
                definition = constructed.Definition;
                arguments = constructed.Arguments
                    .Select(static argument => (ModuleTypeReference)new ModuleTypeReference.Closed(argument))
                    .ToImmutableArray();
                return true;
            case ModuleTypeReference.Closed closed:
                definition = closed.Type.Identity;
                arguments = [];
                return true;
            case ModuleTypeReference.Constructed constructed:
                definition = constructed.Definition;
                arguments = constructed.Arguments;
                return true;
            default:
                definition = null!;
                arguments = [];
                return false;
        }
    }

    private static bool TrySubstituteTypeParameters(
        FunctionSignature signature,
        ImmutableArray<ModuleTypeReference> arguments,
        out FunctionSignature substituted)
    {
        if (signature is null || signature.Parameters.IsDefault || arguments.IsDefault)
        {
            substituted = null!;
            return false;
        }
        var parameters = ImmutableArray.CreateBuilder<ModuleParameterType>(
            signature.Parameters.Length);
        foreach (var parameter in signature.Parameters)
        {
            ChargeWork();
            if (parameter is null ||
                !TrySubstituteTypeParameters(parameter.Type, arguments, 0, out var type))
            {
                substituted = null!;
                return false;
            }
            parameters.Add(parameter with { Type = type });
        }
        if (!TrySubstituteTypeParameters(
                signature.ReturnType,
                arguments,
                0,
                out var returnType))
        {
            substituted = null!;
            return false;
        }
        substituted = new FunctionSignature(parameters.MoveToImmutable(), returnType);
        return true;
    }

    internal static bool TrySubstituteTypeParameters(
        ModuleTypeReference reference,
        ImmutableArray<ModuleTypeReference> arguments,
        int depth,
        out ModuleTypeReference substituted)
    {
        ChargeWork();
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        if (reference is null || depth > 512)
        {
            substituted = null!;
            return false;
        }
        switch (reference)
        {
            case ModuleTypeReference.GenericParameter
            {
                OwnerKind: GenericParameterOwnerKind.Type,
                Ordinal: var ordinal
            }:
                if (ordinal >= (uint)arguments.Length)
                {
                    substituted = null!;
                    return false;
                }
                substituted = arguments[checked((int)ordinal)];
                return substituted is not null;
            case ModuleTypeReference.Constructed constructed:
            {
                if (!TrySubstituteTypeReferenceArray(
                        constructed.Arguments,
                        arguments,
                        depth + 1,
                        out var values))
                {
                    substituted = null!;
                    return false;
                }
                substituted = CanonicalClosed(constructed with { Arguments = values });
                return true;
            }
            case ModuleTypeReference.Array array:
                if (!TrySubstituteTypeParameters(
                        array.Element,
                        arguments,
                        depth + 1,
                        out var element))
                {
                    substituted = null!;
                    return false;
                }
                substituted = CanonicalClosed(array with { Element = element });
                return true;
            case ModuleTypeReference.Function function:
            {
                if (!TrySubstituteTypeParameters(
                        function.ReturnType,
                        arguments,
                        depth + 1,
                        out var result) ||
                    function.Parameters.IsDefault)
                {
                    substituted = null!;
                    return false;
                }
                var parameters = ImmutableArray.CreateBuilder<ModuleParameterType>(
                    function.Parameters.Length);
                foreach (var parameter in function.Parameters)
                {
                    ChargeWork();
                    if (parameter is null ||
                        !TrySubstituteTypeParameters(
                            parameter.Type,
                            arguments,
                            depth + 1,
                            out var type))
                    {
                        substituted = null!;
                        return false;
                    }
                    parameters.Add(parameter with { Type = type });
                }
                substituted = CanonicalClosed(function with
                {
                    ReturnType = result,
                    Parameters = parameters.MoveToImmutable()
                });
                return true;
            }
            default:
                substituted = reference;
                return true;
        }
    }

    // A recipe whose every part is closed names a closed type, and RMOD names
    // a closed type by its identity: that is the form a producer writes (the
    // new backend's ModuleEmitterContext.Substitute, the old compiler's type
    // interner) and the one the VM keys identically. Substituting a template's
    // signature at closed arguments therefore yields the identity, so that
    // RuntimeSignaturesEqual compares one encoding with one encoding. Without
    // this, `reader(): () => T` called virtually on a `Holder<number>` has
    // evidence `Closed(fn() -> f64)` against a slot substituted to
    // `Function(Closed f64)`, and the module was refused
    // (17-lowering-generics.md, section 4, decision 1).
    private static ModuleTypeReference CanonicalClosed(ModuleTypeReference reference)
    {
        switch (reference)
        {
            case ModuleTypeReference.Constructed constructed when
                !constructed.Arguments.IsDefault &&
                constructed.Arguments.All(static argument => argument is ModuleTypeReference.Closed):
                return new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
                    new ModuleTypeIdentity.Constructed(
                        constructed.Definition,
                        [.. constructed.Arguments.Select(static argument => ((ModuleTypeReference.Closed)argument).Type)]),
                    constructed.Nullability));
            case ModuleTypeReference.Array { Element: ModuleTypeReference.Closed element } array:
                return new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
                    new ModuleTypeIdentity.Array(element.Type),
                    array.Nullability));
            case ModuleTypeReference.Function { ReturnType: ModuleTypeReference.Closed result } function when
                !function.Parameters.IsDefault &&
                function.Parameters.All(static parameter => parameter?.Type is ModuleTypeReference.Closed):
                return new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
                    new ModuleTypeIdentity.Function(
                        result.Type,
                        [.. function.Parameters.Select(static parameter => new ClosedModuleParameterType(
                            ((ModuleTypeReference.Closed)parameter.Type).Type,
                            parameter.Passing,
                            parameter.Mutability))]),
                    function.Nullability));
            default:
                return reference;
        }
    }

    private static bool TrySubstituteTypeReferenceArray(
        ImmutableArray<ModuleTypeReference> values,
        ImmutableArray<ModuleTypeReference> arguments,
        int depth,
        out ImmutableArray<ModuleTypeReference> substituted)
    {
        ChargeWork();
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        if (values.IsDefault)
        {
            substituted = default;
            return false;
        }
        var result = ImmutableArray.CreateBuilder<ModuleTypeReference>(values.Length);
        foreach (var value in values)
        {
            ChargeWork();
            if (!TrySubstituteTypeParameters(value, arguments, depth, out var item))
            {
                substituted = default;
                return false;
            }
            result.Add(item);
        }
        substituted = result.MoveToImmutable();
        return true;
    }

    private static void VerifyClassTypeTemplate(
        TypeTemplateDefinition.Class template,
        HashSet<GenericParameterDeclaration> scope,
        string context,
        ModuleImage image,
        HashSet<ModuleTypeIdentity> types,
        Dictionary<ModuleTypeIdentity, TypeTemplateDefinition> typeTemplates,
        Dictionary<SymbolIdentity, List<TemplateBody>> callableTemplates,
        InstantiationUse[] uses,
        ImmutableArray<string>.Builder errors)
    {
        if (template.BaseType is { } baseType)
        {
            VerifyTypeReference(baseType, types, scope, $"{context} base type", 0, errors);
            if (!IsLegalClassTemplateBase(baseType, image, typeTemplates))
            {
                errors.Add(
                    $"{context} base type must be Object, a closed non-generic class, or a class type " +
                    "constructed over a class type template.");
            }
            else if (TryGetConstructedBase(baseType, out _, out _) &&
                     (template.IsCell || template.ClosureBody is not null))
            {
                errors.Add(
                    $"{context} is a capture cell or closure environment and cannot derive from a constructed class.");
            }
        }
        VerifyClassTemplateBaseContract(template, context, image, typeTemplates, errors);

        if (template.Interfaces.IsDefault)
        {
            errors.Add($"{context} interface table is uninitialized.");
        }
        else
        {
            var interfaces = new List<ModuleTypeReference>();
            for (var index = 0; index < template.Interfaces.Length; index++)
            {
                ChargeWork();
                var interfaceType = template.Interfaces[index];
                var itemContext = $"{context} interface {index}";
                VerifyTypeReference(interfaceType, types, scope, itemContext, 0, errors);
                VerifyKnownInterfaceReference(
                    interfaceType,
                    typeTemplates,
                    itemContext,
                    errors);
                if (interfaces.Any(existing => TypeReferencesEqual(existing, interfaceType, 0)))
                    errors.Add($"{itemContext} duplicates an earlier interface.");
                else
                    interfaces.Add(interfaceType);
            }
        }

        VerifyTypeTemplateLayout(template.Layout, scope, context, types, errors);
        VerifyClassTemplateMethods(
            template,
            scope,
            context,
            image,
            types,
            callableTemplates,
            errors);

        if (template.VTable.IsDefault)
        {
            errors.Add($"{context} vtable is uninitialized.");
        }
        else
        {
            for (var index = 0; index < template.VTable.Length; index++)
            {
                ChargeWork();
                var entry = template.VTable[index];
                var entryContext = $"{context} vtable entry {index}";
                if (entry is null)
                {
                    errors.Add($"{entryContext} is missing.");
                    continue;
                }
                if (entry.Slot != (uint)index)
                {
                    errors.Add(
                        $"{entryContext} has slot {entry.Slot}; expected contiguous slot {index}.");
                }
                VerifyCallableRecipe(
                    entry.Implementation,
                    template.Parameters,
                    scope,
                    entryContext,
                    dispatchRecipe: true,
                    image,
                    types,
                    uses,
                    errors);
            }
        }

        if (template.InterfaceDispatch.IsDefault)
        {
            errors.Add($"{context} interface dispatch table is uninitialized.");
        }
        else
        {
            var interfaces = new List<ModuleTypeReference>();
            for (var index = 0; index < template.InterfaceDispatch.Length; index++)
            {
                ChargeWork();
                var dispatch = template.InterfaceDispatch[index];
                var dispatchContext = $"{context} interface dispatch {index}";
                if (dispatch is null)
                {
                    errors.Add($"{dispatchContext} is missing.");
                    continue;
                }
                VerifyTypeReference(
                    dispatch.Interface,
                    types,
                    scope,
                    $"{dispatchContext} interface",
                    0,
                    errors);
                VerifyKnownInterfaceReference(
                    dispatch.Interface,
                    typeTemplates,
                    $"{dispatchContext} interface",
                    errors);
                if (interfaces.Any(existing =>
                        TypeReferencesEqual(existing, dispatch.Interface, 0)))
                {
                    errors.Add($"{dispatchContext} duplicates an earlier interface.");
                }
                else
                {
                    interfaces.Add(dispatch.Interface);
                }

                if (dispatch.MethodsBySlot.IsDefault)
                {
                    errors.Add($"{dispatchContext} method table is uninitialized.");
                    continue;
                }
                if (TryResolveTypeTemplate(
                        dispatch.Interface,
                        typeTemplates,
                        out var interfaceDefinition) &&
                    interfaceDefinition is TypeTemplateDefinition.Interface knownInterface &&
                    dispatch.MethodsBySlot.Length != knownInterface.Members.Length)
                {
                    errors.Add(
                        $"{dispatchContext} method count {dispatch.MethodsBySlot.Length} does not " +
                        $"match interface slot count {knownInterface.Members.Length}.");
                }
                for (var slot = 0; slot < dispatch.MethodsBySlot.Length; slot++)
                {
                    ChargeWork();
                    VerifyCallableRecipe(
                        dispatch.MethodsBySlot[slot],
                        template.Parameters,
                        scope,
                        $"{dispatchContext} slot {slot}",
                        dispatchRecipe: true,
                        image,
                        types,
                        uses,
                        errors);
                }
            }
        }

        if (template.ClosureBody is { } closureBody)
        {
            if (closureBody is not CallableBindingRecipe.Template)
            {
                errors.Add(
                    $"{context} closure body must be a callable-template recipe.");
            }
            VerifyCallableRecipe(
                closureBody,
                template.Parameters,
                scope,
                $"{context} closure body",
                dispatchRecipe: false,
                image,
                types,
                uses,
                errors);
            if (closureBody is CallableBindingRecipe.Template open)
            {
                VerifyClosureTemplateRecipe(
                    template,
                    open,
                    context,
                    image,
                    callableTemplates,
                    errors);
            }
        }
    }

    private static void VerifyClosureTemplateRecipe(
        TypeTemplateDefinition.Class environment,
        CallableBindingRecipe.Template recipe,
        string context,
        ModuleImage image,
        Dictionary<SymbolIdentity, List<TemplateBody>> callableTemplates,
        ImmutableArray<string>.Builder errors)
    {
        if (!IsKnownInstantiation(recipe.Request, image.Instantiations.Count))
            return;
        var request = image.Instantiations[recipe.Request];
        if (request.Template is not TemplateTargetIdentity.Callable callable ||
            callable.Identity is null)
        {
            return;
        }
        if (!IsExactTypeParameterArgumentVector(
                request.TypeArguments,
                environment.Parameters))
        {
            errors.Add(
                $"{context} closure body arguments are not the exact type-owner parameter vector.");
        }
        if (callable.Identity.Owner is not SymbolOwnerIdentity.Namespace namespaceOwner ||
            namespaceOwner.Module != image.Identity ||
            callable.Identity.Kind != SymbolDeclarationKind.FreeFunction ||
            callable.Identity.DeclaredGenericArity != environment.Identity.GenericArity)
        {
            errors.Add(
                $"{context} closure body must target a local free function template with matching arity.");
            return;
        }
        if (!callableTemplates.TryGetValue(callable.Identity, out var matches) ||
            matches.Count != 1)
        {
            return;
        }

        var body = matches[0];
        if (body.Signature.Parameters.IsDefaultOrEmpty ||
            body.Signature.Parameters[0].Type is not ModuleTypeReference.Constructed first ||
            !ModuleTypeIdentityComparer.Instance.Equals(
                first.Definition,
                environment.Identity) ||
            !IsExactFunctionParameterArgumentVector(
                first.Arguments,
                environment.Identity.GenericArity))
        {
            errors.Add(
                $"{context} callable template signature must begin with the closure environment " +
                "constructed over its function-owner parameter vector.");
        }
    }

    private static void VerifyTypeTemplateLayout(
        TypeTemplateLayoutRecipe layout,
        HashSet<GenericParameterDeclaration> scope,
        string context,
        HashSet<ModuleTypeIdentity> types,
        ImmutableArray<string>.Builder errors)
    {
        if (layout is null)
        {
            errors.Add($"{context} layout is missing.");
            return;
        }
        if (layout.HeaderSize != sizeof(uint))
            errors.Add($"{context} layout header must be one VM slot ({sizeof(uint)} bytes).");
        if (layout.MinimumAlignment < sizeof(uint) || !IsPowerOfTwo(layout.MinimumAlignment))
        {
            errors.Add(
                $"{context} layout minimum alignment must be a VM-slot-sized power of two.");
        }
        if (layout.Fields.IsDefault)
        {
            errors.Add($"{context} field table is uninitialized.");
            return;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < layout.Fields.Length; index++)
        {
            ChargeWork();
            var field = layout.Fields[index];
            var fieldContext = $"{context} field {index}";
            if (field is null)
            {
                errors.Add($"{fieldContext} is missing.");
                continue;
            }
            if (field.Ordinal != (uint)index)
            {
                errors.Add(
                    $"{fieldContext} has ordinal {field.Ordinal}; expected contiguous ordinal {index}.");
            }
            if (string.IsNullOrWhiteSpace(field.Name))
            {
                errors.Add($"{fieldContext} has no name.");
            }
            else if (!names.Add(field.Name))
            {
                errors.Add($"{fieldContext} duplicates field name '{field.Name}'.");
            }
            if (!Enum.IsDefined(field.Storage))
                errors.Add($"{fieldContext} storage kind is invalid.");
            else if (field.Storage == CompilerValueKind.Address)
                errors.Add($"{fieldContext} cannot use Address storage in a class layout.");
            if (field.Type is ModuleTypeReference.GenericParameter &&
                field.Storage != CompilerValueKind.Handle)
            {
                errors.Add($"{fieldContext} generic parameter storage must be Handle.");
            }
            VerifyTypeReference(field.Type, types, scope, $"{fieldContext} type", 0, errors);
        }
    }

    private static void VerifyClassTemplateMethods(
        TypeTemplateDefinition.Class template,
        HashSet<GenericParameterDeclaration> typeScope,
        string context,
        ModuleImage image,
        HashSet<ModuleTypeIdentity> types,
        Dictionary<SymbolIdentity, List<TemplateBody>> callableTemplates,
        ImmutableArray<string>.Builder errors)
    {
        if (template.Methods.IsDefault)
        {
            errors.Add($"{context} method table is uninitialized.");
            return;
        }
        var identities = new HashSet<SymbolIdentity>();
        for (var index = 0; index < template.Methods.Length; index++)
        {
            ChargeWork();
            var method = template.Methods[index];
            var methodContext = $"{context} method {index}";
            if (method is null)
            {
                errors.Add($"{methodContext} is missing.");
                continue;
            }
            VerifyCurrentSymbol(method.Identity, image.Identity, types, methodContext, errors);
            if (method.Identity is null)
                continue;
            if (method.Identity.Kind is not (SymbolDeclarationKind.InstanceMethod or
                SymbolDeclarationKind.Constructor))
            {
                errors.Add($"{methodContext} must be an instance method or constructor.");
            }
            if (method.Identity.Owner is not SymbolOwnerIdentity.Type owner ||
                !ModuleTypeIdentityComparer.Instance.Equals(owner.Definition, template.Identity))
            {
                errors.Add($"{methodContext} owner does not match its class template.");
            }
            if (!identities.Add(method.Identity))
                errors.Add($"{methodContext} duplicates an earlier method identity.");

            var methodScope = VerifyGenericParameters(
                method.Parameters,
                template.Identity.GenericArity,
                method.Identity.DeclaredGenericArity,
                methodContext,
                errors);
            methodScope.UnionWith(typeScope);
            VerifySignature(method.Signature, types, methodScope, $"{methodContext} signature", errors);

            if (method.Body is not TypeTemplateMethodBody.Template body || body.Definition is null)
            {
                errors.Add($"{methodContext} has no callable-template body definition.");
                continue;
            }
            if (body.Definition != method.Identity)
                errors.Add($"{methodContext} identity does not match its body definition.");
            if (!callableTemplates.TryGetValue(body.Definition, out var matches) || matches.Count != 1)
            {
                errors.Add(
                    $"{methodContext} body definition must resolve to exactly one callable template.");
                continue;
            }
            var implementation = matches[0];
            if (implementation.Identity != method.Identity)
                errors.Add($"{methodContext} callable-template identity is cross-wired.");
            if (!RuntimeSignaturesEqual(implementation.Signature, method.Signature))
                errors.Add($"{methodContext} signature does not match its callable template.");
            if (!GenericParameterArraysEqual(implementation.Parameters, method.Parameters))
            {
                errors.Add(
                    $"{methodContext} generic parameter vector does not match its callable template.");
            }
        }
    }

    private static void VerifyInterfaceTypeTemplate(
        TypeTemplateDefinition.Interface template,
        HashSet<GenericParameterDeclaration> scope,
        string context,
        ModuleImage image,
        HashSet<ModuleTypeIdentity> types,
        Dictionary<ModuleTypeIdentity, TypeTemplateDefinition> typeTemplates,
        ImmutableArray<string>.Builder errors)
    {
        if (template.BaseInterfaces.IsDefault)
        {
            errors.Add($"{context} base-interface table is uninitialized.");
        }
        else
        {
            var bases = new List<ModuleTypeReference>();
            for (var index = 0; index < template.BaseInterfaces.Length; index++)
            {
                ChargeWork();
                var baseInterface = template.BaseInterfaces[index];
                var baseContext = $"{context} base interface {index}";
                VerifyTypeReference(baseInterface, types, scope, baseContext, 0, errors);
                VerifyKnownInterfaceReference(baseInterface, typeTemplates, baseContext, errors);
                if (bases.Any(existing => TypeReferencesEqual(existing, baseInterface, 0)))
                    errors.Add($"{baseContext} duplicates an earlier base interface.");
                else
                    bases.Add(baseInterface);
            }
        }

        if (template.Members.IsDefault)
        {
            errors.Add($"{context} member table is uninitialized.");
            return;
        }
        var identities = new HashSet<SymbolIdentity>();
        for (var index = 0; index < template.Members.Length; index++)
        {
            ChargeWork();
            var member = template.Members[index];
            var memberContext = $"{context} member {index}";
            if (member is null)
            {
                errors.Add($"{memberContext} is missing.");
                continue;
            }
            VerifyCurrentSymbol(member.Identity, image.Identity, types, memberContext, errors);
            if (member.Identity is null)
                continue;
            if (member.Identity.Kind != SymbolDeclarationKind.InstanceMethod)
                errors.Add($"{memberContext} must be an instance method.");
            if (member.Identity.DeclaredGenericArity != 0)
                errors.Add($"{memberContext} cannot declare function-owned generic parameters.");
            if (member.Identity.Owner is not SymbolOwnerIdentity.Type owner ||
                !ModuleTypeIdentityComparer.Instance.Equals(owner.Definition, template.Identity))
            {
                errors.Add($"{memberContext} owner does not match its interface template.");
            }
            if (!identities.Add(member.Identity))
                errors.Add($"{memberContext} duplicates an earlier member identity.");
            var memberScope = VerifyGenericParameters(
                member.Parameters,
                template.Identity.GenericArity,
                functionArity: 0,
                memberContext,
                errors);
            memberScope.UnionWith(scope);
            VerifySignature(member.Signature, types, memberScope, $"{memberContext} signature", errors);
            if (member.Slot != (uint)index)
            {
                errors.Add(
                    $"{memberContext} has slot {member.Slot}; expected contiguous slot {index}.");
            }
        }
    }

    private static void VerifyCallableRecipe(
        CallableBindingRecipe recipe,
        ImmutableArray<GenericParameterDeclaration> typeParameters,
        HashSet<GenericParameterDeclaration> scope,
        string context,
        bool dispatchRecipe,
        ModuleImage image,
        HashSet<ModuleTypeIdentity> types,
        InstantiationUse[] uses,
        ImmutableArray<string>.Builder errors)
    {
        switch (recipe)
        {
            case CallableBindingRecipe.Closed closed:
            {
                VerifySymbol(closed.Function, types, $"{context} callable", errors);
                if (closed.Function is null)
                    return;
                if (!IsCallable(closed.Function.Kind))
                    errors.Add($"{context} closed recipe target is not callable.");
                if (!TryGetTotalTemplateArity(closed.Function, out var arity) || arity != 0)
                    errors.Add($"{context} closed recipe target has non-zero template arity.");
                var matches = CountClosedCallableDefinitions(image, closed.Function);
                if (matches != 1)
                {
                    errors.Add(
                        $"{context} closed recipe must resolve to exactly one callable definition.");
                }
                break;
            }
            case CallableBindingRecipe.Template open:
            {
                AddInstantiationUse(
                    open.Request,
                    scope,
                    context,
                    image,
                    uses,
                    errors);
                if (!IsKnownInstantiation(open.Request, image.Instantiations.Count))
                    return;
                var request = image.Instantiations[open.Request];
                if (request.Template is not TemplateTargetIdentity.Callable callable)
                {
                    errors.Add($"{context} template recipe does not target a callable.");
                    return;
                }
                if (dispatchRecipe)
                {
                    if (callable.Identity.DeclaredGenericArity != 0)
                    {
                        errors.Add(
                            $"{context} dispatch recipe targets function-owned generic parameters.");
                    }
                    if (!IsExactTypeParameterArgumentVector(
                            request.TypeArguments,
                            typeParameters))
                    {
                        errors.Add(
                            $"{context} dispatch recipe arguments are not the exact type-owner " +
                            "parameter vector.");
                    }
                }
                break;
            }
            case CallableBindingRecipe.Inherited:
                // Only a class template's vtable and interface dispatch;
                // VerifyClassTemplateBaseContract checks
                // that the base declares the slot.
                if (!dispatchRecipe)
                    errors.Add($"{context} Inherited recipe is valid only in a class template's dispatch.");
                break;
            case null:
                errors.Add($"{context} callable recipe is missing.");
                break;
            default:
                errors.Add($"{context} has an unknown callable recipe kind.");
                break;
        }
    }

    private static int CountClosedCallableDefinitions(ModuleImage image, SymbolIdentity identity)
    {
        if (!TryGetOwnerModule(identity, out var module))
            return 0;
        if (module == image.Identity)
        {
            return image.Functions.Count(function =>
                function is not null && function.Identity == identity);
        }
        return image.Imports.Count(import =>
            import is ModuleImport.Callable callable && callable.TargetIdentity == identity);
    }

    private static void CollectBodyInstantiationUses(
        FunctionBodyImage body,
        HashSet<GenericParameterDeclaration> scope,
        string context,
        ModuleImage image,
        InstantiationUse[] uses,
        ImmutableArray<string>.Builder errors)
    {
        if (body is null)
            return;
        if (!body.Patches.IsDefault)
        {
            for (var index = 0; index < body.Patches.Length; index++)
            {
                ChargeWork();
                if (body.Patches[index] is BodyPatchSite.CallTemplate call)
                {
                    AddInstantiationUse(
                        call.Request,
                        scope,
                        $"{context} call-template patch {index}",
                        image,
                        uses,
                        errors);
                }
                else if (body.Patches[index] is BodyPatchSite.VirtualTemplate virtualCall)
                {
                    AddInstantiationUse(
                        virtualCall.Request,
                        scope,
                        $"{context} virtual-template patch {index}",
                        image,
                        uses,
                        errors);
                }
            }
        }
        if (!body.Relocations.IsDefault)
        {
            for (var index = 0; index < body.Relocations.Length; index++)
            {
                ChargeWork();
                if (body.Relocations[index] is BodyRelocationSite.CallableIndex
                    {
                        Callable: CallableBindingRecipe.Inherited
                    })
                {
                    errors.Add(
                        $"{context} callable relocation {index} cannot bind an Inherited recipe.");
                }
                if (body.Relocations[index] is BodyRelocationSite.CallableIndex
                    {
                        Callable: CallableBindingRecipe.Template open
                    })
                {
                    AddInstantiationUse(
                        open.Request,
                        scope,
                        $"{context} callable relocation {index}",
                        image,
                        uses,
                        errors);
                }
            }
        }
    }

    private static void AddInstantiationUse(
        InstantiationRequestId request,
        HashSet<GenericParameterDeclaration> scope,
        string context,
        ModuleImage image,
        InstantiationUse[] uses,
        ImmutableArray<string>.Builder errors)
    {
        if (!IsKnownInstantiation(request, image.Instantiations.Count))
        {
            errors.Add($"{context} request {request.Value} is out of range.");
            return;
        }
        var use = uses[request.Value - 1];
        use.Scopes.Add(new HashSet<GenericParameterDeclaration>(scope));
        use.CallableContexts.Add(context);
    }

    private static bool IsKnownInstantiation(InstantiationRequestId request, int count) =>
        request.IsValid && request.Value <= count;

    private static bool IsExactTypeParameterArgumentVector(
        ImmutableArray<ModuleTypeReference> arguments,
        ImmutableArray<GenericParameterDeclaration> parameters)
    {
        if (arguments.IsDefault || parameters.IsDefault || arguments.Length != parameters.Length)
            return false;
        for (var index = 0; index < arguments.Length; index++)
        {
            ChargeWork();
            if (parameters[index] != new GenericParameterDeclaration(
                    GenericParameterOwnerKind.Type,
                    (uint)index) ||
                arguments[index] is not ModuleTypeReference.GenericParameter
                {
                    OwnerKind: GenericParameterOwnerKind.Type,
                    Ordinal: var ordinal
                } ||
                ordinal != (uint)index)
            {
                return false;
            }
        }
        return true;
    }

    private static bool IsExactFunctionParameterArgumentVector(
        ImmutableArray<ModuleTypeReference> arguments,
        uint arity)
    {
        if (arguments.IsDefault || (uint)arguments.Length != arity)
            return false;
        for (var index = 0; index < arguments.Length; index++)
        {
            ChargeWork();
            if (arguments[index] is not ModuleTypeReference.GenericParameter
                {
                    OwnerKind: GenericParameterOwnerKind.Function,
                    Ordinal: var ordinal
                } ||
                ordinal != (uint)index)
            {
                return false;
            }
        }
        return true;
    }

    // A class base (VM-GEN-010(1)): Object, a closed non-generic class,
    // or a class type constructed over a class type template, closed or over
    // the template's parameters. A local definition must be a class template
    // that is neither a capture cell nor a closure environment; an imported
    // one is checked by the loader against its provider's template.
    private static bool IsLegalClassTemplateBase(
        ModuleTypeReference reference,
        ModuleImage image,
        Dictionary<ModuleTypeIdentity, TypeTemplateDefinition> typeTemplates)
    {
        switch (reference)
        {
            case ModuleTypeReference.Closed
            {
                Type.Identity: ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Object }
            }:
            case ModuleTypeReference.Closed
            {
                Type.Identity: ModuleTypeIdentity.Nominal { GenericArity: 0 }
            }:
                return true;
        }
        if (!TryGetConstructedBase(reference, out var definition, out var arguments) ||
            arguments.Length != (int)definition.GenericArity || definition.GenericArity == 0)
        {
            return false;
        }
        if (typeTemplates.TryGetValue(definition, out var local))
            return local is TypeTemplateDefinition.Class { IsCell: false, ClosureBody: null };
        return definition.Module != image.Identity;
    }

    // A base constructed over a class type template: its definition and its
    // arguments, as recipes in the derived template's parameter space.
    private static bool TryGetConstructedBase(
        ModuleTypeReference reference,
        out ModuleTypeIdentity.Nominal definition,
        out ImmutableArray<ModuleTypeReference> arguments)
    {
        switch (reference)
        {
            case ModuleTypeReference.Constructed { Definition: ModuleTypeIdentity.Nominal nominal } open when
                !open.Arguments.IsDefault:
                definition = nominal;
                arguments = open.Arguments;
                return true;
            case ModuleTypeReference.Closed
            {
                Type.Identity: ModuleTypeIdentity.Constructed { Definition: ModuleTypeIdentity.Nominal nominal } closed
            } when !closed.Arguments.IsDefault:
                definition = nominal;
                arguments = [.. closed.Arguments.Select(static argument => (ModuleTypeReference)new ModuleTypeReference.Closed(argument))];
                return true;
            default:
                definition = null!;
                arguments = default;
                return false;
        }
    }

    // The loader's D2.5 to D2.7 rules, mirrored where the base is local
    // (VM-GEN-010(5) to (7)): an Inherited recipe needs a
    // base slot, every slot the base declares keeps the base's signature at
    // the base's arguments, and a template over a constructed base repeats
    // its base's interfaces. A base in another module is checked at load.
    private static void VerifyClassTemplateBaseContract(
        TypeTemplateDefinition.Class template,
        string context,
        ModuleImage image,
        Dictionary<ModuleTypeIdentity, TypeTemplateDefinition> typeTemplates,
        ImmutableArray<string>.Builder errors)
    {
        if (template.VTable.IsDefault || template.InterfaceDispatch.IsDefault)
            return;
        var baseSignatures = (ImmutableArray<FunctionSignature>?)null;
        var baseInterfaces = (ImmutableArray<ModuleTypeReference>?)null;
        var hasBase = template.BaseType is not null and not ModuleTypeReference.Closed
        {
            Type.Identity: ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Object }
        };
        if (template.BaseType is { } baseType &&
            TryGetConstructedBase(baseType, out var definition, out var arguments))
        {
            if (typeTemplates.TryGetValue(definition, out var local) &&
                local is TypeTemplateDefinition.Class baseTemplate &&
                !baseTemplate.VTable.IsDefault && !baseTemplate.Interfaces.IsDefault)
            {
                var signatures = ImmutableArray.CreateBuilder<FunctionSignature>(baseTemplate.VTable.Length);
                foreach (var entry in baseTemplate.VTable)
                {
                    ChargeWork();
                    if (entry?.Signature is null ||
                        !TrySubstituteTypeParameters(entry.Signature, arguments, out var substituted))
                    {
                        return;
                    }
                    signatures.Add(substituted);
                }
                baseSignatures = signatures.MoveToImmutable();
                var interfaces = ImmutableArray.CreateBuilder<ModuleTypeReference>(baseTemplate.Interfaces.Length);
                foreach (var @interface in baseTemplate.Interfaces)
                {
                    ChargeWork();
                    if (@interface is null || !TrySubstituteTypeParameters(@interface, arguments, 0, out var substituted))
                        return;
                    interfaces.Add(substituted);
                }
                baseInterfaces = interfaces.MoveToImmutable();
            }
        }
        else if (template.BaseType is ModuleTypeReference.Closed
                 {
                     Type.Identity: ModuleTypeIdentity.Nominal { GenericArity: 0 } closedBase
                 } &&
                 closedBase.Module == image.Identity &&
                 FindTypeId(image.Types, closedBase) is { } baseTypeId &&
                 image.DispatchTables.TryGetValue(baseTypeId, out var baseDispatch) &&
                 baseDispatch is not null && !baseDispatch.VTableSignatures.IsDefault)
        {
            // Note 14, item 30: a closed base's slots keep their signatures too.
            baseSignatures = baseDispatch.VTableSignatures;
        }

        if (baseSignatures is { } inheritedSlots)
        {
            if (template.VTable.Length < inheritedSlots.Length)
            {
                errors.Add($"{context} has fewer vtable slots than its base.");
            }
            for (var slot = 0; slot < Math.Min(inheritedSlots.Length, template.VTable.Length); slot++)
            {
                ChargeWork();
                if (template.VTable[slot]?.Signature is { } signature &&
                    !RuntimeSignaturesEqual(signature, inheritedSlots[slot]))
                {
                    errors.Add($"{context} vtable entry {slot} signature does not match its base slot.");
                }
            }
        }
        for (var slot = 0; slot < template.VTable.Length; slot++)
        {
            ChargeWork();
            if (template.VTable[slot]?.Implementation is not CallableBindingRecipe.Inherited)
                continue;
            if (!hasBase || baseSignatures is { } known && slot >= known.Length)
                errors.Add($"{context} vtable entry {slot} is Inherited, but its base declares no such slot.");
        }

        if (baseInterfaces is { } repeated)
        {
            foreach (var @interface in repeated)
            {
                ChargeWork();
                if (!template.Interfaces.Any(candidate => candidate is not null &&
                        TypeReferencesEqual(CanonicalClosed(candidate), @interface, 0)))
                {
                    errors.Add($"{context} does not repeat its base's interface.");
                    break;
                }
            }
        }
        for (var index = 0; index < template.InterfaceDispatch.Length; index++)
        {
            ChargeWork();
            var dispatch = template.InterfaceDispatch[index];
            if (dispatch is null || dispatch.MethodsBySlot.IsDefault ||
                !dispatch.MethodsBySlot.Any(static recipe => recipe is CallableBindingRecipe.Inherited))
            {
                continue;
            }
            if (!hasBase || baseInterfaces is { } listed && dispatch.Interface is not null &&
                !listed.Any(candidate => TypeReferencesEqual(candidate, CanonicalClosed(dispatch.Interface), 0)))
            {
                errors.Add(
                    $"{context} interface dispatch {index} has an Inherited slot, but its base does not list the interface.");
            }
        }
    }

    private static void VerifyKnownInterfaceReference(
        ModuleTypeReference reference,
        Dictionary<ModuleTypeIdentity, TypeTemplateDefinition> typeTemplates,
        string context,
        ImmutableArray<string>.Builder errors)
    {
        if (TryResolveTypeTemplate(reference, typeTemplates, out var definition) &&
            definition is not TypeTemplateDefinition.Interface)
        {
            errors.Add($"{context} resolves to a class template, not an interface template.");
        }
    }

    private static bool TryResolveTypeTemplate(
        ModuleTypeReference reference,
        Dictionary<ModuleTypeIdentity, TypeTemplateDefinition> typeTemplates,
        out TypeTemplateDefinition definition)
    {
        ModuleTypeIdentity? identity = reference switch
        {
            ModuleTypeReference.Closed closed => closed.Type.Identity switch
            {
                ModuleTypeIdentity.Constructed constructed => constructed.Definition,
                var value => value
            },
            ModuleTypeReference.Constructed constructed => constructed.Definition,
            _ => null
        };
        if (identity is not null && typeTemplates.TryGetValue(identity, out var match))
        {
            definition = match;
            return true;
        }
        definition = null!;
        return false;
    }

    private static bool GenericParameterArraysEqual(
        ImmutableArray<GenericParameterDeclaration> left,
        ImmutableArray<GenericParameterDeclaration> right) =>
        !left.IsDefault && !right.IsDefault && left.AsSpan().SequenceEqual(right.AsSpan());

    private static HashSet<GenericParameterDeclaration> ScopeOf(
        ImmutableArray<GenericParameterDeclaration> parameters) =>
        parameters.IsDefault ? [] : new HashSet<GenericParameterDeclaration>(parameters);

    private sealed class InstantiationUse
    {
        internal List<HashSet<GenericParameterDeclaration>> Scopes { get; } = [];
        internal List<string> CallableContexts { get; } = [];
        internal bool IsRoot { get; set; }
    }

    private static void VerifyInstantiationRequests(
        ModuleImage image,
        HashSet<ModuleTypeIdentity> types,
        Dictionary<ModuleTypeIdentity, TypeTemplateDefinition> typeTemplates,
        Dictionary<SymbolIdentity, List<TemplateBody>> callableTemplates,
        InstantiationUse[] uses,
        ImmutableArray<string>.Builder errors)
    {
        var requests = new Dictionary<InstantiationRequest, int>(new InstantiationComparer());
        for (var index = 0; index < image.Instantiations.Values.Length; index++)
        {
            ChargeWork();
            var request = image.Instantiations.Values[index];
            var context = $"Instantiation request {index}";
            if (request is null)
            {
                errors.Add($"{context} is missing.");
                continue;
            }
            if (requests.TryGetValue(request, out var earlier))
                errors.Add($"{context} structurally duplicates request {earlier}.");
            else requests.Add(request, index);

            uint? targetArity = null;
            switch (request.Template)
            {
                case TemplateTargetIdentity.Callable callable:
                    VerifySymbol(callable.Identity, types, $"{context} target", errors);
                    if (callable.Identity is null)
                        break;
                    if (!IsCallable(callable.Identity.Kind))
                        errors.Add($"{context} target is not callable.");
                    if (!TryGetTotalTemplateArity(callable.Identity, out var callableArity))
                    {
                        errors.Add($"{context} callable target arity overflows.");
                    }
                    else
                    {
                        targetArity = callableArity;
                        if (callableArity == 0)
                            errors.Add($"{context} callable target has zero template arity.");
                    }
                    if (callable.Identity.Kind == SymbolDeclarationKind.StaticMethod &&
                        targetArity != 0)
                    {
                        errors.Add(
                            $"{context} targets a static method with non-zero template arity.");
                    }
                    VerifyCallableInstantiationTarget(
                        callable.Identity,
                        context,
                        image,
                        callableTemplates,
                        errors);
                    break;
                case TemplateTargetIdentity.Type type:
                    VerifyTypeIdentity(type.Identity, types, $"{context} target", errors);
                    if (type.Identity is null)
                        break;
                    targetArity = type.Identity.GenericArity;
                    if (targetArity == 0)
                        errors.Add($"{context} type target has zero generic arity.");
                    VerifyTypeInstantiationTarget(
                        type.Identity,
                        context,
                        image,
                        typeTemplates,
                        errors);
                    foreach (var callableContext in uses[index].CallableContexts)
                    {
                        ChargeWork();
                        errors.Add(
                            $"{callableContext} uses type-target {context.ToLowerInvariant()} " +
                            "as a callable recipe.");
                    }
                    break;
                case null:
                    errors.Add($"{context} target is missing.");
                    break;
                default:
                    errors.Add($"{context} has an unknown target kind.");
                    break;
            }

            if (request.TypeArguments.IsDefault)
            {
                errors.Add($"{context} argument vector is uninitialized.");
                continue;
            }
            if (targetArity is { } arity && (uint)request.TypeArguments.Length != arity)
            {
                errors.Add(
                    $"{context} has {request.TypeArguments.Length} arguments; target arity is {arity}.");
            }

            var allowedScope = IntersectScopes(uses[index].Scopes);
            for (var argument = 0; argument < request.TypeArguments.Length; argument++)
            {
                ChargeWork();
                var value = request.TypeArguments[argument];
                VerifyTypeReference(
                    value,
                    types,
                    allowedScope,
                    $"{context} argument {argument}",
                    0,
                    errors);
                if (uses[index].IsRoot && ContainsGenericParameter(value, 0))
                    errors.Add($"{context} argument {argument} is open but the request is a root.");
            }
        }
    }

    private static void VerifyCallableInstantiationTarget(
        SymbolIdentity identity,
        string context,
        ModuleImage image,
        Dictionary<SymbolIdentity, List<TemplateBody>> callableTemplates,
        ImmutableArray<string>.Builder errors)
    {
        if (!TryGetOwnerModule(identity, out var module))
            return;
        ChargeWork(image.Imports.Length);
        var matches = module == image.Identity
            ? callableTemplates.TryGetValue(identity, out var local) ? local.Count : 0
            : image.Imports.Count(import =>
                import is ModuleImport.Callable callable && callable.TargetIdentity == identity);
        if (matches != 1)
        {
            errors.Add(
                $"{context} target must resolve to exactly one callable template contract.");
        }
    }

    private static void VerifyTypeInstantiationTarget(
        ModuleTypeIdentity.Nominal identity,
        string context,
        ModuleImage image,
        Dictionary<ModuleTypeIdentity, TypeTemplateDefinition> typeTemplates,
        ImmutableArray<string>.Builder errors)
    {
        ChargeWork(image.Imports.Length);
        int matches;
        if (identity.Module == image.Identity)
        {
            matches = typeTemplates.ContainsKey(identity) ? 1 : 0;
        }
        else
        {
            matches = image.Imports.Count(import =>
                import is ModuleImport.Type type &&
                ModuleTypeIdentityComparer.Instance.Equals(type.ExpectedIdentity, identity));
        }
        if (matches != 1)
        {
            errors.Add(
                $"{context} target must resolve to exactly one type-template contract.");
        }
    }

    private static HashSet<GenericParameterDeclaration> IntersectScopes(
        List<HashSet<GenericParameterDeclaration>> scopes)
    {
        if (scopes.Count == 0)
            return [];
        var result = new HashSet<GenericParameterDeclaration>(scopes[0]);
        for (var index = 1; index < scopes.Count; index++)
            result.IntersectWith(scopes[index]);
        return result;
    }

    private sealed class InstantiationComparer : IEqualityComparer<InstantiationRequest>
    {
        private readonly Dictionary<ModuleTypeReference, int> hashes = new(ReferenceEqualityComparer.Instance);
        public bool Equals(InstantiationRequest? left, InstantiationRequest? right)
        {
            ChargeWork();
            return ReferenceEquals(left, right) || left is not null && right is not null && InstantiationRequestsEqual(left, right);
        }
        public int GetHashCode(InstantiationRequest request)
        {
            var hash = new HashCode();
            switch (request.Template)
            {
                case TemplateTargetIdentity.Type type:
                    hash.Add(0);
                    if (type.Identity is not null) hash.Add(ModuleTypeIdentityComparer.Instance.GetHashCode(type.Identity));
                    break;
                case TemplateTargetIdentity.Callable callable:
                    hash.Add(1);
                    hash.Add(callable.Identity);
                    break;
            }
            if (!request.TypeArguments.IsDefault)
                foreach (var argument in request.TypeArguments) hash.Add(HashReference(argument, 0));
            return hash.ToHashCode();
        }
        private int HashReference(ModuleTypeReference? type, int depth)
        {
            ChargeWork();
            if (type is null) return 0;
            if (depth > 128)
                throw new Caldril.Core.ResourceLimitException("Instantiation type-reference depth budget exceeds 128.");
            if (hashes.TryGetValue(type, out var cached)) return cached;
            var hash = new HashCode();
            switch (type)
            {
                case ModuleTypeReference.Closed closed:
                    hash.Add(0);
                    if (closed.Type.Identity is not null) hash.Add(ModuleTypeIdentityComparer.Instance.GetHashCode(closed.Type.Identity));
                    hash.Add(closed.Type.Nullability);
                    break;
                case ModuleTypeReference.GenericParameter parameter:
                    hash.Add(1); hash.Add(parameter.OwnerKind); hash.Add(parameter.Ordinal); hash.Add(parameter.Nullability);
                    break;
                case ModuleTypeReference.Constructed constructed:
                    hash.Add(2); hash.Add(constructed.Nullability);
                    if (constructed.Definition is not null) hash.Add(ModuleTypeIdentityComparer.Instance.GetHashCode(constructed.Definition));
                    if (!constructed.Arguments.IsDefault)
                        foreach (var argument in constructed.Arguments) hash.Add(HashReference(argument, depth + 1));
                    break;
                case ModuleTypeReference.Array array:
                    hash.Add(3); hash.Add(array.Nullability); hash.Add(HashReference(array.Element, depth + 1));
                    break;
                case ModuleTypeReference.Function function:
                    hash.Add(4); hash.Add(function.Nullability); hash.Add(HashReference(function.ReturnType, depth + 1));
                    if (!function.Parameters.IsDefault)
                        foreach (var parameter in function.Parameters)
                        {
                            if (parameter is null) { hash.Add(-1); continue; }
                            hash.Add(parameter.Passing); hash.Add(parameter.Mutability);
                            hash.Add(HashReference(parameter.Type, depth + 1));
                        }
                    break;
            }
            var result = hash.ToHashCode();
            hashes.Add(type, result);
            return result;
        }
    }

    private static bool InstantiationRequestsEqual(
        InstantiationRequest left,
        InstantiationRequest right) =>
        TemplateTargetsEqual(left.Template, right.Template) &&
        TypeReferenceArraysEqual(left.TypeArguments, right.TypeArguments, 0);

    private static bool TemplateTargetsEqual(
        TemplateTargetIdentity left,
        TemplateTargetIdentity right) => (left, right) switch
    {
        (TemplateTargetIdentity.Callable a, TemplateTargetIdentity.Callable b) =>
            a.Identity == b.Identity,
        (TemplateTargetIdentity.Type a, TemplateTargetIdentity.Type b) =>
            ModuleTypeIdentityComparer.Instance.Equals(a.Identity, b.Identity),
        _ => false
    };

    private static bool ContainsGenericParameter(ModuleTypeReference reference, int depth)
    {
        ChargeWork();
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        if (reference is null || depth > 512)
            return false;
        return reference switch
        {
            ModuleTypeReference.GenericParameter => true,
            ModuleTypeReference.Constructed constructed =>
                !constructed.Arguments.IsDefault && constructed.Arguments.Any(argument =>
                    ContainsGenericParameter(argument, depth + 1)),
            ModuleTypeReference.Array array => ContainsGenericParameter(array.Element, depth + 1),
            ModuleTypeReference.Function function =>
                ContainsGenericParameter(function.ReturnType, depth + 1) ||
                (!function.Parameters.IsDefault && function.Parameters.Any(parameter =>
                    parameter is not null &&
                    ContainsGenericParameter(parameter.Type, depth + 1))),
            _ => false
        };
    }

    private static Dictionary<ModuleTypeIdentity, TypeTemplateDefinition> VerifyTypeTemplates(
        ModuleImage image,
        HashSet<ModuleTypeIdentity> types,
        Dictionary<SymbolIdentity, List<TemplateBody>> callableTemplates,
        InstantiationUse[] uses,
        ImmutableArray<string>.Builder errors)
    {
        var definitions = new Dictionary<ModuleTypeIdentity, TypeTemplateDefinition>(
            ModuleTypeIdentityComparer.Instance);
        var scopes = new HashSet<GenericParameterDeclaration>[image.TypeTemplates.Length];
        for (var index = 0; index < image.TypeTemplates.Length; index++)
        {
            ChargeWork();
            var template = image.TypeTemplates[index];
            if (template is null)
            {
                errors.Add($"Type template {index} is missing.");
                scopes[index] = [];
                continue;
            }
            var context = $"Type template {index}";
            if (template.Identity is null)
            {
                errors.Add($"{context} identity is missing.");
                scopes[index] = [];
                continue;
            }
            VerifyTypeIdentity(template.Identity, types, $"{context} identity", errors);
            if (template.Identity.Module != image.Identity)
                errors.Add($"{context} identity belongs to a different module.");
            if (string.IsNullOrWhiteSpace(template.Identity.Name))
                errors.Add($"{context} identity has no name.");
            if (template.Identity.GenericArity == 0)
                errors.Add($"{context} identity has zero generic arity.");
            scopes[index] = VerifyGenericParameters(
                template.Parameters,
                template.Identity.GenericArity,
                functionArity: 0,
                context,
                errors);
            if (!definitions.TryAdd(template.Identity, template))
                errors.Add($"{context} duplicates an earlier type-template identity.");
        }

        for (var index = 0; index < image.TypeTemplates.Length; index++)
        {
            ChargeWork();
            var template = image.TypeTemplates[index];
            if (template is null || template.Identity is null)
                continue;
            var context = $"Type template {index}";
            switch (template)
            {
                case TypeTemplateDefinition.Class @class:
                    VerifyClassTypeTemplate(
                        @class,
                        scopes[index],
                        context,
                        image,
                        types,
                        definitions,
                        callableTemplates,
                        uses,
                        errors);
                    break;
                case TypeTemplateDefinition.Interface @interface:
                    VerifyInterfaceTypeTemplate(
                        @interface,
                        scopes[index],
                        context,
                        image,
                        types,
                        definitions,
                        errors);
                    break;
                default:
                    errors.Add($"{context} has an unknown definition kind.");
                    break;
            }
        }
        return definitions;
    }

    private static void VerifyClosures(
        ModuleImage image,
        HashSet<ModuleTypeIdentity> types,
        ImmutableArray<string>.Builder errors)
    {
        var environments = new HashSet<ModuleTypeId>();
        for (var index = 0; index < image.Closures.Length; index++)
        {
            ChargeWork();
            var closure = image.Closures[index];
            if (closure is null)
                continue;

            var context = $"Closure {index}";
            if (!environments.Add(closure.EnvironmentType))
            {
                errors.Add(
                    $"{context} duplicates environment type {closure.EnvironmentType.Value}.");
            }

            var environmentIsKnown = IsKnownType(closure.EnvironmentType, image.Types.Count);
            if (!environmentIsKnown)
            {
                errors.Add(
                    $"{context} environment type {closure.EnvironmentType.Value} is out of range.");
            }
            else if (!image.TypeLayouts.TryGetValue(closure.EnvironmentType, out var layout) ||
                layout is null)
            {
                errors.Add(
                    $"{context} environment type {closure.EnvironmentType.Value} has no type layout.");
            }
            else if (layout.Kind != ModuleLayoutKind.HeapObject)
            {
                errors.Add(
                    $"{context} environment type {closure.EnvironmentType.Value} must use a " +
                    $"HeapObject layout, not {layout.Kind}.");
            }

            if (closure.Body.Value >= (uint)image.Functions.Length)
            {
                errors.Add(
                    $"{context} body function index {closure.Body.Value} is out of range.");
                continue;
            }

            var body = image.Functions[checked((int)closure.Body.Value)];
            if (body is null)
                continue;
            if (body.Body.Frame.ArgumentCount == 0)
            {
                errors.Add(
                    $"{context} body function {closure.Body.Value} has no hidden environment argument.");
            }

            if (!environmentIsKnown)
                continue;

            if (body.Signature.Parameters.IsDefaultOrEmpty)
            {
                errors.Add(
                    $"{context} body function {closure.Body.Value} has no first signature " +
                    "parameter for its closed environment type.");
                continue;
            }

            var parameter = body.Signature.Parameters[0];
            if (parameter is null ||
                parameter.Type is not ModuleTypeReference.Closed closed ||
                !ModuleTypeIdentityComparer.Instance.Equals(
                    closed.Type.Identity,
                    image.Types[closure.EnvironmentType]))
            {
                errors.Add(
                    $"{context} body function {closure.Body.Value} first signature parameter " +
                    $"does not name its closed environment type {closure.EnvironmentType.Value}.");
            }

            if (TryBuildClosureFunctionType(body.Signature, out var functionType) &&
                !types.Contains(functionType))
            {
                errors.Add(
                    $"{context} body function {closure.Body.Value} exposed function type is not interned.");
            }
        }
    }

    private static bool TryBuildClosureFunctionType(
        FunctionSignature signature,
        out ModuleTypeIdentity.Function functionType)
    {
        if (signature?.ReturnType is not ModuleTypeReference.Closed returnType ||
            signature.Parameters.IsDefaultOrEmpty)
        {
            functionType = null!;
            return false;
        }

        var parameters = ImmutableArray.CreateBuilder<ClosedModuleParameterType>(
            signature.Parameters.Length - 1);
        for (var index = 1; index < signature.Parameters.Length; index++)
        {
            ChargeWork();
            var parameter = signature.Parameters[index];
            if (parameter?.Type is not ModuleTypeReference.Closed closed)
            {
                functionType = null!;
                return false;
            }
            parameters.Add(new ClosedModuleParameterType(
                closed.Type,
                parameter.Passing,
                parameter.Mutability));
        }

        functionType = new ModuleTypeIdentity.Function(
            returnType.Type,
            parameters.MoveToImmutable());
        return true;
    }

    private static void VerifyTypeLayout(
        ModuleImage image,
        ModuleTypeId type,
        ModuleTypeLayout layout,
        ImmutableArray<string>.Builder errors)
    {
        if (!Enum.IsDefined(layout.Kind))
            errors.Add($"Type layout {type.Value} has an unknown layout kind.");
        if (layout.Alignment == 0 || !IsPowerOfTwo(layout.Alignment))
            errors.Add($"Type layout {type.Value} alignment must be a non-zero power of two.");
        if (layout.Size < layout.HeaderSize)
            errors.Add($"Type layout {type.Value} is smaller than its header.");

        if (layout.Kind == ModuleLayoutKind.Struct)
        {
            if (layout.HeaderSize != 0)
                errors.Add($"Struct layout {type.Value} must not have a heap header.");
            if (layout.Size == 0 || layout.Size % sizeof(uint) != 0)
                errors.Add($"Struct layout {type.Value} size must be a non-zero VM slot multiple.");
            else if (layout.Size / sizeof(uint) > ushort.MaxValue)
                errors.Add($"Struct layout {type.Value} exceeds the VM aggregate slot limit.");
        }
        else if (layout.Kind == ModuleLayoutKind.HeapObject &&
                 (layout.HeaderSize % sizeof(uint) != 0 || layout.Size % sizeof(uint) != 0))
        {
            errors.Add($"Heap layout {type.Value} header and size must use VM slot alignment.");
        }
        else if (layout.Kind == ModuleLayoutKind.Enum)
        {
            if (layout.HeaderSize != 0 ||
                layout.Size != sizeof(uint) ||
                layout.Alignment != sizeof(uint) ||
                !layout.Fields.IsDefaultOrEmpty ||
                !layout.ReferenceOffsets.IsDefaultOrEmpty)
            {
                errors.Add(
                    $"Enum layout {type.Value} must be an exact fieldless i32 layout.");
            }

            if (!type.IsValid ||
                type.Value > image.Types.Count ||
                image.Types[type] is not ModuleTypeIdentity.Nominal
                {
                    Module: var owner,
                    GenericArity: 0
                } ||
                owner != image.Identity)
            {
                errors.Add(
                    $"Enum layout {type.Value} must belong to an owned, arity-zero nominal type.");
            }
        }

        if (layout.Fields.IsDefault)
        {
            errors.Add($"Type layout {type.Value} field table is uninitialized.");
        }
        else
        {
            var ranges = new List<(uint Start, uint End)>();
            // RMOD-SECTIONS-007(7)
            var writes = layout.Access.HasFlag(LayoutAccess.Write);
            if (writes != layout.Fields.Any(static field => field.WritePrefix != 0) || writes && layout.OutputOrder is null)
                errors.Add($"Type layout {type.Value} has inconsistent optional writes.");
            if ((layout.JsonData || layout.DisplayPrefix is not null || layout.OutputOrder is not null && !writes) &&
                !layout.Fields.Any(static f => f.OutputName is not null && !f.LookupOnly))
                errors.Add($"Type layout {type.Value} has no public output fields.");
            bool Auxiliary(int at, bool reference) =>
                (uint)at < layout.Fields.Length && layout.Fields[at] is { OutputName: null, IsCapability: false, Size: 4, Type: { IsValid: true } id } aux &&
                aux.IsReference == reference && aux.Alignment == 4 && id.Value <= image.Types.Count &&
                (reference ? image.Types[id] is ModuleTypeIdentity.Array { Element.Identity: ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.String } }
                           : image.Types[id] is ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Int32 });
            if (layout.OutputOrder is { } order && !Auxiliary(order, true))
                errors.Add($"Type layout {type.Value} has invalid output order.");
            if (layout.Access != LayoutAccess.None &&
                (layout.Kind != ModuleLayoutKind.HeapObject || layout.IsCell || layout.IsRecord ||
                 (byte)layout.Access > 31 || layout.Access.HasFlag(LayoutAccess.ObjectPrototype) && !layout.Access.HasFlag(LayoutAccess.Has)))
                errors.Add($"Type layout {type.Value} has invalid access flags.");
            var outputNames = new HashSet<string>(StringComparer.Ordinal);
            var presenceBits = new HashSet<(int, int)>();
            var nameCount = writes ? layout.Fields.Count(static field => field.OutputName is not null) : 0;
            for (var index = 0; index < layout.Fields.Length; index++)
            {
                ChargeWork();
                var field = layout.Fields[index];
                if (field.LookupOnly && (field.OutputName is null || layout.Access == LayoutAccess.None))
                    errors.Add($"Type layout {type.Value} field {index} has an unexpected lookup name.");
                if (field.OutputPresence is { } presence && (field.OutputName is null || !field.IsReference ||
                    !presenceBits.Add(presence) ||
                    !IsPowerOfTwo(unchecked((uint)presence.Bit)) || !Auxiliary(presence.Field, false)))
                    errors.Add($"Type layout {type.Value} field {index} has invalid presence metadata.");
                if (field.OutputName is { } name && (layout.Kind != ModuleLayoutKind.HeapObject || layout.IsCell || layout.IsRecord ||
                    field.IsCapability || field.Type is null || name.Length == 0 || !outputNames.Add(name)))
                    errors.Add($"Type layout {type.Value} field {index} has invalid output metadata.");
                // spec: RMOD-SECTIONS-007. The write contract is exactly object?.
                if (field.WritePrefix != 0 && (!writes || field.OutputPresence is null ||
                    field.WritePrefix < outputNames.Count || field.WritePrefix > nameCount ||
                    field.Type is not { IsValid: true } fieldType || fieldType.Value > image.Types.Count ||
                    image.Types[fieldType] is not ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Object }))
                    errors.Add($"Type layout {type.Value} field {index} has invalid optional write metadata.");
                if (field.Size == 0)
                    errors.Add($"Type layout {type.Value} field {index} has zero size.");
                if (field.Alignment == 0 || !IsPowerOfTwo(field.Alignment))
                    errors.Add($"Type layout {type.Value} field {index} has invalid alignment.");
                else if (field.Offset % field.Alignment != 0)
                    errors.Add($"Type layout {type.Value} field {index} is misaligned.");
                if (field.Offset < layout.HeaderSize)
                    errors.Add($"Type layout {type.Value} field {index} overlaps its header.");
                if (field.Offset > layout.Size || field.Size > layout.Size - field.Offset)
                {
                    errors.Add($"Type layout {type.Value} field {index} is out of range.");
                }
                else if (field.Size != 0)
                {
                    ranges.Add((field.Offset, field.Offset + field.Size));
                }
            }

            ranges.Sort(static (left, right) => left.Start.CompareTo(right.Start));
            for (var index = 1; index < ranges.Count; index++)
            {
                ChargeWork();
                if (ranges[index].Start < ranges[index - 1].End)
                {
                    errors.Add($"Type layout {type.Value} fields overlap.");
                    break;
                }
            }
        }

        if (layout.ReferenceOffsets.IsDefault)
        {
            errors.Add($"Type layout {type.Value} reference-offset table is uninitialized.");
            return;
        }

        // TS-LIBRARY-011(34), TS-JSON-002(4). Named reads require an owned
        // class with complete, contiguous slots and an agreeing GC map.
        if (!layout.Fields.IsDefault && (layout.Access != LayoutAccess.None || layout.Fields.Any(static field => field.OutputName is not null)))
        {
            if (!type.IsValid || type.Value > image.Types.Count ||
                image.Types[type] is not ModuleTypeIdentity.Nominal { Module: var module, GenericArity: 0 } || module != image.Identity)
                errors.Add($"Output layout {type.Value} must belong to a local class.");
            var next = layout.HeaderSize;
            var reference = 0;
            foreach (var field in layout.Fields)
            {
                ChargeWork();
                if (field.Offset != next || field.Size is not (4 or 8) ||
                    field.IsReference && (field.Size != 4 || reference >= layout.ReferenceOffsets.Length ||
                        layout.ReferenceOffsets[reference++] != next))
                    errors.Add($"Output layout {type.Value} disagrees with its field storage.");
                next += field.Size;
                if (field.OutputName is null)
                    continue;
                if (field.Alignment != 4 || field.Type is not { IsValid: true } id || id.Value > image.Types.Count ||
                    field.IsReference && image.Types[id] is ModuleTypeIdentity.BuiltIn && IsKnownNonReferenceType(image, image.Types[id]) ||
                    !field.IsReference && (field.Size, image.Types[id]) is not
                        ((8, ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Float64 }) or
                         (4, ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Boolean })))
                    errors.Add($"Output layout {type.Value} has invalid output storage.");
            }
            if (reference != layout.ReferenceOffsets.Length || next != layout.Size)
                errors.Add($"Output layout {type.Value} has inconsistent size or reference offsets.");
        }

        uint? previous = null;
        for (var index = 0; index < layout.ReferenceOffsets.Length; index++)
        {
            ChargeWork();
            var offset = layout.ReferenceOffsets[index];
            if (offset < layout.HeaderSize ||
                offset % sizeof(uint) != 0 ||
                layout.Size < sizeof(uint) ||
                offset > layout.Size - sizeof(uint))
            {
                errors.Add($"Type layout {type.Value} reference offset {index} is invalid.");
            }
            if (previous is not null && offset <= previous.Value)
                errors.Add($"Type layout {type.Value} reference offsets must be sorted and unique.");
            previous = offset;
        }
    }

    private static void VerifyEnumLayoutCoverage(
        ModuleImage image,
        ImmutableArray<string>.Builder errors)
    {
        if (!image.Contract.Types.IsDefault)
        {
            for (var index = 0; index < image.Contract.Types.Length; index++)
            {
                ChargeWork();
                var exported = image.Contract.Types[index];
                if (exported?.Descriptor?.Kind != ExportedTypeKind.Enum ||
                    exported.Body is not ExportedTypeBody.Closed closed ||
                    !closed.Type.IsValid ||
                    closed.Type.Value > image.Types.Count)
                {
                    continue;
                }
                if (!image.TypeLayouts.TryGetValue(closed.Type, out var layout) ||
                    layout is null ||
                    layout.Kind != ModuleLayoutKind.Enum)
                {
                    errors.Add(
                        $"Exported enum type {index} has no matching Enum layout.");
                }
            }
        }

        foreach (var (type, layout) in image.TypeLayouts)
        {
            ChargeWork();
            if (layout is null ||
                layout.Kind != ModuleLayoutKind.Enum ||
                !type.IsValid ||
                type.Value > image.Types.Count ||
                image.Types[type] is not ModuleTypeIdentity.Nominal nominal ||
                image.Contract.Types.IsDefault)
            {
                continue;
            }
            var exported = image.Contract.Types.FirstOrDefault(candidate =>
                candidate is not null &&
                ModuleTypeIdentityComparer.Instance.Equals(
                    candidate.Type, nominal));
            if (exported is not null &&
                exported.Descriptor?.Kind != ExportedTypeKind.Enum)
            {
                errors.Add(
                    $"Enum layout {type.Value} conflicts with its exported type descriptor.");
            }
        }
    }

    private static void VerifyDispatchTable(
        ModuleImage image,
        ModuleTypeId key,
        ModuleClassDispatchTable table,
        ImmutableArray<string>.Builder errors)
    {
        var context = $"Dispatch table {key.Value}";
        var types = BuildTypeSet(image.Types, errors);
        if (key != table.ClassType)
        {
            errors.Add(
                $"Dispatch table key {key.Value} does not match class type " +
                $"{table.ClassType.Value}.");
        }
        if (!IsKnownType(table.ClassType, image.Types.Count))
            errors.Add($"{context} class type {table.ClassType.Value} is out of range.");
        if (table.BaseType is { } baseType && !IsKnownType(baseType, image.Types.Count))
            errors.Add($"{context} base type {baseType.Value} is out of range.");
        else if (table.BaseType is { } closedBase && !IsLegalClosedClassBase(image.Types[closedBase]))
        {
            // A closed class's base is a closed class or a closed constructed class
            // type, never a generic definition (VM-GEN-010(9)).
            errors.Add($"{context} has a base that is not a closed class or a closed constructed class type.");
        }
        VerifyClosedClassBaseContract(image, table, context, errors);

        if (table.VTable.IsDefault)
        {
            errors.Add($"{context} vtable is uninitialized.");
        }
        else if (table.VTableSignatures.IsDefault)
        {
            errors.Add($"{context} vtable signature table is uninitialized.");
        }
        else if (table.VTableSignatures.Length != table.VTable.Length)
        {
            errors.Add(
                $"{context} vtable signature count {table.VTableSignatures.Length} does not " +
                $"match method count {table.VTable.Length}.");
        }
        else
        {
            for (var index = 0; index < table.VTable.Length; index++)
            {
                ChargeWork();
                var signature = table.VTableSignatures[index];
                VerifySignature(
                    signature,
                    types,
                    [],
                    $"{context} vtable signature {index}",
                    errors);
                VerifyDispatchTarget(
                    table.VTable[index],
                    image,
                    $"{context} vtable method {index}",
                    errors);
                var targetSignature = table.VTable[index] switch
                {
                    ModuleDispatchTarget.Local local when
                        local.Function.Value < (uint)image.Functions.Length =>
                        image.Functions[checked((int)local.Function.Value)].Signature,
                    ModuleDispatchTarget.Imported imported when
                        imported.Import.Value < (uint)image.Imports.Length &&
                        image.Imports[checked((int)imported.Import.Value)] is
                            ModuleImport.Callable callable => callable.ExpectedSignature,
                    _ => null
                };
                if (targetSignature is not null &&
                    !RuntimeSignaturesEqual(signature, targetSignature))
                {
                    errors.Add(
                        $"{context} vtable method {index} does not match its expected signature.");
                }
            }

            if (table.BaseType is { } declaredBase &&
                image.DispatchTables.TryGetValue(declaredBase, out var baseDispatch) &&
                baseDispatch is not null &&
                !baseDispatch.VTable.IsDefault &&
                !baseDispatch.VTableSignatures.IsDefault)
            {
                var inheritedCount = Math.Min(
                    baseDispatch.VTable.Length,
                    table.VTable.Length);
                if (baseDispatch.VTableSignatures.Length < inheritedCount)
                {
                    errors.Add(
                        $"{context} base vtable signature metadata is incomplete.");
                }
                else
                {
                    for (var index = 0; index < inheritedCount; index++)
                    {
                        ChargeWork();
                        if (!RuntimeSignaturesEqual(
                                table.VTableSignatures[index],
                                baseDispatch.VTableSignatures[index]))
                        {
                            errors.Add(
                                $"{context} vtable signature {index} does not match its base slot.");
                        }
                    }
                }
            }
        }

        if (table.Interfaces.IsDefault)
        {
            errors.Add($"{context} interface table is uninitialized.");
            return;
        }

        var interfaceTypes = new HashSet<ModuleTypeId>();
        for (var index = 0; index < table.Interfaces.Length; index++)
        {
            ChargeWork();
            var dispatch = table.Interfaces[index];
            if (dispatch is null)
            {
                errors.Add($"{context} interface {index} is missing.");
                continue;
            }

            var interfaceContext = $"{context} interface {index}";
            if (!IsKnownType(dispatch.InterfaceType, image.Types.Count))
            {
                errors.Add(
                    $"{interfaceContext} type {dispatch.InterfaceType.Value} is out of range.");
            }
            if (!interfaceTypes.Add(dispatch.InterfaceType))
            {
                errors.Add(
                    $"{interfaceContext} duplicates interface type " +
                    $"{dispatch.InterfaceType.Value}.");
            }

            if (dispatch.Methods.IsDefault)
            {
                errors.Add($"{interfaceContext} method table is uninitialized.");
                continue;
            }
            if (dispatch.Signatures.IsDefault)
            {
                errors.Add($"{interfaceContext} signature table is uninitialized.");
                continue;
            }
            if (dispatch.Signatures.Length != dispatch.Methods.Length)
            {
                errors.Add(
                    $"{interfaceContext} signature count {dispatch.Signatures.Length} does not " +
                    $"match method count {dispatch.Methods.Length}.");
                continue;
            }
            for (var methodIndex = 0; methodIndex < dispatch.Methods.Length; methodIndex++)
            {
                ChargeWork();
                var signature = dispatch.Signatures[methodIndex];
                VerifySignature(
                    signature,
                    types,
                    [],
                    $"{interfaceContext} signature {methodIndex}",
                    errors);
                VerifyDispatchTarget(
                    dispatch.Methods[methodIndex],
                    image,
                    $"{interfaceContext} method {methodIndex}",
                    errors);
                var targetSignature = dispatch.Methods[methodIndex] switch
                {
                    ModuleDispatchTarget.Local local when
                        local.Function.Value < (uint)image.Functions.Length =>
                        image.Functions[checked((int)local.Function.Value)].Signature,
                    ModuleDispatchTarget.Imported imported when
                        imported.Import.Value < (uint)image.Imports.Length &&
                        image.Imports[checked((int)imported.Import.Value)] is
                            ModuleImport.Callable callable => callable.ExpectedSignature,
                    _ => null
                };
                if (targetSignature is not null &&
                    !RuntimeSignaturesEqual(signature, targetSignature))
                {
                    errors.Add(
                        $"{interfaceContext} method {methodIndex} does not match its expected signature.");
                }
            }
        }
    }

    private static void VerifyDispatchTarget(
        ModuleDispatchTarget target,
        ModuleImage image,
        string context,
        ImmutableArray<string>.Builder errors)
    {
        switch (target)
        {
            case ModuleDispatchTarget.Local local when
                local.Function.Value >= (uint)image.Functions.Length:
                errors.Add(
                    $"{context} function index {local.Function.Value} is out of range.");
                break;
            case ModuleDispatchTarget.Local:
                break;
            case ModuleDispatchTarget.Imported imported when
                imported.Import.Value >= (uint)image.Imports.Length:
                errors.Add(
                    $"{context} callable import index {imported.Import.Value} is out of range.");
                break;
            case ModuleDispatchTarget.Imported imported when
                image.Imports[checked((int)imported.Import.Value)] is not ModuleImport.Callable:
                errors.Add(
                    $"{context} import index {imported.Import.Value} is not callable.");
                break;
            case ModuleDispatchTarget.Imported imported when
                image.Imports[checked((int)imported.Import.Value)] is ModuleImport.Callable callable &&
                !callable.ExpectedParameters.IsEmpty:
                errors.Add(
                    $"{context} callable import index {imported.Import.Value} is generic.");
                break;
            case ModuleDispatchTarget.Imported:
                break;
            case ModuleDispatchTarget.Inherited:
                break;   // its base slot (ModuleVerifier.ClosedOverConstructed.cs)
            case null:
                errors.Add($"{context} is missing.");
                break;
            default:
                errors.Add($"{context} has an unknown dispatch target kind.");
                break;
        }
    }

    private static bool IsKnownType(ModuleTypeId type, int count) =>
        type.IsValid && type.Value <= count;

    private static bool IsPowerOfTwo(uint value) =>
        value != 0 && (value & (value - 1)) == 0;

    private static void VerifyReferenceOrdinals(
        ImmutableArray<ModuleReference> references,
        ImmutableArray<string>.Builder errors)
    {
        for (var index = 0; index < references.Length; index++)
        {
            ChargeWork();
            var reference = references[index];
            if (reference is null)
            {
                errors.Add($"Module reference {index} is missing.");
                continue;
            }

            var expected = checked((uint)index);
            if (reference.Ordinal.Value != expected)
            {
                errors.Add(
                    $"Module reference {index} has ordinal {reference.Ordinal.Value}; " +
                    $"expected contiguous ordinal {expected}.");
            }

            if (!reference.Identity.IsValid)
                errors.Add($"Module reference {index} has no identity.");
        }
    }

    // NATIVE_TYPES: each witness names a distinct record or
    // class with a heap layout, in increasing order, with one named field per
    // layout field.
    private static void VerifyNativeTypes(
        ModuleImage image,
        ImmutableArray<string>.Builder errors)
    {
        if (image.NativeTypes.IsDefault)
        {
            errors.Add("Native type witness table is uninitialized.");
            return;
        }
        var types = BuildTypeSet(image.Types, errors);
        var previous = 0;
        for (var index = 0; index < image.NativeTypes.Length; index++)
        {
            ChargeWork();
            var witness = image.NativeTypes[index];
            if (witness is null || witness.Fields.IsDefault)
            {
                errors.Add($"Native type witness {index} is missing.");
                continue;
            }
            if (!witness.Type.IsValid || witness.Type.Value > image.Types.Count ||
                witness.Type.Value <= previous)
            {
                errors.Add($"Native type witness {index} names an invalid or repeated type.");
                continue;
            }
            previous = witness.Type.Value;
            if (!image.TypeLayouts.TryGetValue(witness.Type, out var layout) ||
                layout.Kind != ModuleLayoutKind.HeapObject)
            {
                errors.Add($"Native type witness {index} names a type with no heap layout.");
            }
            else if (layout.Fields.Length != witness.Fields.Length)
            {
                errors.Add($"Native type witness {index} names {witness.Fields.Length} fields; its layout has {layout.Fields.Length}.");
            }
            for (var field = 0; field < witness.Fields.Length; field++)
            {
                ChargeWork();
                var entry = witness.Fields[field];
                if (entry is null || string.IsNullOrEmpty(entry.Name))
                {
                    errors.Add($"Native type witness {index} field {field} has no name.");
                    continue;
                }
                VerifyTypeReference(
                    entry.Type,
                    types,
                    new HashSet<GenericParameterDeclaration>(),
                    $"Native type witness {index} field {field}",
                    0,
                    errors);
            }
        }
    }

    private static void VerifyNativeInterfaceBases(
        ModuleImage image,
        ImmutableArray<string>.Builder errors)
    {
        if (image.NativeInterfaceBases.IsDefault)
        {
            errors.Add("Native interface base table is uninitialized.");
            return;
        }
        var previous = 0;
        foreach (var entry in image.NativeInterfaceBases)
        {
            ChargeWork();
            if (entry is null || entry.Bases.IsDefaultOrEmpty || !entry.Interface.IsValid ||
                entry.Interface.Value > image.Types.Count || entry.Interface.Value <= previous ||
                entry.Bases.Any(type => !type.IsValid || type.Value > image.Types.Count || type == entry.Interface))
            {
                errors.Add("Native interface bases are malformed.");
                continue;
            }
            previous = entry.Interface.Value;
        }
    }

    private static void VerifyImports(
        ModuleImage image,
        HashSet<ModuleTypeIdentity> nonInterfaces,
        ImmutableArray<string>.Builder errors)
    {
        var types = BuildTypeSet(image.Types, errors);
        var identities = new HashSet<SymbolIdentity>();
        for (var index = 0; index < image.Imports.Length; index++)
        {
            ChargeWork();
            var import = image.Imports[index];
            if (import is null)
            {
                errors.Add($"Import {index} is missing.");
                continue;
            }
            if (import is ModuleImport.Native native)
            {
                if (string.IsNullOrEmpty(native.Library) || string.IsNullOrEmpty(native.Interface) ||
                    native.IsCreate != string.IsNullOrEmpty(native.Symbol))
                    errors.Add($"Import {index} native import is malformed.");
                VerifySignature(native.ExpectedSignature, types, new HashSet<GenericParameterDeclaration>(), $"Import {index} native signature", errors);
                if (native.InterfaceType is not ModuleTypeReference.Closed)
                    errors.Add($"Import {index} native interface type is not a closed type.");
                else
                    VerifyTypeReference(native.InterfaceType, types, new HashSet<GenericParameterDeclaration>(), $"Import {index} native interface type", 0, errors);
                continue;
            }
            VerifySymbol(import.Target, types, $"Import {index} target", errors);
            if (!identities.Add(import.Target))
                errors.Add($"Import {index} duplicates an earlier target identity.");

            switch (import)
            {
                case ModuleImport.Callable callable:
                {
                    if (!IsCallable(callable.TargetIdentity.Kind))
                        errors.Add($"Import {index} callable target does not have a callable declaration kind.");
                    var parameters = VerifyGenericParameters(
                        callable.ExpectedParameters,
                        $"Import {index}",
                        errors);
                    if (!TryGetTotalTemplateArity(callable.TargetIdentity, out var targetArity))
                    {
                        errors.Add($"Import {index} target total template arity overflows.");
                    }
                    else if (!callable.ExpectedParameters.IsDefault &&
                        (uint)callable.ExpectedParameters.Length != targetArity)
                    {
                        errors.Add(
                            $"Import {index} generic parameter vector does not match its total arity.");
                    }
                    VerifySignature(
                        callable.ExpectedSignature,
                        types,
                        parameters,
                        $"Import {index} signature",
                        errors);
                    break;
                }
                case ModuleImport.Type type:
                    if (type.TargetIdentity.Kind != SymbolDeclarationKind.Type)
                        errors.Add($"Import {index} type target does not have declaration kind Type.");
                    VerifyTypeIdentity(type.ExpectedIdentity, types, $"Import {index} expected identity", errors);
                    if (type.ExpectedIdentity is not ModuleTypeIdentity.Nominal expected)
                    {
                        errors.Add($"Import {index} expected type identity is not nominal.");
                    }
                    else
                    {
                        VerifySymbolMatchesNominal(
                            type.TargetIdentity,
                            expected,
                            $"Import {index}",
                            errors);
                    }
                    break;
                case ModuleImport.Token token:
                    if (token.TargetIdentity.Kind != SymbolDeclarationKind.Token)
                        errors.Add($"Import {index} token target does not have declaration kind Token.");
                    VerifyClosedUse(token.ExpectedServiceType, types, $"Import {index} service type", errors);
                    if (!ProvisionSection.ValidTokenKind(nonInterfaces, token.Kind, token.ExpectedServiceType))
                        errors.Add($"provision-invalid: import {index} token kind or interface");
                    break;
                case ModuleImport.ErrorCode errorCode:
                    VerifyErrorCodeIdentity(errorCode.TargetIdentity, $"Import {index}", errors);
                    if (errorCode.ExpectedPayloadType is { } expectedPayload)
                        VerifyErrorCodePayload(expectedPayload, types, $"Import {index} payload type", errors);
                    break;
                default:
                    errors.Add($"Import {index} has an unknown kind.");
                    break;
            }
        }
    }

    private static void VerifyTokens(
        ModuleImage image,
        HashSet<ModuleTypeIdentity> nonInterfaces,
        ImmutableArray<string>.Builder errors)
    {
        var types = BuildTypeSet(image.Types, errors);
        var identities = new HashSet<SymbolIdentity>();
        for (var index = 0; index < image.Tokens.Values.Length; index++)
        {
            ChargeWork();
            var token = image.Tokens.Values[index];
            if (token is null)
            {
                errors.Add($"Token definition {index} is missing.");
                continue;
            }
            VerifyCurrentSymbol(token.Identity, image.Identity, types, $"Token definition {index}", errors);
            if (token.Identity.Kind != SymbolDeclarationKind.Token)
                errors.Add($"Token definition {index} does not have declaration kind Token.");
            if (!identities.Add(token.Identity))
                errors.Add($"Token definition {index} duplicates an earlier identity.");
            VerifyClosedUse(token.ServiceType, types, $"Token definition {index} service type", errors);
            if (!ProvisionSection.ValidTokenKind(nonInterfaces, token.Kind, token.ServiceType))
                errors.Add($"provision-invalid: token {index} kind or interface");
        }
    }

    // ERROR_CODES (RMOD-ERRORS-001(1)): definitions
    // unique by identity and owned by this module, closed non-nullable nominal
    // payload types, and each ErrorCode import named by exactly one entry.
    private static void VerifyErrorCodes(
        ModuleImage image,
        ImmutableArray<string>.Builder errors)
    {
        if (image.ErrorCodes.IsDefault)
        {
            errors.Add("Error code table is uninitialized.");
            return;
        }
        if (image.ErrorCodes.Length > CodeOperand.MaximumErrorCodes)
            errors.Add("ERROR_CODES has more than 0x8000 entries.");
        var types = BuildTypeSet(image.Types, errors);
        var identities = new HashSet<SymbolIdentity>();
        var named = new HashSet<uint>();
        for (var index = 0; index < image.ErrorCodes.Length; index++)
        {
            ChargeWork();
            var context = $"Error code {index}";
            switch (image.ErrorCodes[index])
            {
                case ErrorCodeEntry.Definition definition:
                    VerifyErrorCodeIdentity(definition.Identity, context, errors);
                    if (definition.Identity.Owner is not SymbolOwnerIdentity.Namespace { } owner || owner.Module != image.Identity)
                        errors.Add($"{context} is not owned by this module.");
                    if (!identities.Add(definition.Identity))
                        errors.Add($"{context} duplicates an earlier identity.");
                    if (definition.PayloadType is { } payload)
                        VerifyErrorCodePayload(payload, types, $"{context} payload type", errors);
                    break;
                case ErrorCodeEntry.Import import:
                    if (import.Ordinal.Value >= (uint)image.Imports.Length ||
                        image.Imports[checked((int)import.Ordinal.Value)] is not ModuleImport.ErrorCode)
                        errors.Add($"{context} names no ErrorCode import.");
                    else if (!named.Add(import.Ordinal.Value))
                        errors.Add($"{context} names an ErrorCode import already named.");
                    break;
                default:
                    errors.Add($"{context} is missing.");
                    break;
            }
        }
        for (var index = 0; index < image.Imports.Length; index++)
        {
            if (image.Imports[index] is ModuleImport.ErrorCode && !named.Contains((uint)index))
                errors.Add($"Import {index} is an ErrorCode import that no ERROR_CODES entry names.");
        }
    }

    private static void VerifyErrorCodeIdentity(SymbolIdentity identity, string context, ImmutableArray<string>.Builder errors)
    {
        if (identity.Kind != SymbolDeclarationKind.ErrorCode)
            errors.Add($"{context} does not have declaration kind ErrorCode.");
        if (identity.Owner is not SymbolOwnerIdentity.Namespace)
            errors.Add($"{context} is not owned by a namespace.");
        if (identity.DeclaredGenericArity != 0)
            errors.Add($"{context} has a generic arity.");
    }

    private static void VerifyErrorCodePayload(
        ClosedModuleTypeUse payload,
        HashSet<ModuleTypeIdentity> types,
        string context,
        ImmutableArray<string>.Builder errors)
    {
        VerifyClosedUse(payload, types, context, errors);
        if (payload.Identity is not ModuleTypeIdentity.Nominal { GenericArity: 0 })
            errors.Add($"{context} is not a closed nominal reference type.");
        if (payload.Nullability == ModuleNullability.Nullable)
            errors.Add($"{context} is nullable.");
    }

    private static void VerifyContract(
        ModuleImage image,
        ImmutableArray<string>.Builder errors)
    {
        var contract = image.Contract;
        if (contract.Types.IsDefault)
            errors.Add("Exported type table is uninitialized.");
        if (contract.Callables.IsDefault)
            errors.Add("Exported callable table is uninitialized.");
        if (contract.Tokens.IsDefault)
            errors.Add("Exported token table is uninitialized.");
        if (contract.Types.IsDefault || contract.Callables.IsDefault || contract.Tokens.IsDefault)
            return;

        var types = BuildTypeSet(image.Types, errors);
        var typeIdentities = new HashSet<SymbolIdentity>();
        var intrinsicRoles = new HashSet<ExportedIntrinsicTypeRole>();
        for (var index = 0; index < contract.Types.Length; index++)
        {
            ChargeWork();
            var exported = contract.Types[index];
            if (exported is null)
            {
                errors.Add($"Exported type {index} is missing.");
                continue;
            }
            var context = $"Exported type {index}";
            if (exported.Body is ExportedTypeBody.ReExport) continue;
            VerifyCurrentSymbol(exported.Identity, image.Identity, types, context, errors);
            if (exported.Identity.Kind != SymbolDeclarationKind.Type)
                errors.Add($"{context} does not have declaration kind Type.");
            if (!typeIdentities.Add(exported.Identity))
                errors.Add($"{context} duplicates an earlier identity.");
            if (!Enum.IsDefined(exported.IntrinsicRole))
            {
                errors.Add($"{context} has an invalid intrinsic type role.");
            }
            else if (exported.IntrinsicRole != ExportedIntrinsicTypeRole.Ordinary &&
                !intrinsicRoles.Add(exported.IntrinsicRole))
            {
                errors.Add($"{context} duplicates intrinsic type role {exported.IntrinsicRole}.");
            }
            if (exported.IntrinsicRole == ExportedIntrinsicTypeRole.ResultCarrier &&
                exported.Descriptor is { Kind: not ExportedTypeKind.Interface })
            {
                errors.Add($"{context} ResultCarrier role requires an interface descriptor.");
            }
            // VM-LOAD-009(6)
            if (exported.Descriptor is { Fields.IsDefault: false, Methods.IsDefault: false, Interfaces.IsDefault: false } shape &&
                IntrinsicRoleShapes.Problem(exported.Type, shape, exported.IntrinsicRole) is { } needed)
                errors.Add($"{context} role {exported.IntrinsicRole} requires {needed}.");
            VerifyTypeIdentity(exported.Type, types, $"{context} nominal identity", errors);
            if (exported.Type.Module != image.Identity)
                errors.Add($"{context} nominal identity belongs to a different module.");
            if (!string.Equals(exported.Identity.Name, exported.Type.Name, StringComparison.Ordinal) ||
                exported.Identity.DeclaredGenericArity != exported.Type.GenericArity)
            {
                errors.Add($"{context} symbol identity does not match its nominal type identity.");
            }
            if (exported.Identity.Owner is SymbolOwnerIdentity.Namespace owner &&
                owner.Path != exported.Type.Namespace)
            {
                errors.Add($"{context} namespace owner does not match its nominal namespace.");
            }

            switch (exported.Body)
            {
                case ExportedTypeBody.Closed closed:
                    if (!closed.Type.IsValid || closed.Type.Value > image.Types.Count)
                    {
                        errors.Add($"{context} closed body type is out of range.");
                    }
                    else if (!ModuleTypeIdentityComparer.Instance.Equals(image.Types[closed.Type], exported.Type))
                    {
                        errors.Add($"{context} closed body does not name its nominal type identity.");
                    }
                    break;
                case ExportedTypeBody.Template template:
                    if (template.Index.Value >= (uint)image.TypeTemplates.Length)
                    {
                        errors.Add($"{context} type-template body is out of range.");
                    }
                    else
                    {
                        var implementation = image.TypeTemplates[checked((int)template.Index.Value)];
                        if (implementation is null)
                        {
                            errors.Add($"{context} type-template body is missing.");
                        }
                        else
                        {
                            if (!ModuleTypeIdentityComparer.Instance.Equals(
                                    implementation.Identity,
                                    exported.Type))
                            {
                                errors.Add(
                                    $"{context} identity does not match its type-template body.");
                            }
                            var kindMatches = (implementation, exported.Descriptor?.Kind) switch
                            {
                                (TypeTemplateDefinition.Class, ExportedTypeKind.Class or ExportedTypeKind.Record) => true,
                                (TypeTemplateDefinition.Interface, ExportedTypeKind.Interface) => true,
                                _ => false
                            };
                            if (!kindMatches)
                            {
                                errors.Add(
                                    $"{context} descriptor kind does not match its type-template body.");
                            }
                        }
                    }
                    break;
                case null:
                    errors.Add($"{context} body is missing.");
                    break;
                default:
                    errors.Add($"{context} body has an unknown kind.");
                    break;
            }

            VerifyExportedTypeDescriptor(exported, image, types, context, errors);
        }

        if (contract.Types.Any(type => type?.Body is ExportedTypeBody.ReExport))
            VerifyReExports(image, errors);
        var callableIdentities = new HashSet<SymbolIdentity>();
        for (var index = 0; index < contract.Callables.Length; index++)
        {
            ChargeWork();
            var exported = contract.Callables[index];
            if (exported is null)
            {
                errors.Add($"Exported callable {index} is missing.");
                continue;
            }
            var context = $"Exported callable {index}";
            VerifyCurrentSymbol(exported.Identity, image.Identity, types, context, errors);
            if (!IsCallable(exported.Identity.Kind))
                errors.Add($"{context} does not have a callable declaration kind.");
            if (!callableIdentities.Add(exported.Identity))
                errors.Add($"{context} duplicates an earlier identity.");
            var parameters = VerifyGenericParameters(exported.Parameters, context, errors);
            if (!TryGetTotalTemplateArity(exported.Identity, out var exportedArity))
            {
                errors.Add($"{context} total template arity overflows.");
            }
            else if (!exported.Parameters.IsDefault &&
                (uint)exported.Parameters.Length != exportedArity)
            {
                errors.Add($"{context} generic parameter vector does not match its total arity.");
            }
            VerifySignature(exported.Signature, types, parameters, $"{context} signature", errors);

            switch (exported.Body)
            {
                case ExportedCallableBody.Function function:
                    if (function.Index.Value >= (uint)image.Functions.Length)
                    {
                        errors.Add($"{context} function body is out of range.");
                    }
                    else
                    {
                        var implementation = image.Functions[checked((int)function.Index.Value)];
                        if (implementation.Identity != exported.Identity)
                            errors.Add($"{context} identity does not match its function body.");
                        if (!RuntimeSignaturesEqual(implementation.Signature, exported.Signature))
                            errors.Add($"{context} signature does not match its function body.");
                    }
                    break;
                case ExportedCallableBody.Template template:
                    if (template.Index.Value >= (uint)image.Templates.Length)
                    {
                        errors.Add($"{context} template body is out of range.");
                    }
                    else
                    {
                        var implementation = image.Templates[checked((int)template.Index.Value)];
                        if (implementation is null)
                        {
                            errors.Add($"{context} template body is missing.");
                            break;
                        }
                        if (implementation.Identity != exported.Identity)
                            errors.Add($"{context} identity does not match its template body.");
                        if (!RuntimeSignaturesEqual(implementation.Signature, exported.Signature))
                            errors.Add($"{context} signature does not match its template body.");
                        if (!GenericParameterArraysEqual(
                                implementation.Parameters,
                                exported.Parameters))
                        {
                            errors.Add(
                                $"{context} generic parameter vector does not match its template body.");
                        }
                    }
                    break;
                case null:
                    errors.Add($"{context} body is missing.");
                    break;
                default:
                    errors.Add($"{context} body has an unknown kind.");
                    break;
            }
        }

        var tokenIdentities = new HashSet<SymbolIdentity>();
        for (var index = 0; index < contract.Tokens.Length; index++)
        {
            ChargeWork();
            var exported = contract.Tokens[index];
            if (exported is null)
            {
                errors.Add($"Exported token {index} is missing.");
                continue;
            }
            var context = $"Exported token {index}";
            VerifyCurrentSymbol(exported.Identity, image.Identity, types, context, errors);
            if (exported.Identity.Kind != SymbolDeclarationKind.Token)
                errors.Add($"{context} does not have declaration kind Token.");
            if (!tokenIdentities.Add(exported.Identity))
                errors.Add($"{context} duplicates an earlier identity.");
            VerifyClosedUse(exported.ServiceType, types, $"{context} service type", errors);
            if (!exported.Token.IsValid || exported.Token.Value > image.Tokens.Count)
            {
                errors.Add($"{context} token index is out of range.");
                continue;
            }
            var definition = image.Tokens[exported.Token];
            if (definition.Kind != exported.Kind)
                errors.Add($"{context} kind does not match its token definition.");
            if (definition.Identity != exported.Identity)
                errors.Add($"{context} identity does not match its token definition.");
            if (!ClosedUsesEqual(definition.ServiceType, exported.ServiceType))
                errors.Add($"{context} service type does not match its token definition.");
        }
    }

    private static void VerifyExportedTypeDescriptor(
        ExportedType exported,
        ModuleImage image,
        HashSet<ModuleTypeIdentity> types,
        string context,
        ImmutableArray<string>.Builder errors)
    {
        var descriptor = exported.Descriptor;
        if (descriptor is null)
        {
            errors.Add($"{context} descriptor is missing.");
            return;
        }
        if (!Enum.IsDefined(descriptor.Kind))
            errors.Add($"{context} descriptor kind is invalid.");
        if (descriptor.Interfaces.IsDefault)
            errors.Add($"{context} interface table is uninitialized.");
        if (descriptor.Fields.IsDefault)
            errors.Add($"{context} field table is uninitialized.");
        if (descriptor.Methods.IsDefault)
            errors.Add($"{context} method table is uninitialized.");

        var typeParameters = new HashSet<GenericParameterDeclaration>();
        const uint maximumVerifiedGenericArity = ushort.MaxValue + 1U;
        if (exported.Type.GenericArity > maximumVerifiedGenericArity)
        {
            errors.Add($"{context} generic arity exceeds the implementation limit.");
        }
        else
        {
            for (uint ordinal = 0; ordinal < exported.Type.GenericArity; ordinal++)
            {
                ChargeWork();
                typeParameters.Add(new GenericParameterDeclaration(
                    GenericParameterOwnerKind.Type,
                    ordinal));
            }
        }
        if (descriptor.BaseType is not null)
            VerifyTypeReference(descriptor.BaseType, types, typeParameters, $"{context} base type", 0, errors);
        if (!descriptor.Interfaces.IsDefault)
        {
            for (var index = 0; index < descriptor.Interfaces.Length; index++)
            {
                ChargeWork();
                VerifyTypeReference(
                    descriptor.Interfaces[index],
                    types,
                    typeParameters,
                    $"{context} interface {index}",
                    0,
                    errors);
            }
        }
        if (!descriptor.Fields.IsDefault)
        {
            for (var index = 0; index < descriptor.Fields.Length; index++)
            {
                ChargeWork();
                var field = descriptor.Fields[index];
                if (field is null)
                {
                    errors.Add($"{context} field {index} is missing.");
                    continue;
                }
                if (string.IsNullOrWhiteSpace(field.Name))
                    errors.Add($"{context} field {index} has no name.");
                if (!Enum.IsDefined(field.Storage))
                    errors.Add($"{context} field {index} storage kind is invalid.");
                VerifyTypeReference(
                    field.Type,
                    types,
                    typeParameters,
                    $"{context} field {index} type",
                    0,
                    errors);
                if (field.DefaultRecord is { } defaultRecord)
                {
                    VerifyTypeReference(defaultRecord, types, [], $"{context} field {index} default", 0, errors);
                    if (defaultRecord is not ModuleTypeReference.Closed { Type.Nullability: ModuleNullability.NonNullable,
                        Type.Identity: ModuleTypeIdentity.Nominal { GenericArity: 0 } nominal } ||
                        field.Storage != CompilerValueKind.Reference)
                        errors.Add($"{context} field {index} default requires a closed nonnullable record reference.");
                    else
                    {
                        var layouts = image.TypeLayouts.Where(pair => pair.Key.IsValid && pair.Key.Value <= image.Types.Count && image.Types[pair.Key] == nominal).Select(pair => pair.Value).ToArray();
                        if (layouts.Any(layout => !layout.IsRecord || !layout.Fields.IsEmpty) ||
                            (nominal.Module == image.Identity && layouts.Length != 1))
                            errors.Add($"{context} field {index} default must construct an empty record.");
                    }
                }
            }
        }
        if (!descriptor.Methods.IsDefault)
        {
            var identities = new HashSet<SymbolIdentity>();
            for (var index = 0; index < descriptor.Methods.Length; index++)
            {
                ChargeWork();
                var method = descriptor.Methods[index];
                if (method is null)
                {
                    errors.Add($"{context} method {index} is missing.");
                    continue;
                }
                var methodContext = $"{context} method {index}";
                VerifyCurrentSymbol(method.Identity, image.Identity, types, methodContext, errors);
                if (!IsCallable(method.Identity.Kind))
                    errors.Add($"{methodContext} does not have a callable declaration kind.");
                if (!identities.Add(method.Identity))
                    errors.Add($"{methodContext} duplicates an earlier method identity.");
                if (!string.Equals(method.Name, method.Identity.Name, StringComparison.Ordinal))
                    errors.Add($"{methodContext} name does not match its symbol identity.");
                var methodParameters = VerifyGenericParameters(method.Parameters, methodContext, errors);
                if (!TryGetTotalTemplateArity(method.Identity, out var methodArity))
                {
                    errors.Add($"{methodContext} total template arity overflows.");
                }
                else if (!method.Parameters.IsDefault &&
                    (uint)method.Parameters.Length != methodArity)
                {
                    errors.Add(
                        $"{methodContext} generic parameter vector does not match its total arity.");
                }
                methodParameters.UnionWith(typeParameters);
                VerifySignature(method.Signature, types, methodParameters, $"{methodContext} signature", errors);
            }
        }

        if (descriptor.Kind == ExportedTypeKind.Alias && descriptor.AliasTarget is null)
            errors.Add($"{context} alias descriptor has no alias target.");
        if (descriptor.Kind != ExportedTypeKind.Alias && descriptor.AliasTarget is not null)
            errors.Add($"{context} non-alias descriptor has an alias target.");
        if (descriptor.AliasTarget is not null)
        {
            VerifyTypeReference(
                descriptor.AliasTarget,
                types,
                typeParameters,
                $"{context} alias target",
                0,
                errors);
        }
    }

    private static HashSet<ModuleTypeIdentity> BuildTypeSet(
        FrozenArena<ModuleTypeId, ModuleTypeIdentity> arena,
        ImmutableArray<string>.Builder errors)
    {
        if (currentBudget is { Types: { } known } budget && ReferenceEquals(budget.TypeArena, arena))
        {
            // The budget counts every use, so its limit does not depend on this reuse.
            ChargeWork(arena.Values.Length);
            return known;
        }
        var reported = errors.Count;
        var result = new HashSet<ModuleTypeIdentity>(arena.Values.Length, ModuleTypeIdentityComparer.Instance);
        for (var index = 0; index < arena.Values.Length; index++)
        {
            ChargeWork();
            var type = arena.Values[index];
            if (type is null)
            {
                errors.Add($"Module type {index} is missing.");
                continue;
            }
            if (!result.Add(type))
                errors.Add($"Module type {index} duplicates an earlier structural identity.");
        }
        if (errors.Count == reported && currentBudget is { } current)
            (current.TypeArena, current.Types) = (arena, result);
        return result;
    }

    // A union holds at least two oblivious, distinct members in canonical
    // order, none a union, at most one a string choice, and none without a
    // checked union representation; a string choice holds at least one value,
    // distinct and ordered. Readers apply the same rules.
    private static void VerifyContractIdentities(
        FrozenArena<ModuleTypeId, ModuleTypeIdentity> arena,
        ImmutableArray<string>.Builder errors)
    {
        for (var index = 0; index < arena.Values.Length; index++)
        {
            ChargeWork();
            switch (arena.Values[index])
            {
                case ModuleTypeIdentity.Union union:
                    if (union.Members.IsDefault || union.Members.Length < 2)
                    {
                        errors.Add($"Module type {index} is a union with fewer than two members.");
                        break;
                    }
                    if (union.Members.Any(static member => member.Nullability != ModuleNullability.Oblivious))
                        errors.Add($"Module type {index} union member carries its own nullability.");
                    if (union.Members.Any(static member => member.Identity is ModuleTypeIdentity.Union))
                        errors.Add($"Module type {index} union member is itself a union.");
                    if (union.Members.Count(static member => member.Identity is ModuleTypeIdentity.StringChoice) > 1)
                        errors.Add($"Module type {index} union holds more than one string choice.");
                    if (union.Members.Any(static member => member.Identity is ModuleTypeIdentity.BuiltIn
                        {
                            Kind: ModuleBuiltInType.Void or ModuleBuiltInType.Never or ModuleBuiltInType.Object or
                            ModuleBuiltInType.Handle or ModuleBuiltInType.RuntimeTypeId
                        }))
                    {
                        errors.Add($"Module type {index} union member has no checked union representation.");
                    }
                    if (!ModuleTypeIdentityComparer.Instance.Equals(
                            union,
                            ModuleTypeIdentity.Union.Create(union.Members.Select(static member => member.Identity))))
                    {
                        errors.Add($"Module type {index} union members are not distinct and in canonical order.");
                    }
                    break;
                case ModuleTypeIdentity.Tuple tuple:
                    if (tuple.Elements.IsDefaultOrEmpty)
                        errors.Add($"Module type {index} is a tuple with no elements.");
                    else if (tuple.Elements.Any(static element => element.Identity is ModuleTypeIdentity.BuiltIn
                             {
                                 Kind: ModuleBuiltInType.Void or ModuleBuiltInType.Never
                             }))
                        errors.Add($"Module type {index} tuple element holds no value.");
                    break;
                case ModuleTypeIdentity.StringChoice choice:
                    if (choice.Values.IsDefaultOrEmpty)
                        errors.Add($"Module type {index} is a string choice with no values.");
                    else if (!choice.Values.SequenceEqual(
                                 ModuleTypeIdentity.StringChoice.Create(choice.Values).Values,
                                 StringComparer.Ordinal))
                        errors.Add($"Module type {index} string choice values are not distinct and ordered.");
                    break;
            }
        }
    }

    private static void VerifySymbol(
        SymbolIdentity identity,
        HashSet<ModuleTypeIdentity> types,
        string context,
        ImmutableArray<string>.Builder errors)
    {
        if (identity is null)
        {
            errors.Add($"{context} identity is missing.");
            return;
        }
        if (string.IsNullOrWhiteSpace(identity.Name))
            errors.Add($"{context} has no name.");
        if (!Enum.IsDefined(identity.Kind))
            errors.Add($"{context} declaration kind is invalid.");
        switch (identity.Owner)
        {
            case SymbolOwnerIdentity.Namespace owner:
                if (!owner.Module.IsValid)
                    errors.Add($"{context} namespace owner has no module identity.");
                for (var index = 0; index < owner.Path.Segments.Length; index++)
                {
                    ChargeWork();
                    if (string.IsNullOrWhiteSpace(owner.Path.Segments[index]))
                        errors.Add($"{context} namespace segment {index} is empty.");
                }
                if (identity.Kind is SymbolDeclarationKind.StaticMethod or
                    SymbolDeclarationKind.InstanceMethod)
                {
                    errors.Add($"{context} method has a namespace owner.");
                }
                if (identity.Kind == SymbolDeclarationKind.Constructor)
                    errors.Add($"{context} constructor has a namespace owner.");
                break;
            case SymbolOwnerIdentity.Type owner:
                VerifyTypeIdentity(owner.Definition, types, $"{context} owner type", errors);
                if (identity.Kind == SymbolDeclarationKind.FreeFunction)
                    errors.Add($"{context} free function has a type owner.");
                break;
            case null:
                errors.Add($"{context} owner is missing.");
                break;
            default:
                errors.Add($"{context} owner has an unknown kind.");
                break;
        }
    }

    private static void VerifyCurrentSymbol(
        SymbolIdentity identity,
        ModuleIdentity module,
        HashSet<ModuleTypeIdentity> types,
        string context,
        ImmutableArray<string>.Builder errors)
    {
        VerifySymbol(identity, types, context, errors);
        if (identity is not null && TryGetOwnerModule(identity, out var ownerModule) && ownerModule != module)
            errors.Add($"{context} belongs to module '{ownerModule.Value}', not '{module.Value}'.");
    }

    private static void VerifySymbolMatchesNominal(
        SymbolIdentity identity,
        ModuleTypeIdentity.Nominal nominal,
        string context,
        ImmutableArray<string>.Builder errors)
    {
        if (!string.Equals(identity.Name, nominal.Name, StringComparison.Ordinal) ||
            identity.DeclaredGenericArity != nominal.GenericArity)
        {
            errors.Add($"{context} symbol identity does not match its nominal type identity.");
        }
        switch (identity.Owner)
        {
            case SymbolOwnerIdentity.Namespace owner:
                if (owner.Module != nominal.Module || owner.Path != nominal.Namespace)
                    errors.Add($"{context} owner does not match its nominal type identity.");
                break;
            case SymbolOwnerIdentity.Type owner:
                if (owner.Definition.Module != nominal.Module)
                    errors.Add($"{context} owner module does not match its nominal type identity.");
                break;
        }
    }

    private static bool TryGetOwnerModule(SymbolIdentity identity, out ModuleIdentity module)
    {
        switch (identity.Owner)
        {
            case SymbolOwnerIdentity.Namespace owner:
                module = owner.Module;
                return true;
            case SymbolOwnerIdentity.Type owner:
                module = owner.Definition.Module;
                return true;
            default:
                module = default;
                return false;
        }
    }

    private static HashSet<GenericParameterDeclaration> VerifyGenericParameters(
        ImmutableArray<GenericParameterDeclaration> parameters,
        uint typeArity,
        uint functionArity,
        string context,
        ImmutableArray<string>.Builder errors)
    {
        var result = VerifyGenericParameters(parameters, context, errors);
        if (parameters.IsDefault)
            return result;
        var totalArity = (ulong)typeArity + functionArity;
        if ((ulong)parameters.Length != totalArity)
        {
            errors.Add(
                $"{context} generic parameter vector has {parameters.Length} entries; " +
                $"expected {totalArity}.");
        }
        for (var index = 0; index < parameters.Length; index++)
        {
            ChargeWork();
            var ordinal = (uint)index;
            var expected = ordinal < typeArity
                ? new GenericParameterDeclaration(GenericParameterOwnerKind.Type, ordinal)
                : new GenericParameterDeclaration(
                    GenericParameterOwnerKind.Function,
                    ordinal - typeArity);
            if (parameters[index] != expected)
            {
                errors.Add(
                    $"{context} generic parameter {index} is {parameters[index].OwnerKind}." +
                    $"{parameters[index].Ordinal}; expected {expected.OwnerKind}.{expected.Ordinal}.");
            }
        }
        return result;
    }

    private static HashSet<GenericParameterDeclaration> VerifyGenericParameters(
        ImmutableArray<GenericParameterDeclaration> parameters,
        string context,
        ImmutableArray<string>.Builder errors)
    {
        var result = new HashSet<GenericParameterDeclaration>();
        if (parameters.IsDefault)
        {
            errors.Add($"{context} generic parameter vector is uninitialized.");
            return result;
        }
        var nextType = 0U;
        var nextFunction = 0U;
        var sawFunctionParameter = false;
        for (var index = 0; index < parameters.Length; index++)
        {
            ChargeWork();
            var parameter = parameters[index];
            if (!Enum.IsDefined(parameter.OwnerKind))
            {
                errors.Add($"{context} generic parameter {index} owner kind is invalid.");
                continue;
            }
            if (!result.Add(parameter))
                errors.Add($"{context} generic parameter {index} duplicates an earlier entry.");
            if (parameter.OwnerKind == GenericParameterOwnerKind.Function)
            {
                sawFunctionParameter = true;
            }
            else if (sawFunctionParameter)
            {
                errors.Add(
                    $"{context} generic parameter {index} is type-owned after a function-owned parameter.");
            }
            ref var expected = ref parameter.OwnerKind == GenericParameterOwnerKind.Type
                ? ref nextType
                : ref nextFunction;
            if (parameter.Ordinal != expected)
            {
                errors.Add(
                    $"{context} generic parameter {index} has ordinal {parameter.Ordinal}; " +
                    $"expected {expected} for {parameter.OwnerKind}.");
            }
            else
            {
                expected++;
            }
        }
        return result;
    }

    private static void VerifyBodyTypes(
        ModuleImage image,
        FunctionBodyImage body,
        HashSet<ModuleTypeIdentity> types,
        HashSet<GenericParameterDeclaration> parameters,
        string context,
        ImmutableArray<string>.Builder errors)
    {
        var frame = body.Frame;
        if (!body.Patches.IsDefault && !body.Code.IsDefault)
            foreach (var patch in body.Patches.OfType<BodyPatchSite.ConstTid>())
            {
                var pc = patch.Destination.Instruction.Value;
                if (pc < (uint)body.Code.Length && RmodV6Catalog.NeedsExactTypePatch((OpCode)body.Code[(int)pc]))
                    VerifyTypeReference(patch.Type, types, parameters, $"{context} exact type at pc={pc}", 0, errors);
            }
        VerifyBodyValueSlots(
            image,
            frame.Registers,
            types,
            parameters,
            $"{context} register",
            allowTransport: true,
            errors);
        VerifyBodyValueSlots(
            image,
            frame.Locals,
            types,
            parameters,
            $"{context} local",
            allowTransport: false,
            errors);
    }

    private static void VerifyBodyValueSlots(
        ModuleImage image,
        ImmutableArray<ValueSlotDescriptor> slots,
        HashSet<ModuleTypeIdentity> types,
        HashSet<GenericParameterDeclaration> parameters,
        string context,
        bool allowTransport,
        ImmutableArray<string>.Builder errors)
    {
        if (slots.IsDefault)
            return;
        for (var index = 0; index < slots.Length; index++)
        {
            ChargeWork();
            var slot = slots[index];
            var slotContext = $"{context} {index}";
            if (!Enum.IsDefined(slot.Kind))
                errors.Add($"{slotContext} has an invalid storage kind.");
            if (!Enum.IsDefined(slot.Role))
                errors.Add($"{slotContext} has an invalid slot role.");
            else if (slot.Role == ValueSlotRole.GenericAbi &&
                slot.Kind != CompilerValueKind.Handle)
            {
                errors.Add(
                    $"{slotContext} uses GenericAbi provenance without Handle storage.");
            }
            else if (slot.Role == ValueSlotRole.Transport &&
                (!allowTransport ||
                 slot.Kind != CompilerValueKind.Handle ||
                 slot.SemanticType is not ModuleTypeReference.Closed
                 {
                     Type.Identity: ModuleTypeIdentity.BuiltIn
                     {
                         Kind: ModuleBuiltInType.Handle
                     }
                 }))
            {
                errors.Add(
                    $"{slotContext} uses Transport provenance outside a raw Handle register.");
            }
            VerifyTypeReference(
                slot.SemanticType,
                types,
                parameters,
                $"{slotContext} semantic type",
                0,
                errors);
            // VM-VER-015(10). This also checks closed slots in template bodies.
            if (slot.SemanticType is ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.BuiltIn
                { Kind: ModuleBuiltInType.Settlement } } seal &&
                (slot.Kind != CompilerValueKind.Capability || slot.Role != ValueSlotRole.Ordinary ||
                 seal.Type.Nullability != ModuleNullability.NonNullable))
                errors.Add($"{slotContext} has invalid settlement capability storage.");
            if (slot.Kind == CompilerValueKind.I32 &&
                !IsI32SemanticType(image, slot.SemanticType))
            {
                errors.Add(
                    $"{slotContext} has incompatible I32 semantic storage.");
            }
            if (slot.Kind == CompilerValueKind.Handle &&
                slot.Role != ValueSlotRole.GenericAbi &&
                RequiresGenericAbiHandleProvenance(image, slot.SemanticType))
            {
                errors.Add(
                    $"{slotContext} uses Handle storage for a non-reference semantic type " +
                    "without GenericAbi provenance.");
            }
        }
    }

    private static bool IsI32SemanticType(
        ModuleImage image,
        ModuleTypeReference reference)
    {
        if (reference is not ModuleTypeReference.Closed closed)
            return false;
        if (closed.Type.Identity is ModuleTypeIdentity.BuiltIn builtIn)
            return builtIn.Kind == ModuleBuiltInType.Int32;
        if (closed.Type.Identity is not ModuleTypeIdentity.Nominal nominal)
            return false;

        if (nominal.Module != image.Identity)
        {
            return image.Imports.Any(import =>
                import is ModuleImport.Type type &&
                ModuleTypeIdentityComparer.Instance.Equals(
                    type.ExpectedIdentity, nominal));
        }

        for (var index = 0; index < image.Types.Values.Length; index++)
        {
            ChargeWork();
            if (!ModuleTypeIdentityComparer.Instance.Equals(
                    image.Types.Values[index], nominal))
            {
                continue;
            }
            var typeId = ModuleTypeId.FromValue(index + 1);
            return image.TypeLayouts.TryGetValue(typeId, out var layout) &&
                layout.Kind == ModuleLayoutKind.Enum;
        }
        return false;
    }

    private static bool RequiresGenericAbiHandleProvenance(
        ModuleImage image,
        ModuleTypeReference reference) => reference switch
    {
        ModuleTypeReference.GenericParameter => true,
        ModuleTypeReference.Closed closed =>
            IsKnownNonReferenceType(image, closed.Type.Identity),
        ModuleTypeReference.Constructed constructed =>
            IsKnownNonReferenceType(image, constructed.Definition),
        _ => false
    };

    private static bool IsKnownNonReferenceType(
        ModuleImage image,
        ModuleTypeIdentity identity)
    {
        ChargeWork();
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (identity)
        {
            case ModuleTypeIdentity.BuiltIn builtIn:
                return builtIn.Kind is not (
                    ModuleBuiltInType.String or
                    ModuleBuiltInType.BigInt or
                    ModuleBuiltInType.Object or
                    ModuleBuiltInType.Handle);
            case ModuleTypeIdentity.Constructed constructed:
                return IsKnownNonReferenceType(image, constructed.Definition);
            case ModuleTypeIdentity.Nominal nominal:
            {
                if (!image.Contract.Types.IsDefault)
                {
                    var exported = image.Contract.Types.FirstOrDefault(candidate =>
                        candidate is not null &&
                        ModuleTypeIdentityComparer.Instance.Equals(
                            candidate.Type,
                            nominal));
                    if (exported?.Descriptor.Kind is
                        ExportedTypeKind.Struct or ExportedTypeKind.Enum)
                    {
                        return true;
                    }
                    if (exported?.Descriptor.Kind is
                        ExportedTypeKind.Class or
                        ExportedTypeKind.Interface or
                        ExportedTypeKind.Record)
                    {
                        return false;
                    }
                }
                for (var index = 0; index < image.Types.Values.Length; index++)
                {
                    ChargeWork();
                    if (!ModuleTypeIdentityComparer.Instance.Equals(
                            image.Types.Values[index],
                            nominal))
                    {
                        continue;
                    }
                    var typeId = ModuleTypeId.FromValue(index + 1);
                    return image.TypeLayouts.TryGetValue(typeId, out var layout) &&
                        layout.Kind is ModuleLayoutKind.Struct or ModuleLayoutKind.Enum;
                }
                return false;
            }
            default:
                return false;
        }
    }

    private static void VerifySignature(
        FunctionSignature signature,
        HashSet<ModuleTypeIdentity> types,
        HashSet<GenericParameterDeclaration> parameters,
        string context,
        ImmutableArray<string>.Builder errors)
    {
        if (signature is null)
        {
            errors.Add($"{context} is missing.");
            return;
        }
        if (signature.Parameters.IsDefault)
        {
            errors.Add($"{context} parameter table is uninitialized.");
        }
        else
        {
            for (var index = 0; index < signature.Parameters.Length; index++)
            {
                ChargeWork();
                var parameter = signature.Parameters[index];
                if (parameter is null)
                {
                    errors.Add($"{context} parameter {index} is missing.");
                    continue;
                }
                if (!Enum.IsDefined(parameter.Passing))
                    errors.Add($"{context} parameter {index} pass style is invalid.");
                if (!Enum.IsDefined(parameter.Mutability))
                    errors.Add($"{context} parameter {index} mutability is invalid.");
                VerifyTypeReference(
                    parameter.Type,
                    types,
                    parameters,
                    $"{context} parameter {index}",
                    0,
                    errors);
            }
        }
        VerifyTypeReference(signature.ReturnType, types, parameters, $"{context} return type", 0, errors);
    }

    private static void VerifyTypeReference(
        ModuleTypeReference reference,
        HashSet<ModuleTypeIdentity> types,
        HashSet<GenericParameterDeclaration> parameters,
        string context,
        int depth,
        ImmutableArray<string>.Builder errors)
    {
        ChargeWork();
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        const int maximumDepth = 512;
        if (reference is null)
        {
            errors.Add($"{context} is missing.");
            return;
        }
        if (depth > maximumDepth)
        {
            errors.Add($"{context} exceeds the type-reference nesting limit of {maximumDepth}.");
            return;
        }
        switch (reference)
        {
            case ModuleTypeReference.Closed closed:
                VerifyClosedUse(closed.Type, types, context, errors);
                break;
            case ModuleTypeReference.GenericParameter generic:
                if (!Enum.IsDefined(generic.OwnerKind))
                    errors.Add($"{context} generic owner kind is invalid.");
                if (!Enum.IsDefined(generic.Nullability))
                    errors.Add($"{context} nullability is invalid.");
                if (!parameters.Contains(new GenericParameterDeclaration(generic.OwnerKind, generic.Ordinal)))
                    errors.Add($"{context} refers to an undeclared generic parameter.");
                break;
            case ModuleTypeReference.Constructed constructed:
                if (constructed.Definition is not ModuleTypeIdentity.Nominal)
                    errors.Add($"{context} constructed definition is not nominal.");
                VerifyTypeIdentity(constructed.Definition, types, $"{context} definition", errors);
                if (!Enum.IsDefined(constructed.Nullability))
                    errors.Add($"{context} nullability is invalid.");
                if (constructed.Arguments.IsDefault)
                {
                    errors.Add($"{context} argument table is uninitialized.");
                }
                else
                {
                    if (constructed.Definition is ModuleTypeIdentity.Nominal nominal &&
                        (uint)constructed.Arguments.Length != nominal.GenericArity)
                    {
                        errors.Add($"{context} argument count does not match its definition arity.");
                    }
                    for (var index = 0; index < constructed.Arguments.Length; index++)
                    {
                        ChargeWork();
                        VerifyTypeReference(
                            constructed.Arguments[index],
                            types,
                            parameters,
                            $"{context} argument {index}",
                            depth + 1,
                            errors);
                    }
                }
                break;
            case ModuleTypeReference.Array array:
                if (!Enum.IsDefined(array.Nullability))
                    errors.Add($"{context} nullability is invalid.");
                VerifyTypeReference(array.Element, types, parameters, $"{context} element", depth + 1, errors);
                break;
            case ModuleTypeReference.Function function:
                if (!Enum.IsDefined(function.Nullability))
                    errors.Add($"{context} nullability is invalid.");
                VerifyTypeReference(
                    function.ReturnType,
                    types,
                    parameters,
                    $"{context} return type",
                    depth + 1,
                    errors);
                if (function.Parameters.IsDefault)
                {
                    errors.Add($"{context} parameter table is uninitialized.");
                }
                else
                {
                    for (var index = 0; index < function.Parameters.Length; index++)
                    {
                        ChargeWork();
                        var parameter = function.Parameters[index];
                        if (parameter is null)
                        {
                            errors.Add($"{context} parameter {index} is missing.");
                            continue;
                        }
                        if (!Enum.IsDefined(parameter.Passing))
                            errors.Add($"{context} parameter {index} pass style is invalid.");
                        if (!Enum.IsDefined(parameter.Mutability))
                            errors.Add($"{context} parameter {index} mutability is invalid.");
                        VerifyTypeReference(
                            parameter.Type,
                            types,
                            parameters,
                            $"{context} parameter {index}",
                            depth + 1,
                            errors);
                    }
                }
                break;
            default:
                errors.Add($"{context} has an unknown type-reference kind.");
                break;
        }
    }

    private static void VerifyClosedUse(
        ClosedModuleTypeUse use,
        HashSet<ModuleTypeIdentity> types,
        string context,
        ImmutableArray<string>.Builder errors)
    {
        VerifyTypeIdentity(use.Identity, types, context, errors);
        if (!Enum.IsDefined(use.Nullability))
            errors.Add($"{context} nullability is invalid.");
    }

    private static void VerifyTypeIdentity(
        ModuleTypeIdentity identity,
        HashSet<ModuleTypeIdentity> types,
        string context,
        ImmutableArray<string>.Builder errors)
    {
        if (identity is null)
        {
            errors.Add($"{context} is missing.");
            return;
        }
        if (!types.Contains(identity))
            errors.Add($"{context} structural identity is absent from the type table.");
    }

    private static bool IsCallable(SymbolDeclarationKind kind) => kind is
        SymbolDeclarationKind.FreeFunction or
        SymbolDeclarationKind.StaticMethod or
        SymbolDeclarationKind.InstanceMethod or
        SymbolDeclarationKind.Constructor;

    private static uint PhysicalArgumentCount(
        SymbolDeclarationKind kind,
        int namedParameterCount) => checked(
            (uint)namedParameterCount +
            (kind is SymbolDeclarationKind.InstanceMethod or SymbolDeclarationKind.Constructor
                ? 1u
                : 0u));

    private static bool TryGetTotalTemplateArity(SymbolIdentity identity, out uint arity)
    {
        var value = (ulong)identity.DeclaredGenericArity;
        if (identity.Kind is SymbolDeclarationKind.StaticMethod or
            SymbolDeclarationKind.InstanceMethod or
            SymbolDeclarationKind.Constructor)
        {
            value += identity.TypeOwnerArity;
        }
        if (value > uint.MaxValue)
        {
            arity = 0;
            return false;
        }
        arity = (uint)value;
        return true;
    }

    private static bool ClosedUsesEqual(ClosedModuleTypeUse left, ClosedModuleTypeUse right) =>
        left.Nullability == right.Nullability &&
        ModuleTypeIdentityComparer.Instance.Equals(left.Identity, right.Identity);

    // Whether two signatures have one runtime form. A contract signature may
    // name a union where its executable body names `object`, or a string
    // choice where it names `string`.
    private static bool RuntimeSignaturesEqual(FunctionSignature left, FunctionSignature right) =>
        left is not null && right is not null &&
        SignaturesEqual(left.Erase(), right.Erase());

    private static bool SignaturesEqual(FunctionSignature left, FunctionSignature right)
    {
        if (left is null || right is null || left.Parameters.IsDefault || right.Parameters.IsDefault ||
            left.Parameters.Length != right.Parameters.Length ||
            !TypeReferencesEqual(left.ReturnType, right.ReturnType, 0))
        {
            return false;
        }
        for (var index = 0; index < left.Parameters.Length; index++)
        {
            ChargeWork();
            var leftParameter = left.Parameters[index];
            var rightParameter = right.Parameters[index];
            if (leftParameter is null || rightParameter is null ||
                leftParameter.Passing != rightParameter.Passing ||
                leftParameter.Mutability != rightParameter.Mutability ||
                !TypeReferencesEqual(leftParameter.Type, rightParameter.Type, 0))
            {
                return false;
            }
        }
        return true;
    }

    internal static bool TypeReferencesEqual(
        ModuleTypeReference left,
        ModuleTypeReference right,
        int depth)
    {
        ChargeWork();
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        if (ReferenceEquals(left, right))
            return true;
        if (left is null || right is null || depth > 512)
            return false;
        return (left, right) switch
        {
            (ModuleTypeReference.Closed a, ModuleTypeReference.Closed b) =>
                ClosedUsesEqual(a.Type, b.Type),
            (ModuleTypeReference.GenericParameter a, ModuleTypeReference.GenericParameter b) =>
                a.OwnerKind == b.OwnerKind && a.Ordinal == b.Ordinal && a.Nullability == b.Nullability,
            (ModuleTypeReference.Constructed a, ModuleTypeReference.Constructed b) =>
                a.Nullability == b.Nullability &&
                ModuleTypeIdentityComparer.Instance.Equals(a.Definition, b.Definition) &&
                TypeReferenceArraysEqual(a.Arguments, b.Arguments, depth + 1),
            (ModuleTypeReference.Array a, ModuleTypeReference.Array b) =>
                a.Nullability == b.Nullability && TypeReferencesEqual(a.Element, b.Element, depth + 1),
            (ModuleTypeReference.Function a, ModuleTypeReference.Function b) =>
                a.Nullability == b.Nullability &&
                TypeReferencesEqual(a.ReturnType, b.ReturnType, depth + 1) &&
                ParameterArraysEqual(a.Parameters, b.Parameters, depth + 1),
            _ => false
        };
    }

    private static bool TypeReferenceArraysEqual(
        ImmutableArray<ModuleTypeReference> left,
        ImmutableArray<ModuleTypeReference> right,
        int depth)
    {
        ChargeWork();
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        if (left.IsDefault || right.IsDefault || left.Length != right.Length)
            return false;
        for (var index = 0; index < left.Length; index++)
        {
            ChargeWork();
            if (!TypeReferencesEqual(left[index], right[index], depth))
                return false;
        }
        return true;
    }

    private static bool ParameterArraysEqual(
        ImmutableArray<ModuleParameterType> left,
        ImmutableArray<ModuleParameterType> right,
        int depth)
    {
        ChargeWork();
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        if (left.IsDefault || right.IsDefault || left.Length != right.Length)
            return false;
        for (var index = 0; index < left.Length; index++)
        {
            ChargeWork();
            var a = left[index];
            var b = right[index];
            if (a is null || b is null || a.Passing != b.Passing || a.Mutability != b.Mutability ||
                !TypeReferencesEqual(a.Type, b.Type, depth))
            {
                return false;
            }
        }
        return true;
    }

    private static void VerifyInitialized<T>(
        ImmutableArray<T> values,
        string name,
        ImmutableArray<string>.Builder errors)
    {
        if (values.IsDefault)
            errors.Add($"{name} table is uninitialized.");
    }
}
