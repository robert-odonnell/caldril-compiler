using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Backend.Emission;

// EXPORTS (Ir/Exports.cs). The contract is written from the
// built image, so each entry's identity and signature are exactly its body's, and each exported
// type's fingerprint is stamped from its layout and dispatch evidence
// (TypeContractFingerprintBuilder), as the verifier and the loader rebuild it. Every type an
// entry names is one the image's own bodies, layouts and type templates, or the methods below, already interned.
internal sealed partial class ModuleEmitterContext
{
    private readonly List<ExportedType> reExports = [];

    // No body need name an exported native interface, so its type is interned here.
    public void InternNativeInterfaces()
    {
        foreach (var native in program.Exports?.NativeInterfaces ?? [])
            TypeTable.Intern(Builder, native.Type);
    }

    // A class whose frontend spells its layout's field types (IrClass.FieldTypes) may have a field
    // whose own type no body, layout or signature names, such as a record only a declared native
    // method takes. The contract names it, so it is interned here.
    public void InternExportedFields()
    {
        foreach (var exported in program.Exports?.Classes ?? [])
            if (program.Classes[exported.Class] is { FieldTypes.IsDefaultOrEmpty: false } @class && !IsGenericClass(exported.Class))
                foreach (var field in @class.Fields.Skip(@class.Base is { } @base ? program.Classes[@base].Fields.Length : 0))
                    TypeTable.Intern(Builder, Reference(field.Type));
    }

    public void PrepareReExports()
    {
        foreach (var nominal in program.ReExportedTypes.Distinct()
            .OrderBy(type => TypeContractFingerprintBuilder.EncodeClosedUse(new(type, ModuleNullability.Oblivious)), StringComparer.Ordinal))
        {
            var provider = program.References.Single(reference => reference.Identity == nominal.Module);
            var index = Array.FindIndex(provider.Image.Contract.Types.ToArray(), type => type.Type == nominal);
            if (index < 0) throw new NotSupportedException($"The pinned module does not export '{nominal.Name}'.");
            var definition = provider.Image.Contract.Types[index];
            ImportType(nominal);
            var body = new ExportedTypeBody.ReExport(Builder.InternType(nominal), provider.File, index);
            reExports.Add(definition with { Body = body });
        }
    }

    // Whether the module has a contract, whose fingerprints the finalizer stamps
    // (ModuleFinalizer, ModuleFinalization.StampFingerprints).
    public bool HasContract => program.Exports is not null || reExports.Count != 0;

    // RMOD-IDENTITY-005(3), VM-LOAD-006. Executable slots erase shapes to
    // object. Publish the key-bearing view in the contract before that erasure.
    private readonly HashSet<int> symbolShapes = [];

    public void InternSymbolShapes()
    {
        var views = Enumerable.Range(0, program.Shapes.Length);
        symbolShapes.UnionWith(views.Where(index => ShapeView(index).Members.Any(member => member.KeyKind != MemberKeyKind.String)));
        if (symbolShapes.Count == 0)
            return;
        // Retain enclosing shapes too, including recursive views. Otherwise an
        // outer result would erase the evidence for its nested member keys.
        var parents = views.SelectMany(parent => Mentions(parent).Select(child => (parent, child)))
            .ToLookup(edge => edge.child, edge => edge.parent);
        var pending = new Queue<int>(symbolShapes);
        while (pending.TryDequeue(out var child))
            foreach (var parent in parents[child])
                if (symbolShapes.Add(parent))
                    pending.Enqueue(parent);
        foreach (var index in symbolShapes.Order())
            ShapeInterface(index);
    }

    private ModuleTypeReference ExportReference(IrType type, ModuleTypeReference storage) =>
        type.IsShape && symbolShapes.Contains(type.Index)
            ? new ModuleTypeReference.Closed(new ClosedModuleTypeUse(ShapeInterface(type.Index),
                type.IsNullable ? ModuleNullability.Nullable : ModuleNullability.NonNullable))
            : storage;

    // What a slot or field holds for an exported use: the contract states a view as its shape
    // (ExportReference), and the class's dispatch table and layout state its storage, an object.
    private static ModuleTypeReference SlotStorage(ModuleTypeReference type) =>
        type is ModuleTypeReference.Closed { Type: { Identity: ModuleTypeIdentity.Shape } use }
            ? new ModuleTypeReference.Closed(use with { Identity = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Object) })
            : type;

    public static FunctionSignature SlotStorage(FunctionSignature signature) =>
        new([.. signature.Parameters.Select(static parameter => parameter with { Type = SlotStorage(parameter.Type) })],
            SlotStorage(signature.ReturnType));

    private FunctionSignature ExportSignature(IrFunction function, FunctionSignature signature)
    {
        if (!function.ReturnType.IsShape && !function.Parameters.Any(p => p.Type.IsShape))
            return signature;
        return new FunctionSignature([.. function.Parameters.Zip(signature.Parameters, (local, parameter) =>
            parameter with { Type = ExportReference(local.Type, parameter.Type) })],
            ExportReference(function.ReturnType, signature.ReturnType));
    }

    // RMOD-IDENTITY-005(4). A row says what the loader matches, the runtime forms: a view in a generic body has no closed identity.
    private ImmutableArray<ShapeObligation> shapeObligations = [];

    public void PrepareShapeObligations()
    {
        var rows = new SortedDictionary<(string Source, string Target), ShapeObligation>(Comparer<(string Source, string Target)>.Create(static (left, right) =>
            Utf8Order(left.Source, right.Source) is var order && order != 0 ? order : Utf8Order(left.Target, right.Target)));
        foreach (var (source, target) in program.Exports?.ShapeViews ?? [])
        {
            var forms = (ShapeView(source).RuntimeForm(), ShapeView(target).RuntimeForm());
            if (forms.Item1 != forms.Item2 && !rows.ContainsKey(forms))
                rows.Add(forms, new(CarrierShape(source), CarrierShape(target)));
        }
        foreach (var row in rows.Values)
        {
            TypeTable.Intern(Builder, row.Source);
            TypeTable.Intern(Builder, row.Target);
        }
        shapeObligations = [.. rows.Values];

        static int Utf8Order(string left, string right) =>
            System.Text.Encoding.UTF8.GetBytes(left).AsSpan().SequenceCompareTo(System.Text.Encoding.UTF8.GetBytes(right));

        ModuleTypeIdentity.Shape CarrierShape(int shape) => ModuleTypeIdentity.Shape.Create(ShapeView(shape).Members.Select(member =>
            new ShapeMember(member.ContractName, member.Kind == IrShapeMemberKind.Property ? ShapeMemberKind.Property : ShapeMemberKind.Method,
                Flags(member), CarrierUse(member.Type), member.Kind == IrShapeMemberKind.Property ? [] : [.. member.Parameters.Select(CarrierUse)]) { KeyKind = member.KeyKind }));

        static ClosedModuleTypeUse CarrierUse(IrType carrier) =>
            carrier == IrType.Number ? new(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Float64), ModuleNullability.NonNullable) :
            carrier == IrType.Boolean ? new(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Boolean), ModuleNullability.NonNullable) :
            carrier == IrType.String ? new(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.String), ModuleNullability.NonNullable) :
            carrier == IrType.Void ? new(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Void), ModuleNullability.NonNullable) :
            new(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Object), ModuleNullability.Nullable);
    }

    public ModuleImage WithExports(ModuleImage image)
    {
        if (!HasContract) return image;
        var exports = program.Exports ?? new IrExports([], [], []);
        var callables = new List<ExportedCallable>();
        var types = new List<ExportedType>();
        foreach (var index in exports.Functions.Distinct().Order())
        {
            if ((uint)index >= (uint)program.Functions.Length || program.Functions[index].Kind != IrFunctionKind.Free)
                throw new NotSupportedException($"Exported function {index} is not a free function of the program.");
            var compiled = image.Functions[index];
            callables.Add(new ExportedCallable(compiled.Identity, [], ExportSignature(program.Functions[index], compiled.Signature), new ExportedCallableBody.Function(new FunctionIndex((uint)index))));
        }
        foreach (var index in exports.Templates.Distinct().Order())
        {
            if ((uint)index >= (uint)program.Templates.Length || program.Templates[index].Kind != IrFunctionKind.Free)
                throw new NotSupportedException($"Exported template {index} is not a generic free function of the program.");
            var body = image.Templates[index];
            callables.Add(new ExportedCallable(body.Identity, body.Parameters, body.Signature, new ExportedCallableBody.Template(new TemplateIndex((uint)index))));
        }
        foreach (var exported in exports.Classes.DistinctBy(static exported => exported.Class).OrderBy(static exported => exported.Class))
            types.Add(ExportClass(image, exported, callables));
        types.AddRange(exports.NativeInterfaces.OrderBy(static native => TypeContractFingerprintBuilder.EncodeClosedUse(new(native.Type, ModuleNullability.Oblivious)), StringComparer.Ordinal)
            .Select(native => native with { Body = new ExportedTypeBody.Closed(Builder.InternType(native.Type)) }));
        foreach (var exported in exports.RoleInterfaces)
            types.Add(ExportRole(image, exported));
        foreach (var index in exports.Interfaces.Distinct().Order())
            types.Add(ExportInterface(index));
        types.AddRange(reExports);
        return image with
        {
            Contract = image.Contract with
            {
                ShapeObligations = shapeObligations,
                Types = [.. types],
                Callables = [.. callables],
                Tokens = [.. exports.Tokens.Select(identity =>
                {
                    var id = localTokens[identity];
                    return new ExportedToken(identity, id, image.Tokens[id].ServiceType, image.Tokens[id].Kind);
                })],
            },
        };
    }

    // Another module's class instance as a shape: the class's own module must list the shape for
    // it, in the dispatch table of the module the program links (a raw MOV, as a local class's
    // conversion is). This program cannot add the listing, and a listing it did not see would
    // trap at the first access, so a conversion its frontend let through is checked here too.
    private void CheckForeignShapeConversion(IrType source, IrType target)
    {
        var foreign = ForeignType(source.NonNull());
        // Identities are compared by their canonical encoding, the one the loader interns by.
        static string Key(ModuleTypeIdentity identity) =>
            TypeContractFingerprintBuilder.EncodeClosedUse(new ClosedModuleTypeUse(identity, ModuleNullability.NonNullable));
        var shape = Key(ShapeInterface(target.Index));
        var module = program.References.FirstOrDefault(reference => reference.Identity == foreign.Definition.Module)?.Image;
        // A generic class's template lists one interface for every instantiation, told by its runtime form.
        if (module is not null && foreign.Export.Body is ExportedTypeBody.Template { Index: var template } &&
            module.TypeTemplates[(int)template.Value] is TypeTemplateDefinition.Class { InterfaceDispatch: var entries } &&
            entries.Any(entry => entry.Interface is ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Shape listed } &&
                listed.RuntimeForm() == ShapeView(target.Index).RuntimeForm()))
            return;
        if (!foreign.Arguments.IsEmpty || foreign.Export.Body is not ExportedTypeBody.Closed { Type: var type } || module is null ||
            !module.DispatchTables.TryGetValue(type, out var table) ||
            !table.Interfaces.Any(listed => listed.InterfaceType.IsValid && listed.InterfaceType.Value <= module.Types.Count &&
                Key(module.Types[listed.InterfaceType]) == shape))
            throw new ImportedClassContractException(
                $"The class '{foreign.Definition.Name}' of '{foreign.Definition.Module.Value}' does not list the shape {ShapeView(target.Index).Key}, so its instances cannot be viewed as it.");
    }

    // A closed nominal interface: its slots in order, each with its contract signature.
    private ExportedType ExportInterface(int index)
    {
        if (InterfaceReference(IrType.InterfaceOf(index)) is not ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Nominal nominal })
            throw new NotSupportedException($"The exported interface '{program.Interfaces[index].Name}' is not a closed nominal interface.");
        var identity = new SymbolIdentity(new SymbolOwnerIdentity.Namespace(nominal.Module, nominal.Namespace), nominal.Name, SymbolDeclarationKind.Type, 0);
        var body = new ExportedTypeBody.Closed(Builder.InternType(nominal));
        var methods = program.Interfaces[index].Slots.Select((slot, ordinal) => new ExportedMethod(
            new SymbolIdentity(new SymbolOwnerIdentity.Type(nominal), slot.Name, SymbolDeclarationKind.InstanceMethod, 0), slot.Name, [],
            InterfaceSlotSignature(index, ordinal), null, (uint)ordinal));
        var descriptor = new ExportedTypeDescriptor(ExportedTypeKind.Interface, null, [], [], [.. methods], null);
        return new ExportedType(identity, nominal, body, descriptor,
            TypeContractFingerprintBuilder.Descriptor(nominal, descriptor, body, ExportedIntrinsicTypeRole.Ordinary));
    }

    private static ExportedType ExportRole(ModuleImage image, IrExportedRole exported)
    {
        var nominal = exported.Interface;
        var index = Array.FindIndex(image.TypeTemplates.ToArray(), template => template.Identity == nominal);
        if (index < 0)
            throw new NotSupportedException($"The exported interface '{nominal.Name}' is not an interface of the program.");
        var identity = new SymbolIdentity(new SymbolOwnerIdentity.Namespace(nominal.Module, nominal.Namespace), nominal.Name,
            SymbolDeclarationKind.Type, nominal.GenericArity);
        var body = new ExportedTypeBody.Template(new TypeTemplateIndex((uint)index));
        var descriptor = new ExportedTypeDescriptor(ExportedTypeKind.Interface, null, [], [], [], null);
        return new ExportedType(identity, nominal, body, descriptor,
            TypeContractFingerprintBuilder.Descriptor(nominal, descriptor, body, exported.Role), exported.Role);
    }

    private ExportedType ExportClass(ModuleImage image, IrExportedClass exported, List<ExportedCallable> callables)
    {
        var index = exported.Class;
        if ((uint)index >= (uint)program.Classes.Length)
            throw new NotSupportedException($"Exported class {index} is not a class of the program.");
        var @class = program.Classes[index];
        if (@class.IsCell || @class.ClosureBody is not null || @class.IsLiteral)
            throw new NotSupportedException($"The synthetic class '{@class.Name}' is not exported.");
        var generic = IsGenericClass(index);
        var nominal = classIdentities[index];
        var identity = new SymbolIdentity(new SymbolOwnerIdentity.Namespace(nominal.Module, nominal.Namespace), nominal.Name,
            SymbolDeclarationKind.Type, nominal.GenericArity);

        ModuleTypeReference? baseType = null;
        var inherited = 0;
        if (@class.Base is { } baseIndex)
        {
            baseType = IsGenericClass(baseIndex) ? GenericBaseReference(@class) : ClassReference(baseIndex);
            inherited = program.Classes[baseIndex].Fields.Length;
        }

        var fields = ImmutableArray.CreateBuilder<ExportedField>();
        for (var field = inherited; field < @class.Fields.Length; field++)
        {
            var declared = @class.Fields[field];
            var type = generic ? FieldReference(declared.Type) : Reference(declared.Type);
            var storage = generic ? FieldStorage(declared.Type) : BareSlot(declared.Type).Kind;
            fields.Add(new ExportedField(declared.Name, ExportReference(declared.Type, type), storage, !exported.ReadonlyFields.Contains(declared.Name))
                { SymbolKey = exported.SymbolKeys.GetValueOrDefault(declared.Name), WellKnownKey = exported.WellKnownKeys.GetValueOrDefault(declared.Name) });
        }

        var methods = ImmutableArray.CreateBuilder<ExportedMethod>();
        for (var function = 0; function < program.Functions.Length; function++)
        {
            var member = program.Functions[function];
            if (member.Owner != index || member.Kind is not (IrFunctionKind.Constructor or IrFunctionKind.Method or IrFunctionKind.Static) ||
                member.Name == ProvisionDeclaration.ConstructorName)
                continue;
            var compiled = image.Functions[function];
            callables.Add(new ExportedCallable(compiled.Identity, [], ExportSignature(member, compiled.Signature), new ExportedCallableBody.Function(new FunctionIndex((uint)function))));
            // A linked subclass can inherit the dispatch adapter, without exposing it
            // as a source member of the exported class.
            if (member.Name.StartsWith(ProvisionDeclaration.AdapterNamePrefix, StringComparison.Ordinal))
                continue;
            uint? slot = member.Kind == IrFunctionKind.Method && @class.VTable.IndexOf(function) is var at and >= 0 ? (uint)at : null;
            methods.Add(new ExportedMethod(compiled.Identity, compiled.Identity.Name, [], ExportSignature(member, compiled.Signature), slot, null)
                { SymbolKey = Key(exported.SymbolKeys, member), WellKnownKey = Key(exported.WellKnownKeys, member) });
        }
        for (var template = 0; template < program.Templates.Length; template++)
        {
            var member = program.Templates[template];
            if (member.Owner != index || member.Kind is not (IrFunctionKind.Constructor or IrFunctionKind.Method or IrFunctionKind.Static))
                continue;
            var body = image.Templates[template];
            uint? slot = generic && member.Kind == IrFunctionKind.Method && @class.VTable.IndexOf(template) is var at and >= 0 ? (uint)at : null;
            if (member.Kind == IrFunctionKind.Method && member.TypeParameterCount > 0 && @class.GenericSlots.IndexOf(template) is var genericSlot and >= 0)
                slot = (uint)genericSlot;
            methods.Add(new ExportedMethod(body.Identity, body.Identity.Name, body.Parameters, body.Signature, slot, null)
                { SymbolKey = Key(exported.SymbolKeys, member), WellKnownKey = Key(exported.WellKnownKeys, member) });
            callables.Add(new ExportedCallable(body.Identity, body.Parameters, body.Signature, new ExportedCallableBody.Template(new TemplateIndex((uint)template))));
        }

        // A static member can share an instance member's key; the key's tag is the instance member's.
        static string? Key(ImmutableDictionary<string, string> keys, IrFunction member) =>
            member.Kind == IrFunctionKind.Method ? keys.GetValueOrDefault(member.Name) : null;

        ExportedTypeBody exportedBody = generic
            ? new ExportedTypeBody.Template(new TypeTemplateIndex((uint)Enumerable.Range(0, index).Count(i => IsGenericClass(i) && program.Classes[i].ImportedDefinition is null)))
            : new ExportedTypeBody.Closed(classTypes[index]);
        var nominalInterfaces = @class.Implementations.Select(implementation => Reference(implementation.Interface.NonNull())).ToImmutableArray();
        var descriptor = new ExportedTypeDescriptor(@class.IsRecord ? ExportedTypeKind.Record : ExportedTypeKind.Class, baseType, nominalInterfaces, fields.ToImmutable(), methods.ToImmutable(), null);
        if (IntrinsicRoleShapes.Problem(nominal, descriptor, exported.Role) is { } shape)
            throw new IntrinsicRoleShapeException(index, exported.Role, shape);
        return new ExportedType(identity, nominal, exportedBody, descriptor,
            TypeContractFingerprintBuilder.Descriptor(nominal, descriptor, exportedBody, exported.Role), exported.Role);
    }
}

// An exported class whose members are not the ones its role needs (VM-LOAD-009(6)).
public sealed class IntrinsicRoleShapeException(int @class, ExportedIntrinsicTypeRole role, string shape)
    : NotSupportedException($"The role {role} requires {shape}.")
{
    // The class, by its index in ExecutableProgram.Classes.
    public int Class { get; } = @class;
}
