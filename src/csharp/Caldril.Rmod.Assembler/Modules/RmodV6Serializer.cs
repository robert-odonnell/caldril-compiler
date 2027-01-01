using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Text;
using Caldril.Bytecode;
using Caldril.Rmod;

namespace Caldril.Modules;

internal static class RmodV6Serializer
{
    private const ushort IdentitySchemaVersion = 1;
    // The FUNCTIONS schema includes ordered link tails and exact
    // per-PC indirect-call evidence.
    private const ushort RichSectionSchemaVersion = 1;
    private const ushort TemplateSchemaVersion = 2;
    private const ushort RichSectionFlags = 0;
    private const uint HeaderSize = 16;
    private const uint DirectoryEntrySize = 12;
    private const int MaximumContractTypeDepth = 512;

    public static byte[] Serialize(ModuleImage image)
    {
        ValidateSupportedFeatures(image);

        var verification = ModuleVerifier.Verify(image);
        if (!verification.IsValid)
            throw new InvalidOperationException(string.Join(Environment.NewLine, verification.Errors));

        var strings = new StringPoolBuilder(image.Strings);
        foreach (var layout in image.TypeLayouts.OrderBy(static pair => pair.Key.Value))
        {
            if (layout.Value.DisplayPrefix is { } prefix)
                strings.Intern(prefix, "display prefix");
            foreach (var field in layout.Value.Fields)
                if (field.OutputName is { } name)
                    strings.Intern(name, "output member");
        }
        var moduleIdentityIndex = strings.Intern(image.Identity.Value, "module identity");
        var origins = image.Origins.IsEmpty ? null : BuildOrigins(image.Origins, strings);
        foreach (var reference in image.References)
            strings.Intern(reference.Identity.Value, "module reference identity");
        foreach (var type in image.Types.Values)
            InternTypeStrings(type, strings);
        foreach (var function in image.Functions)
            InternFunctionStrings(function, strings);
        foreach (var import in image.Imports)
            InternImportStrings(import, strings);
        foreach (var token in image.Tokens.Values)
            InternTokenStrings(token, strings);
        foreach (var entry in image.ErrorCodes)
            if (entry is ErrorCodeEntry.Definition definition)
                InternSymbolIdentityStrings(definition.Identity, strings, "error code definition");
        if (image.Initialization is { } initialization)
            strings.Intern(initialization.Reason, "module initialization reason");
        foreach (var scope in image.Declarations?.Scopes ?? [])
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            strings.Intern(scope.Name, "declarations scope");
            strings.Intern(scope.Text, "declarations text");
        }
        InternRichSectionStrings(image, strings);
        InternContractStrings(image.Contract, strings);
        foreach (var witness in image.NativeTypes)
            foreach (var field in witness.Fields)
                strings.Intern(field.Name, "native type field name");
        strings.AppendDebugDocuments(image.Strings);

        var typeIndexes = BuildTypeIndex(image.Types);
        ValidateTypeComponents(image.Types, typeIndexes);

        List<WireSection> sections =
        [
            new(RmodSectionKind.Strings, BuildStrings(strings)),
            new(RmodSectionKind.ModuleReferences, BuildModuleReferences(image, strings)),
            new(RmodSectionKind.Types, BuildTypes(image.Types, strings, typeIndexes)),
            new(RmodSectionKind.Runtime, BuildRuntime(moduleIdentityIndex, image.Types)),
            new(RmodSectionKind.Functions, BuildFunctions(
                image.Functions,
                strings,
                typeIndexes,
                image.Instantiations.Count))
        ];

        if (!image.DependencyDigests.IsDefaultOrEmpty)
        {
            var digests = new WireBuffer();
            digests.WriteUInt16(1);
            digests.WriteUInt32(checked((uint)image.DependencyDigests.Length));
            uint? previousOrdinal = null;
            foreach (var digest in image.DependencyDigests)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                if (digest.Ordinal.Value >= image.References.Length || digest.Sha256.Length != 32 ||
                    previousOrdinal is not null && digest.Ordinal.Value <= previousOrdinal)
                    throw new InvalidDataException("Invalid dependency digest.");
                previousOrdinal = digest.Ordinal.Value;
                digests.WriteUInt32(digest.Ordinal.Value);
                digests.WriteBytes(digest.Sha256.AsSpan());
            }
            sections.Add(new(RmodSectionKind.DependencyDigests, digests.ToArray()));
        }

        if (!image.Imports.IsDefaultOrEmpty)
        {
            sections.Add(new WireSection(
                RmodSectionKind.Imports,
                BuildImports(image.Imports, strings, typeIndexes)));
        }
        if (image.Tokens.Count != 0)
        {
            sections.Add(new WireSection(
                RmodSectionKind.Tokens,
                BuildTokens(image.Tokens, strings, typeIndexes)));
        }
        if (!image.ErrorCodes.IsDefaultOrEmpty)
        {
            sections.Add(new WireSection(
                RmodSectionKind.ErrorCodes,
                BuildErrorCodes(image, strings, typeIndexes)));
        }
        if (!image.Contract.Types.IsDefaultOrEmpty ||
            !image.Contract.Callables.IsDefaultOrEmpty ||
            !image.Contract.Tokens.IsDefaultOrEmpty ||
            !image.Contract.ShapeObligations.IsDefaultOrEmpty)
        {
            sections.Add(new WireSection(
                RmodSectionKind.Exports,
                BuildExports(image, strings, typeIndexes)));
        }

        var code = BuildCode(image.Functions);
        if (code.Length != 0)
            sections.Add(new WireSection(RmodSectionKind.Code, code));

        if (!image.Templates.IsDefaultOrEmpty || !image.TypeTemplates.IsDefaultOrEmpty)
        {
            sections.Add(new WireSection(
                RmodSectionKind.Templates,
                BuildTemplates(image, strings, typeIndexes)));
        }
        if (image.Instantiations.Count != 0 || !image.InstantiationRoots.IsDefaultOrEmpty)
        {
            sections.Add(new WireSection(
                RmodSectionKind.Instantiations,
                BuildInstantiations(image, strings, typeIndexes)));
        }
        if (!image.Closures.IsDefaultOrEmpty)
            sections.Add(new WireSection(RmodSectionKind.Closures, BuildClosures(image)));
        if (image.TypeLayouts.Count != 0)
            sections.Add(new WireSection(RmodSectionKind.Classes, BuildTypeLayouts(image, strings)));
        if (image.DispatchTables.Count != 0)
        {
            sections.Add(new WireSection(
                RmodSectionKind.VTables,
                BuildVTables(image, typeIndexes)));
            sections.Add(new WireSection(
                RmodSectionKind.ITables,
                BuildITables(image, typeIndexes)));
        }
        if (!image.NativeTypes.IsDefaultOrEmpty || !image.NativeInterfaceBases.IsDefaultOrEmpty)
        {
            sections.Add(new WireSection(
                RmodSectionKind.NativeTypes,
                BuildNativeTypes(image, strings, typeIndexes)));
        }

        if (!image.Provisions.IsEmpty)
            sections.Add(new(RmodSectionKind.Provisions, ProvisionSection.Encode(image.Provisions)));
        if (!image.InterfaceConformances.IsEmpty)
            sections.Add(new(RmodSectionKind.ExportConformance, InterfaceConformanceWitness.Encode(image)));

        if (!image.GenericDispatch.IsEmpty)
            sections.Add(new(RmodSectionKind.GenericDispatch, GenericDispatchSection.Encode(image)));

        if (image.Initialization is not null)
            sections.Add(new(RmodSectionKind.ModuleInit, ModuleInitializationSection.Encode(image, text => strings.IndexOf(text))));

        if (image.Declarations is not null)
            sections.Add(new(RmodSectionKind.Declarations, ModuleDeclarationsSection.Encode(image, text => strings.IndexOf(text))));

        if (!image.Sites.IsEmpty)
            sections.Add(new(RmodSectionKind.Sites, CheckSites.Write(image.Sites)));
        if (origins is not null)
            sections.Add(new(RmodSectionKind.Origins, origins));

        sections.Sort(static (left, right) => left.Kind.CompareTo(right.Kind));
        return BuildFile(sections, RmodV6Catalog.RequiredFlags);
    }

    // spec: RMOD-ORIGINS-001
    private static byte[] BuildOrigins(ImmutableArray<ModuleOrigin> origins, StringPoolBuilder strings)
    {
        var wire = new WireBuffer();
        wire.WriteUInt32(1);
        wire.WriteUInt32((uint)origins.Length);
        foreach (var origin in origins)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            wire.WriteUInt32(strings.Intern(origin.Identity.Value, "origin identity"));
            wire.WriteUInt32((uint)origin.Effect);
            wire.WriteBytes(origin.Digest.AsSpan());
            wire.WriteUInt32((uint)origin.Files.Length);
            foreach (var file in origin.Files)
                wire.WriteUInt32(strings.Intern(origin.Identity.Value + "/" + file, "origin scope"));
        }
        return wire.ToArray();
    }

    private static void ValidateSupportedFeatures(ModuleImage image)
    {
        if (image.Functions.IsDefault)
            throw new InvalidOperationException("The ordinary function table is uninitialized.");
        for (var index = 0; index < image.Functions.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var function = image.Functions[index]
                ?? throw new InvalidOperationException($"Ordinary function {index} is missing.");
            if (function.Identity.DeclaredGenericArity != 0 ||
                function.Identity.TypeOwnerArity != 0)
            {
                throw Unsupported(
                    $"ordinary function {index} with non-zero total generic arity");
            }
            var ownerModule = function.Identity.Owner switch
            {
                SymbolOwnerIdentity.Namespace owner => owner.Module,
                SymbolOwnerIdentity.Type owner => owner.Definition.Module,
                _ => default
            };
            if (ownerModule != image.Identity)
            {
                throw new InvalidOperationException(
                    $"Ordinary function {index} owner belongs to module '{ownerModule.Value}', " +
                    $"not '{image.Identity.Value}'.");
            }
            if (function.Body.Patches.IsDefault || function.Body.Relocations.IsDefault)
            {
                throw new InvalidOperationException(
                    $"Ordinary function {index} patch or relocation table is uninitialized.");
            }
        }

        if (image.Contract is null)
            throw new InvalidOperationException("The module contract is missing.");
        if (image.Imports.IsDefault)
            throw new InvalidOperationException("The import table is uninitialized.");
        if (image.Contract.Types.IsDefault ||
            image.Contract.Callables.IsDefault ||
            image.Contract.Tokens.IsDefault)
        {
            throw new InvalidOperationException("The module contract contains an uninitialized table.");
        }
        var intrinsicRoles = new HashSet<ExportedIntrinsicTypeRole>();
        foreach (var exported in image.Contract.Types)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            ArgumentNullException.ThrowIfNull(exported);
            ValidateEnum(exported.IntrinsicRole, "exported intrinsic type role");
            if (exported.Body is not ExportedTypeBody.ReExport && exported.IntrinsicRole != ExportedIntrinsicTypeRole.Ordinary &&
                !intrinsicRoles.Add(exported.IntrinsicRole))
            {
                throw new InvalidOperationException(
                    $"The module contract repeats intrinsic type role {exported.IntrinsicRole}.");
            }
        }
    }

    private static Dictionary<ModuleTypeIdentity, uint> BuildTypeIndex(
        FrozenArena<ModuleTypeId, ModuleTypeIdentity> types)
    {
        var result = new Dictionary<ModuleTypeIdentity, uint>(ModuleTypeIdentityComparer.Instance);
        for (var index = 0; index < types.Values.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var type = types.Values[index]
                ?? throw new InvalidOperationException($"Module type {index} is missing.");
            if (!result.TryAdd(type, checked((uint)index)))
                throw new InvalidOperationException($"Module type {index} duplicates an earlier structural identity.");
        }
        return result;
    }

    private static void ValidateTypeComponents(
        FrozenArena<ModuleTypeId, ModuleTypeIdentity> types,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes)
    {
        for (var index = 0; index < types.Values.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var type = types.Values[index];
            switch (type)
            {
                case ModuleTypeIdentity.BuiltIn builtIn:
                    ValidateEnum(builtIn.Kind, $"module type {index} built-in kind");
                    break;

                case ModuleTypeIdentity.Nominal nominal:
                    if (!nominal.Module.IsValid)
                        throw new InvalidOperationException($"Module type {index} has no nominal module identity.");
                    if (string.IsNullOrWhiteSpace(nominal.Name))
                        throw new InvalidOperationException($"Module type {index} has no nominal name.");
                    break;

                case ModuleTypeIdentity.Constructed constructed:
                    ResolveTypeIndex(constructed.Definition, typeIndexes, index, "definition");
                    if (constructed.Arguments.IsDefault)
                        throw new InvalidOperationException($"Module type {index} has an uninitialized argument list.");
                    for (var argumentIndex = 0; argumentIndex < constructed.Arguments.Length; argumentIndex++)
                    {
                        Caldril.Core.CompilationBudget.Checkpoint();
                        ValidateClosedUse(
                            constructed.Arguments[argumentIndex],
                            typeIndexes,
                            index,
                            $"argument {argumentIndex}");
                    }
                    break;

                case ModuleTypeIdentity.Array array:
                    ValidateClosedUse(array.Element, typeIndexes, index, "element");
                    break;

                case ModuleTypeIdentity.Function function:
                    ValidateClosedUse(function.ReturnType, typeIndexes, index, "return type");
                    if (function.Parameters.IsDefault)
                        throw new InvalidOperationException($"Module type {index} has an uninitialized parameter list.");
                    for (var parameterIndex = 0; parameterIndex < function.Parameters.Length; parameterIndex++)
                    {
                        Caldril.Core.CompilationBudget.Checkpoint();
                        var parameter = function.Parameters[parameterIndex]
                            ?? throw new InvalidOperationException(
                                $"Module type {index} parameter {parameterIndex} is missing.");
                        ValidateClosedUse(
                            parameter.Type,
                            typeIndexes,
                            index,
                            $"parameter {parameterIndex}");
                        ValidateEnum(parameter.Passing, $"module type {index} parameter {parameterIndex} pass style");
                        ValidateEnum(parameter.Mutability, $"module type {index} parameter {parameterIndex} mutability");
                    }
                    break;

                case ModuleTypeIdentity.Union union:
                    if (union.Members.IsDefault)
                        throw new InvalidOperationException($"Module type {index} has an uninitialized member list.");
                    for (var memberIndex = 0; memberIndex < union.Members.Length; memberIndex++)
                        ValidateClosedUse(union.Members[memberIndex], typeIndexes, index, $"member {memberIndex}");
                    break;

                case ModuleTypeIdentity.StringChoice choice:
                    if (choice.Values.IsDefault)
                        throw new InvalidOperationException($"Module type {index} has an uninitialized value list.");
                    break;

                case ModuleTypeIdentity.Tuple tuple:
                    if (tuple.Elements.IsDefault)
                        throw new InvalidOperationException($"Module type {index} has an uninitialized element list.");
                    for (var elementIndex = 0; elementIndex < tuple.Elements.Length; elementIndex++)
                        ValidateClosedUse(tuple.Elements[elementIndex], typeIndexes, index, $"element {elementIndex}");
                    break;

                case ModuleTypeIdentity.ShapeRecursion recursion:
                    if (recursion.Depth > RmodV6ContractSchema.ShapeRecursionDepthLimit)
                        throw new InvalidOperationException($"Module type {index} is a shape back-reference too deep to encode.");
                    break;

                case ModuleTypeIdentity.Shape shape:
                    if (shape.Members.IsDefault || shape.Members.Any(static member => member is null || member.Parameters.IsDefault))
                        throw new InvalidOperationException($"Module type {index} has an uninitialized member list.");
                    for (var memberIndex = 0; memberIndex < shape.Members.Length; memberIndex++)
                    {
                        Caldril.Core.CompilationBudget.Checkpoint();
                        ValidateClosedUse(shape.Members[memberIndex].Type, typeIndexes, index, $"shape member {memberIndex}");
                        foreach (var parameter in shape.Members[memberIndex].Parameters)
                            ValidateClosedUse(parameter, typeIndexes, index, $"shape member {memberIndex} parameter");
                    }
                    break;

                default:
                    throw new InvalidOperationException($"Module type {index} has an unknown structural kind.");
            }
        }
    }

    private static void ValidateClosedUse(
        ClosedModuleTypeUse use,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        int ownerIndex,
        string role)
    {
        if (use.Identity is null)
            throw new InvalidOperationException($"Module type {ownerIndex} {role} identity is missing.");
        ResolveTypeIndex(use.Identity, typeIndexes, ownerIndex, role);
        ValidateEnum(use.Nullability, $"module type {ownerIndex} {role} nullability");
    }

    private static uint ResolveTypeIndex(
        ModuleTypeIdentity identity,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        int ownerIndex,
        string role)
    {
        if (!typeIndexes.TryGetValue(identity, out var index))
        {
            throw new InvalidOperationException(
                $"Module type {ownerIndex} {role} structural identity is absent from the TYPES table.");
        }
        return index;
    }

    private static void ValidateEnum<T>(T value, string context)
        where T : struct, Enum
    {
        if (!Enum.IsDefined(value))
            throw new InvalidOperationException($"The {context} value is invalid.");
    }

    private static byte MapDeclarationKind(SymbolDeclarationKind value) => value switch
    {
        SymbolDeclarationKind.FreeFunction => RmodV6FunctionSchema.FreeFunction,
        SymbolDeclarationKind.StaticMethod => RmodV6FunctionSchema.StaticMethod,
        SymbolDeclarationKind.InstanceMethod => RmodV6FunctionSchema.InstanceMethod,
        SymbolDeclarationKind.Constructor => RmodV6FunctionSchema.Constructor,
        _ => throw new InvalidOperationException("A non-callable declaration kind cannot be encoded in FUNCTIONS.")
    };

    private static byte MapSymbolDeclarationKind(SymbolDeclarationKind value) => value switch
    {
        SymbolDeclarationKind.FreeFunction => RmodV6ContractSchema.FreeFunction,
        SymbolDeclarationKind.StaticMethod => RmodV6ContractSchema.StaticMethod,
        SymbolDeclarationKind.InstanceMethod => RmodV6ContractSchema.InstanceMethod,
        SymbolDeclarationKind.Type => RmodV6ContractSchema.TypeDeclaration,
        SymbolDeclarationKind.Token => RmodV6ContractSchema.TokenDeclaration,
        SymbolDeclarationKind.Constructor => RmodV6ContractSchema.Constructor,
        SymbolDeclarationKind.ErrorCode => RmodV6ContractSchema.ErrorCodeDeclaration,
        _ => throw new InvalidOperationException("An invalid symbol declaration kind cannot be encoded.")
    };

    private static byte MapGenericOwner(GenericParameterOwnerKind value) => value switch
    {
        GenericParameterOwnerKind.Type => RmodV6ContractSchema.TypeParameterOwner,
        GenericParameterOwnerKind.Function => RmodV6ContractSchema.FunctionParameterOwner,
        _ => throw new InvalidOperationException("An invalid generic parameter owner cannot be encoded.")
    };

    private static byte MapExportedTypeKind(ExportedTypeKind value) => value switch
    {
        ExportedTypeKind.Class => RmodV6ContractSchema.ClassType,
        ExportedTypeKind.Interface => RmodV6ContractSchema.InterfaceType,
        ExportedTypeKind.Struct => RmodV6ContractSchema.StructType,
        ExportedTypeKind.Record => RmodV6ContractSchema.RecordType,
        ExportedTypeKind.Enum => RmodV6ContractSchema.EnumType,
        ExportedTypeKind.Alias => RmodV6ContractSchema.AliasType,
        _ => throw new InvalidOperationException("An invalid exported type kind cannot be encoded.")
    };

    private static byte MapLayoutKind(ModuleLayoutKind value) => value switch
    {
        ModuleLayoutKind.Struct => RmodV6ContractSchema.StructLayout,
        ModuleLayoutKind.HeapObject => RmodV6ContractSchema.HeapObjectLayout,
        ModuleLayoutKind.Enum => RmodV6ContractSchema.EnumLayout,
        _ => throw new InvalidOperationException("An invalid module layout kind cannot be encoded.")
    };

    private static byte MapExportedIntrinsicTypeRole(ExportedIntrinsicTypeRole value)
    {
        ValidateEnum(value, "exported intrinsic type role");
        return (byte)value;
    }

    private static byte MapNullability(ModuleNullability value) =>
        RmodV6NullabilityCodec.TryToWire(value, out var wire)
            ? wire
            : throw new InvalidOperationException("An invalid nullability cannot be encoded.");

    private static byte MapPassStyle(ModulePassStyle value) =>
        RmodV6PassStyleCodec.TryToWire(value, out var wire)
            ? wire
            : throw new InvalidOperationException("An invalid pass style cannot be encoded.");

    private static byte MapMutability(ModuleMutability value) =>
        RmodV6MutabilityCodec.TryToWire(value, out var wire)
            ? wire
            : throw new InvalidOperationException("An invalid mutability cannot be encoded.");

    private static byte MapValueKind(CompilerValueKind value) =>
        RmodV6ValueKindCodec.TryToWire(value, out var wire)
            ? wire
            : throw new InvalidOperationException("An invalid compiler value kind cannot be encoded.");

    private static byte MapSlotRole(ValueSlotRole value) => value switch
    {
        ValueSlotRole.Ordinary => RmodV6FunctionSchema.OrdinarySlot,
        ValueSlotRole.GenericAbi => RmodV6FunctionSchema.GenericAbiSlot,
        ValueSlotRole.Transport => RmodV6FunctionSchema.TransportSlot,
        _ => throw new InvalidOperationException("An invalid value slot role cannot be encoded.")
    };

    private static byte MapHandlerKind(ExceptionHandlerKind value) => value switch
    {
        ExceptionHandlerKind.Catch => RmodV6FunctionSchema.CatchHandler,
        ExceptionHandlerKind.Finally => RmodV6FunctionSchema.FinallyHandler,
        _ => throw new InvalidOperationException("An invalid exception handler kind cannot be encoded.")
    };

    private static void InternTypeStrings(ModuleTypeIdentity type, StringPoolBuilder strings)
    {
        if (type is ModuleTypeIdentity.Shape shape)
        {
            foreach (var member in shape.Members)
                if (member.KeyKind != MemberKeyKind.WellKnownSymbol)
                    strings.Intern(member.Name, "shape member name");
            return;
        }
        if (type is ModuleTypeIdentity.StringChoice choice)
        {
            foreach (var text in choice.Values)
                strings.Intern(text, "string choice value");
            return;
        }
        if (type is not ModuleTypeIdentity.Nominal nominal)
            return;

        strings.Intern(nominal.Module.Value, "nominal module identity");
        foreach (var segment in nominal.Namespace.Segments)
            strings.Intern(segment, "nominal namespace segment");
        strings.Intern(nominal.Name, "nominal type name");
    }

    private static void InternFunctionStrings(CompiledFunction function, StringPoolBuilder strings)
    {
        strings.Intern(function.Identity.Name, "function name");
        if (function.Identity.Owner is not SymbolOwnerIdentity.Namespace owner)
            return;

        strings.Intern(owner.Module.Value, "function owner module identity");
        foreach (var segment in owner.Path.Segments)
            strings.Intern(segment, "function owner namespace segment");
    }

    private static void InternImportStrings(ModuleImport import, StringPoolBuilder strings)
    {
        ArgumentNullException.ThrowIfNull(import);
        if (import is ModuleImport.Native native)
        {
            strings.Intern(native.Library, "native library");
            strings.Intern(native.Interface, "native interface");
            strings.Intern(native.Symbol, "native symbol");
            foreach (var right in native.Rights)
                strings.Intern(right, "native right");
            return;
        }
        InternSymbolIdentityStrings(import.Target, strings, "import target");
    }

    private static void InternTokenStrings(TokenDefinition token, StringPoolBuilder strings)
    {
        ArgumentNullException.ThrowIfNull(token);
        InternSymbolIdentityStrings(token.Identity, strings, "token definition");
    }

    private static void InternRichSectionStrings(ModuleImage image, StringPoolBuilder strings)
    {
        for (var index = 0; index < image.Templates.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var template = image.Templates[index]
                ?? throw new InvalidOperationException($"Callable template {index} is missing.");
            InternSymbolIdentityStrings(template.Identity, strings, $"callable template {index}");
            InternBodyLinkStrings(template.Body, strings, $"callable template {index}");
        }

        for (var index = 0; index < image.TypeTemplates.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var template = image.TypeTemplates[index]
                ?? throw new InvalidOperationException($"Type template {index} is missing.");
            switch (template)
            {
                case TypeTemplateDefinition.Class @class:
                    foreach (var field in @class.Layout.Fields)
                        strings.Intern(field.Name, $"type template {index} field name");
                    foreach (var method in @class.Methods)
                    {
                        Caldril.Core.CompilationBudget.Checkpoint();
                        InternSymbolIdentityStrings(
                            method.Identity,
                            strings,
                            $"type template {index} class method");
                        if (method.Body is TypeTemplateMethodBody.Template body)
                        {
                            InternSymbolIdentityStrings(
                                body.Definition,
                                strings,
                                $"type template {index} method body");
                        }
                    }
                    foreach (var entry in @class.VTable)
                        InternCallableRecipeStrings(entry.Implementation, strings, $"type template {index} vtable");
                    foreach (var dispatch in @class.InterfaceDispatch)
                        foreach (var method in dispatch.MethodsBySlot)
                            InternCallableRecipeStrings(method, strings, $"type template {index} interface dispatch");
                    if (@class.ClosureBody is { } closure)
                        InternCallableRecipeStrings(closure, strings, $"type template {index} closure body");
                    break;
                case TypeTemplateDefinition.Interface @interface:
                    foreach (var member in @interface.Members)
                    {
                        Caldril.Core.CompilationBudget.Checkpoint();
                        InternSymbolIdentityStrings(
                            member.Identity,
                            strings,
                            $"type template {index} interface member");
                    }
                    break;
            }
        }

        for (var index = 0; index < image.Instantiations.Values.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            if (image.Instantiations.Values[index].Template is TemplateTargetIdentity.Callable callable)
            {
                InternSymbolIdentityStrings(
                    callable.Identity,
                    strings,
                    $"instantiation request {index} target");
            }
        }

        for (var index = 0; index < image.Functions.Length; index++)
            InternBodyLinkStrings(image.Functions[index].Body, strings, $"ordinary function {index}");
    }

    private static void InternBodyLinkStrings(
        FunctionBodyImage body,
        StringPoolBuilder strings,
        string context)
    {
        foreach (var relocation in body.Relocations)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            switch (relocation)
            {
                case BodyRelocationSite.TokenIndex token:
                    InternSymbolIdentityStrings(token.Token, strings, $"{context} token relocation");
                    break;
                case BodyRelocationSite.CallableIndex callable:
                    InternCallableRecipeStrings(callable.Callable, strings, $"{context} callable relocation");
                    break;
            }
        }
    }

    private static void InternCallableRecipeStrings(
        CallableBindingRecipe recipe,
        StringPoolBuilder strings,
        string context)
    {
        if (recipe is CallableBindingRecipe.Closed closed)
            InternSymbolIdentityStrings(closed.Function, strings, context);
    }

    private static void InternContractStrings(ModuleContract contract, StringPoolBuilder strings)
    {
        ArgumentNullException.ThrowIfNull(contract);
        foreach (var type in contract.Types)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            ArgumentNullException.ThrowIfNull(type);
            InternSymbolIdentityStrings(type.Identity, strings, "exported type");
            foreach (var field in type.Descriptor.Fields)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                strings.Intern(field.Name, "exported field name");
                if (field.SymbolKey is { } symbol) strings.Intern(symbol, "exported symbol key");
            }
            foreach (var method in type.Descriptor.Methods)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                strings.Intern(method.Name, "exported method name");
                if (method.SymbolKey is { } symbol) strings.Intern(symbol, "exported symbol key");
                InternSymbolIdentityStrings(method.Identity, strings, "exported method");
            }
        }
        foreach (var callable in contract.Callables)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            ArgumentNullException.ThrowIfNull(callable);
            InternSymbolIdentityStrings(callable.Identity, strings, "exported callable");
        }
        foreach (var token in contract.Tokens)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            ArgumentNullException.ThrowIfNull(token);
            InternSymbolIdentityStrings(token.Identity, strings, "exported token");
        }
    }

    private static void InternSymbolIdentityStrings(
        SymbolIdentity identity,
        StringPoolBuilder strings,
        string context)
    {
        ArgumentNullException.ThrowIfNull(identity);
        strings.Intern(identity.Name, $"{context} name");
        switch (identity.Owner)
        {
            case SymbolOwnerIdentity.Namespace owner:
                strings.Intern(owner.Module.Value, $"{context} owner module");
                foreach (var segment in owner.Path.Segments)
                    strings.Intern(segment, $"{context} owner namespace");
                break;
            case SymbolOwnerIdentity.Type owner:
                InternTypeStrings(owner.Definition, strings);
                break;
            default:
                throw new InvalidOperationException($"The {context} has an unknown owner kind.");
        }
    }

    private static byte[] BuildStrings(StringPoolBuilder strings)
    {
        var output = new WireBuffer();
        output.WriteVarUInt(checked((ulong)strings.Values.Count));
        foreach (var value in strings.Values)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            byte[] encoded;
            try
            {
                encoded = StringPoolBuilder.StrictUtf8.GetBytes(value);
            }
            catch (EncoderFallbackException error)
            {
                throw new InvalidOperationException("A string-pool entry is not valid UTF-8 text.", error);
            }
            output.WriteVarUInt(checked((ulong)encoded.Length));
            output.WriteBytes(encoded);
        }
        return output.ToArray();
    }

    private static byte[] BuildModuleReferences(ModuleImage image, StringPoolBuilder strings)
    {
        var output = new WireBuffer();
        output.WriteUInt16(IdentitySchemaVersion);
        output.WriteVarUInt(checked((ulong)image.References.Length));
        foreach (var reference in image.References)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            output.WriteUInt32(reference.Ordinal.Value);
            output.WriteUInt32(strings.IndexOf(reference.Identity.Value));
        }
        return output.ToArray();
    }

    private static byte[] BuildTypes(
        FrozenArena<ModuleTypeId, ModuleTypeIdentity> types,
        StringPoolBuilder strings,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes)
    {
        var output = new WireBuffer();
        // Schema 2 is the table that may hold unions and string choices; one
        // without them keeps schema 1 and its bytes.
        output.WriteUInt16(types.Values.Any(static type =>
                type is ModuleTypeIdentity.Union or ModuleTypeIdentity.StringChoice or ModuleTypeIdentity.Tuple or ModuleTypeIdentity.Shape or
                    ModuleTypeIdentity.ShapeRecursion)
            ? RmodV6ContractSchema.ContractIdentityVersion
            : IdentitySchemaVersion);
        output.WriteVarUInt(checked((ulong)types.Count));
        for (var index = 0; index < types.Values.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            switch (types.Values[index])
            {
                case ModuleTypeIdentity.BuiltIn builtIn:
                    output.WriteByte(0);
                    output.WriteByte((byte)builtIn.Kind);
                    break;

                case ModuleTypeIdentity.Nominal nominal:
                    output.WriteByte(1);
                    output.WriteUInt32(strings.IndexOf(nominal.Module.Value));
                    output.WriteVarUInt(checked((ulong)nominal.Namespace.Segments.Length));
                    foreach (var segment in nominal.Namespace.Segments)
                        output.WriteUInt32(strings.IndexOf(segment));
                    output.WriteUInt32(strings.IndexOf(nominal.Name));
                    output.WriteUInt32(nominal.GenericArity);
                    break;

                case ModuleTypeIdentity.Constructed constructed:
                    output.WriteByte(2);
                    output.WriteUInt32(ResolveTypeIndex(
                        constructed.Definition,
                        typeIndexes,
                        index,
                        "definition"));
                    output.WriteVarUInt(checked((ulong)constructed.Arguments.Length));
                    foreach (var argument in constructed.Arguments)
                        WriteClosedUse(output, argument, typeIndexes, index, "argument");
                    break;

                case ModuleTypeIdentity.Array array:
                    output.WriteByte(3);
                    WriteClosedUse(output, array.Element, typeIndexes, index, "element");
                    break;

                case ModuleTypeIdentity.Function function:
                    output.WriteByte(4);
                    WriteClosedUse(output, function.ReturnType, typeIndexes, index, "return type");
                    output.WriteVarUInt(checked((ulong)function.Parameters.Length));
                    foreach (var parameter in function.Parameters)
                    {
                        Caldril.Core.CompilationBudget.Checkpoint();
                        WriteClosedUse(output, parameter.Type, typeIndexes, index, "parameter");
                        output.WriteByte(MapPassStyle(parameter.Passing));
                        output.WriteByte(MapMutability(parameter.Mutability));
                    }
                    break;

                case ModuleTypeIdentity.Union union:
                    output.WriteByte(RmodV6ContractSchema.UnionIdentity);
                    output.WriteVarUInt(checked((ulong)union.Members.Length));
                    foreach (var member in union.Members)
                        WriteClosedUse(output, member, typeIndexes, index, "member");
                    break;

                case ModuleTypeIdentity.Tuple tuple:
                    output.WriteByte(RmodV6ContractSchema.TupleIdentity);
                    output.WriteVarUInt(checked((ulong)tuple.Elements.Length));
                    foreach (var element in tuple.Elements)
                        WriteClosedUse(output, element, typeIndexes, index, "element");
                    break;

                case ModuleTypeIdentity.StringChoice choice:
                    output.WriteByte(RmodV6ContractSchema.StringChoiceIdentity);
                    output.WriteVarUInt(checked((ulong)choice.Values.Length));
                    foreach (var text in choice.Values)
                        output.WriteUInt32(strings.IndexOf(text));
                    break;

                case ModuleTypeIdentity.ShapeRecursion recursion:
                    output.WriteByte(RmodV6ContractSchema.ShapeRecursionIdentity);
                    output.WriteVarUInt(recursion.Depth);
                    break;

                case ModuleTypeIdentity.Shape shape:
                    output.WriteByte(RmodV6ContractSchema.ShapeIdentity);
                    output.WriteVarUInt(checked((ulong)shape.Members.Length));
                    foreach (var member in shape.Members)
                    {
                        Caldril.Core.CompilationBudget.Checkpoint();
                        if (member.KeyKind == MemberKeyKind.WellKnownSymbol && WellKnownSymbols.Id(member.Name) is null)
                            throw new InvalidOperationException("Unknown well-known shape member key (RMOD-IDENTITY-005(1)).");
                        output.WriteUInt32(TagMemberKey(member.KeyKind == MemberKeyKind.WellKnownSymbol
                            ? (uint)WellKnownSymbols.Id(member.Name)!.Value : strings.IndexOf(member.Name), member.KeyKind));
                        output.WriteByte((byte)member.Kind);
                        output.WriteByte((byte)member.Flags);
                        if (member.Kind == ShapeMemberKind.Method)
                        {
                            output.WriteVarUInt(checked((ulong)member.Parameters.Length));
                            foreach (var parameter in member.Parameters)
                                WriteClosedUse(output, parameter, typeIndexes, index, "shape parameter");
                        }
                        WriteClosedUse(output, member.Type, typeIndexes, index, "shape member");
                    }
                    break;

                default:
                    throw new InvalidOperationException($"Module type {index} has an unknown structural kind.");
            }
        }
        return output.ToArray();
    }

    private static void WriteClosedUse(
        WireBuffer output,
        ClosedModuleTypeUse use,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        int ownerIndex,
        string role)
    {
        ValidateEnum(use.Nullability, $"module item {ownerIndex} {role} nullability");
        output.WriteUInt32(ResolveTypeIndex(use.Identity, typeIndexes, ownerIndex, role));
        output.WriteByte(MapNullability(use.Nullability));
    }

    private static byte[] BuildRuntime(
        uint moduleIdentityIndex,
        FrozenArena<ModuleTypeId, ModuleTypeIdentity> types)
    {
        var output = new WireBuffer();
        output.WriteUInt16(IdentitySchemaVersion);
        output.WriteUInt32(moduleIdentityIndex);

        for (var index = 0; index < types.Values.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            if (types.Values[index] is not ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Int32 })
                continue;

            output.WriteByte(1);
            output.WriteUInt32(checked((uint)index));
            return output.ToArray();
        }

        output.WriteByte(0);
        return output.ToArray();
    }

    private static byte[] BuildFunctions(
        ImmutableArray<CompiledFunction> functions,
        StringPoolBuilder strings,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        int instantiationCount)
    {
        var output = new WireBuffer();
        output.Compact = true;
        output.WriteUInt16(RmodV6FunctionSchema.Version);
        output.WriteUInt16(RmodV6FunctionSchema.Flags);
        output.WriteVarUInt(checked((ulong)functions.Length));

        for (var functionIndex = 0; functionIndex < functions.Length; functionIndex++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var function = functions[functionIndex];
            var physicalArgumentCount = PhysicalArgumentCount(
                function.Identity.Kind,
                function.Signature.Parameters.Length);
            if (physicalArgumentCount != function.Body.Frame.ArgumentCount)
            {
                throw new InvalidOperationException(
                    $"Ordinary function {functionIndex} signature requires {physicalArgumentCount} " +
                    "physical arguments but its frame has a different argument count.");
            }
            WriteFunctionIdentity(output, function.Identity, strings, typeIndexes, functionIndex);
            WriteFunctionSignature(output, function.Signature, typeIndexes, functionIndex);
            WriteFunctionBody(
                output,
                function.Body,
                strings,
                typeIndexes,
                functionIndex,
                instantiationCount,
                allowOpenTypes: false,
                "ordinary function");
        }
        return output.ToArray();
    }

    private static void WriteFunctionIdentity(
        WireBuffer output,
        SymbolIdentity identity,
        StringPoolBuilder strings,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        int functionIndex)
    {
        ArgumentNullException.ThrowIfNull(identity);
        switch (identity.Owner)
        {
            case SymbolOwnerIdentity.Namespace owner:
                if (identity.Kind != SymbolDeclarationKind.FreeFunction)
                {
                    throw new InvalidOperationException(
                        $"Ordinary function {functionIndex} has a namespace owner but is not a free function.");
                }
                output.WriteByte(RmodV6FunctionSchema.NamespaceOwner);
                output.WriteUInt32(strings.IndexOf(owner.Module.Value));
                output.WriteVarUInt(checked((ulong)owner.Path.Segments.Length));
                foreach (var segment in owner.Path.Segments)
                    output.WriteUInt32(strings.IndexOf(segment));
                break;

            case SymbolOwnerIdentity.Type owner:
                if (identity.Kind is not (SymbolDeclarationKind.StaticMethod or
                    SymbolDeclarationKind.InstanceMethod or
                    SymbolDeclarationKind.Constructor))
                {
                    throw new InvalidOperationException(
                        $"Ordinary function {functionIndex} has a type owner but is not a method or constructor.");
                }
                output.WriteByte(RmodV6FunctionSchema.TypeOwner);
                output.WriteUInt32(ResolveTypeIndex(
                    owner.Definition,
                    typeIndexes,
                    functionIndex,
                    "owner type"));
                break;

            default:
                throw new InvalidOperationException($"Ordinary function {functionIndex} has an unknown owner kind.");
        }

        output.WriteUInt32(strings.IndexOf(identity.Name));
        ValidateEnum(identity.Kind, $"ordinary function {functionIndex} declaration kind");
        output.WriteByte(MapDeclarationKind(identity.Kind));
        output.WriteUInt32(identity.DeclaredGenericArity);
    }

    private static void WriteFunctionSignature(
        WireBuffer output,
        FunctionSignature signature,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        int functionIndex)
    {
        ArgumentNullException.ThrowIfNull(signature);
        if (signature.Parameters.IsDefault)
            throw new InvalidOperationException($"Ordinary function {functionIndex} has an uninitialized signature.");

        output.WriteVarUInt(checked((ulong)signature.Parameters.Length));
        for (var parameterIndex = 0; parameterIndex < signature.Parameters.Length; parameterIndex++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var parameter = signature.Parameters[parameterIndex]
                ?? throw new InvalidOperationException(
                    $"Ordinary function {functionIndex} parameter {parameterIndex} is missing.");
            WriteClosedReference(
                output,
                parameter.Type,
                typeIndexes,
                functionIndex,
                $"signature parameter {parameterIndex}");
            ValidateEnum(parameter.Passing, $"ordinary function {functionIndex} parameter {parameterIndex} pass style");
            ValidateEnum(parameter.Mutability, $"ordinary function {functionIndex} parameter {parameterIndex} mutability");
            output.WriteByte(MapPassStyle(parameter.Passing));
            output.WriteByte(MapMutability(parameter.Mutability));
        }

        WriteClosedReference(
            output,
            signature.ReturnType,
            typeIndexes,
            functionIndex,
            "signature return type");
    }

    private static void WriteFunctionBody(
        WireBuffer output,
        FunctionBodyImage body,
        StringPoolBuilder strings,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        int functionIndex,
        int instantiationCount,
        bool allowOpenTypes,
        string ownerKind)
    {
        ArgumentNullException.ThrowIfNull(body);
        var frame = body.Frame ?? throw new InvalidOperationException(
            $"Ordinary function {functionIndex} frame is missing.");

        output.WriteUInt32(frame.RegisterCount);
        output.WriteUInt32(frame.LocalCount);
        output.WriteUInt32(frame.ArgumentCount);
        output.WriteUInt32(frame.LocalMemorySize);
        output.WriteUInt32(frame.ReturnMemorySize);
        WriteValueSlots(
            output,
            frame.Registers,
            frame.RegisterCount,
            typeIndexes,
            functionIndex,
            "register",
            allowOpenTypes);
        WriteValueSlots(
            output,
            frame.Locals,
            frame.LocalCount,
            typeIndexes,
            functionIndex,
            "local",
            allowOpenTypes);

        RequireInitialized(frame.LocalStorage, functionIndex, "local storage table");
        if ((uint)frame.LocalStorage.Length != frame.LocalCount)
        {
            throw new InvalidOperationException(
                $"Ordinary function {functionIndex} local storage count does not match its frame.");
        }
        output.WriteVarUInt((ulong)frame.LocalStorage.Count(static item => item.Kind != LocalStorageKind.Slot));
        for (var localIndex = 0; localIndex < frame.LocalStorage.Length; localIndex++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var storage = frame.LocalStorage[localIndex];
            ValidateEnum(storage.Kind, $"ordinary function {functionIndex} local {localIndex} storage kind");
            if (storage.Kind == LocalStorageKind.Slot)
            {
                if (storage != default)
                    throw new InvalidOperationException("Slot storage cannot carry memory metadata.");
                continue;
            }
            output.WriteUInt32((uint)localIndex);
            output.WriteUInt32(storage.MemoryOffset);
            output.WriteUInt32(storage.MemorySize);
            output.WriteUInt32(storage.ReferenceOffsets.Start);
            output.WriteUInt32(storage.ReferenceOffsets.Count);
        }

        RequireInitialized(frame.LocalMemoryReferenceOffsets, functionIndex, "local reference table");
        output.WriteVarUInt(checked((ulong)frame.LocalMemoryReferenceOffsets.Length));
        foreach (var referenceOffset in frame.LocalMemoryReferenceOffsets)
            output.WriteUInt32(referenceOffset);

        RequireInitialized(body.Code, functionIndex, "code");
        output.WriteVarUInt(checked((ulong)body.Code.Length));

        RequireInitialized(body.TryRegions, functionIndex, "try region table");
        output.WriteVarUInt(checked((ulong)body.TryRegions.Length));
        foreach (var region in body.TryRegions)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            output.WriteUInt32(region.Start.Value);
            output.WriteUInt32(region.End.Value);
            output.WriteUInt32(region.Handlers.Start);
            output.WriteUInt32(region.Handlers.Count);
        }

        RequireInitialized(body.Handlers, functionIndex, "exception handler table");
        output.WriteVarUInt(checked((ulong)body.Handlers.Length));
        for (var handlerIndex = 0; handlerIndex < body.Handlers.Length; handlerIndex++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var handler = body.Handlers[handlerIndex];
            ValidateEnum(handler.Kind, $"ordinary function {functionIndex} handler {handlerIndex} kind");
            output.WriteByte(MapHandlerKind(handler.Kind));
            output.WriteUInt32(handler.Handler.Value);
            if (handler.Kind == ExceptionHandlerKind.Catch &&
                handler.CatchCode is not { } catchCode)
            {
                throw new InvalidOperationException(
                    $"{ownerKind} {functionIndex} catch handler {handlerIndex} has no trap code.");
            }
            if (handler.Kind == ExceptionHandlerKind.Finally && handler.CatchCode is not null)
            {
                throw new InvalidOperationException(
                    $"{ownerKind} {functionIndex} finally handler {handlerIndex} has a trap code.");
            }
            if (handler.CatchCode is null)
            {
                output.WriteByte(0);
            }
            else
            {
                // A code operand (VM-TRAP-016(1)); CodeOperand only holds
                // catalogue codes 1..30 and ERROR_CODES entries, whose range
                // the verifier checks.
                if (handler.CatchCode.Value.Value == 0)
                {
                    throw new InvalidOperationException(
                        $"{ownerKind} {functionIndex} catch handler {handlerIndex} uses trap code zero.");
                }
                output.WriteByte(1);
                output.WriteUInt16(handler.CatchCode.Value.Value);
            }
        }

        RequireInitialized(body.DebugSpans, functionIndex, "debug span table");
        output.WriteVarUInt(checked((ulong)body.DebugSpans.Length));
        for (var spanIndex = 0; spanIndex < body.DebugSpans.Length; spanIndex++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var span = body.DebugSpans[spanIndex];
            if (!span.Source.Document.IsValid || span.Source.Document.Value > strings.Values.Count)
            {
                throw new InvalidOperationException(
                    $"Ordinary function {functionIndex} debug span {spanIndex} document is out of range.");
            }
            output.WriteUInt32(span.Start.Value);
            output.WriteUInt32(checked(span.End.Value - span.Start.Value));
            output.WriteUInt32(strings.DebugDocumentIndex(span.Source.Document));
            output.WriteUInt32(span.Source.Start);
            output.WriteUInt32(span.Source.Length);
        }

        WriteBodyLinks(
            output,
            body,
            strings,
            typeIndexes,
            instantiationCount,
            $"{ownerKind} {functionIndex}");
        WriteIndirectCallEvidence(
            output,
            body,
            typeIndexes,
            $"{ownerKind} {functionIndex}");
    }

    private static void WriteValueSlots(
        WireBuffer output,
        ImmutableArray<ValueSlotDescriptor> slots,
        uint expectedCount,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        int functionIndex,
        string tableName,
        bool allowOpenTypes)
    {
        RequireInitialized(slots, functionIndex, $"{tableName} descriptor table");
        if ((uint)slots.Length != expectedCount)
        {
            throw new InvalidOperationException(
                $"Ordinary function {functionIndex} {tableName} descriptor count does not match its frame.");
        }
        output.WriteVarUInt(checked((ulong)slots.Length));
        // First use defines the next one-based descriptor. Templates have open types.
        var entries = new SortedDictionary<(byte, uint, byte, byte), uint>();
        for (var slotIndex = 0; slotIndex < slots.Length; slotIndex++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var slot = slots[slotIndex];
            ValidateEnum(slot.Kind, $"ordinary function {functionIndex} {tableName} {slotIndex} value kind");
            ValidateEnum(slot.Role, $"ordinary function {functionIndex} {tableName} {slotIndex} role");
            if (!allowOpenTypes && slot.SemanticType is not ModuleTypeReference.Closed)
            {
                throw Unsupported(
                    $"ordinary function {functionIndex} open {tableName} {slotIndex} semantic type");
            }
            if (!allowOpenTypes)
            {
                var use = ((ModuleTypeReference.Closed)slot.SemanticType).Type;
                var key = (MapValueKind(slot.Kind), ResolveTypeIndex(use.Identity, typeIndexes, functionIndex, tableName),
                    MapNullability(use.Nullability), MapSlotRole(slot.Role));
                if (entries.TryGetValue(key, out var entry))
                {
                    output.WriteUInt32(entry);
                    continue;
                }
                entries.Add(key, (uint)entries.Count + 1);
                output.WriteUInt32(0);
            }
            output.WriteByte(MapValueKind(slot.Kind));
            if (allowOpenTypes)
            {
                WriteTypeReference(
                    output,
                    slot.SemanticType,
                    typeIndexes,
                    $"template {functionIndex} {tableName} {slotIndex} semantic type",
                    0);
            }
            else
            {
                var closed = (ModuleTypeReference.Closed)slot.SemanticType;
                ValidateSlotSemanticType(
                    slot.Kind,
                    closed.Type,
                    functionIndex,
                    tableName,
                    slotIndex);
                WriteClosedUse(
                    output,
                    closed.Type,
                    typeIndexes,
                    functionIndex,
                    $"{tableName} {slotIndex} semantic type");
            }
            output.WriteByte(MapSlotRole(slot.Role));
        }
    }

    private static void WriteBodyLinks(
        WireBuffer output,
        FunctionBodyImage body,
        StringPoolBuilder strings,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        int instantiationCount,
        string context)
    {
        RequireInitialized(body.Patches, context, "patch table");
        output.WriteVarUInt(checked((ulong)body.Patches.Length));
        for (var index = 0; index < body.Patches.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            switch (body.Patches[index])
            {
                case BodyPatchSite.ConstTid patch:
                    output.WriteByte(0);
                    WriteOperandLocation(output, patch.Destination);
                    WriteTypeReference(
                        output,
                        patch.Type,
                        typeIndexes,
                        $"{context} patch {index} type",
                        0);
                    ValidateEnum(patch.Purpose, $"{context} patch {index} type-id purpose");
                    output.WriteByte((byte)patch.Purpose);
                    break;
                case BodyPatchSite.CallTemplate patch:
                    output.WriteByte(1);
                    output.WriteUInt32(patch.Instruction.Value);
                    output.WriteUInt32(ResolveInstantiationIndex(
                        patch.Request,
                        instantiationCount,
                        $"{context} patch {index}"));
                    break;
                case BodyPatchSite.VirtualTemplate patch:
                    output.WriteByte(2);
                    output.WriteUInt32(patch.Instruction.Value);
                    output.WriteUInt32(ResolveInstantiationIndex(
                        patch.Request,
                        instantiationCount,
                        $"{context} patch {index}"));
                    break;
                case null:
                    throw new InvalidOperationException($"The {context} patch {index} is missing.");
                default:
                    throw new InvalidOperationException($"The {context} patch {index} has an unknown kind.");
            }
        }

        RequireInitialized(body.Relocations, context, "relocation table");
        output.WriteVarUInt(checked((ulong)body.Relocations.Length));
        for (var index = 0; index < body.Relocations.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            switch (body.Relocations[index])
            {
                case BodyRelocationSite.TokenIndex relocation:
                    output.WriteByte(0);
                    WriteOperandLocation(output, relocation.Destination);
                    WriteSymbolIdentity(
                        output,
                        relocation.Token,
                        strings,
                        typeIndexes,
                        $"{context} relocation {index} token");
                    break;
                case BodyRelocationSite.CallableIndex relocation:
                    output.WriteByte(1);
                    WriteOperandLocation(output, relocation.Destination);
                    WriteCallableRecipe(
                        output,
                        relocation.Callable,
                        strings,
                        typeIndexes,
                        instantiationCount,
                        $"{context} relocation {index} callable");
                    break;
                case null:
                    throw new InvalidOperationException($"The {context} relocation {index} is missing.");
                default:
                    throw new InvalidOperationException(
                        $"The {context} relocation {index} has an unknown kind.");
            }
        }
    }

    private static void WriteOperandLocation(WireBuffer output, OperandLocation location)
    {
        output.WriteUInt32(location.Instruction.Value);
        output.WriteByte(location.OperandOrdinal);
    }

    private static void WriteIndirectCallEvidence(
        WireBuffer output,
        FunctionBodyImage body,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        string context)
    {
        RequireInitialized(body.IndirectCalls, context, "indirect-call evidence table");
        output.WriteVarUInt(checked((ulong)body.IndirectCalls.Length));
        for (var index = 0; index < body.IndirectCalls.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var evidence = body.IndirectCalls[index]
                ?? throw new InvalidOperationException(
                    $"The {context} indirect-call evidence {index} is missing.");
            output.WriteUInt32(evidence.Instruction.Value);
            ValidateEnum(evidence.Kind, $"{context} indirect-call evidence {index} kind");
            output.WriteByte((byte)evidence.Kind);
            WriteTypeReference(
                output,
                evidence.DispatchType,
                typeIndexes,
                $"{context} indirect-call evidence {index} dispatch type",
                0);
            output.WriteUInt32(evidence.Slot);
            WriteContractSignature(
                output,
                evidence.Signature,
                typeIndexes,
                $"{context} indirect-call evidence {index} signature");
        }
    }

    private static void WriteCallableRecipe(
        WireBuffer output,
        CallableBindingRecipe recipe,
        StringPoolBuilder strings,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        int instantiationCount,
        string context)
    {
        switch (recipe)
        {
            case CallableBindingRecipe.Closed closed:
                output.WriteByte(0);
                WriteSymbolIdentity(output, closed.Function, strings, typeIndexes, context);
                break;
            case CallableBindingRecipe.Template template:
                output.WriteByte(1);
                output.WriteUInt32(ResolveInstantiationIndex(
                    template.Request,
                    instantiationCount,
                    context));
                break;
            case CallableBindingRecipe.Inherited:
                // Inherited: kind 2, no payload. The verifier admits it only in
                // a class template's vtable and interface dispatch.
                output.WriteByte(2);
                break;
            case null:
                throw new InvalidOperationException($"The {context} recipe is missing.");
            default:
                throw new InvalidOperationException($"The {context} recipe has an unknown kind.");
        }
    }

    private static uint ResolveInstantiationIndex(
        InstantiationRequestId request,
        int count,
        string context)
    {
        if (!request.IsValid || request.Value > count)
            throw new InvalidOperationException($"The {context} request ID {request.Value} is out of range.");
        return checked((uint)(request.Value - 1));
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
            throw new InvalidOperationException(
                $"Ordinary function {functionIndex} {tableName} {slotIndex} has incompatible " +
                $"{kind} semantic storage.");
        }
    }

    private static void WriteClosedReference(
        WireBuffer output,
        ModuleTypeReference reference,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        int functionIndex,
        string role)
    {
        if (reference is not ModuleTypeReference.Closed closed)
            throw Unsupported($"ordinary function {functionIndex} open {role}");
        WriteClosedUse(output, closed.Type, typeIndexes, functionIndex, role);
    }

    private static byte[] BuildImports(
        ImmutableArray<ModuleImport> imports,
        StringPoolBuilder strings,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes)
    {
        var hasTokenKind = imports.Any(static import => import is ModuleImport.Token);
        var output = StartContractSection(hasTokenKind ? (ushort)2 : RmodV6ContractSchema.Version);
        output.WriteVarUInt(checked((ulong)imports.Length));
        for (var index = 0; index < imports.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var import = imports[index]
                ?? throw new InvalidOperationException($"Import {index} is missing.");
            switch (import)
            {
                case ModuleImport.Callable callable:
                    output.WriteByte(RmodV6ContractSchema.CallableImport);
                    WriteSymbolIdentity(output, callable.TargetIdentity, strings, typeIndexes, $"import {index}");
                    WriteGenericParameters(output, callable.ExpectedParameters, $"import {index}");
                    WriteContractSignature(
                        output,
                        callable.ExpectedSignature,
                        typeIndexes,
                        $"import {index} signature");
                    break;
                case ModuleImport.Type type:
                    output.WriteByte(RmodV6ContractSchema.TypeImport);
                    WriteSymbolIdentity(output, type.TargetIdentity, strings, typeIndexes, $"import {index}");
                    output.WriteUInt32(ResolveContractTypeIndex(
                        type.ExpectedIdentity,
                        typeIndexes,
                        $"import {index} expected type identity"));
                    WriteFingerprint(output, type.ExpectedContractFingerprint);
                    break;
                case ModuleImport.Native native:
                    output.WriteByte(RmodV6ContractSchema.NativeImport);
                    output.WriteUInt32(strings.IndexOf(native.Library));
                    output.WriteUInt32(native.Version);
                    output.WriteUInt32(strings.IndexOf(native.Interface));
                    WriteTypeReference(output, native.InterfaceType, typeIndexes, $"import {index} native interface type", 0);
                    output.WriteUInt32(strings.IndexOf(native.Symbol));
                    output.WriteByte(native.IsCreate ? (byte)1 : native.IsStatic ? (byte)2 : (byte)0);
                    output.WriteVarUInt(checked((ulong)native.Rights.Length));
                    foreach (var right in native.Rights)
                        output.WriteUInt32(strings.IndexOf(right));
                    WriteContractSignature(
                        output,
                        native.ExpectedSignature,
                        typeIndexes,
                        $"import {index} native signature");
                    break;
                case ModuleImport.Token token:
                    output.WriteByte(RmodV6ContractSchema.TokenImport);
                    WriteSymbolIdentity(output, token.TargetIdentity, strings, typeIndexes, $"import {index}");
                    WriteContractClosedUse(
                        output,
                        token.ExpectedServiceType,
                        typeIndexes,
                        $"import {index} service type");
                    if (hasTokenKind)
                        output.WriteByte((byte)token.Kind);
                    break;
                case ModuleImport.ErrorCode errorCode:
                    output.WriteByte(RmodV6ContractSchema.ErrorCodeImport);
                    WriteSymbolIdentity(output, errorCode.TargetIdentity, strings, typeIndexes, $"import {index}");
                    WriteErrorCodePayload(output, 0, errorCode.ExpectedPayloadType, typeIndexes, $"import {index} payload type");
                    break;
                default:
                    throw new InvalidOperationException($"Import {index} has an unknown kind.");
            }
        }
        return output.ToArray();
    }

    // ERROR_CODES (CONTRACT-RMOD 6.10): u16 schema 1, varu count,
    // then each entry, u8 kind: 0, a definition (its identity, u8 flags: bit 0
    // exported, bit 1 a payload type follows, then the payload type), or 1, an
    // import (varu IMPORTS ordinal of an ErrorCode import). The verifier checks
    // the entries (ModuleVerifier.ErrorCodes).
    private static byte[] BuildErrorCodes(
        ModuleImage image,
        StringPoolBuilder strings,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes)
    {
        var output = new WireBuffer();
        output.WriteUInt16(RmodV6ContractSchema.ErrorCodesSchema);
        output.WriteVarUInt(checked((ulong)image.ErrorCodes.Length));
        for (var index = 0; index < image.ErrorCodes.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            switch (image.ErrorCodes[index])
            {
                case ErrorCodeEntry.Definition definition:
                    output.WriteByte(RmodV6ContractSchema.ErrorCodeDefinition);
                    WriteSymbolIdentity(output, definition.Identity, strings, typeIndexes, $"error code {index}");
                    WriteErrorCodePayload(
                        output,
                        definition.IsExported ? RmodV6ContractSchema.ErrorCodeExported : (byte)0,
                        definition.PayloadType,
                        typeIndexes,
                        $"error code {index} payload type");
                    break;
                case ErrorCodeEntry.Import import:
                    output.WriteByte(RmodV6ContractSchema.ErrorCodeImportEntry);
                    output.WriteVarUInt(import.Ordinal.Value);
                    break;
                default:
                    throw new InvalidOperationException($"Error code {index} has an unknown kind.");
            }
        }
        return output.ToArray();
    }

    private static void WriteErrorCodePayload(
        WireBuffer output,
        byte flags,
        ClosedModuleTypeUse? payload,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        string context)
    {
        output.WriteByte((byte)(flags | (payload is null ? 0 : RmodV6ContractSchema.ErrorCodeHasPayload)));
        if (payload is { } use)
            WriteContractClosedUse(output, use, typeIndexes, context);
    }

    // NATIVE_TYPES: each witnessed type's TYPES index, then its
    // fields in layout order, each a name and a contract type reference.
    private static byte[] BuildNativeTypes(
        ModuleImage image,
        StringPoolBuilder strings,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes)
    {
        var output = StartContractSection();
        output.WriteVarUInt(checked((ulong)image.NativeTypes.Length));
        for (var index = 0; index < image.NativeTypes.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var witness = image.NativeTypes[index]
                ?? throw new InvalidOperationException($"Native type witness {index} is missing.");
            output.WriteUInt32(ResolveContractTypeIndex(
                image.Types[witness.Type],
                typeIndexes,
                $"native type witness {index}"));
            output.WriteVarUInt(checked((ulong)witness.Fields.Length));
            for (var field = 0; field < witness.Fields.Length; field++)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                output.WriteUInt32(strings.IndexOf(witness.Fields[field].Name));
                WriteTypeReference(
                    output,
                    witness.Fields[field].Type,
                    typeIndexes,
                    $"native type witness {index} field {field}",
                    0);
            }
        }
        // Then, only when some local native interface extends others (D13),
        // each such interface's TYPES index and its bases'.
        if (!image.NativeInterfaceBases.IsDefaultOrEmpty)
        {
            output.WriteVarUInt(checked((ulong)image.NativeInterfaceBases.Length));
            foreach (var entry in image.NativeInterfaceBases)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                output.WriteUInt32(ResolveContractTypeIndex(image.Types[entry.Interface], typeIndexes, "native interface"));
                output.WriteVarUInt(checked((ulong)entry.Bases.Length));
                foreach (var @base in entry.Bases)
                    output.WriteUInt32(ResolveContractTypeIndex(image.Types[@base], typeIndexes, "native interface base"));
            }
        }
        return output.ToArray();
    }

    private static byte[] BuildTokens(
        FrozenArena<ModuleTokenId, TokenDefinition> tokens,
        StringPoolBuilder strings,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes)
    {
        var output = StartContractSection(2);
        output.WriteVarUInt(checked((ulong)tokens.Count));
        for (var index = 0; index < tokens.Values.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var token = tokens.Values[index]
                ?? throw new InvalidOperationException($"Token definition {index} is missing.");
            WriteSymbolIdentity(output, token.Identity, strings, typeIndexes, $"token definition {index}");
            WriteContractClosedUse(
                output,
                token.ServiceType,
                typeIndexes,
                $"token definition {index} service type");
            if (!Enum.IsDefined(token.Kind))
                throw new InvalidOperationException($"Token definition {index} has an unknown kind.");
            output.WriteByte((byte)token.Kind);
        }
        return output.ToArray();
    }

    // RMOD-IDENTITY-005. Tag 0 is the original string SID. For tag 1 the
    // following SID is the executable name used by the callable/layout.
    private static void WriteMemberKey(WireBuffer output, StringPoolBuilder strings, string name, string? symbol, string? wellKnown)
    {
        if (wellKnown is not null)
        {
            if (symbol is not null || WellKnownSymbols.Id(wellKnown) is not { } key)
                throw new InvalidOperationException("A descriptor member cannot carry two symbol keys (RMOD-IDENTITY-005(1)).");
            output.WriteUInt32(TagMemberKey((uint)key, MemberKeyKind.WellKnownSymbol));
            output.WriteUInt32(strings.IndexOf(name));
            return;
        }
        var sid = strings.IndexOf(symbol ?? name);
        output.WriteUInt32(TagMemberKey(sid, symbol is null ? MemberKeyKind.String : MemberKeyKind.SymbolDeclaration));
        if (symbol is not null) output.WriteUInt32(strings.IndexOf(name));
    }

    private static uint TagMemberKey(uint sid, MemberKeyKind kind)
    {
        if (sid >= (1u << 30) || !Enum.IsDefined(kind))
            throw new InvalidOperationException("Invalid member key kind or SID.");
        return sid | ((uint)kind << 30);
    }

    private static byte[] BuildExports(
        ModuleImage image,
        StringPoolBuilder strings,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes)
    {
        var ordinals = image.References.ToLookup(reference => reference.Identity);
        var providers = image.Contract.Types.Select(type => type.Body).OfType<ExportedTypeBody.ReExport>()
            .Select(body => body.Provider).DistinctBy(provider => provider.Image.Identity)
            .OrderBy(provider => ordinals[provider.Image.Identity].Single().Ordinal.Value).ToArray();
        var providerIndexes = providers.Select((provider, index) => (provider.Image.Identity, index)).ToDictionary();
        var defaults = image.Contract.Types.SelectMany((type, typeIndex) => type.Descriptor.Fields
            .Select((field, fieldIndex) => (field, typeIndex, fieldIndex)))
            .Where(item => item.field.DefaultRecord is not null && image.Contract.Types[item.typeIndex].Body is not ExportedTypeBody.ReExport).ToArray();
        var obligations = image.Contract.ShapeObligations.IsDefault ? [] : image.Contract.ShapeObligations;
        var output = StartContractSection(
            providers.Length != 0 ? RmodV6ContractSchema.ExportsReExportVersion :
            !obligations.IsEmpty ? RmodV6ContractSchema.ExportsObligationsVersion :
            defaults.Length == 0 ? RmodV6ContractSchema.ExportsVersion : RmodV6ContractSchema.ExportsDefaultsVersion);
        if (providers.Length != 0)
        {
            output.WriteVarUInt((uint)providers.Length);
            foreach (var provider in providers)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                output.WriteVarUInt((uint)provider.Bytes.Length);
                output.WriteBytes(provider.Bytes.AsSpan());
            }
        }
        output.WriteVarUInt(checked((ulong)image.Contract.Types.Length));
        for (var index = 0; index < image.Contract.Types.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            WriteExportedType(
                output,
                image.Contract.Types[index],
                providerIndexes,
                image,
                strings,
                typeIndexes,
                index);
        }

        output.WriteVarUInt(checked((ulong)image.Contract.Callables.Length));
        for (var index = 0; index < image.Contract.Callables.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            WriteExportedCallable(
                output,
                image.Contract.Callables[index],
                image,
                strings,
                typeIndexes,
                index);
        }

        output.WriteVarUInt(checked((ulong)image.Contract.Tokens.Length));
        for (var index = 0; index < image.Contract.Tokens.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            WriteExportedToken(
                output,
                image.Contract.Tokens[index],
                image,
                strings,
                typeIndexes,
                index);
        }
        if (defaults.Length > 0 || !obligations.IsEmpty || providers.Length != 0)
        {
            output.WriteVarUInt(checked((ulong)defaults.Length));
            foreach (var item in defaults)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                output.WriteVarUInt(checked((ulong)item.typeIndex));
                output.WriteVarUInt(checked((ulong)item.fieldIndex));
                WriteTypeReference(output, item.field.DefaultRecord!, typeIndexes, "exported field default", 0);
            }
        }
        if (!obligations.IsEmpty || providers.Length != 0)
        {
            output.WriteVarUInt(checked((ulong)obligations.Length));
            for (var index = 0; index < obligations.Length; index++)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                output.WriteUInt32(ResolveContractTypeIndex(obligations[index].Source, typeIndexes, $"shape obligation {index} source"));
                output.WriteUInt32(ResolveContractTypeIndex(obligations[index].Target, typeIndexes, $"shape obligation {index} target"));
            }
        }
        return output.ToArray();
    }

    private static void WriteExportedType(
        WireBuffer output,
        ExportedType exported,
        Dictionary<ModuleIdentity, int> providerIndexes,
        ModuleImage image,
        StringPoolBuilder strings,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        int index)
    {
        ArgumentNullException.ThrowIfNull(exported);
        var context = $"exported type {index}";
        WriteSymbolIdentity(output, exported.Identity, strings, typeIndexes, context);
        output.WriteUInt32(ResolveContractTypeIndex(exported.Type, typeIndexes, $"{context} nominal type"));
        switch (exported.Body)
        {
            case ExportedTypeBody.ReExport forwarded:
                output.WriteByte(RmodV6ContractSchema.ReExportTypeBody);
                output.WriteUInt32((uint)providerIndexes[forwarded.Provider.Image.Identity]);
                output.WriteUInt32(checked((uint)forwarded.ExportIndex));
                return;
            case ExportedTypeBody.Closed closed:
                if (!closed.Type.IsValid)
                    throw new InvalidOperationException($"The {context} closed body is invalid.");
                output.WriteByte(RmodV6ContractSchema.ClosedTypeBody);
                output.WriteUInt32(checked((uint)(closed.Type.Value - 1)));
                break;
            case ExportedTypeBody.Template template:
                if (template.Index.Value >= (uint)image.TypeTemplates.Length)
                    throw new InvalidOperationException(
                        $"The {context} type-template index is out of range.");
                output.WriteByte(RmodV6ContractSchema.TypeTemplateBody);
                output.WriteUInt32(template.Index.Value);
                break;
            default:
                throw new InvalidOperationException($"The {context} body has an unknown kind.");
        }

        var descriptor = exported.Descriptor
            ?? throw new InvalidOperationException($"The {context} descriptor is missing.");
        output.WriteByte(MapExportedTypeKind(descriptor.Kind));
        output.WriteByte(MapExportedIntrinsicTypeRole(exported.IntrinsicRole));
        WriteOptionalTypeReference(
            output,
            descriptor.BaseType,
            typeIndexes,
            $"{context} base type");

        RequireInitialized(descriptor.Interfaces, context, "interface table");
        output.WriteVarUInt(checked((ulong)descriptor.Interfaces.Length));
        for (var interfaceIndex = 0; interfaceIndex < descriptor.Interfaces.Length; interfaceIndex++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            WriteTypeReference(
                output,
                descriptor.Interfaces[interfaceIndex],
                typeIndexes,
                $"{context} interface {interfaceIndex}",
                0);
        }

        RequireInitialized(descriptor.Fields, context, "field table");
        output.WriteVarUInt(checked((ulong)descriptor.Fields.Length));
        for (var fieldIndex = 0; fieldIndex < descriptor.Fields.Length; fieldIndex++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var field = descriptor.Fields[fieldIndex]
                ?? throw new InvalidOperationException($"The {context} field {fieldIndex} is missing.");
            WriteMemberKey(output, strings, field.Name, field.SymbolKey, field.WellKnownKey);
            WriteTypeReference(
                output,
                field.Type,
                typeIndexes,
                $"{context} field {fieldIndex} type",
                0);
            output.WriteByte(MapValueKind(field.Storage));
            WriteBoolean(output, field.IsMutable);
        }

        RequireInitialized(descriptor.Methods, context, "method table");
        output.WriteVarUInt(checked((ulong)descriptor.Methods.Length));
        for (var methodIndex = 0; methodIndex < descriptor.Methods.Length; methodIndex++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var method = descriptor.Methods[methodIndex]
                ?? throw new InvalidOperationException($"The {context} method {methodIndex} is missing.");
            var methodContext = $"{context} method {methodIndex}";
            WriteSymbolIdentity(output, method.Identity, strings, typeIndexes, methodContext);
            WriteMemberKey(output, strings, method.Name, method.SymbolKey, method.WellKnownKey);
            WriteGenericParameters(output, method.Parameters, methodContext);
            WriteContractSignature(output, method.Signature, typeIndexes, $"{methodContext} signature");
            WriteOptionalUInt32(output, method.VirtualSlot);
            WriteOptionalUInt32(output, method.InterfaceSlot);
        }

        WriteOptionalTypeReference(
            output,
            descriptor.AliasTarget,
            typeIndexes,
            $"{context} alias target");
        WriteFingerprint(output, exported.ContractFingerprint);
    }

    private static void WriteExportedCallable(
        WireBuffer output,
        ExportedCallable exported,
        ModuleImage image,
        StringPoolBuilder strings,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        int index)
    {
        ArgumentNullException.ThrowIfNull(exported);
        var context = $"exported callable {index}";
        WriteSymbolIdentity(output, exported.Identity, strings, typeIndexes, context);
        WriteGenericParameters(output, exported.Parameters, context);
        WriteContractSignature(output, exported.Signature, typeIndexes, $"{context} signature");
        switch (exported.Body)
        {
            case ExportedCallableBody.Function function:
                if (function.Index.Value >= (uint)image.Functions.Length)
                    throw new InvalidOperationException($"The {context} function index is out of range.");
                output.WriteByte(RmodV6ContractSchema.FunctionBody);
                output.WriteUInt32(function.Index.Value);
                break;
            case ExportedCallableBody.Template template:
                if (template.Index.Value >= (uint)image.Templates.Length)
                    throw new InvalidOperationException(
                        $"The {context} callable-template index is out of range.");
                output.WriteByte(RmodV6ContractSchema.CallableTemplateBody);
                output.WriteUInt32(template.Index.Value);
                break;
            default:
                throw new InvalidOperationException($"The {context} body has an unknown kind.");
        }
    }

    private static void WriteExportedToken(
        WireBuffer output,
        ExportedToken exported,
        ModuleImage image,
        StringPoolBuilder strings,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        int index)
    {
        ArgumentNullException.ThrowIfNull(exported);
        var context = $"exported token {index}";
        WriteSymbolIdentity(output, exported.Identity, strings, typeIndexes, context);
        if (!exported.Token.IsValid || exported.Token.Value > image.Tokens.Count)
            throw new InvalidOperationException($"The {context} token index is out of range.");
        output.WriteUInt32(checked((uint)(exported.Token.Value - 1)));
        WriteContractClosedUse(output, exported.ServiceType, typeIndexes, $"{context} service type");
    }

    private static WireBuffer StartContractSection(
        ushort version = RmodV6ContractSchema.Version)
    {
        var output = new WireBuffer();
        output.WriteUInt16(version);
        output.WriteUInt16(RmodV6ContractSchema.Flags);
        return output;
    }

    private static void WriteSymbolIdentity(
        WireBuffer output,
        SymbolIdentity identity,
        StringPoolBuilder strings,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        string context)
    {
        ArgumentNullException.ThrowIfNull(identity);
        switch (identity.Owner)
        {
            case SymbolOwnerIdentity.Namespace owner:
                output.WriteByte(RmodV6ContractSchema.NamespaceOwner);
                output.WriteUInt32(strings.IndexOf(owner.Module.Value));
                output.WriteVarUInt(checked((ulong)owner.Path.Segments.Length));
                foreach (var segment in owner.Path.Segments)
                    output.WriteUInt32(strings.IndexOf(segment));
                break;
            case SymbolOwnerIdentity.Type owner:
                output.WriteByte(RmodV6ContractSchema.TypeOwner);
                output.WriteUInt32(ResolveContractTypeIndex(
                    owner.Definition,
                    typeIndexes,
                    $"{context} owner type"));
                break;
            default:
                throw new InvalidOperationException($"The {context} has an unknown owner kind.");
        }
        output.WriteUInt32(strings.IndexOf(identity.Name));
        output.WriteByte(MapSymbolDeclarationKind(identity.Kind));
        output.WriteUInt32(identity.DeclaredGenericArity);
    }

    private static void WriteGenericParameters(
        WireBuffer output,
        ImmutableArray<GenericParameterDeclaration> parameters,
        string context)
    {
        RequireInitialized(parameters, context, "generic parameter vector");
        output.WriteVarUInt(checked((ulong)parameters.Length));
        for (var index = 0; index < parameters.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var parameter = parameters[index];
            output.WriteByte(MapGenericOwner(parameter.OwnerKind));
            output.WriteUInt32(parameter.Ordinal);
        }
    }

    private static void WriteContractSignature(
        WireBuffer output,
        FunctionSignature signature,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        string context)
    {
        ArgumentNullException.ThrowIfNull(signature);
        RequireInitialized(signature.Parameters, context, "parameter table");
        output.WriteVarUInt(checked((ulong)signature.Parameters.Length));
        for (var index = 0; index < signature.Parameters.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var parameter = signature.Parameters[index]
                ?? throw new InvalidOperationException($"The {context} parameter {index} is missing.");
            WriteTypeReference(
                output,
                parameter.Type,
                typeIndexes,
                $"{context} parameter {index}",
                0);
            output.WriteByte(MapPassStyle(parameter.Passing));
            output.WriteByte(MapMutability(parameter.Mutability));
        }
        WriteTypeReference(output, signature.ReturnType, typeIndexes, $"{context} return type", 0);
    }

    private static void WriteTypeReference(
        WireBuffer output,
        ModuleTypeReference reference,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        string context,
        int depth)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        ArgumentNullException.ThrowIfNull(reference);
        if (depth > MaximumContractTypeDepth)
        {
            throw new InvalidOperationException(
                $"The {context} exceeds the type-reference nesting limit of {MaximumContractTypeDepth}.");
        }

        switch (reference)
        {
            case ModuleTypeReference.Closed closed:
                output.WriteByte(RmodV6ContractSchema.ClosedTypeReference);
                WriteContractClosedUse(output, closed.Type, typeIndexes, context);
                break;
            case ModuleTypeReference.GenericParameter generic:
                output.WriteByte(RmodV6ContractSchema.GenericParameterTypeReference);
                output.WriteByte(MapGenericOwner(generic.OwnerKind));
                output.WriteUInt32(generic.Ordinal);
                output.WriteByte(MapNullability(generic.Nullability));
                break;
            case ModuleTypeReference.Constructed constructed:
                if (constructed.Definition is not ModuleTypeIdentity.Nominal)
                    throw new InvalidOperationException($"The {context} constructed definition is not nominal.");
                RequireInitialized(constructed.Arguments, context, "constructed argument table");
                output.WriteByte(RmodV6ContractSchema.ConstructedTypeReference);
                output.WriteUInt32(ResolveContractTypeIndex(
                    constructed.Definition,
                    typeIndexes,
                    $"{context} definition"));
                output.WriteVarUInt(checked((ulong)constructed.Arguments.Length));
                for (var index = 0; index < constructed.Arguments.Length; index++)
                {
                    Caldril.Core.CompilationBudget.Checkpoint();
                    WriteTypeReference(
                        output,
                        constructed.Arguments[index],
                        typeIndexes,
                        $"{context} argument {index}",
                        depth + 1);
                }
                output.WriteByte(MapNullability(constructed.Nullability));
                break;
            case ModuleTypeReference.Array array:
                output.WriteByte(RmodV6ContractSchema.ArrayTypeReference);
                WriteTypeReference(output, array.Element, typeIndexes, $"{context} element", depth + 1);
                output.WriteByte(MapNullability(array.Nullability));
                break;
            case ModuleTypeReference.Function function:
                RequireInitialized(function.Parameters, context, "function parameter table");
                output.WriteByte(RmodV6ContractSchema.FunctionTypeReference);
                WriteTypeReference(
                    output,
                    function.ReturnType,
                    typeIndexes,
                    $"{context} return type",
                    depth + 1);
                output.WriteVarUInt(checked((ulong)function.Parameters.Length));
                for (var index = 0; index < function.Parameters.Length; index++)
                {
                    Caldril.Core.CompilationBudget.Checkpoint();
                    var parameter = function.Parameters[index]
                        ?? throw new InvalidOperationException($"The {context} parameter {index} is missing.");
                    WriteTypeReference(
                        output,
                        parameter.Type,
                        typeIndexes,
                        $"{context} parameter {index}",
                        depth + 1);
                    output.WriteByte(MapPassStyle(parameter.Passing));
                    output.WriteByte(MapMutability(parameter.Mutability));
                }
                output.WriteByte(MapNullability(function.Nullability));
                break;
            default:
                throw new InvalidOperationException($"The {context} has an unknown type-reference kind.");
        }
    }

    private static void WriteContractClosedUse(
        WireBuffer output,
        ClosedModuleTypeUse use,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        string context)
    {
        if (use.Identity is null)
            throw new InvalidOperationException($"The {context} identity is missing.");
        output.WriteUInt32(ResolveContractTypeIndex(use.Identity, typeIndexes, context));
        output.WriteByte(MapNullability(use.Nullability));
    }

    private static void WriteOptionalTypeReference(
        WireBuffer output,
        ModuleTypeReference? reference,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        string context)
    {
        if (reference is null)
        {
            output.WriteByte(0);
            return;
        }
        output.WriteByte(1);
        WriteTypeReference(output, reference, typeIndexes, context, 0);
    }

    private static void WriteOptionalUInt32(WireBuffer output, uint? value)
    {
        if (value is null)
        {
            output.WriteByte(0);
            return;
        }
        output.WriteByte(1);
        output.WriteUInt32(value.Value);
    }

    private static void WriteBoolean(WireBuffer output, bool value) =>
        output.WriteByte(value ? (byte)1 : (byte)0);

    private static void WriteFingerprint(
        WireBuffer output,
        TypeContractFingerprint fingerprint)
    {
        output.WriteUInt64(fingerprint.A);
        output.WriteUInt64(fingerprint.B);
        output.WriteUInt64(fingerprint.C);
        output.WriteUInt64(fingerprint.D);
    }

    private static uint ResolveContractTypeIndex(
        ModuleTypeIdentity identity,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        string context)
    {
        ArgumentNullException.ThrowIfNull(identity);
        if (!typeIndexes.TryGetValue(identity, out var index))
            throw new InvalidOperationException($"The {context} structural identity is absent from TYPES.");
        return index;
    }

    private static void RequireInitialized<T>(
        ImmutableArray<T> values,
        string context,
        string tableName)
    {
        if (values.IsDefault)
            throw new InvalidOperationException($"The {context} has an uninitialized {tableName}.");
    }

    private static void RequireInitialized<T>(
        ImmutableArray<T> values,
        int functionIndex,
        string tableName)
    {
        if (values.IsDefault)
            throw new InvalidOperationException(
                $"Ordinary function {functionIndex} has an uninitialized {tableName}.");
    }

    // Rich-section grammar (all counts are minimal varu, all table
    // references are zero-based uint32):
    // TEMPLATES v2 = header, callable-template table, type-template table,
    // exact indirect-call evidence, and dispatch signatures.
    // INSTANTIATIONS v1 = request table, root-index table.
    // CLASSES v1 = closed type-layout table.
    // VTABLES/ITABLES v1 = split class dispatch tables.
    // CLOSURES v1 = closed environment/function pairs.
    private static byte[] BuildTemplates(
        ModuleImage image,
        StringPoolBuilder strings,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes)
    {
        var output = NewRichSection(TemplateSchemaVersion);
        output.WriteVarUInt(checked((ulong)image.Templates.Length));
        for (var index = 0; index < image.Templates.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var template = image.Templates[index];
            WriteSymbolIdentity(output, template.Identity, strings, typeIndexes, $"callable template {index}");
            WriteGenericParameters(output, template.Parameters, $"callable template {index}");
            WriteContractSignature(output, template.Signature, typeIndexes, $"callable template {index} signature");
            var physicalArgumentCount = PhysicalArgumentCount(
                template.Identity.Kind,
                template.Signature.Parameters.Length);
            if (physicalArgumentCount != template.Body.Frame.ArgumentCount)
            {
                throw new InvalidOperationException(
                    $"Callable template {index} signature requires {physicalArgumentCount} " +
                    "physical arguments but its frame has a different argument count.");
            }
            output.Compact = true;
            WriteFunctionBody(
                output,
                template.Body,
                strings,
                typeIndexes,
                index,
                image.Instantiations.Count,
                allowOpenTypes: true,
                "callable template");
            output.Compact = false;
            output.WriteBytes(template.Body.Code.AsSpan());
        }

        output.WriteVarUInt(checked((ulong)image.TypeTemplates.Length));
        for (var index = 0; index < image.TypeTemplates.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var template = image.TypeTemplates[index];
            switch (template)
            {
                case TypeTemplateDefinition.Class @class:
                    output.WriteByte(@class.IsCell ? (byte)2 : (byte)0);
                    WriteTypeTemplateHeader(output, @class, typeIndexes, index);
                    WriteOptionalTypeReference(
                        output,
                        @class.BaseType,
                        typeIndexes,
                        $"type template {index} base type");
                    WriteTypeReferenceArray(
                        output,
                        @class.Interfaces,
                        typeIndexes,
                        $"type template {index} interface");
                    WriteTypeTemplateLayout(output, @class.Layout, strings, typeIndexes, index);
                    WriteTypeTemplateMethods(output, @class.Methods, strings, typeIndexes, index);
                    output.WriteVarUInt(checked((ulong)@class.VTable.Length));
                    for (var entry = 0; entry < @class.VTable.Length; entry++)
                    {
                        Caldril.Core.CompilationBudget.Checkpoint();
                        output.WriteUInt32(@class.VTable[entry].Slot);
                        WriteContractSignature(
                            output,
                            @class.VTable[entry].Signature,
                            typeIndexes,
                            $"type template {index} vtable entry {entry} signature");
                        WriteCallableRecipe(
                            output,
                            @class.VTable[entry].Implementation,
                            strings,
                            typeIndexes,
                            image.Instantiations.Count,
                            $"type template {index} vtable entry {entry}");
                    }
                    output.WriteVarUInt(checked((ulong)@class.InterfaceDispatch.Length));
                    for (var dispatch = 0; dispatch < @class.InterfaceDispatch.Length; dispatch++)
                    {
                        Caldril.Core.CompilationBudget.Checkpoint();
                        var value = @class.InterfaceDispatch[dispatch];
                        WriteTypeReference(
                            output,
                            value.Interface,
                            typeIndexes,
                            $"type template {index} interface dispatch {dispatch}",
                            0);
                        output.WriteVarUInt(checked((ulong)value.MethodsBySlot.Length));
                        for (var method = 0; method < value.MethodsBySlot.Length; method++)
                        {
                            Caldril.Core.CompilationBudget.Checkpoint();
                            WriteContractSignature(
                                output,
                                value.Signatures[method],
                                typeIndexes,
                                $"type template {index} interface dispatch {dispatch} method {method} signature");
                            WriteCallableRecipe(
                                output,
                                value.MethodsBySlot[method],
                                strings,
                                typeIndexes,
                                image.Instantiations.Count,
                                $"type template {index} interface dispatch {dispatch} method {method}");
                        }
                    }
                    if (@class.ClosureBody is null)
                    {
                        output.WriteByte(0);
                    }
                    else
                    {
                        output.WriteByte(1);
                        WriteCallableRecipe(
                            output,
                            @class.ClosureBody,
                            strings,
                            typeIndexes,
                            image.Instantiations.Count,
                            $"type template {index} closure body");
                    }
                    break;
                case TypeTemplateDefinition.Interface @interface:
                    output.WriteByte(1);
                    WriteTypeTemplateHeader(output, @interface, typeIndexes, index);
                    WriteTypeReferenceArray(
                        output,
                        @interface.BaseInterfaces,
                        typeIndexes,
                        $"type template {index} base interface");
                    output.WriteVarUInt(checked((ulong)@interface.Members.Length));
                    for (var member = 0; member < @interface.Members.Length; member++)
                    {
                        Caldril.Core.CompilationBudget.Checkpoint();
                        var value = @interface.Members[member];
                        WriteSymbolIdentity(
                            output,
                            value.Identity,
                            strings,
                            typeIndexes,
                            $"type template {index} interface member {member}");
                        WriteGenericParameters(
                            output,
                            value.Parameters,
                            $"type template {index} interface member {member}");
                        WriteContractSignature(
                            output,
                            value.Signature,
                            typeIndexes,
                            $"type template {index} interface member {member} signature");
                        output.WriteUInt32(value.Slot);
                    }
                    break;
                case null:
                    throw new InvalidOperationException($"Type template {index} is missing.");
                default:
                    throw new InvalidOperationException($"Type template {index} has an unknown kind.");
            }
        }
        return output.ToArray();
    }

    private static uint PhysicalArgumentCount(
        SymbolDeclarationKind kind,
        int namedParameterCount) => checked(
            (uint)namedParameterCount +
            (kind is SymbolDeclarationKind.InstanceMethod or SymbolDeclarationKind.Constructor
                ? 1u
                : 0u));

    private static void WriteTypeTemplateHeader(
        WireBuffer output,
        TypeTemplateDefinition template,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        int index)
    {
        output.WriteUInt32(ResolveContractTypeIndex(
            template.Identity,
            typeIndexes,
            $"type template {index} identity"));
        WriteGenericParameters(output, template.Parameters, $"type template {index}");
    }

    private static void WriteTypeReferenceArray(
        WireBuffer output,
        ImmutableArray<ModuleTypeReference> values,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        string context)
    {
        RequireInitialized(values, context, "type-reference table");
        output.WriteVarUInt(checked((ulong)values.Length));
        for (var index = 0; index < values.Length; index++)
            WriteTypeReference(output, values[index], typeIndexes, $"{context} {index}", 0);
    }

    private static void WriteTypeTemplateLayout(
        WireBuffer output,
        TypeTemplateLayoutRecipe layout,
        StringPoolBuilder strings,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        int templateIndex)
    {
        ArgumentNullException.ThrowIfNull(layout);
        RequireInitialized(layout.Fields, $"type template {templateIndex}", "layout field table");
        output.WriteUInt32(layout.HeaderSize);
        output.WriteUInt32(layout.MinimumAlignment);
        output.WriteVarUInt(checked((ulong)layout.Fields.Length));
        for (var index = 0; index < layout.Fields.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var field = layout.Fields[index]
                ?? throw new InvalidOperationException(
                    $"Type template {templateIndex} layout field {index} is missing.");
            output.WriteUInt32(field.Ordinal);
            output.WriteUInt32(strings.IndexOf(field.Name));
            WriteTypeReference(
                output,
                field.Type,
                typeIndexes,
                $"type template {templateIndex} layout field {index}",
                0);
            ValidateEnum(field.Storage, $"type template {templateIndex} layout field {index} storage");
            output.WriteByte(MapValueKind(field.Storage));
            WriteBoolean(output, field.IsMutable);
        }
    }

    private static void WriteTypeTemplateMethods(
        WireBuffer output,
        ImmutableArray<TypeTemplateClassMethod> methods,
        StringPoolBuilder strings,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes,
        int templateIndex)
    {
        RequireInitialized(methods, $"type template {templateIndex}", "method table");
        output.WriteVarUInt(checked((ulong)methods.Length));
        for (var index = 0; index < methods.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var method = methods[index]
                ?? throw new InvalidOperationException(
                    $"Type template {templateIndex} method {index} is missing.");
            WriteSymbolIdentity(
                output,
                method.Identity,
                strings,
                typeIndexes,
                $"type template {templateIndex} method {index}");
            WriteGenericParameters(
                output,
                method.Parameters,
                $"type template {templateIndex} method {index}");
            WriteContractSignature(
                output,
                method.Signature,
                typeIndexes,
                $"type template {templateIndex} method {index} signature");
            if (method.Body is not TypeTemplateMethodBody.Template body)
                throw new InvalidOperationException(
                    $"Type template {templateIndex} method {index} has an unknown body kind.");
            output.WriteByte(0);
            WriteSymbolIdentity(
                output,
                body.Definition,
                strings,
                typeIndexes,
                $"type template {templateIndex} method {index} body");
        }
    }

    private static byte[] BuildInstantiations(
        ModuleImage image,
        StringPoolBuilder strings,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes)
    {
        var output = NewRichSection();
        output.WriteVarUInt(checked((ulong)image.Instantiations.Count));
        for (var index = 0; index < image.Instantiations.Values.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var request = image.Instantiations.Values[index]
                ?? throw new InvalidOperationException($"Instantiation request {index} is missing.");
            switch (request.Template)
            {
                case TemplateTargetIdentity.Callable callable:
                    output.WriteByte(0);
                    WriteSymbolIdentity(
                        output,
                        callable.Identity,
                        strings,
                        typeIndexes,
                        $"instantiation request {index} target");
                    break;
                case TemplateTargetIdentity.Type type:
                    output.WriteByte(1);
                    output.WriteUInt32(ResolveContractTypeIndex(
                        type.Identity,
                        typeIndexes,
                        $"instantiation request {index} type target"));
                    break;
                case null:
                    throw new InvalidOperationException($"Instantiation request {index} has no target.");
                default:
                    throw new InvalidOperationException(
                        $"Instantiation request {index} has an unknown target kind.");
            }
            WriteTypeReferenceArray(
                output,
                request.TypeArguments,
                typeIndexes,
                $"instantiation request {index} argument");
        }
        output.WriteVarUInt(checked((ulong)image.InstantiationRoots.Length));
        for (var index = 0; index < image.InstantiationRoots.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            output.WriteUInt32(ResolveInstantiationIndex(
                image.InstantiationRoots[index],
                image.Instantiations.Count,
                $"instantiation root {index}"));
        }
        return output.ToArray();
    }

    private static byte[] BuildClosures(ModuleImage image)
    {
        var output = NewRichSection();
        output.WriteVarUInt(checked((ulong)image.Closures.Length));
        for (var index = 0; index < image.Closures.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var closure = image.Closures[index]
                ?? throw new InvalidOperationException($"Closure {index} is missing.");
            output.WriteUInt32(ResolveModuleTypeIndex(
                closure.EnvironmentType,
                image.Types.Count,
                $"closure {index} environment"));
            output.WriteUInt32(ResolveFunctionIndex(
                closure.Body,
                image.Functions.Length,
                $"closure {index} body"));
        }
        return output.ToArray();
    }

    private static byte[] BuildTypeLayouts(ModuleImage image, StringPoolBuilder strings)
    {
        var output = NewRichSection();
        var layouts = image.TypeLayouts.OrderBy(static pair => pair.Key.Value).ToArray();
        output.WriteVarUInt(checked((ulong)layouts.Length));
        foreach (var (type, layout) in layouts)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            output.WriteUInt32(ResolveModuleTypeIndex(type, image.Types.Count, "type layout"));
            if ((layout.IsRecord || layout.IsCell) && layout.Kind != ModuleLayoutKind.HeapObject)
            {
                throw new InvalidOperationException(
                    $"Type layout {type.Value} is a record or cell but not a heap object.");
            }
            if (layout.IsRecord && layout.IsCell)
                throw new InvalidOperationException($"Type layout {type.Value} is both a record and a cell.");
            // RMOD-SECTIONS-007(7). Only the defining module authorizes a
            // callback-free traversal. An empty prefix denotes a literal.
            var flags = (layout.JsonData ? 128 : 0) | (layout.DisplayPrefix is null ? 0 : 64) |
                (layout.OutputOrder is null ? 0 : 32) | (layout.Access == LayoutAccess.None ? 0 : 16);
            output.WriteByte((byte)(flags | (layout.IsRecord
                ? RmodV6ContractSchema.RecordLayout
                : layout.IsCell
                    ? RmodV6ContractSchema.CellLayout
                    : MapLayoutKind(layout.Kind))));
            output.WriteUInt32(layout.HeaderSize);
            output.WriteUInt32(layout.Size);
            output.WriteUInt32(layout.Alignment);
            if (layout.DisplayPrefix is { } prefix) output.WriteUInt32(strings.IndexOf(prefix));
            if (layout.OutputOrder is { } order) output.WriteUInt32(checked((uint)order));
            if (layout.Access != LayoutAccess.None) output.WriteByte((byte)layout.Access);
            RequireInitialized(layout.Fields, $"type layout {type.Value}", "field table");
            output.WriteVarUInt(checked((ulong)layout.Fields.Length));
            foreach (var field in layout.Fields)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                output.WriteUInt32(field.Offset);
                output.WriteUInt32(field.Size);
                output.WriteUInt32(field.Alignment);
                if (field.IsReference && field.IsCapability)
                {
                    throw new InvalidOperationException(
                        $"Type layout {type.Value} field at {field.Offset} is both a reference and a capability.");
                }
                output.WriteByte((byte)((field.WritePrefix == 0 ? 0 : 16) | (field.LookupOnly ? 32 : field.OutputName is null ? 0 : 128) | (field.OutputPresence is null ? 0 : 64) | (field.IsCapability ? 2 : field.IsReference ? 1 : 0)));
                output.WriteUInt32(field.Type is { } fieldType
                    ? ResolveModuleTypeIndex(fieldType, image.Types.Count, "type layout field")
                    : RmodV6ContractSchema.NoFieldType);
                if (field.OutputName is { } name)
                    output.WriteUInt32(strings.IndexOf(name));
                if (field.OutputPresence is { } presence)
                {
                    output.WriteUInt32(checked((uint)presence.Field));
                    output.WriteUInt32(unchecked((uint)presence.Bit));
                }
                if (field.WritePrefix != 0) output.WriteUInt32(field.WritePrefix);
            }
            RequireInitialized(
                layout.ReferenceOffsets,
                $"type layout {type.Value}",
                "reference-offset table");
            output.WriteVarUInt(checked((ulong)layout.ReferenceOffsets.Length));
            foreach (var offset in layout.ReferenceOffsets)
                output.WriteUInt32(offset);
        }
        return output.ToArray();
    }

    private static byte[] BuildVTables(
        ModuleImage image,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes)
    {
        var output = NewRichSection();
        var tables = image.DispatchTables.OrderBy(static pair => pair.Key.Value).ToArray();
        output.WriteVarUInt(checked((ulong)tables.Length));
        foreach (var (type, table) in tables)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            output.WriteUInt32(ResolveModuleTypeIndex(type, image.Types.Count, "vtable class"));
            if (table.BaseType is null)
            {
                output.WriteByte(0);
            }
            else
            {
                output.WriteByte(1);
                output.WriteUInt32(ResolveModuleTypeIndex(
                    table.BaseType.Value,
                    image.Types.Count,
                    $"vtable {type.Value} base type"));
            }
            RequireInitialized(table.VTable, $"vtable {type.Value}", "method table");
            RequireInitialized(
                table.VTableSignatures,
                $"vtable {type.Value}",
                "signature table");
            if (table.VTableSignatures.Length != table.VTable.Length)
            {
                throw new InvalidOperationException(
                    $"The vtable {type.Value} signature and method counts differ.");
            }
            output.WriteVarUInt(checked((ulong)table.VTable.Length));
            for (var methodIndex = 0; methodIndex < table.VTable.Length; methodIndex++)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                WriteFunctionSignature(
                    output,
                    table.VTableSignatures[methodIndex],
                    typeIndexes,
                    methodIndex);
                output.WriteUInt32(ResolveDispatchTarget(
                    table.VTable[methodIndex],
                    image,
                    $"vtable {type.Value}"));
            }
        }
        return output.ToArray();
    }

    private static byte[] BuildITables(
        ModuleImage image,
        IReadOnlyDictionary<ModuleTypeIdentity, uint> typeIndexes)
    {
        var output = NewRichSection();
        var tables = image.DispatchTables.OrderBy(static pair => pair.Key.Value).ToArray();
        output.WriteVarUInt(checked((ulong)tables.Length));
        foreach (var (type, table) in tables)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            output.WriteUInt32(ResolveModuleTypeIndex(type, image.Types.Count, "itable class"));
            RequireInitialized(table.Interfaces, $"itable {type.Value}", "interface table");
            output.WriteVarUInt(checked((ulong)table.Interfaces.Length));
            foreach (var dispatch in table.Interfaces)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                output.WriteUInt32(ResolveModuleTypeIndex(
                    dispatch.InterfaceType,
                    image.Types.Count,
                    $"itable {type.Value} interface"));
                RequireInitialized(dispatch.Methods, $"itable {type.Value}", "method table");
                RequireInitialized(dispatch.Signatures, $"itable {type.Value}", "signature table");
                if (dispatch.Signatures.Length != dispatch.Methods.Length)
                {
                    throw new InvalidOperationException(
                        $"The itable {type.Value} signature and method counts differ.");
                }
                output.WriteVarUInt(checked((ulong)dispatch.Methods.Length));
                for (var methodIndex = 0; methodIndex < dispatch.Methods.Length; methodIndex++)
                {
                    Caldril.Core.CompilationBudget.Checkpoint();
                    WriteFunctionSignature(
                        output,
                        dispatch.Signatures[methodIndex],
                        typeIndexes,
                        methodIndex);
                    output.WriteUInt32(ResolveDispatchTarget(
                        dispatch.Methods[methodIndex],
                        image,
                        $"itable {type.Value} method"));
                }
            }
        }
        return output.ToArray();
    }

    private static WireBuffer NewRichSection(
        ushort version = RichSectionSchemaVersion)
    {
        var output = new WireBuffer();
        output.WriteUInt16(version);
        output.WriteUInt16(RichSectionFlags);
        return output;
    }

    private static uint ResolveModuleTypeIndex(ModuleTypeId type, int count, string context)
    {
        if (!type.IsValid || type.Value > count)
            throw new InvalidOperationException($"The {context} type ID {type.Value} is out of range.");
        return checked((uint)(type.Value - 1));
    }

    private static uint ResolveFunctionIndex(FunctionIndex function, int count, string context)
    {
        if (function.Value >= (uint)count)
            throw new InvalidOperationException(
                $"The {context} function index {function.Value} is out of range.");
        return function.Value;
    }

    private static uint ResolveDispatchTarget(
        ModuleDispatchTarget target,
        ModuleImage image,
        string context) => target switch
    {
        ModuleDispatchTarget.Local local => ResolveFunctionIndex(
            local.Function,
            image.Functions.Length,
            context),
        ModuleDispatchTarget.Inherited => RmodV6ContractSchema.InheritedDispatchTarget,
        ModuleDispatchTarget.Imported imported when
            imported.Import.Value < RmodV6ContractSchema.ImportedDispatchTargetTag &&
            imported.Import.Value < (uint)image.Imports.Length &&
            image.Imports[checked((int)imported.Import.Value)] is ModuleImport.Callable
                { ExpectedParameters.IsEmpty: true } =>
            RmodV6ContractSchema.ImportedDispatchTargetTag | imported.Import.Value,
        ModuleDispatchTarget.Imported imported => throw new InvalidOperationException(
            $"The {context} callable import index {imported.Import.Value} is not an ordinary callable import."),
        null => throw new InvalidOperationException($"The {context} dispatch target is missing."),
        _ => throw new InvalidOperationException($"The {context} has an unknown dispatch target kind.")
    };

    private static byte[] BuildCode(ImmutableArray<CompiledFunction> functions)
    {
        var output = new WireBuffer();
        foreach (var function in functions)
            output.WriteBytes(function.Body.Code.AsSpan());
        return output.ToArray();
    }

    private static byte[] BuildFile(IReadOnlyList<WireSection> sections, ushort flags)
    {
        if (sections.Count > RmodV6EnvelopeDecoder.MaximumSectionCount)
            throw new InvalidDataException($"RMOD directory exceeds the {RmodV6EnvelopeDecoder.MaximumSectionCount}-section limit.");
        var sectionCount = checked((uint)sections.Count);
        var payloadOffset = checked(HeaderSize + sectionCount * DirectoryEntrySize);
        var directory = new WireDirectoryEntry[sections.Count];
        for (var index = 0; index < sections.Count; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var size = checked((uint)sections[index].Payload.Length);
            directory[index] = new WireDirectoryEntry(sections[index].Kind, payloadOffset, size);
            payloadOffset = checked(payloadOffset + size);
        }

        var output = new WireBuffer(checked((int)payloadOffset));
        output.WriteUInt32(RmodV6Catalog.Magic);
        output.WriteUInt16(RmodV6Catalog.Version);
        output.WriteUInt16(flags);
        output.WriteUInt32(sectionCount);
        output.WriteUInt32(HeaderSize);
        foreach (var entry in directory)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            output.WriteUInt32((uint)entry.Kind);
            output.WriteUInt32(entry.Offset);
            output.WriteUInt32(entry.Size);
        }
        foreach (var section in sections)
            output.WriteBytes(section.Payload);

        if (output.WrittenCount != payloadOffset)
            throw new InvalidOperationException("RMOD file size calculation did not match serialization.");
        return output.ToArray();
    }

    private static NotSupportedException Unsupported(string feature) =>
        new($"RMOD cannot yet encode {feature}.");

    private sealed class StringPoolBuilder
    {
        internal static readonly Encoding StrictUtf8 = new UTF8Encoding(
            encoderShouldEmitUTF8Identifier: false,
            throwOnInvalidBytes: true);
        private readonly List<string> values = [];
        private readonly Dictionary<string, uint> firstIndexByValue = new(StringComparer.Ordinal);
        private readonly int ordinaryCount;
        private uint[] debugDocumentIndexes = [];

        public StringPoolBuilder(ModuleStringPool source)
        {
            ArgumentNullException.ThrowIfNull(source);
            foreach (var value in source.OrdinaryValues)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                var index = checked((uint)values.Count);
                values.Add(value);
                firstIndexByValue.TryAdd(value, index);
            }
            ordinaryCount = values.Count;
        }

        public void AppendDebugDocuments(ModuleStringPool source)
        {
            debugDocumentIndexes = new uint[source.DebugDocumentCount];
            for (var i = 0; i < debugDocumentIndexes.Length; i++)
                debugDocumentIndexes[i] = Intern(source.Values[ordinaryCount + i], "debug document");
        }

        public uint DebugDocumentIndex(ModuleStringId document)
        {
            var index = document.Value - 1;
            return index < ordinaryCount ? checked((uint)index) : debugDocumentIndexes[index - ordinaryCount];
        }

        public uint Intern(string? value, string context)
        {
            if (value is null)
                throw new InvalidOperationException($"The {context} is null.");
            if (firstIndexByValue.TryGetValue(value, out var existing))
                return existing;
            var index = checked((uint)values.Count);
            values.Add(value);
            firstIndexByValue.Add(value, index);
            return index;
        }

        public uint IndexOf(string value) => firstIndexByValue.TryGetValue(value, out var index)
            ? index
            : throw new InvalidOperationException("A string-pool entry was not interned before serialization.");

        public List<string> Values => values;
    }

    private sealed class WireBuffer
    {
        private readonly ArrayBufferWriter<byte> output;

        public WireBuffer(int initialCapacity = 256) =>
            output = new ArrayBufferWriter<byte>(initialCapacity);

        public int WrittenCount => output.WrittenCount;

        public void WriteByte(byte value)
        {
            output.GetSpan(1)[0] = value;
            output.Advance(1);
        }

        public void WriteUInt16(ushort value)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(output.GetSpan(sizeof(ushort)), value);
            output.Advance(sizeof(ushort));
        }

        public bool Compact { get; set; }

        public void WriteUInt32(uint value)
        {
            if (Compact)
            {
                WriteVarUInt(value);
                return;
            }
            BinaryPrimitives.WriteUInt32LittleEndian(output.GetSpan(sizeof(uint)), value);
            output.Advance(sizeof(uint));
        }

        public void WriteUInt64(ulong value)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(output.GetSpan(sizeof(ulong)), value);
            output.Advance(sizeof(ulong));
        }

        public void WriteVarUInt(ulong value)
        {
            do
            {
                var next = (byte)(value & 0x7f);
                value >>= 7;
                if (value != 0)
                    next |= 0x80;
                WriteByte(next);
            }
            while (value != 0);
        }

        public void WriteBytes(ReadOnlySpan<byte> bytes)
        {
            bytes.CopyTo(output.GetSpan(bytes.Length));
            output.Advance(bytes.Length);
        }

        public byte[] ToArray() => output.WrittenSpan.ToArray();
    }

    private sealed record WireSection(RmodSectionKind Kind, byte[] Payload);
    private readonly record struct WireDirectoryEntry(RmodSectionKind Kind, uint Offset, uint Size);
}
