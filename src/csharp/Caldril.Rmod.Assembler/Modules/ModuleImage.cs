using System.Collections.Immutable;
using Caldril.Bytecode;

namespace Caldril.Modules;

public sealed record ModuleReference(ModuleOrdinal Ordinal, ModuleIdentity Identity);

// Each file is a source scope relative to this library. Its first namespace segment
// in a linked image is Identity.Value + "/" + file, including for nested paths.
public sealed record ModuleOrigin(ModuleIdentity Identity, ImmutableArray<byte> Digest,
    ModuleInitializationEffect Effect, ImmutableArray<string> Files);

public sealed record ModuleImage(
    ModuleIdentity Identity,
    ImmutableArray<ModuleReference> References,
    ModuleStringPool Strings,
    FrozenArena<ModuleTypeId, ModuleTypeIdentity> Types,
    ImmutableArray<CompiledFunction> Functions,
    ImmutableArray<TemplateBody> Templates,
    ImmutableArray<TypeTemplateDefinition> TypeTemplates,
    FrozenArena<InstantiationRequestId, InstantiationRequest> Instantiations,
    ImmutableArray<InstantiationRequestId> InstantiationRoots,
    ImmutableArray<ModuleImport> Imports,
    FrozenArena<ModuleTokenId, TokenDefinition> Tokens,
    ImmutableArray<ClosureDefinition> Closures,
    ImmutableDictionary<ModuleTypeId, ModuleTypeLayout> TypeLayouts,
    ImmutableDictionary<ModuleTypeId, ModuleClassDispatchTable> DispatchTables,
    ModuleContract Contract)
{
    public ImmutableArray<CheckSite> Sites { get; init; } = [];
    public ImmutableArray<ModuleOrigin> Origins { get; init; } = [];
    public ImmutableArray<ProvisionRow> Provisions { get; init; } = [];
    public ImmutableArray<InterfaceConformance> InterfaceConformances { get; init; } = [];


    // Each class's generic slots (GENERIC_DISPATCH; Modules/GenericDispatch.cs),
    // by its TYPES identity: a closed class, or a class type template's identity.
    public ImmutableDictionary<ModuleTypeId, ImmutableArray<GenericSlotBinding>> GenericDispatch { get; init; } =
        ImmutableDictionary<ModuleTypeId, ImmutableArray<GenericSlotBinding>>.Empty;

    // MODULE_INIT (Modules/ModuleInitialization.cs): the
    // module's initializer and state class, or null for a module with no module state.
    public ModuleInitialization? Initialization { get; init; }

    // DECLARATIONS (Modules/ModuleDeclarations.cs): a library's
    // declarations for importers in its source language, or null.
    public ModuleDeclarations? Declarations { get; init; }


    public ImmutableArray<ModuleDependencyDigest> DependencyDigests { get; init; } = [];

    // The type witnesses of the native boundary: for each
    // local record or class a native signature reaches, its field names and
    // declared field types in layout order. Empty for a module that calls no
    // native, which then writes no NATIVE_TYPES section.
    public ImmutableArray<NativeTypeWitness> NativeTypes { get; init; } = [];

    // The base interfaces of each local native interface that has any,
    // so a host object is an instance of its bases too.
    public ImmutableArray<NativeInterfaceBases> NativeInterfaceBases { get; init; } = [];

    // ERROR_CODES: the error codes this module defines and the
    // ones it imports. A code operand 0x8000 + i (CodeOperand.ErrorCode) names
    // entry i. Empty for a module that names none, which then writes no
    // ERROR_CODES section.
    public ImmutableArray<ErrorCodeEntry> ErrorCodes { get; init; } = [];
}

// An ERROR_CODES entry.
public abstract record ErrorCodeEntry
{
    private ErrorCodeEntry()
    {
    }

    // A code this module defines: a namespace-owned identity of kind
    // ErrorCode owned by this module, whether other modules may import it,
    // and its payload type, a closed non-nullable class, or none.
    public sealed record Definition(
        SymbolIdentity Identity,
        bool IsExported,
        ClosedModuleTypeUse? PayloadType) : ErrorCodeEntry;

    // A code another module defines, named by its ModuleImport.ErrorCode.
    public sealed record Import(ImportIndex Ordinal) : ErrorCodeEntry;
}

public sealed record ModuleDependencyDigest(ModuleOrdinal Ordinal, ImmutableArray<byte> Sha256);

public sealed record NativeInterfaceBases(ModuleTypeId Interface, ImmutableArray<ModuleTypeId> Bases);

// A record or class that crosses a native boundary, as the host reads it:
// every field in layout order (a class's inherited fields first), each with
// its source name and its declared type in the contract spelling (a union keeps
// its members, a string choice its choices).
public sealed record NativeTypeWitness(ModuleTypeId Type, ImmutableArray<NativeWitnessField> Fields);

public sealed record NativeWitnessField(string Name, ModuleTypeReference Type);

public sealed class ModuleBuilder
{
    private readonly List<string> strings = [];
    private readonly Dictionary<string, ModuleStringId> stringIds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ModuleStringId> debugDocuments = new(StringComparer.Ordinal);
    private readonly ArenaBuilder<ModuleTypeId, ModuleTypeIdentity> types = new();
    private readonly Dictionary<ModuleTypeIdentity, ModuleTypeId> typeIds = new(ModuleTypeIdentityComparer.Instance);
    private readonly List<ModuleReference> references = [];
    private readonly List<ModuleImport> imports = [];
    private readonly List<CompiledFunction> functions = [];
    private readonly List<TemplateBody> templates = [];
    private readonly List<TypeTemplateDefinition> typeTemplates = [];
    private readonly ArenaBuilder<InstantiationRequestId, InstantiationRequest> instantiations = new();
    private readonly List<InstantiationRequestId> instantiationRoots = [];
    private readonly ArenaBuilder<ModuleTokenId, TokenDefinition> tokens = new();
    private readonly List<ClosureDefinition> closures = [];
    private readonly Dictionary<ModuleTypeId, ModuleTypeLayout> typeLayouts = [];
    private readonly Dictionary<ModuleTypeId, ModuleClassDispatchTable> dispatchTables = [];
    private readonly List<NativeTypeWitness> nativeTypes = [];
    private readonly List<NativeInterfaceBases> nativeInterfaceBases = [];
    private readonly List<ErrorCodeEntry> errorCodes = [];
    private readonly Dictionary<ModuleTypeId, ImmutableArray<GenericSlotBinding>> genericDispatch = [];

    public ModuleBuilder(ModuleIdentity identity)
    {
        if (!identity.IsValid)
            throw new ArgumentException("A module identity is required.", nameof(identity));
        Identity = identity;
    }

    public ModuleIdentity Identity { get; }
    public ModuleContract Contract { get; set; } = new([], [], []);

    // MODULE_INIT, or null.
    public ModuleInitialization? Initialization { get; set; }

    // DECLARATIONS, or null.
    public ModuleDeclarations? Declarations { get; set; }

    public void AddReference(ModuleReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        references.Add(reference);
    }

    public ImportIndex AddImport(ModuleImport import)
    {
        ArgumentNullException.ThrowIfNull(import);
        var index = new ImportIndex(checked((uint)imports.Count));
        imports.Add(import);
        return index;
    }

    // Adds an ERROR_CODES entry and returns the code operand
    // that names it in THROW and in a catch handler.
    public CodeOperand AddErrorCode(ErrorCodeEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (errorCodes.Count >= CodeOperand.MaximumErrorCodes)
            throw new InvalidOperationException("ERROR_CODES has at most 0x8000 entries.");
        errorCodes.Add(entry);
        return CodeOperand.ErrorCode(new ErrorCodeIndex((uint)(errorCodes.Count - 1)));
    }

    public void AddNativeType(NativeTypeWitness witness)
    {
        ArgumentNullException.ThrowIfNull(witness);
        EnsureKnownType(witness.Type, nameof(witness));
        nativeTypes.Add(witness);
    }

    public void AddNativeInterfaceBases(NativeInterfaceBases bases)
    {
        ArgumentNullException.ThrowIfNull(bases);
        EnsureKnownType(bases.Interface, nameof(bases));
        foreach (var type in bases.Bases)
            EnsureKnownType(type, nameof(bases));
        nativeInterfaceBases.Add(bases);
    }

    public FunctionIndex AddFunction(CompiledFunction function)
    {
        ArgumentNullException.ThrowIfNull(function);
        var index = new FunctionIndex((uint)functions.Count);
        functions.Add(function);
        return index;
    }

    public TemplateIndex AddTemplate(TemplateBody template)
    {
        ArgumentNullException.ThrowIfNull(template);
        var index = new TemplateIndex((uint)templates.Count);
        templates.Add(template);
        return index;
    }

    public TypeTemplateIndex AddTypeTemplate(TypeTemplateDefinition template)
    {
        ArgumentNullException.ThrowIfNull(template);
        var index = new TypeTemplateIndex((uint)typeTemplates.Count);
        typeTemplates.Add(template);
        return index;
    }

    public InstantiationRequestId AddInstantiationRequest(InstantiationRequest request)
    {
        return instantiations.Add(request);
    }

    public void AddInstantiationRoot(InstantiationRequestId request) => instantiationRoots.Add(request);

    public ModuleTokenId AddToken(TokenDefinition token) => tokens.Add(token);

    public void AddClosure(ClosureDefinition closure)
    {
        ArgumentNullException.ThrowIfNull(closure);
        closures.Add(closure);
    }

    public ModuleTypeId InternType(ModuleTypeIdentity identity) =>
        typeIds.TryGetValue(identity, out var known) ? known : typeIds[identity] = types.Add(identity);

    public void AddTypeLayout(ModuleTypeId type, ModuleTypeLayout layout)
    {
        EnsureKnownType(type, nameof(type));
        ArgumentNullException.ThrowIfNull(layout);
        if (!typeLayouts.TryAdd(type, layout))
            throw new ArgumentException($"Type {type.Value} already has a layout.", nameof(type));
    }

    public void AddDispatchTable(ModuleClassDispatchTable dispatch)
    {
        ArgumentNullException.ThrowIfNull(dispatch);
        EnsureKnownType(dispatch.ClassType, nameof(dispatch));
        if (!dispatchTables.TryAdd(dispatch.ClassType, dispatch))
        {
            throw new ArgumentException(
                $"Type {dispatch.ClassType.Value} already has a dispatch table.",
                nameof(dispatch));
        }
    }

    // A class's generic slots, its base's first.
    public void AddGenericDispatch(ModuleTypeId classType, ImmutableArray<GenericSlotBinding> slots)
    {
        EnsureKnownType(classType, nameof(classType));
        if (slots.IsDefaultOrEmpty)
            throw new ArgumentException("A class with generic dispatch has at least one generic slot.", nameof(slots));
        if (!genericDispatch.TryAdd(classType, slots))
            throw new ArgumentException($"Type {classType.Value} already has generic dispatch.", nameof(classType));
    }

    private readonly List<CheckSite> sites = [];

    public uint AddSite(CheckSite site)
    {
        sites.Add(site);
        return (uint)sites.Count - 1;
    }

    public ModuleStringId InternString(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (stringIds.TryGetValue(value, out var existing))
            return existing;
        strings.Add(value);
        var id = new ModuleStringId(strings.Count);
        stringIds.Add(value, id);
        return id;
    }

    // The spans emitted so far use temporary document ids. Resolve them after
    // code emission has interned every ordinary string.
    public ModuleStringId InternDebugDocument(string name)
    {
        if (!debugDocuments.TryGetValue(name, out var document))
            debugDocuments.Add(name, document = new ModuleStringId(debugDocuments.Count + 1));
        return document;
    }

    public ModuleImage BuildWithDebugDocuments()
    {
        var image = Build();
        if (debugDocuments.Count == 0)
            return image;
        var values = image.Strings.Values.ToBuilder();
        var documents = new ModuleStringId[debugDocuments.Count];
        foreach (var (name, document) in debugDocuments)
        {
            if (!stringIds.TryGetValue(name, out var resolved))
            {
                values.Add(name);
                resolved = new ModuleStringId(values.Count);
            }
            documents[document.Value - 1] = resolved;
        }
        FunctionBodyImage Resolve(FunctionBodyImage body) => body.DebugSpans.IsEmpty ? body : body with
        {
            DebugSpans = [.. body.DebugSpans.Select(span => span with
            {
                Source = span.Source with { Document = documents[span.Source.Document.Value - 1] },
            })],
        };
        return image with
        {
            Strings = new ModuleStringPool(values.ToImmutable(), values.Count - image.Strings.Count),
            Functions = [.. image.Functions.Select(function => function with { Body = Resolve(function.Body) })],
            Templates = [.. image.Templates.Select(template => template with { Body = Resolve(template.Body) })],
        };
    }

    public ModuleImage Build() => new(
        Identity,
        [.. references],
        new ModuleStringPool([.. strings]),
        types.Freeze(),
        [.. functions],
        [.. templates],
        [.. typeTemplates],
        instantiations.Freeze(),
        [.. instantiationRoots],
        [.. imports],
        tokens.Freeze(),
        [.. closures],
        typeLayouts.ToImmutableDictionary(),
        dispatchTables.ToImmutableDictionary(),
        Contract)
    {
        NativeTypes = [.. nativeTypes.OrderBy(static witness => witness.Type.Value)],
        NativeInterfaceBases = [.. nativeInterfaceBases.OrderBy(static bases => bases.Interface.Value)],
        ErrorCodes = [.. errorCodes],
        GenericDispatch = genericDispatch.ToImmutableDictionary(),
        Sites = [.. sites],
        Initialization = Initialization,
        Declarations = Declarations
    };

    private void EnsureKnownType(ModuleTypeId type, string parameterName)
    {
        if (!type.IsValid || type.Value > types.Count)
            throw new ArgumentOutOfRangeException(parameterName, $"Module type ID {type.Value} is out of range.");
    }
}
