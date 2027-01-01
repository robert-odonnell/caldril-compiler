using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Rmod;

namespace Caldril.Modules;

internal static class RmodV6ModuleDecoder
{
    private const int MaximumStructuralTypeDepth = 512;
    private const int MaximumFunctionCount = ushort.MaxValue + 1;
    private const ushort RichSectionSchemaVersion = 1;
    private const ushort TemplateSchemaVersion = 2;

    public static ModuleImage Decode(
        ReadOnlyMemory<byte> bytes,
        RmodV6Envelope envelope)
    {
        var image = DecodeSections(bytes, envelope);
        var verification = ModuleVerifier.Verify(image);
        if (!verification.IsValid)
        {
            throw Malformed(
                "The RMOD module failed producer-side verification: " +
                string.Join("; ", verification.Errors));
        }

        return image;
    }

    // Both passes make the same checks. The second only names the field that the first refused.
    private static ModuleImage DecodeSections(ReadOnlyMemory<byte> bytes, RmodV6Envelope envelope)
    {
        try
        {
            using (WireLabel.Omit())
                return DecodeSectionsOnce(bytes, envelope);
        }
        catch (Exception refused) when (refused is InvalidDataException or NotSupportedException)
        {
            return DecodeSectionsOnce(bytes, envelope);
        }
    }

    private static ModuleImage DecodeSectionsOnce(ReadOnlyMemory<byte> bytes, RmodV6Envelope envelope)
    {
        RejectUnsupportedSections(envelope);
        var file = bytes.Span;
        var identityImage = RmodV6IdentityDecoder.Decode(file);
        var typeValues = MaterializeTypes(identityImage);
        var types = new FrozenArena<ModuleTypeId, ModuleTypeIdentity>(typeValues);
        var strings = new ModuleStringPool(identityImage.Strings);
        ModuleIdentity moduleIdentity;
        try
        {
            moduleIdentity = new ModuleIdentity(
                identityImage.Strings[checked((int)identityImage.Runtime.ModuleIdentityStringIndex)]);
        }
        catch (ArgumentException error)
        {
            throw Malformed("RUNTIME identifies an invalid module identity.", error);
        }
        var references = identityImage.References.Select(reference =>
            new ModuleReference(
                new ModuleOrdinal(reference.Ordinal),
                new ModuleIdentity(identityImage.Strings[checked((int)reference.IdentityStringIndex)])))
            .ToImmutableArray();
        var (instantiations, instantiationRoots) = DecodeInstantiations(
            file,
            envelope,
            strings,
            typeValues);
        var functions = DecodeFunctions(
            file,
            envelope,
            moduleIdentity,
            strings,
            typeValues,
            instantiations.Count);
        var (templates, typeTemplates) = DecodeTemplates(
            file,
            envelope,
            strings,
            typeValues,
            instantiations.Count);
        var imports = DecodeImports(file, envelope, strings, typeValues);
        var tokens = DecodeTokens(file, envelope, strings, typeValues);
        var closures = DecodeClosures(file, envelope, typeValues.Length, functions.Length);
        var typeLayouts = DecodeTypeLayouts(file, envelope, typeValues.Length, strings);
        var dispatchTables = DecodeDispatchTables(
            file,
            envelope,
            typeValues,
            functions.Length,
            imports);
        var contract = DecodeExports(
            file,
            envelope,
            strings,
            typeValues,
            references,
            functions.Length,
            templates.Length,
            typeTemplates.Length,
            tokens.Count);

        var nativeTypes = DecodeNativeTypes(file, envelope, strings, typeValues, out var nativeInterfaceBases);
        var errorCodes = DecodeErrorCodes(file, envelope, strings, typeValues);

        var image = new ModuleImage(
            moduleIdentity,
            references,
            strings,
            types,
            functions,
            templates,
            typeTemplates,
            instantiations,
            instantiationRoots,
            imports,
            tokens,
            closures,
            typeLayouts,
            dispatchTables,
            contract)
        {
            DependencyDigests = ModuleContentDigest.ReadDigests(bytes.Span, envelope, references.Length),
            NativeTypes = nativeTypes,
            NativeInterfaceBases = nativeInterfaceBases,
            ErrorCodes = errorCodes
        };
        image = image with { Contract = image.Contract with
        {
            Tokens = [.. image.Contract.Tokens.Select(export => export with
            {
                Kind = tokens[export.Token].Kind
            })]
        } };
        if (envelope.TryGetSection(RmodSectionKind.ExportConformance, out var conformance))
            image = image with { InterfaceConformances = InterfaceConformanceWitness.Decode(image, file.Slice(checked((int)conformance.Offset), checked((int)conformance.Size))) };
        if (envelope.TryGetSection(RmodSectionKind.GenericDispatch, out var generic))
            image = image with { GenericDispatch = GenericDispatchSection.Decode(image, file.Slice(checked((int)generic.Offset), checked((int)generic.Size))) };
        if (envelope.TryGetSection(RmodSectionKind.ModuleInit, out var init))
            image = image with { Initialization = ModuleInitializationSection.Decode(image, file.Slice(checked((int)init.Offset), checked((int)init.Size))) };
        if (envelope.TryGetSection(RmodSectionKind.Provisions, out var provisions))
            image = image with { Provisions = ProvisionSection.Decode(file.Slice((int)provisions.Offset, (int)provisions.Size)) };
        if (envelope.TryGetSection(RmodSectionKind.Sites, out var sites))
            image = image with { Sites = CheckSites.Read(image, file.Slice((int)sites.Offset, (int)sites.Size)) };
        if (envelope.TryGetSection(RmodSectionKind.Origins, out var origins))
            image = image with { Origins = OriginSection.Decode(strings, file.Slice((int)origins.Offset, (int)origins.Size)) };
        if (envelope.TryGetSection(RmodSectionKind.Declarations, out var declarations))
            image = image with { Declarations = ModuleDeclarationsSection.Decode(image, file.Slice(checked((int)declarations.Offset), checked((int)declarations.Size))) };
        return image;
    }

    private static void RejectUnsupportedSections(RmodV6Envelope envelope)
    {
        foreach (var section in envelope.Sections)
        {
            if (section.Kind is
                RmodSectionKind.Strings or
                RmodSectionKind.ModuleReferences or
                RmodSectionKind.ExportConformance or
                RmodSectionKind.Sites or
                RmodSectionKind.Origins or
                RmodSectionKind.Provisions or
                RmodSectionKind.GenericDispatch or
                RmodSectionKind.ModuleInit or
                RmodSectionKind.Declarations or
                RmodSectionKind.DependencyDigests or
                RmodSectionKind.Types or
                RmodSectionKind.Runtime or
                RmodSectionKind.Functions or
                RmodSectionKind.Code or
                RmodSectionKind.Imports or
                RmodSectionKind.Exports or
                RmodSectionKind.Tokens or
                RmodSectionKind.Templates or
                RmodSectionKind.Instantiations or
                RmodSectionKind.Closures or
                RmodSectionKind.Classes or
                RmodSectionKind.VTables or
                RmodSectionKind.ITables or
                RmodSectionKind.NativeTypes or
                RmodSectionKind.ErrorCodes)
            {
                continue;
            }

            throw new NotSupportedException(
                $"The {section.Kind} section is reserved and must not be used in RMOD.");
        }
    }

    // A reader never re-sorts: the members must already be in the canonical
    // order a writer produces.
    private static ModuleTypeIdentity.Union CanonicalUnion(int index, IEnumerable<ModuleTypeIdentity> members)
    {
        var written = new ModuleTypeIdentity.Union(members
            .Select(static member => new ClosedModuleTypeUse(member, ModuleNullability.Oblivious))
            .ToImmutableArray());
        var canonical = ModuleTypeIdentity.Union.Create(written.Members.Select(static member => member.Identity));
        if (!ModuleTypeIdentityComparer.Instance.Equals(written, canonical))
            throw Malformed($"TYPES entry {index} union members are not distinct and in canonical order.");
        return written;
    }

    private static ImmutableArray<ModuleTypeIdentity> MaterializeTypes(
        RmodV6IdentityImage image)
    {
        var values = new ModuleTypeIdentity?[image.Types.Length];
        var active = new bool[image.Types.Length];

        ModuleTypeIdentity Materialize(int index, int depth)
        {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            if (values[index] is { } existing)
                return existing;
            if (depth > MaximumStructuralTypeDepth)
            {
                throw Malformed(
                    $"TYPES structural nesting exceeds the limit of {MaximumStructuralTypeDepth}.");
            }
            if (active[index])
                throw Malformed("TYPES contains a cyclic structural identity graph.");

            active[index] = true;
            ModuleTypeIdentity value = image.Types[index] switch
            {
                RmodV6TypeRecord.BuiltIn builtIn =>
                    new ModuleTypeIdentity.BuiltIn(builtIn.Kind),
                RmodV6TypeRecord.Nominal nominal =>
                    new ModuleTypeIdentity.Nominal(
                        new ModuleIdentity(image.Strings[checked((int)nominal.ModuleIdentityStringIndex)]),
                        new ModuleNamespace(nominal.NamespaceStringIndexes
                            .Select(value => image.Strings[checked((int)value)])
                            .ToImmutableArray()),
                        image.Strings[checked((int)nominal.NameStringIndex)],
                        nominal.GenericArity),
                RmodV6TypeRecord.Constructed constructed =>
                    new ModuleTypeIdentity.Constructed(
                        Materialize(checked((int)constructed.DefinitionTypeIndex), depth + 1),
                        constructed.Arguments
                            .Select(argument => new ClosedModuleTypeUse(
                                Materialize(checked((int)argument.TypeIndex), depth + 1),
                                argument.Nullability))
                            .ToImmutableArray()),
                RmodV6TypeRecord.Array array =>
                    new ModuleTypeIdentity.Array(new ClosedModuleTypeUse(
                        Materialize(checked((int)array.Element.TypeIndex), depth + 1),
                        array.Element.Nullability)),
                RmodV6TypeRecord.Function function =>
                    new ModuleTypeIdentity.Function(
                        new ClosedModuleTypeUse(
                            Materialize(checked((int)function.ReturnType.TypeIndex), depth + 1),
                            function.ReturnType.Nullability),
                        function.Parameters.Select(parameter =>
                            new ClosedModuleParameterType(
                                new ClosedModuleTypeUse(
                                    Materialize(checked((int)parameter.Type.TypeIndex), depth + 1),
                                    parameter.Type.Nullability),
                                parameter.Passing,
                                parameter.Mutability))
                            .ToImmutableArray()),
                RmodV6TypeRecord.Union union => CanonicalUnion(
                    index,
                    union.Members.Select(member => Materialize(checked((int)member.TypeIndex), depth + 1))),
                RmodV6TypeRecord.Tuple tuple =>
                    new ModuleTypeIdentity.Tuple(tuple.Elements
                        .Select(element => new ClosedModuleTypeUse(
                            Materialize(checked((int)element.TypeIndex), depth + 1),
                            element.Nullability))
                        .ToImmutableArray()),
                RmodV6TypeRecord.StringChoice choice =>
                    new ModuleTypeIdentity.StringChoice(choice.ValueStringIndexes
                        .Select(value => image.Strings[checked((int)value)])
                        .ToImmutableArray()),
                RmodV6TypeRecord.ShapeRecursion recursion => new ModuleTypeIdentity.ShapeRecursion(recursion.Depth),
                RmodV6TypeRecord.Shape shape =>
                    new ModuleTypeIdentity.Shape(shape.Members
                        .Select(member => new ShapeMember(
                            member.KeyText(image.Strings),
                            member.Kind,
                            member.Flags,
                            new ClosedModuleTypeUse(Materialize(checked((int)member.Type.TypeIndex), depth + 1), member.Type.Nullability),
                            member.Parameters
                                .Select(parameter => new ClosedModuleTypeUse(
                                    Materialize(checked((int)parameter.TypeIndex), depth + 1), parameter.Nullability))
                                .ToImmutableArray()) { KeyKind = member.KeyKind })
                        .ToImmutableArray()),
                _ => throw Malformed($"TYPES entry {index} has an unknown structural kind.")
            };
            active[index] = false;
            values[index] = value;
            return value;
        }

        var result = ImmutableArray.CreateBuilder<ModuleTypeIdentity>(image.Types.Length);
        for (var index = 0; index < image.Types.Length; index++)
            result.Add(Materialize(index, 0));
        return result.MoveToImmutable();
    }

    private static ImmutableArray<ModuleImport> DecodeImports(
        ReadOnlySpan<byte> file,
        RmodV6Envelope envelope,
        ModuleStringPool strings,
        ImmutableArray<ModuleTypeIdentity> types)
    {
        if (!envelope.TryGetSection(RmodSectionKind.Imports, out var section))
            return [];

        var cursor = new RmodV6SectionCursor(
            file.Slice(checked((int)section.Offset), checked((int)section.Size)),
            "IMPORTS");
        var hasTokenKind = ReadContractHeader(ref cursor, newest: 2) == 2;
        var count = cursor.ReadCount("import count", minimumItemSize: 1);
        var imports = ImmutableArray.CreateBuilder<ModuleImport>(count);
        for (var index = 0; index < count; index++)
        {
            var kind = cursor.ReadByte($"import {index} kind");
            if (kind == RmodV6ContractSchema.NativeImport)
            {
                var library = ResolveContractString(strings, cursor.ReadUInt32($"import {index} native library"), $"import {index} native library");
                var version = cursor.ReadUInt32($"import {index} native version");
                var iface = ResolveContractString(strings, cursor.ReadUInt32($"import {index} native interface"), $"import {index} native interface");
                var interfaceType = ReadTypeReference(ref cursor, types, $"import {index} native interface type", 0);
                var symbol = ResolveContractString(strings, cursor.ReadUInt32($"import {index} native symbol"), $"import {index} native symbol");
                var flags = cursor.ReadByte($"import {index} native flags");
                if (flags > 2)
                    throw Malformed($"IMPORTS import {index} native flags {flags} are invalid.");
                var isCreate = flags == 1;
                var rightCount = cursor.ReadCount($"import {index} native right count", minimumItemSize: 4);
                var rights = ImmutableArray.CreateBuilder<string>(rightCount);
                for (var right = 0; right < rightCount; right++)
                    rights.Add(ResolveContractString(strings, cursor.ReadUInt32($"import {index} native right"), $"import {index} native right"));
                imports.Add(new ModuleImport.Native(
                    library,
                    version,
                    iface,
                    symbol,
                    isCreate,
                    rights.MoveToImmutable(),
                    ReadContractSignature(ref cursor, types, $"import {index} native signature"),
                    IsStatic: flags == 2,
                    InterfaceType: interfaceType));
                continue;
            }
            var target = ReadContractSymbolIdentity(
                ref cursor,
                strings,
                types,
                $"import {index}");
            imports.Add(kind switch
            {
                RmodV6ContractSchema.CallableImport => new ModuleImport.Callable(
                    target,
                    ReadGenericParameters(ref cursor, $"import {index}"),
                    ReadContractSignature(ref cursor, types, $"import {index} signature")),
                RmodV6ContractSchema.TypeImport => new ModuleImport.Type(
                    target,
                    ReadContractTypeIdentity(ref cursor, types, $"import {index} expected type identity"),
                    ReadFingerprint(ref cursor, $"import {index} fingerprint")),
                RmodV6ContractSchema.TokenImport => new ModuleImport.Token(
                    target,
                    ReadContractClosedUse(ref cursor, types, $"import {index} service type"),
                    ReadTokenKind(ref cursor, hasTokenKind)),
                RmodV6ContractSchema.ErrorCodeImport => new ModuleImport.ErrorCode(
                    target,
                    ReadErrorCodePayload(ref cursor, types, $"import {index}", allowExported: false).Payload),
                _ => throw Malformed($"IMPORTS import {index} has invalid kind {kind}.")
            });
        }
        cursor.RequireEnd();
        if (hasTokenKind && !imports.Any(import => import is ModuleImport.Token))
            throw Malformed("IMPORTS schema 2 requires a provision token import.");
        return imports.MoveToImmutable();
    }

    // NATIVE_TYPES: the type witnesses of the native boundary.
    private static ImmutableArray<NativeTypeWitness> DecodeNativeTypes(
        ReadOnlySpan<byte> file,
        RmodV6Envelope envelope,
        ModuleStringPool strings,
        ImmutableArray<ModuleTypeIdentity> types,
        out ImmutableArray<NativeInterfaceBases> nativeInterfaceBases)
    {
        nativeInterfaceBases = [];
        if (!envelope.TryGetSection(RmodSectionKind.NativeTypes, out var section))
            return [];

        var cursor = new RmodV6SectionCursor(
            file.Slice(checked((int)section.Offset), checked((int)section.Size)),
            "NATIVE_TYPES");
        ReadContractHeader(ref cursor);
        var count = cursor.ReadCount("native type count", minimumItemSize: 5);
        var witnesses = ImmutableArray.CreateBuilder<NativeTypeWitness>(count);
        for (var index = 0; index < count; index++)
        {
            var type = ReadTypeId(ref cursor, types.Length, $"native type {index}");
            if (index > 0 && type.Value <= witnesses[index - 1].Type.Value)
                throw Malformed($"NATIVE_TYPES entry {index} is not in increasing type order.");
            var fieldCount = cursor.ReadCount($"native type {index} field count", minimumItemSize: 5);
            var fields = ImmutableArray.CreateBuilder<NativeWitnessField>(fieldCount);
            for (var field = 0; field < fieldCount; field++)
            {
                var name = ResolveContractString(
                    strings,
                    cursor.ReadUInt32($"native type {index} field {field} name"),
                    $"native type {index} field {field} name");
                fields.Add(new NativeWitnessField(
                    name,
                    ReadTypeReference(ref cursor, types, $"native type {index} field {field} type", 0)));
            }
            witnesses.Add(new NativeTypeWitness(type, fields.MoveToImmutable()));
        }
        var bases = ImmutableArray<NativeInterfaceBases>.Empty;
        if (!cursor.IsAtEnd)
        {
            var interfaceCount = cursor.ReadCount("native interface count", minimumItemSize: 5);
            var builder = ImmutableArray.CreateBuilder<NativeInterfaceBases>(interfaceCount);
            for (var index = 0; index < interfaceCount; index++)
            {
                var type = ReadTypeId(ref cursor, types.Length, $"native interface {index}");
                if (index > 0 && type.Value <= builder[index - 1].Interface.Value)
                    throw Malformed($"NATIVE_TYPES interface {index} is not in increasing type order.");
                var baseCount = cursor.ReadCount($"native interface {index} base count", minimumItemSize: 4);
                var list = ImmutableArray.CreateBuilder<ModuleTypeId>(baseCount);
                for (var item = 0; item < baseCount; item++)
                    list.Add(ReadTypeId(ref cursor, types.Length, $"native interface {index} base {item}"));
                builder.Add(new NativeInterfaceBases(type, list.MoveToImmutable()));
            }
            bases = builder.MoveToImmutable();
        }
        cursor.RequireEnd();
        nativeInterfaceBases = bases;
        return witnesses.MoveToImmutable();
    }

    private static FrozenArena<ModuleTokenId, TokenDefinition> DecodeTokens(
        ReadOnlySpan<byte> file,
        RmodV6Envelope envelope,
        ModuleStringPool strings,
        ImmutableArray<ModuleTypeIdentity> types)
    {
        if (!envelope.TryGetSection(RmodSectionKind.Tokens, out var section))
            return FrozenArena<ModuleTokenId, TokenDefinition>.Empty;

        var cursor = new RmodV6SectionCursor(
            file.Slice(checked((int)section.Offset), checked((int)section.Size)),
            "TOKENS");
        if (ReadContractHeader(ref cursor, newest: 2) != 2)
            throw Malformed("TOKENS requires explicit kinds.");
        var count = cursor.ReadCount("token definition count", minimumItemSize: 1);
        var tokens = ImmutableArray.CreateBuilder<TokenDefinition>(count);
        for (var index = 0; index < count; index++)
        {
            var token = new TokenDefinition(
                ReadContractSymbolIdentity(
                    ref cursor,
                    strings,
                    types,
                    $"token definition {index}"),
                ReadContractClosedUse(
                    ref cursor,
                    types,
                    $"token definition {index} service type"),
                ReadTokenKind(ref cursor, true));
            tokens.Add(token);
        }
        cursor.RequireEnd();
        return new FrozenArena<ModuleTokenId, TokenDefinition>(tokens.MoveToImmutable());
    }

    [ThreadStatic] private static int providerDepth;

    private static ModuleContract DecodeExports(
        ReadOnlySpan<byte> file,
        RmodV6Envelope envelope,
        ModuleStringPool strings,
        ImmutableArray<ModuleTypeIdentity> types,
        ImmutableArray<ModuleReference> references,
        int functionCount,
        int templateCount,
        int typeTemplateCount,
        int tokenCount)
    {
        if (!envelope.TryGetSection(RmodSectionKind.Exports, out var section))
            return new ModuleContract([], [], []);

        var cursor = new RmodV6SectionCursor(
            file.Slice(checked((int)section.Offset), checked((int)section.Size)),
            "EXPORTS");
        var schema = ReadExportsContractHeader(ref cursor);

        var providers = new List<VerifiedModuleFile>();
        if (schema == RmodV6ContractSchema.ExportsReExportVersion)
        {
            if (providerDepth >= RmodV6ContractSchema.MaximumProviderDepth)
                throw Malformed("EXPORTS provider nesting limit exceeded.");
            var count = cursor.ReadCount("provider count", minimumItemSize: 1);
            if (count == 0) throw Malformed("EXPORTS has no re-export providers.");
            var ordinals = references.ToLookup(reference => reference.Identity);
            uint? previous = null;
            providerDepth++;
            try
            {
                for (var i = 0; i < count; ++i)
                {
                    var length = cursor.ReadIntValue("provider evidence length");
                    var provider = VerifiedModuleFile.Read(cursor.ReadBytes(length, "provider evidence"));
                    if (ordinals[provider.Image.Identity].Take(2).ToArray() is not [var reference] ||
                        previous >= reference.Ordinal.Value)
                        throw Malformed("EXPORTS providers must be distinct and ordered.");
                    previous = reference.Ordinal.Value;
                    providers.Add(provider);
                }
            }
            finally { providerDepth--; }
        }
        var typeCount = cursor.ReadCount("exported type count", minimumItemSize: 1);
        var exportedTypes = ImmutableArray.CreateBuilder<ExportedType>(typeCount);
        var intrinsicRoles = new HashSet<ExportedIntrinsicTypeRole>();
        for (var index = 0; index < typeCount; index++)
        {
            var exported = ReadExportedType(
                ref cursor,
                strings,
                types,
                typeTemplateCount,
                providers,
                index);
            if (exported.Body is not ExportedTypeBody.ReExport && exported.IntrinsicRole != ExportedIntrinsicTypeRole.Ordinary &&
                !intrinsicRoles.Add(exported.IntrinsicRole))
            {
                throw Malformed(
                    $"EXPORTS repeats intrinsic type role {exported.IntrinsicRole}.");
            }
            exportedTypes.Add(exported);
        }

        if (exportedTypes.Select(t => t.Body).OfType<ExportedTypeBody.ReExport>()
            .Select(b => b.Provider).Distinct().Count() != providers.Count)
            throw Malformed("EXPORTS has unused provider evidence.");
        var callableCount = cursor.ReadCount("exported callable count", minimumItemSize: 1);
        var callables = ImmutableArray.CreateBuilder<ExportedCallable>(callableCount);
        for (var index = 0; index < callableCount; index++)
        {
            callables.Add(ReadExportedCallable(
                ref cursor,
                strings,
                types,
                functionCount,
                templateCount,
                index));
        }

        var tokenExportCount = cursor.ReadCount("exported token count", minimumItemSize: 1);
        var exportedTokens = ImmutableArray.CreateBuilder<ExportedToken>(tokenExportCount);
        for (var index = 0; index < tokenExportCount; index++)
        {
            exportedTokens.Add(ReadExportedToken(
                ref cursor,
                strings,
                types,
                tokenCount,
                index));
        }
        if (schema >= RmodV6ContractSchema.ExportsDefaultsVersion)
        {
            var defaults = cursor.ReadCount("field default count", minimumItemSize: 3);
            var seen = new HashSet<(int, int)>();
            for (var index = 0; index < defaults; index++)
            {
                var typeIndex = cursor.ReadIntValue("field default exported type index");
                var fieldIndex = cursor.ReadIntValue("field default field index");
                if (typeIndex >= exportedTypes.Count || exportedTypes[typeIndex].Body is ExportedTypeBody.ReExport || fieldIndex >= exportedTypes[typeIndex].Descriptor.Fields.Length ||
                    !seen.Add((typeIndex, fieldIndex)))
                    throw Malformed("EXPORTS field default repeats a field or has an invalid index.");
                var value = ReadTypeReference(ref cursor, types, "field default record", 0);
                if (value is not ModuleTypeReference.Closed { Type.Nullability: ModuleNullability.NonNullable,
                    Type.Identity: ModuleTypeIdentity.Nominal { GenericArity: 0 } } ||
                    exportedTypes[typeIndex].Descriptor.Fields[fieldIndex].Storage != CompilerValueKind.Reference)
                    throw Malformed("EXPORTS field default requires a closed nonnullable record reference.");
                var exported = exportedTypes[typeIndex];
                exportedTypes[typeIndex] = exported with { Descriptor = exported.Descriptor with
                {
                    Fields = exported.Descriptor.Fields.SetItem(fieldIndex,
                        exported.Descriptor.Fields[fieldIndex] with { DefaultRecord = value })
                } };
            }
        }
        var obligations = ImmutableArray<ShapeObligation>.Empty;
        if (schema >= RmodV6ContractSchema.ExportsObligationsVersion)
        {
            var count = cursor.ReadCount("shape obligation count", minimumItemSize: 8);
            if (count == 0 && schema == RmodV6ContractSchema.ExportsObligationsVersion)
                throw Malformed("EXPORTS schema 4 has no shape obligations.");
            var rows = ImmutableArray.CreateBuilder<ShapeObligation>(count);
            for (var index = 0; index < count; index++)
            {
                var source = cursor.ReadUInt32($"shape obligation {index} source");
                var target = cursor.ReadUInt32($"shape obligation {index} target");
                if (source >= (uint)types.Length || target >= (uint)types.Length ||
                    types[checked((int)source)] is not ModuleTypeIdentity.Shape sourceShape ||
                    types[checked((int)target)] is not ModuleTypeIdentity.Shape targetShape)
                    throw Malformed($"EXPORTS shape obligation {index} does not name two shapes.");
                rows.Add(new ShapeObligation(sourceShape, targetShape));
            }
            obligations = rows.MoveToImmutable();
        }
        cursor.RequireEnd();
        return new ModuleContract(
            exportedTypes.MoveToImmutable(),
            callables.MoveToImmutable(),
            exportedTokens.MoveToImmutable())
        {
            ShapeObligations = obligations,
        };
    }

    private static ExportedType ReadExportedType(
        ref RmodV6SectionCursor cursor,
        ModuleStringPool strings,
        ImmutableArray<ModuleTypeIdentity> types,
        int typeTemplateCount,
        List<VerifiedModuleFile> providers,
        int index)
    {
        var context = $"exported type {index}";
        var identity = ReadContractSymbolIdentity(ref cursor, strings, types, context);
        var typeId = ReadTypeId(ref cursor, types.Length, $"{context} nominal type");
        var nominal = types[typeId.Value - 1] as
            ModuleTypeIdentity.Nominal
            ?? throw Malformed($"EXPORTS {context} nominal type is not nominal.");
        var bodyKind = cursor.ReadByte($"{context} body kind");
        if (bodyKind == RmodV6ContractSchema.ReExportTypeBody)
        {
            var providerIndex = cursor.ReadUInt32("re-export provider");
            var exportIndex = cursor.ReadUInt32("re-export definition");
            if (providerIndex >= providers.Count) throw Malformed("EXPORTS re-export provider is missing.");
            var provider = providers[(int)providerIndex];
            if (exportIndex >= provider.Image.Contract.Types.Length) throw Malformed("EXPORTS re-export definition is missing.");
            var definition = provider.Image.Contract.Types[(int)exportIndex];
            return definition with { Type = nominal, Identity = identity, Body = new ExportedTypeBody.ReExport(typeId, provider, (int)exportIndex) };
        }
        ExportedTypeBody body = bodyKind switch
        {
            RmodV6ContractSchema.ClosedTypeBody => new ExportedTypeBody.Closed(
                ReadTypeId(ref cursor, types.Length, $"{context} closed body")),
            RmodV6ContractSchema.TypeTemplateBody => new ExportedTypeBody.Template(
                ReadTypeTemplateIndex(ref cursor, typeTemplateCount, $"{context} template body")),
            _ => throw Malformed($"EXPORTS {context} has invalid body kind {bodyKind}.")
        };

        var descriptorKind = ReadExportedTypeKind(
            cursor.ReadByte($"{context} descriptor kind"),
            context);
        var intrinsicRole = ReadExportedIntrinsicTypeRole(
            cursor.ReadByte($"{context} intrinsic type role"),
            context);
        var baseType = ReadOptionalTypeReference(
            ref cursor,
            types,
            $"{context} base type");

        var interfaceCount = cursor.ReadCount($"{context} interface count", minimumItemSize: 1);
        var interfaces = ImmutableArray.CreateBuilder<ModuleTypeReference>(interfaceCount);
        for (var interfaceIndex = 0; interfaceIndex < interfaceCount; interfaceIndex++)
        {
            interfaces.Add(ReadTypeReference(
                ref cursor,
                types,
                $"{context} interface {interfaceIndex}",
                0));
        }

        var fieldCount = cursor.ReadCount($"{context} field count", minimumItemSize: 1);
        var fields = ImmutableArray.CreateBuilder<ExportedField>(fieldCount);
        for (var fieldIndex = 0; fieldIndex < fieldCount; fieldIndex++)
        {
            var fieldContext = $"{context} field {fieldIndex}";
            var (memberName, symbolKey, wellKnown) = ReadMemberKey(ref cursor, strings, fieldContext);
            fields.Add(new ExportedField(
                memberName,
                ReadTypeReference(ref cursor, types, $"{fieldContext} type", 0),
                ReadContractValueKind(cursor.ReadByte($"{fieldContext} storage kind"), fieldContext),
                ReadBoolean(ref cursor, $"{fieldContext} mutability")) { SymbolKey = symbolKey, WellKnownKey = wellKnown });
        }

        var methodCount = cursor.ReadCount($"{context} method count", minimumItemSize: 1);
        var methods = ImmutableArray.CreateBuilder<ExportedMethod>(methodCount);
        for (var methodIndex = 0; methodIndex < methodCount; methodIndex++)
        {
            var methodContext = $"{context} method {methodIndex}";
            var methodIdentity = ReadContractSymbolIdentity(
                ref cursor,
                strings,
                types,
                methodContext);
            var (memberName, symbolKey, wellKnown) = ReadMemberKey(ref cursor, strings, methodContext);
            methods.Add(new ExportedMethod(
                methodIdentity,
                memberName,
                ReadGenericParameters(ref cursor, methodContext),
                ReadContractSignature(ref cursor, types, $"{methodContext} signature"),
                ReadOptionalUInt32(ref cursor, $"{methodContext} virtual slot"),
                ReadOptionalUInt32(ref cursor, $"{methodContext} interface slot")) { SymbolKey = symbolKey, WellKnownKey = wellKnown });
        }

        var aliasTarget = ReadOptionalTypeReference(
            ref cursor,
            types,
            $"{context} alias target");
        var fingerprint = ReadFingerprint(ref cursor, $"{context} fingerprint");
        return new ExportedType(
            identity,
            nominal,
            body,
            new ExportedTypeDescriptor(
                descriptorKind,
                baseType,
                interfaces.MoveToImmutable(),
                fields.MoveToImmutable(),
                methods.MoveToImmutable(),
                aliasTarget),
            fingerprint,
            intrinsicRole);
    }

    private static ExportedCallable ReadExportedCallable(
        ref RmodV6SectionCursor cursor,
        ModuleStringPool strings,
        ImmutableArray<ModuleTypeIdentity> types,
        int functionCount,
        int templateCount,
        int index)
    {
        var context = $"exported callable {index}";
        var identity = ReadContractSymbolIdentity(ref cursor, strings, types, context);
        var parameters = ReadGenericParameters(ref cursor, context);
        var signature = ReadContractSignature(ref cursor, types, $"{context} signature");
        var bodyKind = cursor.ReadByte($"{context} body kind");
        ExportedCallableBody body = bodyKind switch
        {
            RmodV6ContractSchema.FunctionBody => new ExportedCallableBody.Function(
                ReadFunctionIndex(ref cursor, functionCount, $"{context} function body")),
            RmodV6ContractSchema.CallableTemplateBody => new ExportedCallableBody.Template(
                ReadTemplateIndex(ref cursor, templateCount, $"{context} template body")),
            _ => throw Malformed($"EXPORTS {context} has invalid body kind {bodyKind}.")
        };
        return new ExportedCallable(identity, parameters, signature, body);
    }

    private static ExportedToken ReadExportedToken(
        ref RmodV6SectionCursor cursor,
        ModuleStringPool strings,
        ImmutableArray<ModuleTypeIdentity> types,
        int tokenCount,
        int index)
    {
        var context = $"exported token {index}";
        return new ExportedToken(
            ReadContractSymbolIdentity(ref cursor, strings, types, context),
            ReadTokenId(ref cursor, tokenCount, $"{context} token"),
            ReadContractClosedUse(ref cursor, types, $"{context} service type"), default);
    }

    private static (string Name, string? Symbol, string? WellKnown) ReadMemberKey(ref RmodV6SectionCursor cursor,
        ModuleStringPool strings, WireLabel context)
    {
        var tagged = cursor.ReadUInt32($"{context} member key");
        if (tagged >> 30 == 2 && WellKnownSymbols.Name(tagged & 0x3fffffff) is { } name)
            return (ResolveContractString(strings, cursor.ReadUInt32($"{context} executable name"), context), null, name);
        var key = ResolveContractString(strings, tagged & 0x3fffffff, context);
        return (tagged >> 30) switch
        {
            0 => (key, null, null),
            1 => (ResolveContractString(strings, cursor.ReadUInt32($"{context} executable name"), context), key, null),
            _ => throw Malformed($"{context} has an unknown member key kind.")
        };
    }

    private static TokenKind ReadTokenKind(ref RmodV6SectionCursor cursor, bool hasTokenKind)
    {
        if (!hasTokenKind)
            throw Malformed("A token import needs an explicit kind.");
        var kind = cursor.ReadByte("token kind");
        return kind is (byte)TokenKind.Provision or (byte)TokenKind.SymbolDeclaration
            ? (TokenKind)kind
            : throw Malformed($"{cursor.SectionName} contains unknown token kind {kind}.");
    }

    private static ushort ReadContractHeader(ref RmodV6SectionCursor cursor, ushort newest = RmodV6ContractSchema.Version)
    {
        var version = cursor.ReadUInt16("schema version");
        if (version < RmodV6ContractSchema.Version || version > newest)
        {
            throw Malformed(
                $"{cursor.SectionName} schema version {version} is not supported; " +
                $"expected {RmodV6ContractSchema.Version}.");
        }
        var flags = cursor.ReadUInt16("section flags");
        if (flags != RmodV6ContractSchema.Flags)
            throw Malformed($"{cursor.SectionName} contains unknown section flags 0x{flags:x4}.");
        return version;
    }

    private static ushort ReadExportsContractHeader(ref RmodV6SectionCursor cursor)
    {
        var version = cursor.ReadUInt16("schema version");
        if (version is not (RmodV6ContractSchema.ExportsVersion or RmodV6ContractSchema.ExportsDefaultsVersion or
            RmodV6ContractSchema.ExportsObligationsVersion or RmodV6ContractSchema.ExportsReExportVersion))
        {
            throw Malformed(
                $"{cursor.SectionName} schema version {version} is not supported; " +
                $"expected {RmodV6ContractSchema.ExportsVersion}, {RmodV6ContractSchema.ExportsDefaultsVersion} or " +
                $"{RmodV6ContractSchema.ExportsObligationsVersion} or {RmodV6ContractSchema.ExportsReExportVersion}.");
        }
        var flags = cursor.ReadUInt16("section flags");
        if (flags != RmodV6ContractSchema.Flags)
            throw Malformed($"{cursor.SectionName} contains unknown section flags 0x{flags:x4}.");
        return version;
    }

    private static SymbolIdentity ReadContractSymbolIdentity(
        ref RmodV6SectionCursor cursor,
        ModuleStringPool strings,
        ImmutableArray<ModuleTypeIdentity> types,
        WireLabel context)
    {
        var ownerKind = cursor.ReadByte($"{context} owner kind");
        SymbolOwnerIdentity owner = ownerKind switch
        {
            RmodV6ContractSchema.NamespaceOwner => ReadContractNamespaceOwner(
                ref cursor,
                strings,
                context),
            RmodV6ContractSchema.TypeOwner => ReadContractTypeOwner(
                ref cursor,
                types,
                context),
            _ => throw Malformed(
                $"{cursor.SectionName} {context} has invalid owner kind {ownerKind}.")
        };
        var nameIndex = cursor.ReadUInt32($"{context} name string index");
        var name = ResolveContractString(strings, nameIndex, $"{context} name");
        var declarationKind = ReadContractDeclarationKind(
            cursor.ReadByte($"{context} declaration kind"),
            cursor.SectionName,
            context);
        var genericArity = cursor.ReadUInt32($"{context} declared generic arity");
        return new SymbolIdentity(owner, name, declarationKind, genericArity);
    }

    private static SymbolOwnerIdentity.Namespace ReadContractNamespaceOwner(
        ref RmodV6SectionCursor cursor,
        ModuleStringPool strings,
        WireLabel context)
    {
        var moduleIndex = cursor.ReadUInt32($"{context} owner module string index");
        var moduleValue = ResolveContractString(strings, moduleIndex, $"{context} owner module");
        ModuleIdentity module;
        try
        {
            module = new ModuleIdentity(moduleValue);
        }
        catch (ArgumentException error)
        {
            throw Malformed($"{cursor.SectionName} {context} owner module identity is invalid.", error);
        }

        var count = cursor.ReadCount($"{context} owner namespace segment count", cursor.Compact ? 1 : sizeof(uint));
        var segments = ImmutableArray.CreateBuilder<string>(count);
        for (var index = 0; index < count; index++)
        {
            var stringIndex = cursor.ReadUInt32($"{context} owner namespace segment {index}");
            segments.Add(ResolveContractString(
                strings,
                stringIndex,
                $"{context} owner namespace segment {index}"));
        }
        return new SymbolOwnerIdentity.Namespace(module, new ModuleNamespace(segments.MoveToImmutable()));
    }

    private static SymbolOwnerIdentity.Type ReadContractTypeOwner(
        ref RmodV6SectionCursor cursor,
        ImmutableArray<ModuleTypeIdentity> types,
        WireLabel context)
    {
        var owner = ReadContractTypeIdentity(ref cursor, types, $"{context} owner type");
        if (owner is not ModuleTypeIdentity.Nominal nominal)
            throw Malformed($"{cursor.SectionName} {context} owner type is not nominal.");
        return new SymbolOwnerIdentity.Type(nominal);
    }

    private static ImmutableArray<GenericParameterDeclaration> ReadGenericParameters(
        ref RmodV6SectionCursor cursor,
        WireLabel context)
    {
        var count = cursor.ReadCount($"{context} generic parameter count", minimumItemSize: 5);
        var parameters = ImmutableArray.CreateBuilder<GenericParameterDeclaration>(count);
        for (var index = 0; index < count; index++)
        {
            parameters.Add(new GenericParameterDeclaration(
                ReadGenericOwner(
                    cursor.ReadByte($"{context} generic parameter {index} owner"),
                    cursor.SectionName,
                    $"{context} generic parameter {index}"),
                cursor.ReadUInt32($"{context} generic parameter {index} ordinal")));
        }
        return parameters.MoveToImmutable();
    }

    private static FunctionSignature ReadContractSignature(
        ref RmodV6SectionCursor cursor,
        ImmutableArray<ModuleTypeIdentity> types,
        WireLabel context)
    {
        var count = cursor.ReadCount($"{context} parameter count", minimumItemSize: 3);
        var parameters = ImmutableArray.CreateBuilder<ModuleParameterType>(count);
        for (var index = 0; index < count; index++)
        {
            parameters.Add(new ModuleParameterType(
                ReadTypeReference(ref cursor, types, $"{context} parameter {index}", 0),
                ReadContractPassStyle(
                    cursor.ReadByte($"{context} parameter {index} pass style"),
                    cursor.SectionName,
                    $"{context} parameter {index}"),
                ReadContractMutability(
                    cursor.ReadByte($"{context} parameter {index} mutability"),
                    cursor.SectionName,
                    $"{context} parameter {index}")));
        }
        return new FunctionSignature(
            parameters.MoveToImmutable(),
            ReadTypeReference(ref cursor, types, $"{context} return type", 0));
    }

    private static ModuleTypeReference ReadTypeReference(
        ref RmodV6SectionCursor cursor,
        ImmutableArray<ModuleTypeIdentity> types,
        WireLabel context,
        int depth)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        if (depth > MaximumStructuralTypeDepth)
        {
            throw Malformed(
                $"{cursor.SectionName} {context} exceeds the type-reference nesting limit " +
                $"of {MaximumStructuralTypeDepth}.");
        }

        var kind = cursor.ReadByte($"{context} kind");
        return kind switch
        {
            RmodV6ContractSchema.ClosedTypeReference => new ModuleTypeReference.Closed(
                ReadContractClosedUse(ref cursor, types, context)),
            RmodV6ContractSchema.GenericParameterTypeReference =>
                new ModuleTypeReference.GenericParameter(
                    ReadGenericOwner(
                        cursor.ReadByte($"{context} generic owner"),
                        cursor.SectionName,
                        context),
                    cursor.ReadUInt32($"{context} generic ordinal"),
                    ReadContractNullability(
                        cursor.ReadByte($"{context} nullability"),
                        cursor.SectionName,
                        context)),
            RmodV6ContractSchema.ConstructedTypeReference =>
                ReadConstructedTypeReference(ref cursor, types, context, depth),
            RmodV6ContractSchema.ArrayTypeReference => new ModuleTypeReference.Array(
                ReadTypeReference(ref cursor, types, $"{context} element", depth + 1),
                ReadContractNullability(
                    cursor.ReadByte($"{context} nullability"),
                    cursor.SectionName,
                    context)),
            RmodV6ContractSchema.FunctionTypeReference =>
                ReadFunctionTypeReference(ref cursor, types, context, depth),
            _ => throw Malformed(
                $"{cursor.SectionName} {context} has invalid type-reference kind {kind}.")
        };
    }

    private static ModuleTypeReference.Constructed ReadConstructedTypeReference(
        ref RmodV6SectionCursor cursor,
        ImmutableArray<ModuleTypeIdentity> types,
        WireLabel context,
        int depth)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        var definition = ReadContractTypeIdentity(ref cursor, types, $"{context} definition");
        if (definition is not ModuleTypeIdentity.Nominal)
            throw Malformed($"{cursor.SectionName} {context} definition is not nominal.");
        var count = cursor.ReadCount($"{context} argument count", minimumItemSize: 1);
        var arguments = ImmutableArray.CreateBuilder<ModuleTypeReference>(count);
        for (var index = 0; index < count; index++)
        {
            arguments.Add(ReadTypeReference(
                ref cursor,
                types,
                $"{context} argument {index}",
                depth + 1));
        }
        var nullability = ReadContractNullability(
            cursor.ReadByte($"{context} nullability"),
            cursor.SectionName,
            context);
        return new ModuleTypeReference.Constructed(
            definition,
            arguments.MoveToImmutable(),
            nullability);
    }

    private static ModuleTypeReference.Function ReadFunctionTypeReference(
        ref RmodV6SectionCursor cursor,
        ImmutableArray<ModuleTypeIdentity> types,
        WireLabel context,
        int depth)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        var returnType = ReadTypeReference(ref cursor, types, $"{context} return type", depth + 1);
        var count = cursor.ReadCount($"{context} parameter count", minimumItemSize: 3);
        var parameters = ImmutableArray.CreateBuilder<ModuleParameterType>(count);
        for (var index = 0; index < count; index++)
        {
            parameters.Add(new ModuleParameterType(
                ReadTypeReference(
                    ref cursor,
                    types,
                    $"{context} parameter {index}",
                    depth + 1),
                ReadContractPassStyle(
                    cursor.ReadByte($"{context} parameter {index} pass style"),
                    cursor.SectionName,
                    $"{context} parameter {index}"),
                ReadContractMutability(
                    cursor.ReadByte($"{context} parameter {index} mutability"),
                    cursor.SectionName,
                    $"{context} parameter {index}")));
        }
        return new ModuleTypeReference.Function(
            returnType,
            parameters.MoveToImmutable(),
            ReadContractNullability(
                cursor.ReadByte($"{context} nullability"),
                cursor.SectionName,
                context));
    }

    private static ClosedModuleTypeUse ReadContractClosedUse(
        ref RmodV6SectionCursor cursor,
        ImmutableArray<ModuleTypeIdentity> types,
        WireLabel context) => new(
            ReadContractTypeIdentity(ref cursor, types, context),
            ReadContractNullability(
                cursor.ReadByte($"{context} nullability"),
                cursor.SectionName,
                context));

    private static ModuleTypeIdentity ReadContractTypeIdentity(
        ref RmodV6SectionCursor cursor,
        ImmutableArray<ModuleTypeIdentity> types,
        WireLabel context)
    {
        var index = cursor.ReadUInt32($"{context} type index");
        if (index >= (uint)types.Length)
            throw Malformed($"{cursor.SectionName} {context} type index {index} is out of range.");
        return types[checked((int)index)];
    }

    private static ModuleTypeReference? ReadOptionalTypeReference(
        ref RmodV6SectionCursor cursor,
        ImmutableArray<ModuleTypeIdentity> types,
        WireLabel context) => cursor.ReadByte($"{context} presence") switch
        {
            0 => null,
            1 => ReadTypeReference(ref cursor, types, context, 0),
            var value => throw Malformed(
                $"{cursor.SectionName} {context} has invalid presence value {value}.")
        };

    private static uint? ReadOptionalUInt32(ref RmodV6SectionCursor cursor, WireLabel context) =>
        cursor.ReadByte($"{context} presence") switch
        {
            0 => null,
            1 => cursor.ReadUInt32(context),
            var value => throw Malformed(
                $"{cursor.SectionName} {context} has invalid presence value {value}.")
        };

    private static bool ReadBoolean(ref RmodV6SectionCursor cursor, WireLabel context) =>
        cursor.ReadByte(context) switch
        {
            0 => false,
            1 => true,
            var value => throw Malformed(
                $"{cursor.SectionName} {context} has invalid boolean value {value}.")
        };

    private static TypeContractFingerprint ReadFingerprint(
        ref RmodV6SectionCursor cursor,
        WireLabel context) => new(
            cursor.ReadUInt64($"{context} component A"),
            cursor.ReadUInt64($"{context} component B"),
            cursor.ReadUInt64($"{context} component C"),
            cursor.ReadUInt64($"{context} component D"));

    private static Caldril.Bytecode.FunctionIndex ReadFunctionIndex(
        ref RmodV6SectionCursor cursor,
        int count,
        WireLabel context)
    {
        var index = cursor.ReadUInt32($"{context} index");
        if (index >= (uint)count)
            throw Malformed($"{cursor.SectionName} {context} index {index} is out of range.");
        return new Caldril.Bytecode.FunctionIndex(index);
    }

    private static ModuleDispatchTarget ReadDispatchTarget(
        ref RmodV6SectionCursor cursor,
        int functionCount,
        ImmutableArray<ModuleImport> imports,
        WireLabel context)
    {
        var encoded = cursor.ReadUInt32($"{context} binding");
        if (encoded == RmodV6ContractSchema.InheritedDispatchTarget)
            return ModuleDispatchTarget.Inherited.Instance;
        if ((encoded & RmodV6ContractSchema.ImportedDispatchTargetTag) == 0)
        {
            if (encoded >= (uint)functionCount)
            {
                throw Malformed(
                    $"{cursor.SectionName} {context} function index {encoded} is out of range.");
            }
            return new ModuleDispatchTarget.Local(new Caldril.Bytecode.FunctionIndex(encoded));
        }

        var importIndex = encoded & ~RmodV6ContractSchema.ImportedDispatchTargetTag;
        if (importIndex >= (uint)imports.Length ||
            imports[checked((int)importIndex)] is not ModuleImport.Callable
                { ExpectedParameters.IsEmpty: true })
        {
            throw Malformed(
                $"{cursor.SectionName} {context} callable import index {importIndex} is invalid.");
        }
        return new ModuleDispatchTarget.Imported(new Caldril.Bytecode.ImportIndex(importIndex));
    }

    private static TemplateIndex ReadTemplateIndex(
        ref RmodV6SectionCursor cursor,
        int count,
        WireLabel context)
    {
        var index = cursor.ReadUInt32($"{context} index");
        if (index >= (uint)count)
            throw Malformed($"{cursor.SectionName} {context} index {index} is out of range.");
        return new TemplateIndex(index);
    }

    private static TypeTemplateIndex ReadTypeTemplateIndex(
        ref RmodV6SectionCursor cursor,
        int count,
        WireLabel context)
    {
        var index = cursor.ReadUInt32($"{context} index");
        if (index >= (uint)count)
            throw Malformed($"{cursor.SectionName} {context} index {index} is out of range.");
        return new TypeTemplateIndex(index);
    }

    private static ModuleTypeId ReadTypeId(
        ref RmodV6SectionCursor cursor,
        int count,
        WireLabel context)
    {
        var index = cursor.ReadUInt32($"{context} type index");
        if (index >= (uint)count)
            throw Malformed($"{cursor.SectionName} {context} type index {index} is out of range.");
        return new ModuleTypeId(checked((int)index + 1));
    }

    private static ModuleTokenId ReadTokenId(
        ref RmodV6SectionCursor cursor,
        int count,
        WireLabel context)
    {
        var index = cursor.ReadUInt32($"{context} index");
        if (index >= (uint)count)
            throw Malformed($"{cursor.SectionName} {context} index {index} is out of range.");
        return new ModuleTokenId(checked((int)index + 1));
    }

    private static string ResolveContractString(
        ModuleStringPool strings,
        uint index,
        WireLabel context)
    {
        if (index >= (uint)strings.Count)
            throw Malformed($"Contract {context} string index {index} is out of range.");
        return strings.Values[checked((int)index)];
    }

    private static SymbolDeclarationKind ReadContractDeclarationKind(
        byte value,
        string section,
        WireLabel context) => value switch
    {
        RmodV6ContractSchema.FreeFunction => SymbolDeclarationKind.FreeFunction,
        RmodV6ContractSchema.StaticMethod => SymbolDeclarationKind.StaticMethod,
        RmodV6ContractSchema.InstanceMethod => SymbolDeclarationKind.InstanceMethod,
        RmodV6ContractSchema.TypeDeclaration => SymbolDeclarationKind.Type,
        RmodV6ContractSchema.TokenDeclaration => SymbolDeclarationKind.Token,
        RmodV6ContractSchema.Constructor => SymbolDeclarationKind.Constructor,
        RmodV6ContractSchema.ErrorCodeDeclaration => SymbolDeclarationKind.ErrorCode,
        _ => throw Malformed($"{section} {context} has invalid declaration kind {value}.")
    };

    private static GenericParameterOwnerKind ReadGenericOwner(
        byte value,
        string section,
        WireLabel context) => value switch
    {
        RmodV6ContractSchema.TypeParameterOwner => GenericParameterOwnerKind.Type,
        RmodV6ContractSchema.FunctionParameterOwner => GenericParameterOwnerKind.Function,
        _ => throw Malformed($"{section} {context} has invalid generic owner {value}.")
    };

    private static ModulePassStyle ReadContractPassStyle(
        byte value,
        string section,
        WireLabel context) =>
        RmodV6PassStyleCodec.TryFromWire(value, out var passStyle)
            ? passStyle
            : throw Malformed($"{section} {context} has invalid pass style {value}.");

    private static ModuleMutability ReadContractMutability(
        byte value,
        string section,
        WireLabel context) =>
        RmodV6MutabilityCodec.TryFromWire(value, out var mutability)
            ? mutability
            : throw Malformed($"{section} {context} has invalid mutability {value}.");

    private static ModuleNullability ReadContractNullability(
        byte value,
        string section,
        WireLabel context) =>
        RmodV6NullabilityCodec.TryFromWire(value, out var nullability)
            ? nullability
            : throw Malformed($"{section} {context} has invalid nullability {value}.");

    private static CompilerValueKind ReadContractValueKind(byte value, WireLabel context) =>
        RmodV6ValueKindCodec.TryFromWire(value, out var kind)
            ? kind
            : throw Malformed($"EXPORTS {context} has invalid storage kind {value}.");

    private static ExportedTypeKind ReadExportedTypeKind(byte value, WireLabel context) => value switch
    {
        RmodV6ContractSchema.ClassType => ExportedTypeKind.Class,
        RmodV6ContractSchema.InterfaceType => ExportedTypeKind.Interface,
        RmodV6ContractSchema.StructType => ExportedTypeKind.Struct,
        RmodV6ContractSchema.RecordType => ExportedTypeKind.Record,
        RmodV6ContractSchema.EnumType => ExportedTypeKind.Enum,
        RmodV6ContractSchema.AliasType => ExportedTypeKind.Alias,
        _ => throw Malformed($"EXPORTS {context} has invalid descriptor kind {value}.")
    };

    private static ExportedIntrinsicTypeRole ReadExportedIntrinsicTypeRole(
        byte value,
        WireLabel context) => Enum.IsDefined((ExportedIntrinsicTypeRole)value)
            ? (ExportedIntrinsicTypeRole)value
            : throw Malformed(
                $"EXPORTS {context} has invalid intrinsic type role {value}.");

    private static (
        FrozenArena<InstantiationRequestId, InstantiationRequest> Requests,
        ImmutableArray<InstantiationRequestId> Roots) DecodeInstantiations(
        ReadOnlySpan<byte> file,
        RmodV6Envelope envelope,
        ModuleStringPool strings,
        ImmutableArray<ModuleTypeIdentity> types)
    {
        if (!envelope.TryGetSection(RmodSectionKind.Instantiations, out var section))
        {
            return (
                FrozenArena<InstantiationRequestId, InstantiationRequest>.Empty,
                []);
        }

        var cursor = new RmodV6SectionCursor(
            file.Slice(checked((int)section.Offset), checked((int)section.Size)),
            "INSTANTIATIONS");
        ReadRichHeader(ref cursor);
        var requestCount = cursor.ReadCount("request count", minimumItemSize: 2);
        if (requestCount > 100_000)
            throw new Caldril.Core.ResourceLimitException("Module instantiation budget exceeds 100000 requests.");
        var requests = ImmutableArray.CreateBuilder<InstantiationRequest>(requestCount);
        for (var index = 0; index < requestCount; index++)
        {
            var context = $"request {index}";
            TemplateTargetIdentity target = cursor.ReadByte($"{context} target kind") switch
            {
                0 => new TemplateTargetIdentity.Callable(ReadContractSymbolIdentity(
                    ref cursor,
                    strings,
                    types,
                    $"{context} callable target")),
                1 => new TemplateTargetIdentity.Type(ReadNominalTypeIndex(
                    ref cursor,
                    types,
                    $"{context} type target")),
                var kind => throw Malformed(
                    $"INSTANTIATIONS {context} has invalid target kind {kind}.")
            };
            requests.Add(new InstantiationRequest(
                target,
                ReadTypeReferenceArray(ref cursor, types, $"{context} argument")));
        }

        var rootCount = cursor.ReadCount("root count", minimumItemSize: sizeof(uint));
        var roots = ImmutableArray.CreateBuilder<InstantiationRequestId>(rootCount);
        for (var index = 0; index < rootCount; index++)
            roots.Add(ReadInstantiationId(ref cursor, requestCount, $"root {index}"));
        cursor.RequireEnd();
        return (
            new FrozenArena<InstantiationRequestId, InstantiationRequest>(requests.MoveToImmutable()),
            roots.MoveToImmutable());
    }

    private static (
        ImmutableArray<TemplateBody> CallableTemplates,
        ImmutableArray<TypeTemplateDefinition> TypeTemplates) DecodeTemplates(
        ReadOnlySpan<byte> file,
        RmodV6Envelope envelope,
        ModuleStringPool strings,
        ImmutableArray<ModuleTypeIdentity> types,
        int instantiationCount)
    {
        if (!envelope.TryGetSection(RmodSectionKind.Templates, out var section))
            return ([], []);

        var cursor = new RmodV6SectionCursor(
            file.Slice(checked((int)section.Offset), checked((int)section.Size)),
            "TEMPLATES");
        ReadRichHeader(ref cursor, TemplateSchemaVersion);
        var callableCount = cursor.ReadCount("callable template count", minimumItemSize: 1);
        var callables = ImmutableArray.CreateBuilder<TemplateBody>(callableCount);
        for (var index = 0; index < callableCount; index++)
        {
            var context = $"callable template {index}";
            var identity = ReadContractSymbolIdentity(ref cursor, strings, types, context);
            var parameters = ReadGenericParameters(ref cursor, context);
            var signature = ReadContractSignature(ref cursor, types, $"{context} signature");
            var physicalArgumentCount = PhysicalArgumentCount(
                identity.Kind,
                signature.Parameters.Length);
            var body = ReadTemplateFunctionBody(
                ref cursor,
                strings,
                types,
                instantiationCount,
                context,
                physicalArgumentCount);
            callables.Add(new TemplateBody(identity, signature, parameters, body));
        }

        var typeTemplateCount = cursor.ReadCount("type template count", minimumItemSize: 1);
        var typeTemplates = ImmutableArray.CreateBuilder<TypeTemplateDefinition>(typeTemplateCount);
        for (var index = 0; index < typeTemplateCount; index++)
        {
            var context = $"type template {index}";
            var kind = cursor.ReadByte($"{context} kind");
            var identity = ReadNominalTypeIndex(ref cursor, types, $"{context} identity");
            var parameters = ReadGenericParameters(ref cursor, context);
            typeTemplates.Add(kind switch
            {
                0 => ReadClassTypeTemplate(
                    ref cursor,
                    strings,
                    types,
                    instantiationCount,
                    context,
                    identity,
                    parameters),
                2 => ReadClassTypeTemplate(
                    ref cursor,
                    strings,
                    types,
                    instantiationCount,
                    context,
                    identity,
                    parameters) with { IsCell = true },
                1 => ReadInterfaceTypeTemplate(
                    ref cursor,
                    strings,
                    types,
                    context,
                    identity,
                    parameters),
                _ => throw Malformed($"TEMPLATES {context} has invalid kind {kind}.")
            });
        }
        cursor.RequireEnd();
        return (callables.MoveToImmutable(), typeTemplates.MoveToImmutable());
    }

    private static ImmutableArray<LocalStorage> ReadStorage(ref RmodV6SectionCursor cursor, uint localCount)
    {
        // The local descriptor count has already been checked against the payload.
        var count = cursor.ReadCount("memory range count", minimumItemSize: 5);
        if (count > localCount)
            throw Malformed("Too many memory ranges.");
        var storage = ImmutableArray.CreateBuilder<LocalStorage>((int)localCount);
        storage.Count = (int)localCount;
        uint previous = 0;
        for (var i = 0; i < count; i++)
        {
            var index = cursor.ReadUInt32("memory local");
            if (index >= localCount || (i != 0 && index <= previous))
                throw Malformed("Invalid or unordered memory local.");
            previous = index;
            storage[(int)index] = new LocalStorage(LocalStorageKind.MemoryRange,
                cursor.ReadUInt32("memory offset"), cursor.ReadUInt32("memory size"),
                new TableRange(cursor.ReadUInt32("reference start"), cursor.ReadUInt32("reference count")));
        }
        return storage.MoveToImmutable();
    }

    private static InstructionOffset ReadSpanEnd(ref RmodV6SectionCursor cursor, InstructionOffset start)
    {
        var length = cursor.ReadUInt32("debug span length");
        if (length > uint.MaxValue - start.Value)
            throw Malformed("Debug span end overflows.");
        return new InstructionOffset(start.Value + length);
    }

    private static FunctionBodyImage ReadTemplateFunctionBody(
        ref RmodV6SectionCursor cursor,
        ModuleStringPool strings,
        ImmutableArray<ModuleTypeIdentity> types,
        int instantiationCount,
        WireLabel context,
        uint expectedArgumentCount)
    {
        cursor.Compact = true;
        var registerCount = cursor.ReadUInt32($"{context} register count");
        var localCount = cursor.ReadUInt32($"{context} local count");
        var argumentCount = cursor.ReadUInt32($"{context} argument count");
        var localMemorySize = cursor.ReadUInt32($"{context} local memory size");
        var returnMemorySize = cursor.ReadUInt32($"{context} return memory size");
        if (argumentCount != expectedArgumentCount || argumentCount > localCount)
            throw Malformed($"TEMPLATES {context} frame argument count is invalid.");
        var registers = ReadOpenValueSlots(ref cursor, types, registerCount, context, "register");
        var locals = ReadOpenValueSlots(ref cursor, types, localCount, context, "local");

        var storage = ReadStorage(ref cursor, localCount);
        var referenceCount = cursor.ReadCount(
            $"{context} local memory reference count",
            minimumItemSize: 1);
        var references = ImmutableArray.CreateBuilder<uint>(referenceCount);
        for (var index = 0; index < referenceCount; index++)
            references.Add(cursor.ReadUInt32($"{context} local memory reference {index}"));

        var codeSize = cursor.ReadIntValue($"{context} code size");
        var tryCount = cursor.ReadCount($"{context} try region count", minimumItemSize: 4);
        var tries = ImmutableArray.CreateBuilder<TryRegion>(tryCount);
        for (var index = 0; index < tryCount; index++)
        {
            tries.Add(new TryRegion(
                new InstructionOffset(cursor.ReadUInt32($"{context} try {index} start")),
                new InstructionOffset(cursor.ReadUInt32($"{context} try {index} end")),
                new TableRange(
                    cursor.ReadUInt32($"{context} try {index} handler start"),
                    cursor.ReadUInt32($"{context} try {index} handler count"))));
        }

        var handlerCount = cursor.ReadCount($"{context} handler count", minimumItemSize: 3);
        var handlers = ImmutableArray.CreateBuilder<ExceptionHandler>(handlerCount);
        for (var index = 0; index < handlerCount; index++)
        {
            var kind = cursor.ReadByte($"{context} handler {index} kind") switch
            {
                RmodV6FunctionSchema.CatchHandler => ExceptionHandlerKind.Catch,
                RmodV6FunctionSchema.FinallyHandler => ExceptionHandlerKind.Finally,
                var value => throw Malformed(
                    $"TEMPLATES {context} handler {index} has invalid kind {value}.")
            };
            var offset = new InstructionOffset(cursor.ReadUInt32($"{context} handler {index} offset"));
            CodeOperand? catchCode = cursor.ReadByte(
                $"{context} handler {index} catch-code presence") switch
            {
                0 => null,
                1 => ReadTrapCode(ref cursor, $"{context} handler {index}"),
                var value => throw Malformed(
                    $"TEMPLATES {context} handler {index} has invalid catch-code presence {value}.")
            };
            ValidateCatchCode(kind, catchCode, $"TEMPLATES {context} handler {index}");
            handlers.Add(new ExceptionHandler(kind, offset, catchCode));
        }

        var debugCount = cursor.ReadCount($"{context} debug span count", minimumItemSize: 5);
        var debug = ImmutableArray.CreateBuilder<PcSpan>(debugCount);
        for (var index = 0; index < debugCount; index++)
        {
            var start = new InstructionOffset(cursor.ReadUInt32($"{context} debug {index} start"));
            var end = ReadSpanEnd(ref cursor, start);
            var document = cursor.ReadUInt32($"{context} debug {index} document");
            RequireStringIndex(strings, document, $"{context} debug {index} document");
            debug.Add(new PcSpan(
                start,
                end,
                new DebugSourceSpan(
                    new ModuleStringId(checked((int)document + 1)),
                    cursor.ReadUInt32($"{context} debug {index} source start"),
                    cursor.ReadUInt32($"{context} debug {index} source length"))));
        }

        var links = ReadBodyLinks(
            ref cursor,
            strings,
            types,
            instantiationCount,
            context);
        var indirectCalls = ReadIndirectCallEvidence(ref cursor, types, context);
        cursor.Compact = false;
        var code = cursor.ReadBytes(codeSize, $"{context} code").ToArray().ToImmutableArray();
        return new FunctionBodyImage(
            new FunctionFrame(
                registerCount,
                localCount,
                argumentCount,
                localMemorySize,
                returnMemorySize,
                registers,
                locals,
                storage,
                references.MoveToImmutable()),
            code,
            tries.MoveToImmutable(),
            handlers.MoveToImmutable(),
            debug.MoveToImmutable(),
            links.Patches,
            links.Relocations)
        {
            IndirectCalls = indirectCalls
        };
    }

    private static ImmutableArray<ValueSlotDescriptor> ReadOpenValueSlots(
        ref RmodV6SectionCursor cursor,
        ImmutableArray<ModuleTypeIdentity> types,
        uint expectedCount,
        WireLabel context,
        string table)
    {
        var count = cursor.ReadCount($"{context} {table} count", minimumItemSize: 3);
        if ((uint)count != expectedCount)
            throw Malformed($"TEMPLATES {context} {table} count does not match its frame.");
        var values = ImmutableArray.CreateBuilder<ValueSlotDescriptor>(count);
        for (var index = 0; index < count; index++)
        {
            values.Add(new ValueSlotDescriptor(
                ReadValueKind(cursor.ReadByte($"{context} {table} {index} kind"), 0, table, index),
                ReadTypeReference(ref cursor, types, $"{context} {table} {index} type", 0),
                ReadSlotRole(cursor.ReadByte($"{context} {table} {index} role"), 0, table, index)));
        }
        return values.MoveToImmutable();
    }

    private static ImmutableArray<IndirectCallEvidence> ReadIndirectCallEvidence(
        ref RmodV6SectionCursor cursor,
        ImmutableArray<ModuleTypeIdentity> types,
        WireLabel context)
    {
        var count = cursor.ReadCount(
            $"{context} indirect-call evidence count",
            minimumItemSize: 6);
        var evidence = ImmutableArray.CreateBuilder<IndirectCallEvidence>(count);
        for (var index = 0; index < count; index++)
        {
            var itemContext = $"{context} indirect-call evidence {index}";
            var instruction = new InstructionOffset(
                cursor.ReadUInt32($"{itemContext} instruction offset"));
            var kindValue = cursor.ReadByte($"{itemContext} kind");
            var kind = kindValue switch
            {
                (byte)IndirectCallDispatchKind.Virtual => IndirectCallDispatchKind.Virtual,
                (byte)IndirectCallDispatchKind.Interface => IndirectCallDispatchKind.Interface,
                (byte)IndirectCallDispatchKind.Closure => IndirectCallDispatchKind.Closure,
                _ => throw Malformed(
                    $"{cursor.SectionName} {itemContext} has invalid kind {kindValue}.")
            };
            var dispatchType = ReadTypeReference(
                ref cursor,
                types,
                $"{itemContext} dispatch type",
                0);
            var slot = cursor.ReadUInt32($"{itemContext} slot");
            var signature = ReadContractSignature(
                ref cursor,
                types,
                $"{itemContext} signature");
            evidence.Add(new IndirectCallEvidence(
                instruction,
                kind,
                dispatchType,
                slot,
                signature));
        }
        return evidence.MoveToImmutable();
    }

    private static TypeTemplateDefinition.Class ReadClassTypeTemplate(
        ref RmodV6SectionCursor cursor,
        ModuleStringPool strings,
        ImmutableArray<ModuleTypeIdentity> types,
        int instantiationCount,
        WireLabel context,
        ModuleTypeIdentity.Nominal identity,
        ImmutableArray<GenericParameterDeclaration> parameters)
    {
        var baseType = ReadOptionalTypeReference(ref cursor, types, $"{context} base type");
        var interfaces = ReadTypeReferenceArray(ref cursor, types, $"{context} interface");
        var headerSize = cursor.ReadUInt32($"{context} layout header size");
        var minimumAlignment = cursor.ReadUInt32($"{context} layout minimum alignment");
        var fieldCount = cursor.ReadCount($"{context} layout field count", minimumItemSize: 7);
        var fields = ImmutableArray.CreateBuilder<TypeTemplateField>(fieldCount);
        for (var index = 0; index < fieldCount; index++)
        {
            var fieldContext = $"{context} layout field {index}";
            var ordinal = cursor.ReadUInt32($"{fieldContext} ordinal");
            var name = ResolveContractString(
                strings,
                cursor.ReadUInt32($"{fieldContext} name"),
                $"{fieldContext} name");
            var type = ReadTypeReference(ref cursor, types, $"{fieldContext} type", 0);
            var storage = ReadContractValueKind(
                cursor.ReadByte($"{fieldContext} storage"),
                fieldContext);
            var mutable = ReadBoolean(ref cursor, $"{fieldContext} mutability");
            fields.Add(new TypeTemplateField(ordinal, name, type, storage, mutable));
        }

        var methodCount = cursor.ReadCount($"{context} method count", minimumItemSize: 1);
        var methods = ImmutableArray.CreateBuilder<TypeTemplateClassMethod>(methodCount);
        for (var index = 0; index < methodCount; index++)
        {
            var methodContext = $"{context} method {index}";
            var methodIdentity = ReadContractSymbolIdentity(
                ref cursor,
                strings,
                types,
                methodContext);
            var methodParameters = ReadGenericParameters(ref cursor, methodContext);
            var signature = ReadContractSignature(ref cursor, types, $"{methodContext} signature");
            var bodyKind = cursor.ReadByte($"{methodContext} body kind");
            if (bodyKind != 0)
                throw Malformed($"TEMPLATES {methodContext} has invalid body kind {bodyKind}.");
            methods.Add(new TypeTemplateClassMethod(
                methodIdentity,
                signature,
                methodParameters,
                new TypeTemplateMethodBody.Template(ReadContractSymbolIdentity(
                    ref cursor,
                    strings,
                    types,
                    $"{methodContext} body"))));
        }

        var vtableCount = cursor.ReadCount($"{context} vtable count", minimumItemSize: 5);
        var vtable = ImmutableArray.CreateBuilder<TypeTemplateVTableEntry>(vtableCount);
        for (var index = 0; index < vtableCount; index++)
        {
            vtable.Add(new TypeTemplateVTableEntry(
                cursor.ReadUInt32($"{context} vtable {index} slot"),
                ReadContractSignature(
                    ref cursor,
                    types,
                    $"{context} vtable {index} signature"),
                ReadCallableRecipe(
                    ref cursor,
                    strings,
                    types,
                    instantiationCount,
                    $"{context} vtable {index}",
                    allowInherited: true)));
        }

        var dispatchCount = cursor.ReadCount(
            $"{context} interface dispatch count",
            minimumItemSize: 2);
        var dispatches = ImmutableArray.CreateBuilder<TypeTemplateInterfaceDispatch>(dispatchCount);
        for (var index = 0; index < dispatchCount; index++)
        {
            var dispatchContext = $"{context} interface dispatch {index}";
            var interfaceType = ReadTypeReference(ref cursor, types, dispatchContext, 0);
            var methodCountBySlot = cursor.ReadCount(
                $"{dispatchContext} method count",
                minimumItemSize: 1);
            var methodRecipes = ImmutableArray.CreateBuilder<CallableBindingRecipe>(methodCountBySlot);
            var signatures = ImmutableArray.CreateBuilder<FunctionSignature>(methodCountBySlot);
            for (var method = 0; method < methodCountBySlot; method++)
            {
                signatures.Add(ReadContractSignature(
                    ref cursor,
                    types,
                    $"{dispatchContext} method {method} signature"));
                methodRecipes.Add(ReadCallableRecipe(
                    ref cursor,
                    strings,
                    types,
                    instantiationCount,
                    $"{dispatchContext} method {method}",
                    allowInherited: true));
            }
            dispatches.Add(new TypeTemplateInterfaceDispatch(
                interfaceType,
                signatures.MoveToImmutable(),
                methodRecipes.MoveToImmutable()));
        }

        var closureBody = cursor.ReadByte($"{context} closure presence") switch
        {
            0 => null,
            1 => ReadCallableRecipe(
                ref cursor,
                strings,
                types,
                instantiationCount,
                $"{context} closure body"),
            var value => throw Malformed(
                $"TEMPLATES {context} has invalid closure presence {value}.")
        };

        return new TypeTemplateDefinition.Class(
            identity,
            parameters,
            baseType,
            interfaces,
            new TypeTemplateLayoutRecipe(headerSize, minimumAlignment, fields.MoveToImmutable()),
            methods.MoveToImmutable(),
            vtable.MoveToImmutable(),
            dispatches.MoveToImmutable(),
            closureBody);
    }

    private static TypeTemplateDefinition.Interface ReadInterfaceTypeTemplate(
        ref RmodV6SectionCursor cursor,
        ModuleStringPool strings,
        ImmutableArray<ModuleTypeIdentity> types,
        WireLabel context,
        ModuleTypeIdentity.Nominal identity,
        ImmutableArray<GenericParameterDeclaration> parameters)
    {
        var bases = ReadTypeReferenceArray(ref cursor, types, $"{context} base interface");
        var memberCount = cursor.ReadCount($"{context} member count", minimumItemSize: 1);
        var members = ImmutableArray.CreateBuilder<TypeTemplateInterfaceMember>(memberCount);
        for (var index = 0; index < memberCount; index++)
        {
            var memberContext = $"{context} member {index}";
            members.Add(new TypeTemplateInterfaceMember(
                ReadContractSymbolIdentity(ref cursor, strings, types, memberContext),
                ReadGenericParameters(ref cursor, memberContext),
                ReadContractSignature(ref cursor, types, $"{memberContext} signature"),
                cursor.ReadUInt32($"{memberContext} slot")));
        }
        return new TypeTemplateDefinition.Interface(
            identity,
            parameters,
            bases,
            members.MoveToImmutable());
    }

    private static ImmutableArray<ModuleTypeReference> ReadTypeReferenceArray(
        ref RmodV6SectionCursor cursor,
        ImmutableArray<ModuleTypeIdentity> types,
        WireLabel context)
    {
        var count = cursor.ReadCount($"{context} count", minimumItemSize: 1);
        var values = ImmutableArray.CreateBuilder<ModuleTypeReference>(count);
        for (var index = 0; index < count; index++)
            values.Add(ReadTypeReference(ref cursor, types, $"{context} {index}", 0));
        return values.MoveToImmutable();
    }

    private static ModuleTypeIdentity.Nominal ReadNominalTypeIndex(
        ref RmodV6SectionCursor cursor,
        ImmutableArray<ModuleTypeIdentity> types,
        WireLabel context)
    {
        var index = cursor.ReadUInt32($"{context} type index");
        if (index >= (uint)types.Length)
            throw Malformed($"{cursor.SectionName} {context} type index {index} is out of range.");
        return types[checked((int)index)] as ModuleTypeIdentity.Nominal
            ?? throw Malformed($"{cursor.SectionName} {context} does not name a nominal type.");
    }

    private static void ReadRichHeader(
        ref RmodV6SectionCursor cursor,
        ushort expectedVersion = RichSectionSchemaVersion)
    {
        var version = cursor.ReadUInt16("schema version");
        if (version != expectedVersion)
        {
            throw Malformed(
                $"{cursor.SectionName} schema version {version} is not supported; " +
                $"expected {expectedVersion}.");
        }
        var flags = cursor.ReadUInt16("section flags");
        if (flags != 0)
            throw Malformed($"{cursor.SectionName} contains unknown section flags 0x{flags:x4}.");
    }

    private static ImmutableArray<ClosureDefinition> DecodeClosures(
        ReadOnlySpan<byte> file,
        RmodV6Envelope envelope,
        int typeCount,
        int functionCount)
    {
        if (!envelope.TryGetSection(RmodSectionKind.Closures, out var section))
            return [];

        var cursor = new RmodV6SectionCursor(
            file.Slice(checked((int)section.Offset), checked((int)section.Size)),
            "CLOSURES");
        ReadRichHeader(ref cursor);
        var count = cursor.ReadCount("closure count", minimumItemSize: 2 * sizeof(uint));
        var closures = ImmutableArray.CreateBuilder<ClosureDefinition>(count);
        for (var index = 0; index < count; index++)
        {
            closures.Add(new ClosureDefinition(
                ReadTypeId(ref cursor, typeCount, $"closure {index} environment"),
                ReadFunctionIndex(ref cursor, functionCount, $"closure {index} body")));
        }
        cursor.RequireEnd();
        return closures.MoveToImmutable();
    }

    private static ImmutableDictionary<ModuleTypeId, ModuleTypeLayout> DecodeTypeLayouts(
        ReadOnlySpan<byte> file,
        RmodV6Envelope envelope,
        int typeCount, ModuleStringPool strings)
    {
        if (!envelope.TryGetSection(RmodSectionKind.Classes, out var section))
            return ImmutableDictionary<ModuleTypeId, ModuleTypeLayout>.Empty;

        var cursor = new RmodV6SectionCursor(
            file.Slice(checked((int)section.Offset), checked((int)section.Size)),
            "CLASSES");
        ReadRichHeader(ref cursor);
        var count = cursor.ReadCount("layout count", minimumItemSize: 18);
        var layouts = ImmutableDictionary.CreateBuilder<ModuleTypeId, ModuleTypeLayout>();
        for (var index = 0; index < count; index++)
        {
            var context = $"layout {index}";
            var type = ReadTypeId(ref cursor, typeCount, context);
            if (layouts.ContainsKey(type))
                throw Malformed($"CLASSES {context} duplicates type index {type.Value - 1}.");
            var kindByte = cursor.ReadByte($"{context} kind");
            var flags = kindByte & 240;
            kindByte &= 15;
            var isRecord = kindByte == RmodV6ContractSchema.RecordLayout;
            var isCell = kindByte == RmodV6ContractSchema.CellLayout;
            var kind = kindByte switch
            {
                RmodV6ContractSchema.StructLayout => ModuleLayoutKind.Struct,
                RmodV6ContractSchema.HeapObjectLayout => ModuleLayoutKind.HeapObject,
                RmodV6ContractSchema.RecordLayout => ModuleLayoutKind.HeapObject,
                RmodV6ContractSchema.CellLayout => ModuleLayoutKind.HeapObject,
                RmodV6ContractSchema.EnumLayout => ModuleLayoutKind.Enum,
                var value => throw Malformed($"CLASSES {context} has invalid kind {value}.")
            };
            var headerSize = cursor.ReadUInt32($"{context} header size");
            var size = cursor.ReadUInt32($"{context} size");
            var alignment = cursor.ReadUInt32($"{context} alignment");
            var prefix = (flags & 64) == 0 ? null : ResolveContractString(strings, cursor.ReadUInt32("display prefix"), "display prefix");
            int? order = (flags & 32) == 0 ? null : unchecked((int)cursor.ReadUInt32("order field"));
            var access = (flags & 16) == 0 ? LayoutAccess.None : (LayoutAccess)cursor.ReadByte("layout access");
            if ((flags & 16) != 0 && access == LayoutAccess.None)
                throw Malformed($"CLASSES {context} has an empty access mask.");
            var fieldCount = cursor.ReadCount($"{context} field count", minimumItemSize: 17);
            var fields = ImmutableArray.CreateBuilder<ModuleFieldLayout>(fieldCount);
            for (var fieldIndex = 0; fieldIndex < fieldCount; fieldIndex++)
            {
                var offset = cursor.ReadUInt32($"{context} field {fieldIndex} offset");
                var fieldSize = cursor.ReadUInt32($"{context} field {fieldIndex} size");
                var fieldAlignment = cursor.ReadUInt32($"{context} field {fieldIndex} alignment");
                var slotKind = cursor.ReadByte($"{context} field {fieldIndex} slot kind");
                var named = (slotKind & 160) != 0;
                var lookupOnly = (slotKind & 32) != 0;
                var optional = (slotKind & 64) != 0;
                if ((slotKind & 160) == 160) throw Malformed("CLASSES duplicate name flags.");
                var writable = (slotKind & 16) != 0;
                slotKind &= 15;
                if (slotKind > 2)
                    throw Malformed($"CLASSES {context} field {fieldIndex} has invalid slot kind {slotKind}.");
                var rawFieldType = cursor.ReadUInt32($"{context} field {fieldIndex} type index");
                if (rawFieldType != RmodV6ContractSchema.NoFieldType && rawFieldType >= (uint)typeCount)
                    throw Malformed($"CLASSES {context} field {fieldIndex} type index {rawFieldType} is out of range.");
                fields.Add(new ModuleFieldLayout(
                    offset,
                    fieldSize,
                    fieldAlignment,
                    IsReference: slotKind == 1,
                    IsCapability: slotKind == 2,
                    Type: rawFieldType == RmodV6ContractSchema.NoFieldType
                        ? null
                        : new ModuleTypeId(checked((int)rawFieldType + 1)),
                    OutputName: named ? ResolveContractString(strings, cursor.ReadUInt32("output member"), "output member") : null,
                    OutputPresence: optional ? (unchecked((int)cursor.ReadUInt32("presence field")),
                        unchecked((int)cursor.ReadUInt32("presence mask"))) : null, LookupOnly: lookupOnly,
                    WritePrefix: writable ? cursor.ReadUInt32("initial order length") : 0));
                if (writable && fields[^1].WritePrefix == 0)
                    throw Malformed("CLASSES empty write prefix.");
            }

            var referenceCount = cursor.ReadCount(
                $"{context} reference offset count",
                minimumItemSize: sizeof(uint));
            var references = ImmutableArray.CreateBuilder<uint>(referenceCount);
            for (var referenceIndex = 0; referenceIndex < referenceCount; referenceIndex++)
            {
                references.Add(cursor.ReadUInt32(
                    $"{context} reference offset {referenceIndex}"));
            }

            layouts.Add(type, new ModuleTypeLayout(
                kind,
                headerSize,
                size,
                alignment,
                fields.MoveToImmutable(),
                references.MoveToImmutable(),
                isRecord,
                isCell, (flags & 128) != 0, prefix, order, access));
        }
        cursor.RequireEnd();
        return layouts.ToImmutable();
    }

    private static ImmutableDictionary<ModuleTypeId, ModuleClassDispatchTable> DecodeDispatchTables(
        ReadOnlySpan<byte> file,
        RmodV6Envelope envelope,
        ImmutableArray<ModuleTypeIdentity> types,
        int functionCount,
        ImmutableArray<ModuleImport> imports)
    {
        var typeCount = types.Length;
        var hasVTables = envelope.TryGetSection(RmodSectionKind.VTables, out var vtableSection);
        var hasITables = envelope.TryGetSection(RmodSectionKind.ITables, out var itableSection);
        if (!hasVTables && !hasITables)
            return ImmutableDictionary<ModuleTypeId, ModuleClassDispatchTable>.Empty;
        if (hasVTables != hasITables)
        {
            throw Malformed(
                "Dispatch metadata must contain both VTABLES and ITABLES sections.");
        }

        var vtableCursor = new RmodV6SectionCursor(
            file.Slice(checked((int)vtableSection.Offset), checked((int)vtableSection.Size)),
            "VTABLES");
        ReadRichHeader(ref vtableCursor);
        var vtableCount = vtableCursor.ReadCount("class count", minimumItemSize: 6);
        var vtables = new Dictionary<ModuleTypeId, (
            ModuleTypeId? BaseType,
            ImmutableArray<FunctionSignature> Signatures,
            ImmutableArray<ModuleDispatchTarget> Methods)>();
        for (var index = 0; index < vtableCount; index++)
        {
            var context = $"class {index}";
            var type = ReadTypeId(ref vtableCursor, typeCount, context);
            if (vtables.ContainsKey(type))
                throw Malformed($"VTABLES {context} duplicates type index {type.Value - 1}.");
            var baseType = vtableCursor.ReadByte($"{context} base presence") switch
            {
                0 => (ModuleTypeId?)null,
                1 => ReadTypeId(ref vtableCursor, typeCount, $"{context} base"),
                var value => throw Malformed(
                    $"VTABLES {context} has invalid base presence {value}.")
            };
            var methodCount = vtableCursor.ReadCount(
                $"{context} method count",
                minimumItemSize: sizeof(uint) + 5);
            var signatures = ImmutableArray.CreateBuilder<FunctionSignature>(methodCount);
            var methods = ImmutableArray.CreateBuilder<ModuleDispatchTarget>(methodCount);
            for (var methodIndex = 0; methodIndex < methodCount; methodIndex++)
            {
                signatures.Add(ReadFunctionSignature(
                    ref vtableCursor,
                    types,
                    methodIndex));
                methods.Add(ReadDispatchTarget(
                    ref vtableCursor,
                    functionCount,
                    imports,
                    $"{context} method {methodIndex}"));
            }
            vtables.Add(
                type,
                (baseType, signatures.MoveToImmutable(), methods.MoveToImmutable()));
        }
        vtableCursor.RequireEnd();

        var itableCursor = new RmodV6SectionCursor(
            file.Slice(checked((int)itableSection.Offset), checked((int)itableSection.Size)),
            "ITABLES");
        ReadRichHeader(ref itableCursor);
        var itableCount = itableCursor.ReadCount("class count", minimumItemSize: 5);
        if (itableCount != vtableCount)
        {
            throw Malformed(
                $"ITABLES class count {itableCount} does not match VTABLES class count {vtableCount}.");
        }
        var dispatch = ImmutableDictionary.CreateBuilder<ModuleTypeId, ModuleClassDispatchTable>();
        for (var index = 0; index < itableCount; index++)
        {
            var context = $"class {index}";
            var type = ReadTypeId(ref itableCursor, typeCount, context);
            if (dispatch.ContainsKey(type))
                throw Malformed($"ITABLES {context} duplicates type index {type.Value - 1}.");
            if (!vtables.TryGetValue(type, out var vtable))
            {
                throw Malformed(
                    $"ITABLES {context} type index {type.Value - 1} has no matching VTABLES entry.");
            }

            var interfaceCount = itableCursor.ReadCount(
                $"{context} interface count",
                minimumItemSize: 5);
            var interfaces = ImmutableArray.CreateBuilder<ModuleInterfaceDispatch>(interfaceCount);
            var interfaceTypes = new HashSet<ModuleTypeId>();
            for (var interfaceIndex = 0; interfaceIndex < interfaceCount; interfaceIndex++)
            {
                var interfaceContext = $"{context} interface {interfaceIndex}";
                var interfaceType = ReadTypeId(ref itableCursor, typeCount, interfaceContext);
                if (!interfaceTypes.Add(interfaceType))
                {
                    throw Malformed(
                        $"ITABLES {interfaceContext} duplicates type index " +
                        $"{interfaceType.Value - 1}.");
                }
                var methodCount = itableCursor.ReadCount(
                    $"{interfaceContext} method count",
                    minimumItemSize: sizeof(uint) + 5);
                var signatures = ImmutableArray.CreateBuilder<FunctionSignature>(methodCount);
                var methods = ImmutableArray.CreateBuilder<ModuleDispatchTarget>(methodCount);
                for (var methodIndex = 0; methodIndex < methodCount; methodIndex++)
                {
                    signatures.Add(ReadFunctionSignature(
                        ref itableCursor,
                        types,
                        methodIndex));
                    methods.Add(ReadDispatchTarget(
                        ref itableCursor,
                        functionCount,
                        imports,
                        $"{interfaceContext} method {methodIndex}"));
                }
                interfaces.Add(new ModuleInterfaceDispatch(
                    interfaceType,
                    signatures.MoveToImmutable(),
                    methods.MoveToImmutable()));
            }
            dispatch.Add(type, new ModuleClassDispatchTable(
                type,
                vtable.BaseType,
                vtable.Signatures,
                vtable.Methods,
                interfaces.MoveToImmutable()));
        }
        itableCursor.RequireEnd();
        return dispatch.ToImmutable();
    }

    private static (
        ImmutableArray<BodyPatchSite> Patches,
        ImmutableArray<BodyRelocationSite> Relocations) ReadBodyLinks(
        ref RmodV6SectionCursor cursor,
        ModuleStringPool strings,
        ImmutableArray<ModuleTypeIdentity> types,
        int instantiationCount,
        WireLabel context)
    {
        var patchCount = cursor.ReadCount($"{context} patch count", minimumItemSize: 1);
        var patches = ImmutableArray.CreateBuilder<BodyPatchSite>(patchCount);
        for (var index = 0; index < patchCount; index++)
        {
            var patchContext = $"{context} patch {index}";
            patches.Add(cursor.ReadByte($"{patchContext} kind") switch
            {
                0 => new BodyPatchSite.ConstTid(
                    ReadOperandLocation(ref cursor, patchContext),
                    ReadTypeReference(ref cursor, types, $"{patchContext} type", 0),
                    ReadRuntimeTypeIdPurpose(
                        cursor.ReadByte($"{patchContext} purpose"),
                        patchContext)),
                1 => new BodyPatchSite.CallTemplate(
                    new InstructionOffset(cursor.ReadUInt32($"{patchContext} instruction")),
                    ReadInstantiationId(ref cursor, instantiationCount, patchContext)),
                2 => new BodyPatchSite.VirtualTemplate(
                    new InstructionOffset(cursor.ReadUInt32($"{patchContext} instruction")),
                    ReadInstantiationId(ref cursor, instantiationCount, patchContext)),
                var kind => throw Malformed(
                    $"{cursor.SectionName} {patchContext} has invalid kind {kind}.")
            });
        }

        var relocationCount = cursor.ReadCount(
            $"{context} relocation count",
            minimumItemSize: 1);
        var relocations = ImmutableArray.CreateBuilder<BodyRelocationSite>(relocationCount);
        for (var index = 0; index < relocationCount; index++)
        {
            var relocationContext = $"{context} relocation {index}";
            relocations.Add(cursor.ReadByte($"{relocationContext} kind") switch
            {
                0 => new BodyRelocationSite.TokenIndex(
                    ReadOperandLocation(ref cursor, relocationContext),
                    ReadContractSymbolIdentity(
                        ref cursor,
                        strings,
                        types,
                        $"{relocationContext} token")),
                1 => new BodyRelocationSite.CallableIndex(
                    ReadOperandLocation(ref cursor, relocationContext),
                    ReadCallableRecipe(
                        ref cursor,
                        strings,
                        types,
                        instantiationCount,
                        $"{relocationContext} callable")),
                var kind => throw Malformed(
                    $"{cursor.SectionName} {relocationContext} has invalid kind {kind}.")
            });
        }
        return (patches.MoveToImmutable(), relocations.MoveToImmutable());
    }

    private static OperandLocation ReadOperandLocation(
        ref RmodV6SectionCursor cursor,
        WireLabel context) => new(
        new InstructionOffset(cursor.ReadUInt32($"{context} instruction")),
        cursor.ReadByte($"{context} operand ordinal"));

    private static RuntimeTypeIdPurpose ReadRuntimeTypeIdPurpose(byte value, WireLabel context) =>
        value switch
        {
            0 => RuntimeTypeIdPurpose.ExactType,
            1 => RuntimeTypeIdPurpose.OuterWitness,
            _ => throw Malformed($"{context} has invalid runtime type-id purpose {value}.")
        };

    private static CallableBindingRecipe ReadCallableRecipe(
        ref RmodV6SectionCursor cursor,
        ModuleStringPool strings,
        ImmutableArray<ModuleTypeIdentity> types,
        int instantiationCount,
        WireLabel context,
        bool allowInherited = false) => cursor.ReadByte($"{context} recipe kind") switch
        {
            // Inherited: kind 2, with no payload, in a class
            // template's vtable and interface dispatch only.
            2 when allowInherited => CallableBindingRecipe.Inherited.Instance,
            0 => new CallableBindingRecipe.Closed(ReadContractSymbolIdentity(
                ref cursor,
                strings,
                types,
                context)),
            1 => new CallableBindingRecipe.Template(ReadInstantiationId(
                ref cursor,
                instantiationCount,
                context)),
            var kind => throw Malformed(
                $"{cursor.SectionName} {context} has invalid callable recipe kind {kind}.")
        };

    private static InstantiationRequestId ReadInstantiationId(
        ref RmodV6SectionCursor cursor,
        int count,
        WireLabel context)
    {
        var index = cursor.ReadUInt32($"{context} request index");
        if (index >= (uint)count)
            throw Malformed($"{cursor.SectionName} {context} request index {index} is out of range.");
        return new InstantiationRequestId(checked((int)index + 1));
    }

    private static ImmutableArray<CompiledFunction> DecodeFunctions(
        ReadOnlySpan<byte> file,
        RmodV6Envelope envelope,
        ModuleIdentity module,
        ModuleStringPool strings,
        ImmutableArray<ModuleTypeIdentity> types,
        int instantiationCount)
    {
        var payload = RequiredSection(file, envelope, RmodSectionKind.Functions);
        var cursor = new RmodV6SectionCursor(payload, "FUNCTIONS") { Compact = true };
        var version = cursor.ReadUInt16("schema version");
        if (version != RmodV6FunctionSchema.Version)
        {
            throw Malformed(
                $"FUNCTIONS schema version {version} is not supported; " +
                $"expected {RmodV6FunctionSchema.Version}.");
        }
        var flags = cursor.ReadUInt16("section flags");
        if (flags != RmodV6FunctionSchema.Flags)
            throw Malformed($"FUNCTIONS contains unknown section flags 0x{flags:x4}.");

        var functionCount = cursor.ReadCount("function count", minimumItemSize: 1);
        if (functionCount > MaximumFunctionCount)
        {
            throw Malformed(
                $"FUNCTIONS contains {functionCount} entries; the limit is {MaximumFunctionCount}.");
        }

        var records = new WireFunction[functionCount];
        ulong totalCodeSize = 0;
        for (var index = 0; index < records.Length; index++)
        {
            var identity = ReadFunctionIdentity(ref cursor, strings, types, index);
            var ownerModule = identity.Owner switch
            {
                SymbolOwnerIdentity.Namespace owner => owner.Module,
                SymbolOwnerIdentity.Type owner => owner.Definition.Module,
                _ => default
            };
            if (ownerModule != module)
            {
                throw Malformed(
                    $"FUNCTIONS function {index} owner belongs to module '{ownerModule.Value}', " +
                    $"not '{module.Value}'.");
            }
            var signature = ReadFunctionSignature(ref cursor, types, index);
            var registerCount = cursor.ReadUInt32($"function {index} register count");
            var localCount = cursor.ReadUInt32($"function {index} local count");
            var argumentCount = cursor.ReadUInt32($"function {index} argument count");
            var localMemorySize = cursor.ReadUInt32($"function {index} local memory size");
            var returnMemorySize = cursor.ReadUInt32($"function {index} return memory size");
            if (argumentCount > localCount)
                throw Malformed($"FUNCTIONS function {index} argument count exceeds its local count.");
            var physicalArgumentCount = PhysicalArgumentCount(
                identity.Kind,
                signature.Parameters.Length);
            if (argumentCount != physicalArgumentCount)
            {
                throw Malformed(
                    $"FUNCTIONS function {index} argument count does not match its physical signature.");
            }

            var registers = ReadValueSlots(
                ref cursor,
                types,
                registerCount,
                index,
                "register");
            var locals = ReadValueSlots(
                ref cursor,
                types,
                localCount,
                index,
                "local");
            var localStorage = ReadStorage(ref cursor, localCount);
            var referenceCount = cursor.ReadCount(
                $"function {index} local memory reference count",
                minimumItemSize: 1);
            var referenceOffsets = ImmutableArray.CreateBuilder<uint>(referenceCount);
            for (var referenceIndex = 0; referenceIndex < referenceCount; referenceIndex++)
            {
                referenceOffsets.Add(cursor.ReadUInt32(
                    $"function {index} local memory reference {referenceIndex}"));
            }

            var codeSize = cursor.ReadIntValue($"function {index} code size");
            totalCodeSize = checked(totalCodeSize + (uint)codeSize);
            var tryCount = cursor.ReadCount(
                $"function {index} try region count",
                minimumItemSize: 4);
            var tryRegions = ImmutableArray.CreateBuilder<TryRegion>(tryCount);
            for (var tryIndex = 0; tryIndex < tryCount; tryIndex++)
            {
                tryRegions.Add(new TryRegion(
                    new InstructionOffset(cursor.ReadUInt32(
                        $"function {index} try region {tryIndex} start")),
                    new InstructionOffset(cursor.ReadUInt32(
                        $"function {index} try region {tryIndex} end")),
                    new TableRange(
                        cursor.ReadUInt32($"function {index} try region {tryIndex} handler start"),
                        cursor.ReadUInt32($"function {index} try region {tryIndex} handler count"))));
            }

            var handlerCount = cursor.ReadCount(
                $"function {index} exception handler count",
                minimumItemSize: 3);
            var handlers = ImmutableArray.CreateBuilder<ExceptionHandler>(handlerCount);
            for (var handlerIndex = 0; handlerIndex < handlerCount; handlerIndex++)
            {
                var kind = ReadHandlerKind(
                    cursor.ReadByte($"function {index} handler {handlerIndex} kind"),
                    index,
                    handlerIndex);
                var handler = new InstructionOffset(cursor.ReadUInt32(
                    $"function {index} handler {handlerIndex} offset"));
                CodeOperand? catchCode = cursor.ReadByte(
                    $"function {index} handler {handlerIndex} catch-code presence") switch
                {
                    0 => null,
                    1 => ReadTrapCode(ref cursor, $"function {index} handler {handlerIndex}"),
                    var value => throw Malformed(
                        $"FUNCTIONS function {index} handler {handlerIndex} has invalid " +
                        $"catch-code presence {value}.")
                };
                ValidateCatchCode(
                    kind,
                    catchCode,
                    $"FUNCTIONS function {index} handler {handlerIndex}");
                handlers.Add(new ExceptionHandler(kind, handler, catchCode));
            }

            var debugCount = cursor.ReadCount(
                $"function {index} debug span count",
                minimumItemSize: 5);
            var debugSpans = ImmutableArray.CreateBuilder<PcSpan>(debugCount);
            for (var spanIndex = 0; spanIndex < debugCount; spanIndex++)
            {
                var start = new InstructionOffset(cursor.ReadUInt32(
                    $"function {index} debug span {spanIndex} start"));
                var end = ReadSpanEnd(ref cursor, start);
                var documentIndex = cursor.ReadUInt32(
                    $"function {index} debug span {spanIndex} document");
                RequireStringIndex(strings, documentIndex, $"function {index} debug span {spanIndex} document");
                var sourceStart = cursor.ReadUInt32(
                    $"function {index} debug span {spanIndex} source start");
                var sourceLength = cursor.ReadUInt32(
                    $"function {index} debug span {spanIndex} source length");
                debugSpans.Add(new PcSpan(
                    start,
                    end,
                    new DebugSourceSpan(
                        new ModuleStringId(checked((int)documentIndex + 1)),
                        sourceStart,
                        sourceLength)));
            }

            var links = ReadBodyLinks(
                ref cursor,
                strings,
                types,
                instantiationCount,
                $"function {index}");
            var indirectCalls = ReadIndirectCallEvidence(
                ref cursor,
                types,
                $"function {index}");

            var frame = new FunctionFrame(
                registerCount,
                localCount,
                argumentCount,
                localMemorySize,
                returnMemorySize,
                registers,
                locals,
                localStorage,
                referenceOffsets.MoveToImmutable());
            records[index] = new WireFunction(
                identity,
                signature,
                frame,
                codeSize,
                tryRegions.MoveToImmutable(),
                handlers.MoveToImmutable(),
                debugSpans.MoveToImmutable(),
                links.Patches,
                links.Relocations,
                indirectCalls);
        }
        cursor.RequireEnd();

        ReadOnlySpan<byte> code;
        if (totalCodeSize == 0)
        {
            if (envelope.TryGetSection(RmodSectionKind.Code, out _))
                throw Malformed("A module with no function code must omit the CODE section.");
            code = [];
        }
        else
        {
            code = RequiredSection(file, envelope, RmodSectionKind.Code);
            if ((ulong)code.Length != totalCodeSize)
            {
                throw Malformed(
                    $"CODE contains {code.Length} bytes; FUNCTIONS declares {totalCodeSize} bytes.");
            }
        }

        var result = ImmutableArray.CreateBuilder<CompiledFunction>(records.Length);
        var codeOffset = 0;
        foreach (var record in records)
        {
            var functionCode = code.Slice(codeOffset, record.CodeSize).ToArray().ToImmutableArray();
            codeOffset = checked(codeOffset + record.CodeSize);
            result.Add(new CompiledFunction(
                record.Identity,
                record.Signature,
                new FunctionBodyImage(
                    record.Frame,
                    functionCode,
                    record.TryRegions,
                    record.Handlers,
                    record.DebugSpans,
                    record.Patches,
                    record.Relocations)
                {
                    IndirectCalls = record.IndirectCalls
                }));
        }
        return result.MoveToImmutable();
    }

    private static uint PhysicalArgumentCount(
        SymbolDeclarationKind kind,
        int namedParameterCount) => checked(
            (uint)namedParameterCount +
            (kind is SymbolDeclarationKind.InstanceMethod or SymbolDeclarationKind.Constructor
                ? 1u
                : 0u));

    private static SymbolIdentity ReadFunctionIdentity(
        ref RmodV6SectionCursor cursor,
        ModuleStringPool strings,
        ImmutableArray<ModuleTypeIdentity> types,
        int functionIndex)
    {
        var ownerKind = cursor.ReadByte($"function {functionIndex} owner kind");
        SymbolOwnerIdentity owner = ownerKind switch
        {
            RmodV6FunctionSchema.NamespaceOwner => ReadNamespaceOwner(
                ref cursor,
                strings,
                functionIndex),
            RmodV6FunctionSchema.TypeOwner => ReadTypeOwner(
                ref cursor,
                types,
                functionIndex),
            _ => throw Malformed(
                $"FUNCTIONS function {functionIndex} has invalid owner kind {ownerKind}.")
        };

        var nameIndex = cursor.ReadUInt32($"function {functionIndex} name string index");
        var name = ResolveString(strings, nameIndex, $"function {functionIndex} name");
        var declarationKindValue = cursor.ReadByte($"function {functionIndex} declaration kind");
        var declarationKind = ReadDeclarationKind(declarationKindValue, functionIndex);
        if (owner is SymbolOwnerIdentity.Namespace && declarationKind != SymbolDeclarationKind.FreeFunction)
        {
            throw Malformed(
                $"FUNCTIONS function {functionIndex} has a namespace owner but is not a free function.");
        }
        if (owner is SymbolOwnerIdentity.Type &&
            declarationKind is not (SymbolDeclarationKind.StaticMethod or
                SymbolDeclarationKind.InstanceMethod or
                SymbolDeclarationKind.Constructor))
        {
            throw Malformed(
                $"FUNCTIONS function {functionIndex} has a type owner but is not a method or constructor.");
        }

        var genericArity = cursor.ReadUInt32($"function {functionIndex} declared generic arity");
        if (genericArity != 0)
        {
            throw new NotSupportedException(
                $"ModuleReader does not yet support generic ordinary function {functionIndex}.");
        }

        var result = new SymbolIdentity(owner, name, declarationKind, genericArity);
        if (result.TotalTemplateArity != 0)
        {
            throw new NotSupportedException(
                $"ModuleReader does not yet support ordinary function {functionIndex} " +
                "owned by a generic type.");
        }
        return result;
    }

    private static SymbolOwnerIdentity.Namespace ReadNamespaceOwner(
        ref RmodV6SectionCursor cursor,
        ModuleStringPool strings,
        int functionIndex)
    {
        var moduleIndex = cursor.ReadUInt32($"function {functionIndex} owner module string index");
        var moduleValue = ResolveString(strings, moduleIndex, $"function {functionIndex} owner module");
        ModuleIdentity module;
        try
        {
            module = new ModuleIdentity(moduleValue);
        }
        catch (ArgumentException error)
        {
            throw Malformed($"FUNCTIONS function {functionIndex} owner module identity is invalid.", error);
        }

        var namespaceCount = cursor.ReadCount(
            $"function {functionIndex} owner namespace segment count",
            minimumItemSize: 1);
        var segments = ImmutableArray.CreateBuilder<string>(namespaceCount);
        for (var segmentIndex = 0; segmentIndex < namespaceCount; segmentIndex++)
        {
            var stringIndex = cursor.ReadUInt32(
                $"function {functionIndex} owner namespace segment {segmentIndex}");
            segments.Add(ResolveString(
                strings,
                stringIndex,
                $"function {functionIndex} owner namespace segment {segmentIndex}"));
        }
        return new SymbolOwnerIdentity.Namespace(module, new ModuleNamespace(segments.MoveToImmutable()));
    }

    private static SymbolOwnerIdentity.Type ReadTypeOwner(
        ref RmodV6SectionCursor cursor,
        ImmutableArray<ModuleTypeIdentity> types,
        int functionIndex)
    {
        var typeIndex = cursor.ReadUInt32($"function {functionIndex} owner type index");
        var type = ResolveType(types, typeIndex, $"function {functionIndex} owner type");
        if (type is not ModuleTypeIdentity.Nominal nominal)
            throw Malformed($"FUNCTIONS function {functionIndex} owner type is not nominal.");
        return new SymbolOwnerIdentity.Type(nominal);
    }

    private static FunctionSignature ReadFunctionSignature(
        ref RmodV6SectionCursor cursor,
        ImmutableArray<ModuleTypeIdentity> types,
        int functionIndex)
    {
        var parameterCount = cursor.ReadCount(
            $"function {functionIndex} signature parameter count",
            minimumItemSize: 4);
        var parameters = ImmutableArray.CreateBuilder<ModuleParameterType>(parameterCount);
        for (var parameterIndex = 0; parameterIndex < parameterCount; parameterIndex++)
        {
            var type = ReadClosedReference(
                ref cursor,
                types,
                $"function {functionIndex} signature parameter {parameterIndex}");
            var passing = ReadPassStyle(
                cursor.ReadByte($"function {functionIndex} parameter {parameterIndex} pass style"),
                functionIndex,
                parameterIndex);
            var mutability = ReadMutability(
                cursor.ReadByte($"function {functionIndex} parameter {parameterIndex} mutability"),
                functionIndex,
                parameterIndex);
            parameters.Add(new ModuleParameterType(type, passing, mutability));
        }
        var returnType = ReadClosedReference(
            ref cursor,
            types,
            $"function {functionIndex} signature return type");
        return new FunctionSignature(parameters.MoveToImmutable(), returnType);
    }

    private static ImmutableArray<ValueSlotDescriptor> ReadValueSlots(
        ref RmodV6SectionCursor cursor,
        ImmutableArray<ModuleTypeIdentity> types,
        uint expectedCount,
        int functionIndex,
        string tableName)
    {
        var count = cursor.ReadCount(
            $"function {functionIndex} {tableName} type count",
            minimumItemSize: 1);
        if ((uint)count != expectedCount)
        {
            throw Malformed(
                $"FUNCTIONS function {functionIndex} {tableName} type count {count} " +
                $"does not match declared count {expectedCount}.");
        }

        var entries = new List<ValueSlotDescriptor>();
        var seen = new SortedSet<(CompilerValueKind, uint, ModuleNullability, ValueSlotRole)>();
        var result = ImmutableArray.CreateBuilder<ValueSlotDescriptor>(count);
        for (var index = 0; index < count; index++)
        {
            var entry = cursor.ReadUInt32("slot descriptor index");
            if (entry > entries.Count)
                throw Malformed("Unknown slot descriptor index.");
            if (entry != 0)
            {
                result.Add(entries[(int)entry - 1]);
                continue;
            }
            var kind = ReadValueKind(
                cursor.ReadByte($"function {functionIndex} {tableName} {index} value kind"),
                functionIndex,
                tableName,
                index);
            var semanticType = ReadClosedReference(
                ref cursor,
                types,
                $"function {functionIndex} {tableName} {index} semantic type", out var typeIndex);
            ValidateSlotSemanticType(kind, semanticType.Type, functionIndex, tableName, index);
            var role = ReadSlotRole(
                cursor.ReadByte($"function {functionIndex} {tableName} {index} role"),
                functionIndex,
                tableName,
                index);
            if (!seen.Add((kind, typeIndex, semanticType.Type.Nullability, role)))
                throw Malformed("Duplicate slot descriptor definition.");
            var slot = new ValueSlotDescriptor(kind, semanticType, role);
            entries.Add(slot);
            result.Add(slot);
        }
        return result.MoveToImmutable();
    }

    private static void ValidateSlotSemanticType(
        CompilerValueKind kind,
        ClosedModuleTypeUse type,
        int functionIndex,
        string tableName,
        int slotIndex)
    {
        var identity = type.Identity;
        // VM-FIBER-006(4): settlement authority has exactly one carrier.
        var compatible = identity is ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Settlement }
            ? kind == CompilerValueKind.Capability && type.Nullability == ModuleNullability.NonNullable
            : kind switch
        {
            CompilerValueKind.I32 =>
                identity is ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Int32 } or
                    ModuleTypeIdentity.Nominal,
            CompilerValueKind.Bool =>
                identity is ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Boolean },
            CompilerValueKind.U8 =>
                identity is ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.UInt8 },
            CompilerValueKind.F32 =>
                identity is ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Float32 },
            CompilerValueKind.I64 =>
                identity is ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Int64 },
            CompilerValueKind.F64 =>
                identity is ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Float64 },
            CompilerValueKind.Reference => identity is
                ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.String or ModuleBuiltInType.BigInt or ModuleBuiltInType.Object } or
                ModuleTypeIdentity.Array or
                ModuleTypeIdentity.Nominal or
                ModuleTypeIdentity.Constructed or
                ModuleTypeIdentity.Tuple or
                ModuleTypeIdentity.Shape or
                ModuleTypeIdentity.ShapeRecursion,
            CompilerValueKind.TypeWitness =>
                identity is ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.RuntimeTypeId },
            CompilerValueKind.Capability =>
                identity is ModuleTypeIdentity.Nominal or ModuleTypeIdentity.Constructed,
            CompilerValueKind.Handle or CompilerValueKind.Address => true,
            _ => false
        };
        if (!compatible)
        {
            throw Malformed(
                $"FUNCTIONS function {functionIndex} {tableName} {slotIndex} has incompatible " +
                $"{kind} semantic storage.");
        }
    }

    private static ModuleTypeReference.Closed ReadClosedReference(
        ref RmodV6SectionCursor cursor,
        ImmutableArray<ModuleTypeIdentity> types,
        WireLabel context) => ReadClosedReference(ref cursor, types, context, out _);

    private static ModuleTypeReference.Closed ReadClosedReference(
        ref RmodV6SectionCursor cursor,
        ImmutableArray<ModuleTypeIdentity> types,
        WireLabel context,
        out uint typeIndex)
    {
        typeIndex = cursor.ReadUInt32($"{context} type index");
        var nullabilityValue = cursor.ReadByte($"{context} nullability");
        var nullability = ReadNullability(nullabilityValue, context);
        return new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
            ResolveType(types, typeIndex, context),
            nullability));
    }

    private static ModuleTypeIdentity ResolveType(
        ImmutableArray<ModuleTypeIdentity> types,
        uint index,
        WireLabel context)
    {
        if (index >= (uint)types.Length)
            throw Malformed($"FUNCTIONS {context} type index {index} is out of range.");
        return types[checked((int)index)];
    }

    private static string ResolveString(ModuleStringPool strings, uint index, WireLabel context)
    {
        RequireStringIndex(strings, index, context);
        return strings.Values[checked((int)index)];
    }

    private static void RequireStringIndex(ModuleStringPool strings, uint index, WireLabel context)
    {
        if (index >= (uint)strings.Count)
            throw Malformed($"FUNCTIONS {context} string index {index} is out of range.");
    }

    private static SymbolDeclarationKind ReadDeclarationKind(byte value, int functionIndex) => value switch
    {
        RmodV6FunctionSchema.FreeFunction => SymbolDeclarationKind.FreeFunction,
        RmodV6FunctionSchema.StaticMethod => SymbolDeclarationKind.StaticMethod,
        RmodV6FunctionSchema.InstanceMethod => SymbolDeclarationKind.InstanceMethod,
        RmodV6FunctionSchema.Constructor => SymbolDeclarationKind.Constructor,
        4 => throw Malformed(
            $"FUNCTIONS function {functionIndex} declaration kind {value} is not callable."),
        _ => throw Malformed(
            $"FUNCTIONS function {functionIndex} has invalid declaration kind {value}.")
    };

    private static ModulePassStyle ReadPassStyle(
        byte value,
        int functionIndex,
        int parameterIndex) =>
        RmodV6PassStyleCodec.TryFromWire(value, out var passStyle)
            ? passStyle
            : throw Malformed(
                $"FUNCTIONS function {functionIndex} parameter {parameterIndex} has invalid pass style {value}.");

    private static ModuleMutability ReadMutability(
        byte value,
        int functionIndex,
        int parameterIndex) =>
        RmodV6MutabilityCodec.TryFromWire(value, out var mutability)
            ? mutability
            : throw Malformed(
                $"FUNCTIONS function {functionIndex} parameter {parameterIndex} has invalid mutability {value}.");

    private static ModuleNullability ReadNullability(byte value, WireLabel context) =>
        RmodV6NullabilityCodec.TryFromWire(value, out var nullability)
            ? nullability
            : throw Malformed($"FUNCTIONS {context} has invalid nullability {value}.");

    private static CompilerValueKind ReadValueKind(
        byte value,
        int functionIndex,
        string tableName,
        int slotIndex) =>
        RmodV6ValueKindCodec.TryFromWire(value, out var kind)
            ? kind
            : throw Malformed(
                $"FUNCTIONS function {functionIndex} {tableName} {slotIndex} has invalid value kind {value}.");

    private static ValueSlotRole ReadSlotRole(
        byte value,
        int functionIndex,
        string tableName,
        int slotIndex) => value switch
    {
        RmodV6FunctionSchema.OrdinarySlot => ValueSlotRole.Ordinary,
        RmodV6FunctionSchema.GenericAbiSlot => ValueSlotRole.GenericAbi,
        RmodV6FunctionSchema.TransportSlot => ValueSlotRole.Transport,
        _ => throw Malformed(
            $"FUNCTIONS function {functionIndex} {tableName} {slotIndex} has invalid slot role {value}.")
    };

    private static ExceptionHandlerKind ReadHandlerKind(
        byte value,
        int functionIndex,
        int handlerIndex) => value switch
    {
        RmodV6FunctionSchema.CatchHandler => ExceptionHandlerKind.Catch,
        RmodV6FunctionSchema.FinallyHandler => ExceptionHandlerKind.Finally,
        _ => throw Malformed(
            $"FUNCTIONS function {functionIndex} handler {handlerIndex} has invalid kind {value}.")
    };

    // A code operand (VM-TRAP-016(1)): a catalogue code 1..30, or 0x8000 + an
    // ERROR_CODES index, which the verifier checks against ERROR_CODES.
    private static CodeOperand ReadTrapCode(ref RmodV6SectionCursor cursor, WireLabel context)
    {
        var value = cursor.ReadUInt16($"{context} trap code");
        return CodeOperand.FromWire(value, CodeOperand.MaximumErrorCodes) ??
            throw Malformed($"{cursor.SectionName} {context} has invalid trap code {value}.");
    }

    // ERROR_CODES: u16 schema 1, varu count, then each entry: a
    // definition (identity, u8 flags, an optional closed payload type) or an
    // import (varu IMPORTS ordinal).
    private static ImmutableArray<ErrorCodeEntry> DecodeErrorCodes(
        ReadOnlySpan<byte> file,
        RmodV6Envelope envelope,
        ModuleStringPool strings,
        ImmutableArray<ModuleTypeIdentity> types)
    {
        if (!envelope.TryGetSection(RmodSectionKind.ErrorCodes, out var section))
            return [];
        var cursor = new RmodV6SectionCursor(
            file.Slice(checked((int)section.Offset), checked((int)section.Size)),
            "ERROR_CODES");
        var schema = cursor.ReadUInt16("schema version");
        if (schema != RmodV6ContractSchema.ErrorCodesSchema)
            throw Malformed($"ERROR_CODES schema {schema} is unsupported.");
        var count = cursor.ReadCount("entry count", minimumItemSize: 1);
        if (count is 0 or > CodeOperand.MaximumErrorCodes)
            throw Malformed($"ERROR_CODES entry count {count} is invalid.");
        var entries = ImmutableArray.CreateBuilder<ErrorCodeEntry>(count);
        for (var index = 0; index < count; index++)
        {
            var kind = cursor.ReadByte($"entry {index} kind");
            if (kind == RmodV6ContractSchema.ErrorCodeImportEntry)
            {
                var ordinal = cursor.ReadVarUInt($"entry {index} import ordinal");
                if (ordinal > uint.MaxValue)
                    throw Malformed($"ERROR_CODES entry {index} names an import out of range.");
                entries.Add(new ErrorCodeEntry.Import(new ImportIndex((uint)ordinal)));
                continue;
            }
            if (kind != RmodV6ContractSchema.ErrorCodeDefinition)
                throw Malformed($"ERROR_CODES entry {index} has invalid kind {kind}.");
            var identity = ReadContractSymbolIdentity(ref cursor, strings, types, $"entry {index}");
            var (exported, payload) = ReadErrorCodePayload(ref cursor, types, $"entry {index}", allowExported: true);
            entries.Add(new ErrorCodeEntry.Definition(identity, exported, payload));
        }
        cursor.RequireEnd();
        return entries.MoveToImmutable();
    }

    private static (bool Exported, ClosedModuleTypeUse? Payload) ReadErrorCodePayload(
        ref RmodV6SectionCursor cursor,
        ImmutableArray<ModuleTypeIdentity> types,
        WireLabel context,
        bool allowExported)
    {
        var flags = cursor.ReadByte($"{context} error code flags");
        var allowed = RmodV6ContractSchema.ErrorCodeHasPayload |
            (allowExported ? RmodV6ContractSchema.ErrorCodeExported : 0);
        if ((flags & ~allowed) != 0)
            throw Malformed($"{cursor.SectionName} {context} has invalid error code flags {flags}.");
        ClosedModuleTypeUse? payload = (flags & RmodV6ContractSchema.ErrorCodeHasPayload) != 0
            ? ReadContractClosedUse(ref cursor, types, $"{context} payload type")
            : null;
        return ((flags & RmodV6ContractSchema.ErrorCodeExported) != 0, payload);
    }

    private static void ValidateCatchCode(
        ExceptionHandlerKind kind,
        CodeOperand? catchCode,
        WireLabel context)
    {
        if (kind == ExceptionHandlerKind.Catch && catchCode is null)
            throw Malformed($"{context} catch handler has no trap code.");
        if (kind == ExceptionHandlerKind.Finally && catchCode is not null)
            throw Malformed($"{context} finally handler has a trap code.");
    }

    private static ReadOnlySpan<byte> RequiredSection(
        ReadOnlySpan<byte> file,
        RmodV6Envelope envelope,
        RmodSectionKind kind)
    {
        if (!envelope.TryGetSection(kind, out var section))
            throw Malformed($"RMOD requires the {kind} section.");
        return file.Slice(checked((int)section.Offset), checked((int)section.Size));
    }

    private static InvalidDataException Malformed(string message, Exception? inner = null) =>
        new(message, inner);

    private sealed record WireFunction(
        SymbolIdentity Identity,
        FunctionSignature Signature,
        FunctionFrame Frame,
        int CodeSize,
        ImmutableArray<TryRegion> TryRegions,
        ImmutableArray<ExceptionHandler> Handlers,
        ImmutableArray<PcSpan> DebugSpans,
        ImmutableArray<BodyPatchSite> Patches,
        ImmutableArray<BodyRelocationSite> Relocations,
        ImmutableArray<IndirectCallEvidence> IndirectCalls);

}
