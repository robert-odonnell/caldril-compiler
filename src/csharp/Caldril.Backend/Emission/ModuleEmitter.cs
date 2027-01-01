using System.Collections.Immutable;
using Caldril.Backend.Debug;
using Caldril.Backend.Ir;
using Caldril.Backend.Verification;
using Caldril.Bytecode;
using Caldril.Modules;
using ResourceLimitException = Caldril.Core.ResourceLimitException;
using SourceSpan = Caldril.Core.SourceSpan;
using TypeLimits = Caldril.Core.TypeLimits;

namespace Caldril.Backend.Emission;

// A compiled module: its image, and the names its `.rdbg` sidecar records
// (Debug/IrDebugNames.cs).
public sealed record EmittedModule(ModuleImage Image, IrDebugNames DebugNames);

// Lowers an executable program to an RMOD module image through the
// assembler's ModuleBuilder and BytecodeAssembler. The IR verifier checks the
// program first (Verification/IrVerifier.cs), and the shared ModuleFinalizer
// finishes the image (Caldril.Rmod.Assembler), verification included.
public static class ModuleEmitter
{
    public static bool UsesTypeScriptTasks(ExecutableProgram program) => AsyncLowering.UsesTasks(program);

    public static ModuleImage Emit(ExecutableProgram program) => Build(program, debugNames: false, preserveLocals: false).Image;

    // The module and the names of its `.rdbg` sidecar.
    public static EmittedModule Compile(ExecutableProgram program)
    {
        var (image, names) = Build(program, debugNames: true, preserveLocals: true);
        return new EmittedModule(image, names!);
    }

    // spec: CMP-DRIVER-005(13). The module as Emit gives it, and the names that hold for it: its types, fields and
    // functions. No variable: a release build shares and drops their slots.
    public static EmittedModule EmitNamed(ExecutableProgram program)
    {
        var (image, names) = Build(program, debugNames: true, preserveLocals: false);
        return new EmittedModule(image, names!);
    }

    private static (ModuleImage Image, IrDebugNames? DebugNames) Build(ExecutableProgram program, bool debugNames, bool preserveLocals)
    {
        // A program the verifier refuses is a defect of its frontend, never of the
        // program it was lowered from (CMP-IR-002).
        Caldril.Core.CompilationParts.Start("check ir");
        IrVerifier.Require(program);
        var declared = program;
        Caldril.Core.CompilationParts.Start("async");
        program = AsyncLowering.Lower(program);
        Caldril.Core.CompilationParts.Start("write");
        var builder = new ModuleBuilder(program.Identity);
        for (var index = 0; index < program.References.Length; index++)
            builder.AddReference(new ModuleReference(new ModuleOrdinal((uint)index), program.References[index].Identity));

        var context = new ModuleEmitterContext(program, builder) { PreservesDebugLocals = preserveLocals };
        context.CheckImportedLayouts();
        context.AddTokens();
        foreach (var symbol in program.SymbolImports)
            context.ResolveToken(symbol);
        foreach (var token in program.ProvisionReferences)
            context.ResolveToken(token);
        foreach (var native in program.NativeImports)
            context.NativeImport(native);
        // A declared error code is entered before any function; any other on first use (CMP-IR-026).
        if (program.ErrorCode.Declare)
            _ = context.ErrorCode;
        Caldril.Core.CompilationParts.Start("code");
        for (var index = 0; index < program.Functions.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            if (program.Functions[index].ImportedMember is { } imported)
                context.CheckImportedSignature(program.Functions[index], imported);
            var function = context.EmittedFunction(index);
            var emitter = new FunctionEmitter(program, function, context, preserveDebugLocals: preserveLocals);
            var added = builder.AddFunction(emitter.Emit());
            context.Variables.Add(emitter.Variables);
            if (added != new FunctionIndex((uint)index))
                throw new InvalidOperationException("Functions must be added in program order: calls name them by index.");
        }
        Caldril.Core.CompilationParts.Start("tables");
        context.AddTemplates();
        context.AddClassMetadata();
        context.AddNativeWitnesses();
        context.AddTypeTemplates();
        context.AddGenericDispatch();   // ModuleEmitter.GenericsCompleteness.cs
        context.AddInstantiationRoots();
        context.AddInitialization();   // MODULE_INIT (ModuleEmitter.Modules.cs)
        builder.Declarations = program.Declarations;   // DECLARATIONS (Ir/Exports.cs)

        context.InternSymbolShapes();
        context.InternNativeInterfaces();
        context.InternExportedFields();
        context.PrepareReExports();
        context.PrepareShapeObligations();
        context.AddCheckSites();
        Caldril.Core.CompilationParts.Start("image");
        var image = builder.BuildWithDebugDocuments() with { Origins = program.Origins };
        ModuleTypeBudget.Validate(image.Types.Values);
        GenericExpansion.Check(image);
        image = context.WithExports(image);   // EXPORTS (ModuleEmitter.Exports.cs)

        var digests = program.References.ToDictionary(
            reference => reference.Identity.Value,
            reference => reference.Digest.ToArray(),
            StringComparer.Ordinal);
        ImmutableArray<ModuleImage> providers = [.. program.References.Select(static reference => reference.Image)];
        Caldril.Core.CompilationParts.Start("finish");
        image = ModuleFinalizer.Finalize(image, new ModuleFinalization
        {
            StampFingerprints = context.HasContract,
            Provisions = program.Provisions,
            TypeProviders = providers,
            Digests = digests,
            Verify = !program.CompletedAfterEmission,
        });
        return (image, debugNames ? IrDebugNames.Collect(declared, program, image, context.EmittedFunction,
            context.Variables, context.TemplateVariables, preserveLocals) : null);
    }
}

// What every function of one module shares: the builder, the import table,
// the classes' type ids, and the mapping from IR types to RMOD slots and type
// references.
internal sealed partial class ModuleEmitterContext
{
    // Every object starts with a 4-byte header; a field is a 4-byte slot, or
    // 8 bytes for a number, aligned to 4 (the layout the old compiler and the
    // VM use for class objects).
    private const uint HeaderSize = 4;

    private readonly ExecutableProgram program;
    private readonly ImmutableArray<ModuleTypeIdentity.Nominal> classIdentities;
    // Each class's type identity: its nominal identity, or the structural one its frontend gives it
    // (IrClass.StructuralIdentity, Ir/Records.cs), whose class has no nominal identity at all.
    private readonly ImmutableArray<ModuleTypeIdentity> classTypeIdentities;
    private readonly ImmutableArray<ModuleTypeId> classTypes;
    private readonly Dictionary<SymbolIdentity, ImportIndex> imports = [];
    private readonly Dictionary<IrType, ValueSlotDescriptor> slots = [];

    // A compilation that publishes names (FunctionEmitter.Variables.cs): each function's variables
    // and each template's, in the module's own order.
    public bool PreservesDebugLocals { get; init; }

    public List<ImmutableArray<IrLocalDebugName>> Variables { get; } = [];

    public List<ImmutableArray<IrLocalDebugName>> TemplateVariables { get; } = [];

    public ModuleEmitterContext(ExecutableProgram program, ModuleBuilder builder)
    {
        this.program = program;
        Builder = builder;
        foreach (var type in new[] { ModuleBuiltInType.Void, ModuleBuiltInType.Boolean, ModuleBuiltInType.Int32,
                     ModuleBuiltInType.String, ModuleBuiltInType.Handle, ModuleBuiltInType.Float64, ModuleBuiltInType.RuntimeTypeId })
            builder.InternType(new ModuleTypeIdentity.BuiltIn(type));
        classIdentities = [.. program.Classes.Select(@class => @class.StructuralIdentity is not null ? null! :
            @class.ImportedDefinition?.Type ?? new ModuleTypeIdentity.Nominal(program.Identity, new ModuleNamespace(@class.Namespace.IsDefault ? [] : @class.Namespace), @class.Name, (uint)@class.TypeParameterCount))];
        classTypeIdentities = [.. program.Classes.Select((@class, index) => @class.StructuralIdentity ?? (ModuleTypeIdentity)classIdentities[index])];
        classTypes = [.. classTypeIdentities.Select(builder.InternType)];
        foreach (var definition in classIdentities)
            if (definition is not null)
                ImportType(definition);
        InternInterfaces();   // ModuleEmitter.Interfaces.cs
        TransportSlot = new ValueSlotDescriptor(CompilerValueKind.Handle, BuiltIn(ModuleBuiltInType.Handle), ValueSlotRole.Transport);
        WitnessSlot = new ValueSlotDescriptor(CompilerValueKind.TypeWitness, BuiltIn(ModuleBuiltInType.RuntimeTypeId), ValueSlotRole.Ordinary);
    }

    internal IrFunction EmittedFunction(int index)
    {
        var function = program.Functions[index];
        return function.ImportedMember is null ? function : function with
        {
            Name = $"<>import{index}", Kind = IrFunctionKind.Free, Owner = null, ParameterCount = function.ArgumentCount,
            DeclaredSignature = null,
        };
    }

    public ModuleBuilder Builder { get; }

    public ValueSlotDescriptor TransportSlot { get; }

    public ValueSlotDescriptor WitnessSlot { get; }

    // Every slot's type is interned, as the module verifier requires: once, since most registers
    // and locals of a module are of a few types.
    public ValueSlotDescriptor Slot(IrType type)
    {
        if (slots.TryGetValue(type, out var known))
            return known;
        var slot = slots[type] = BareSlot(type);
        TypeTable.Intern(Builder, slot.SemanticType);
        return slot;
    }

    private ValueSlotDescriptor BareSlot(IrType type) => type.Kind switch
    {
        IrTypeKind.Number => new(CompilerValueKind.F64, Reference(type), ValueSlotRole.Ordinary),
        IrTypeKind.Boolean => new(CompilerValueKind.Bool, Reference(type), ValueSlotRole.Ordinary),
        IrTypeKind.String or IrTypeKind.BigInt or IrTypeKind.Class or IrTypeKind.Array => new(CompilerValueKind.Reference, Reference(type), ValueSlotRole.Ordinary),
        IrTypeKind.Function => new(CompilerValueKind.Handle, Reference(type), ValueSlotRole.Ordinary),
        IrTypeKind.Task => new(CompilerValueKind.Reference, Reference(type), ValueSlotRole.Ordinary),
        IrTypeKind.ExitCode => new(CompilerValueKind.I32, Reference(type), ValueSlotRole.Ordinary),
        IrTypeKind.Object => new(CompilerValueKind.Reference, Reference(type), ValueSlotRole.Ordinary),
        IrTypeKind.ClassTypeParameter or IrTypeKind.FunctionTypeParameter => TypeParameterSlot(type),
        IrTypeKind.Constructed => new(CompilerValueKind.Reference, Reference(type), ValueSlotRole.Ordinary),
        IrTypeKind.Shape => new(CompilerValueKind.Reference, Reference(type), ValueSlotRole.Ordinary),
        IrTypeKind.Foreign => new(CompilerValueKind.Reference, Reference(type), ValueSlotRole.Ordinary),   // ModuleEmitter.Foreign.cs
        IrTypeKind.Interface => new(CompilerValueKind.Reference, Reference(type), ValueSlotRole.Ordinary),   // ModuleEmitter.Interfaces.cs
        // The scalar kinds (Ir/Scalars.cs).
        IrTypeKind.I32 => new(CompilerValueKind.I32, Reference(type), ValueSlotRole.Ordinary),
        IrTypeKind.U8 => new(CompilerValueKind.U8, Reference(type), ValueSlotRole.Ordinary),
        IrTypeKind.I64 => new(CompilerValueKind.I64, Reference(type), ValueSlotRole.Ordinary),
        // Both are 32-bit scalar slots with distinct VM tags (VM-VAL-001).
        IrTypeKind.Capability => new(CompilerValueKind.Capability, Reference(type), ValueSlotRole.Ordinary),
        // The erased reference and a runtime type id (Ir/Witnesses.cs).
        IrTypeKind.Handle => new(CompilerValueKind.Handle, Reference(type), ValueSlotRole.Ordinary),
        IrTypeKind.TypeId => new(CompilerValueKind.TypeWitness, Reference(type), ValueSlotRole.Ordinary),
        _ => throw new NotSupportedException($"No value slot holds {type}.")
    };

    private readonly ModuleTypeBudget emittedTypes = new();
    private readonly Dictionary<IrType, ModuleTypeReference> typeReferences = [];
    private int typeReferenceDepth;

    public ModuleTypeReference Reference(IrType type)
    {
        if (typeReferences.TryGetValue(type, out var cached))
            return cached;
        typeReferenceDepth++;
        try
        {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            // Nullable references visit the same type once more without its
            // modifier. The exact depth is checked on the completed identity.
            if (typeReferenceDepth > TypeLimits.Nesting * 2)
                throw new ResourceLimitException($"Type nesting exceeds the limit of {TypeLimits.Nesting}.");
            var reference = ReferenceCore(type);
            if (reference is ModuleTypeReference.Closed closed)
                emittedTypes.Check(closed.Type.Identity);
            typeReferences.Add(type, reference);
            return reference;
        }
        catch (ResourceLimitException limit) when (limit.SourceSpan == SourceSpan.None &&
            program.TypeLocations.TryGetValue(type, out var at))
        {
            throw new ResourceLimitException(limit.Message) { SourceSpan = at };
        }
        finally
        {
            typeReferenceDepth--;
        }
    }

    private ModuleTypeReference ReferenceCore(IrType type) => type.IsNullable ? NullableReference(type) : type.Kind switch
    {
        IrTypeKind.Capability when type == IrType.Settlement => BuiltIn(ModuleBuiltInType.Settlement),
        IrTypeKind.Capability => program.AuthorityTypes[type.Index],
        IrTypeKind.Void => BuiltIn(ModuleBuiltInType.Void),
        IrTypeKind.Number => BuiltIn(ModuleBuiltInType.Float64),
        IrTypeKind.Boolean => BuiltIn(ModuleBuiltInType.Boolean),
        IrTypeKind.String => BuiltIn(ModuleBuiltInType.String),
        IrTypeKind.BigInt => BuiltIn(ModuleBuiltInType.BigInt),
        IrTypeKind.ExitCode => BuiltIn(ModuleBuiltInType.Int32),
        IrTypeKind.Class when IsGenericClass(type.Class) => throw new NotSupportedException(
            $"Generic class '{program.Classes[type.Class].Name}' is used without type arguments; name a constructed type."),
        IrTypeKind.Class => new ModuleTypeReference.Closed(new ClosedModuleTypeUse(classTypeIdentities[type.Class], ModuleNullability.NonNullable)),
        IrTypeKind.Function => FunctionReference(type.Index),
        IrTypeKind.Object => BuiltIn(ModuleBuiltInType.Object),
        IrTypeKind.Task => TaskReference(type),
        IrTypeKind.ClassTypeParameter or IrTypeKind.FunctionTypeParameter => TypeParameterReference(type),
        IrTypeKind.Constructed => ConstructedReference(type.Index),
        IrTypeKind.Array => ArrayReference(type),
        // A shape is `object` in a slot (Ir/Shapes.cs): its interface is named only by
        // tests, boxes and dispatch.
        IrTypeKind.Shape => BuiltIn(ModuleBuiltInType.Object),
        IrTypeKind.Foreign => ForeignReference(type),   // ModuleEmitter.Foreign.cs
        IrTypeKind.Interface => InterfaceReference(type),   // ModuleEmitter.Interfaces.cs
        IrTypeKind.I32 => BuiltIn(ModuleBuiltInType.Int32),
        IrTypeKind.U8 => BuiltIn(ModuleBuiltInType.UInt8),
        IrTypeKind.I64 => BuiltIn(ModuleBuiltInType.Int64),
        IrTypeKind.Handle => BuiltIn(ModuleBuiltInType.Handle),
        IrTypeKind.TypeId => BuiltIn(ModuleBuiltInType.RuntimeTypeId),
        _ => throw new NotSupportedException(type.ToString())
    };

    private ModuleTypeIdentity.Function FunctionIdentity(int functionType)
    {
        var type = program.FunctionTypes[functionType];
        return new ModuleTypeIdentity.Function(
            Use(type.Result),
            [.. type.Parameters.Select(parameter => new ClosedModuleParameterType(Use(parameter), ModulePassStyle.Value, ModuleMutability.Immutable))]);
    }

    private ClosedModuleTypeUse Use(IrType type) => ((ModuleTypeReference.Closed)Reference(type)).Type;

    public SymbolIdentity FunctionIdentity(IrFunction function) => function.Kind switch
    {
        IrFunctionKind.Free or IrFunctionKind.Closure => new(
            new SymbolOwnerIdentity.Namespace(program.Identity, new ModuleNamespace(function.Namespace.IsDefault ? [] : function.Namespace)),
            function.Name, SymbolDeclarationKind.FreeFunction, (uint)function.TypeParameterCount),
        IrFunctionKind.Constructor => new(
            new SymbolOwnerIdentity.Type(classIdentities[function.Owner!.Value]),
            function.Name == ProvisionDeclaration.ConstructorName ? function.Name : "constructor", SymbolDeclarationKind.Constructor, (uint)function.TypeParameterCount),
        IrFunctionKind.Static => new(
            new SymbolOwnerIdentity.Type(classIdentities[function.Owner!.Value]),
            function.Name, SymbolDeclarationKind.StaticMethod, (uint)function.TypeParameterCount),
        _ => new(
            new SymbolOwnerIdentity.Type(classIdentities[function.Owner!.Value]),
            function.Name, SymbolDeclarationKind.InstanceMethod, (uint)function.TypeParameterCount),
    };

    // A signature lists the declared parameters, not the receiver; a
    // closure body's lists its environment first.
    public FunctionSignature Signature(IrFunction function) => function.DeclaredSignature ?? new(
        [.. function.Locals.Take(function.Kind == IrFunctionKind.Closure ? function.ArgumentCount : 0)
            .Concat(function.Kind == IrFunctionKind.Closure ? [] : function.Parameters)
            .Select(parameter => new ModuleParameterType(Reference(parameter.Type), ModulePassStyle.Value, ModuleMutability.Immutable))],
        Reference(function.ReturnType));

    public ModuleTypeReference ClassReference(int @class) => Reference(IrType.Of(@class));

    // LD_FIELD and ST_FIELD address a field by its first 4-byte slot after
    // the header, not by its position: a number takes two slots.
    public ushort FieldSlot(int @class, int field)
    {
        if (HasGenericAncestor(@class))
            return GenericFieldSlot(@class, field);   // the declaring classes' layouts (ModuleEmitter.GenericsCompleteness.cs)
        var slot = 0;
        for (var index = 0; index < field; index++)
            slot += program.Classes[@class].Fields[index].Type.IsWide ? 2 : 1;
        return BytecodeAssembler.RequireU16(slot);
    }

    public void CheckImportedSignature(IrFunction function, IrCallee.Imported imported)
    {
        if (!SameSignature(SlotStorage(Signature(function)), SlotStorage(imported.Signature)))
            throw new ImportedClassContractException($"The imported member '{imported.Identity.Name}' differs from its required signature.");
    }

    private readonly Dictionary<ModuleImport.Native, ImportIndex> nativeImports = [];

    public ImportIndex NativeImport(ModuleImport.Native native)
    {
        if (!nativeImports.TryGetValue(native, out var index))
        {
            if (native.InterfaceType is ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Nominal owner })
                ImportType(owner);
            TypeTable.Intern(Builder, native.ExpectedSignature);
            TypeTable.Intern(Builder, native.InterfaceType);
            index = Builder.AddImport(native);
            nativeImports.Add(native, index);
        }
        return index;
    }

    public ImportIndex Import(IrCallee.Imported callee)
    {
        if (!imports.TryGetValue(callee.Identity, out var index))
        {
            if (callee.Identity.Owner is SymbolOwnerIdentity.Type owner)
                ImportType(owner.Definition);
            TypeTable.Intern(Builder, callee.Identity);
            TypeTable.Intern(Builder, callee.Signature);
            index = Builder.AddImport(new ModuleImport.Callable(callee.Identity, [], callee.Signature));
            imports.Add(callee.Identity, index);
        }
        return index;
    }

    private ModuleDispatchTarget DispatchTarget(int function) =>
        program.Functions[function].ImportedMember is { } imported
            ? new ModuleDispatchTarget.Imported(Import(imported))
            : new ModuleDispatchTarget.Local(new FunctionIndex((uint)function));

    // Each class's object layout and dispatch table.
    public void AddClassMetadata()
    {
        for (var index = 0; index < program.Classes.Length; index++)
        {
            var @class = program.Classes[index];
            if (@class.TypeParameterCount > 0 || @class.ImportedDefinition is not null)
                continue; // a type template (ModuleEmitter.Generics.cs)
            if (HasGenericAncestor(index))
            {
                AddClosedClassOverInstantiation(index);   // ModuleEmitter.GenericsCompleteness.cs
                continue;
            }
            var fields = ImmutableArray.CreateBuilder<ModuleFieldLayout>();
            var references = ImmutableArray.CreateBuilder<uint>();
            var offset = HeaderSize;
            for (var ordinal = 0; ordinal < @class.Fields.Length; ordinal++)
            {
                var field = @class.Fields[ordinal];
                var size = field.Type.IsWide ? 8u : 4u;
                fields.Add(new ModuleFieldLayout(offset, size, 4, field.Type.IsReference, field.Type.IsCapability,
                    TypeTable.Intern(Builder, FieldTypeIdentity(@class, ordinal)), field.OutputMember || field.LookupMember ? field.Name : null,
                    field.OutputMember || field.LookupMember ? field.Presence : null, LookupOnly: field.LookupMember && !field.OutputMember,
                    WritePrefix: field.WritePrefix));
                if (field.Type.IsReference)
                    references.Add(offset);
                offset += size;
            }
            Builder.AddTypeLayout(classTypes[index], new ModuleTypeLayout(
                ModuleLayoutKind.HeapObject, HeaderSize, offset, 4, fields.ToImmutable(), references.ToImmutable(),
                IsCell: @class.IsCell, IsRecord: @class.IsRecord,
                JsonData: @class.JsonData, DisplayPrefix: @class.DisplayPrefix, OutputOrder: @class.OutputOrder, Access: @class.Access));
            if (@class.ClosureBody is { } body)
            {
                // The function type a closure exposes: its body's signature
                // without the environment.
                var function = program.Functions[body];
                TypeTable.Intern(Builder, new ModuleTypeIdentity.Function(
                    Use(function.ReturnType),
                    [.. function.Parameters.Select(parameter => new ClosedModuleParameterType(Use(parameter.Type), ModulePassStyle.Value, ModuleMutability.Immutable))]));
                Builder.AddClosure(new ClosureDefinition(classTypes[index], new FunctionIndex((uint)body)));
            }
            // A closure has no methods, but the function that a class is as a value lists what it prints as.
            if (@class.IsCell || @class.ClosureBody is not null && @class.Conformances.IsEmpty)
                continue;

            var signatures = @class.VTable.Select(method => Signature(program.Functions[method])).ToImmutableArray();
            foreach (var signature in signatures)
                TypeTable.Intern(Builder, signature);
            Builder.AddDispatchTable(new ModuleClassDispatchTable(
                classTypes[index],
                @class.Base is { } baseClass ? classTypes[baseClass] : null,
                signatures,
                [.. @class.VTable.Select(DispatchTarget)],
                [.. ShapeDispatch(index), .. NominalDispatch(index)]));   // ModuleEmitter.Interfaces.cs
        }
    }

    // A foreign nominal type the module names needs an exact type import,
    // pinned to the contract fingerprint its module exports (vm.load refuses
    // a foreign nominal dependency without one).
    private void ImportType(ModuleTypeIdentity.Nominal type)
    {
        if (type.Module == program.Identity)
            return;
        var exported = program.References
            .Where(reference => reference.Identity == type.Module)
            .SelectMany(reference => reference.Image.Contract.Types)
            .FirstOrDefault(candidate => candidate.Type == type) ??
            throw new InvalidOperationException($"No linked module exports the type {type.Name}.");
        if (imports.ContainsKey(exported.Identity))
            return;
        TypeTable.Intern(Builder, type);
        imports.Add(exported.Identity, Builder.AddImport(
            new ModuleImport.Type(exported.Identity, type, exported.ContractFingerprint)));
    }

    private static ModuleTypeReference.Closed BuiltIn(ModuleBuiltInType type) =>
        new(new ClosedModuleTypeUse(new ModuleTypeIdentity.BuiltIn(type), ModuleNullability.NonNullable));
}
