using System.Collections.Immutable;
using System.Text;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Backend.Emission;

// Generics as VM templates (engineering/typescript-evolution/phase-3/09-generics.html):
// - a template (ExecutableProgram.Templates) becomes a TemplateBody whose
//   frame types its type-parameter values as Handle slots with the
//   GenericAbi role (VM-GEN-008(1));
// - a generic class becomes a class type template: its layout recipe, its
//   constructors and methods, its dispatch recipes, and, for a closure
//   environment, its closure-body recipe (CMP-GENERICS-011, -015);
// - every use of a template at type arguments is one structurally interned
//   instantiation request (CMP-GENERICS-012), and a request whose arguments
//   are all closed is a root, as is every closed constructed type the module
//   names (CMP-GENERICS-002, -013(2));
// - a field or capture typed by a type parameter holds a whole cell over two
//   slots and is moved by LD_FIELD_WIDE and ST_FIELD_WIDE (VM-GEN-008(4),
//   RMOD-SECTIONS-006).
// The VM stamps a concrete function or type per closed argument vector at
// load (VM-GEN-001, -006), so nothing here specialises.
internal sealed partial class ModuleEmitterContext
{
    private readonly Dictionary<string, InstantiationRequestId> requests = new(StringComparer.Ordinal);
    private readonly List<InstantiationRequestId> roots = [];
    private readonly HashSet<InstantiationRequestId> rooted = [];
    // The closed constructed types the module names, each once, in the order the emission first
    // named them: their instantiation roots follow this order (CMP-IR-012). A
    // Dictionary's enumeration order is not part of its contract, so the order lives in the list.
    private readonly HashSet<string> closedConstructedKeys = new(StringComparer.Ordinal);
    private readonly List<ModuleTypeIdentity.Constructed> closedConstructedTypes = [];

    public bool IsGenericClass(int @class) => program.Classes[@class].TypeParameterCount > 0;

    // ---- types --------------------------------------------------------------

    // The slot of a type parameter's value: Handle storage under the
    // GenericAbi role, whatever the argument (VM-GEN-008(1)).
    private ValueSlotDescriptor TypeParameterSlot(IrType type) =>
        new(CompilerValueKind.Handle, Reference(type), ValueSlotRole.GenericAbi);

    private static ModuleTypeReference.GenericParameter TypeParameterReference(IrType type) => new(
        type.Kind == IrTypeKind.ClassTypeParameter ? GenericParameterOwnerKind.Type : GenericParameterOwnerKind.Function,
        checked((uint)type.Index),
        ModuleNullability.NonNullable);

    // A constructed type is closed when its arguments are; a closed one is
    // also an instantiation root, so the VM stamps it before any slot or
    // patch names it.
    private ModuleTypeReference ConstructedReference(int index)
    {
        var constructed = program.ConstructedTypes[index];
        var definition = program.Classes[constructed.Class];
        if (definition.TypeParameterCount == 0 || constructed.Arguments.Length != definition.TypeParameterCount)
            throw new NotSupportedException(
                $"Constructed type {index} applies {constructed.Arguments.Length} type arguments to class '{definition.Name}', " +
                $"which has {definition.TypeParameterCount} type parameters.");
        var arguments = ArgumentReferences(constructed.Arguments, constructed.ContractArguments);
        var nominal = classIdentities[constructed.Class];
        if (!arguments.All(static argument => argument is ModuleTypeReference.Closed))
            return new ModuleTypeReference.Constructed(nominal, arguments, ModuleNullability.NonNullable);
        return ClosedConstructed(nominal, arguments, ModuleNullability.NonNullable);
    }

    // A closed constructed type, recorded as an instantiation root.
    private ModuleTypeReference.Closed ClosedConstructed(
        ModuleTypeIdentity definition, ImmutableArray<ModuleTypeReference> arguments, ModuleNullability nullability)
    {
        var identity = new ModuleTypeIdentity.Constructed(definition,
            [.. arguments.Select(static argument => ((ModuleTypeReference.Closed)argument).Type)]);
        emittedTypes.Check(identity);
        // A linked module's template applied here is a root of this module too (Ir/Foreign.cs).
        if (definition is ModuleTypeIdentity.Nominal && closedConstructedKeys.Add(TypeContractFingerprintBuilder.EncodeClosedUse(
                new ClosedModuleTypeUse(identity, ModuleNullability.NonNullable))))
            closedConstructedTypes.Add(identity);
        return new ModuleTypeReference.Closed(new ClosedModuleTypeUse(identity, nullability));
    }

    // A function type is closed unless a parameter or the result names a
    // type parameter; an open one is a recipe the VM closes when it stamps.
    private ModuleTypeReference FunctionReference(int functionType)
    {
        var type = program.FunctionTypes[functionType];
        var parameters = type.Parameters.Select(parameter => Reference(parameter)).ToImmutableArray();
        var result = Reference(type.Result);
        if (result is ModuleTypeReference.Closed && parameters.All(static parameter => parameter is ModuleTypeReference.Closed))
            return new ModuleTypeReference.Closed(new ClosedModuleTypeUse(FunctionIdentity(functionType), ModuleNullability.NonNullable));
        return new ModuleTypeReference.Function(result,
            [.. parameters.Select(static parameter => new ModuleParameterType(parameter, ModulePassStyle.Value, ModuleMutability.Immutable))],
            ModuleNullability.NonNullable);
    }

    // A type argument is a value that fits one cell: a template's frame
    // holds it in one Handle slot (VM-GEN-008(2)).
    public ModuleTypeReference TypeArgument(IrType type)
    {
        if (type.Kind is IrTypeKind.Void or IrTypeKind.ExitCode || type == Witness)
            throw new NotSupportedException($"{type.Kind} is not a type argument.");
        var slot = BareSlot(type);
        if (slot.Kind is CompilerValueKind.TypeWitness or CompilerValueKind.Capability)
            throw new NotSupportedException($"A {slot.Kind} value is not a type argument: it does not fit a generic slot.");
        return slot.SemanticType;
    }

    // Keep exact source arguments where a carrier erases their identity
    // (for example a nullable scalar held in a nullable handle).
    private ImmutableArray<ModuleTypeReference> ArgumentReferences(ImmutableArray<IrType> types,
        ImmutableArray<ModuleTypeReference> exact)
    {
        var carriers = types.Select(TypeArgument).ToImmutableArray();
        if (exact.IsDefaultOrEmpty)
            return carriers;
        if (exact.Length != carriers.Length)
            throw new NotSupportedException("A template argument vector differs in length from its exact type references.");
        return exact;
    }

    // A temporary that holds a runtime type id, as FunctionEmitter marks it.
    private static readonly IrType Witness = new((IrTypeKind)255);

    // The type substituted into a template signature at the receiver's
    // arguments: a virtual call's evidence names the slot's signature as the
    // caller sees it.
    public ModuleTypeReference Substitute(ModuleTypeReference type, ImmutableArray<ModuleTypeReference> classArguments)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (type)
        {
            case ModuleTypeReference.GenericParameter { OwnerKind: GenericParameterOwnerKind.Type } parameter:
                return classArguments[(int)parameter.Ordinal];
            case ModuleTypeReference.Constructed constructed:
            {
                var arguments = constructed.Arguments.Select(argument => Substitute(argument, classArguments)).ToImmutableArray();
                if (!arguments.All(static argument => argument is ModuleTypeReference.Closed))
                    return constructed with { Arguments = arguments };
                return ClosedConstructed(constructed.Definition, arguments, constructed.Nullability);
            }
            case ModuleTypeReference.Function function:
            {
                var result = Substitute(function.ReturnType, classArguments);
                var parameters = function.Parameters.Select(parameter => parameter with { Type = Substitute(parameter.Type, classArguments) }).ToImmutableArray();
                if (result is not ModuleTypeReference.Closed closedResult ||
                    !parameters.All(static parameter => parameter.Type is ModuleTypeReference.Closed))
                    return new ModuleTypeReference.Function(result, parameters, function.Nullability);
                return new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
                    new ModuleTypeIdentity.Function(closedResult.Type,
                        [.. parameters.Select(static parameter => new ClosedModuleParameterType(
                            ((ModuleTypeReference.Closed)parameter.Type).Type, parameter.Passing, parameter.Mutability))]),
                    function.Nullability));
            }
            case ModuleTypeReference.Array array:
            {
                var element = Substitute(array.Element, classArguments);
                return element is ModuleTypeReference.Closed closedElement
                    ? new ModuleTypeReference.Closed(new ClosedModuleTypeUse(new ModuleTypeIdentity.Array(closedElement.Type), array.Nullability))
                    : array with { Element = element };
            }
            default:
                return type;
        }
    }

    public FunctionSignature Substitute(FunctionSignature signature, ImmutableArray<ModuleTypeReference> classArguments) => new(
        [.. signature.Parameters.Select(parameter => parameter with { Type = Substitute(parameter.Type, classArguments) })],
        Substitute(signature.ReturnType, classArguments));

    // ---- fields -------------------------------------------------------------

    // A generic class's field slot: a number and a type-parameter field each
    // take two slots (RMOD-SECTIONS-005, -006).
    // An inherited field takes the slots its declaring class gives it (ModuleEmitter.GenericBases.cs).
    public ushort GenericFieldSlot(int @class, int field)
    {
        var fields = program.Classes[@class].Fields;
        if ((uint)field >= (uint)fields.Length)
            throw new NotSupportedException($"Class '{program.Classes[@class].Name}' has no field {field}.");
        var slot = 0;
        for (var index = 0; index < field; index++)
            slot += IsWideField(DeclaredField(@class, index).Type) ? 2 : 1;
        return BytecodeAssembler.RequireU16(slot);
    }

    public static bool IsWideField(IrType declared) => declared.IsWide || declared.Kind == IrTypeKind.ClassTypeParameter;

    // Capability and token values occupy fields directly, including in a class template.
    private ModuleTypeReference FieldReference(IrType type) =>
        type.IsTypeParameter || type.Kind == IrTypeKind.Capability ? Reference(type) : TypeArgument(type);

    private CompilerValueKind FieldStorage(IrType declared) => declared.Kind switch
    {
        IrTypeKind.ClassTypeParameter => CompilerValueKind.Handle,
        IrTypeKind.FunctionTypeParameter => throw new NotSupportedException(
            "A class field cannot be typed by a function's type parameter."),
        IrTypeKind.Function => CompilerValueKind.Reference,
        _ => BareSlot(declared).Kind,
    };

    // ---- instantiation requests ---------------------------------------------

    // The total type-parameter vector of a template: its class's, then its
    // own (CMP-GENERICS-013(1)). A closure body's identity is a free
    // function, so it has only its own.
    public int ClassArity(IrFunction template) =>
        template.Kind is IrFunctionKind.Constructor or IrFunctionKind.Method && template.Owner is { } owner
            ? program.Classes[owner].TypeParameterCount
            : 0;

    private ImmutableArray<GenericParameterDeclaration> TemplateParameters(IrFunction template) =>
    [
        .. Enumerable.Range(0, ClassArity(template)).Select(static ordinal => new GenericParameterDeclaration(GenericParameterOwnerKind.Type, (uint)ordinal)),
        .. Enumerable.Range(0, template.TypeParameterCount).Select(static ordinal => new GenericParameterDeclaration(GenericParameterOwnerKind.Function, (uint)ordinal)),
    ];

    private static ImmutableArray<ModuleTypeReference> ForwardedClassParameters(int count) =>
        [.. Enumerable.Range(0, count).Select(ordinal => (ModuleTypeReference)new ModuleTypeReference.GenericParameter(
            GenericParameterOwnerKind.Type, (uint)ordinal, ModuleNullability.NonNullable))];

    // The request for a template at IR type arguments, from a function body.
    public InstantiationRequestId CallableRequest(int template, ImmutableArray<IrType> typeArguments, ImmutableArray<ModuleTypeReference> exact = default)
    {
        if ((uint)template >= (uint)program.Templates.Length)
            throw new NotSupportedException($"There is no template {template}.");
        var definition = program.Templates[template];
        var arity = ClassArity(definition) + definition.TypeParameterCount;
        if (typeArguments.Length != arity)
            throw new NotSupportedException(
                $"Template '{definition.Name}' takes {arity} type arguments (its class's, then its own), not {typeArguments.Length}.");
        return CallableRequest(definition, ArgumentReferences(typeArguments, exact));
    }

    // The request for a linked module's exported template, which this module
    // imports as a generic callable (VM-GEN-005(2)): a generic free function,
    // or a constructor or method of an exported class template, whose owner
    // type is imported too (Ir/Foreign.cs).
    public InstantiationRequestId ImportedRequest(IrCallee.ImportedGeneric callee, ImmutableArray<IrExpression> operands)
    {
        var identity = callee.Identity;
        var module = identity switch
        {
            { Owner: SymbolOwnerIdentity.Namespace scope, Kind: SymbolDeclarationKind.FreeFunction } => scope.Module,
            { Owner: SymbolOwnerIdentity.Type owner, Kind: SymbolDeclarationKind.Constructor or SymbolDeclarationKind.InstanceMethod or SymbolDeclarationKind.StaticMethod } =>
                owner.Definition.Module,
            _ => throw new NotSupportedException($"Imported template '{identity.Name}' is not a free function, constructor or method."),
        };
        if (callee.Parameters.IsDefaultOrEmpty || callee.Parameters.Length != identity.TotalTemplateArity ||
            callee.TypeArguments.Length != callee.Parameters.Length)
            throw new NotSupportedException(
                $"Imported template '{identity.Name}' takes {callee.Parameters.Length} type arguments, not {callee.TypeArguments.Length}.");
        if (identity.Owner is SymbolOwnerIdentity.Type ownerType)
            ImportType(ownerType.Definition);
        var exported = program.References.Where(reference => reference.Identity == module)
            .SelectMany(reference => reference.Image.Contract.Callables)
            .FirstOrDefault(candidate => candidate.Identity == identity) ??
            throw new NotSupportedException($"No linked module exports '{identity.Name}'.");
        if (exported.Body is not ExportedCallableBody.Template || !exported.Parameters.SequenceEqual(callee.Parameters))
            throw new NotSupportedException($"'{identity.Name}' is not exported as a template with these type parameters.");
        if (!imports.ContainsKey(identity))
        {
            TypeTable.Intern(Builder, identity);
            TypeTable.Intern(Builder, callee.Signature);
            imports.Add(identity, Builder.AddImport(new ModuleImport.Callable(identity, callee.Parameters, callee.Signature)));
        }
        var arguments = ArgumentReferences(callee.TypeArguments, callee.ContractArguments);
        return Request(new InstantiationRequest(new TemplateTargetIdentity.Callable(identity), arguments));
    }

    private InstantiationRequestId CallableRequest(IrFunction template, ImmutableArray<ModuleTypeReference> arguments) =>
        Request(new InstantiationRequest(new TemplateTargetIdentity.Callable(FunctionIdentity(template)), arguments));

    // One request per structural target and argument vector; a closed one is
    // a root (CMP-GENERICS-012, -013).
    private InstantiationRequestId Request(InstantiationRequest request)
    {
        foreach (var argument in request.TypeArguments)
            TypeTable.Intern(Builder, argument);
        if (request.Template is TemplateTargetIdentity.Callable callable)
            TypeTable.Intern(Builder, callable.Identity);
        else if (request.Template is TemplateTargetIdentity.Type type)
            TypeTable.Intern(Builder, type.Identity);
        var key = RequestKey(request);
        if (!requests.TryGetValue(key, out var id))
        {
            id = Builder.AddInstantiationRequest(request);
            requests.Add(key, id);
        }
        if (request.TypeArguments.All(static argument => argument is ModuleTypeReference.Closed) && rooted.Add(id))
            roots.Add(id);
        return id;
    }

    private static string RequestKey(InstantiationRequest request)
    {
        var key = new StringBuilder();
        switch (request.Template)
        {
            case TemplateTargetIdentity.Callable callable:
                key.Append("F:").Append(TypeContractFingerprintBuilder.EncodeClosedUse(SymbolOwner(callable.Identity)))
                    .Append(':').Append(callable.Identity.Name).Append(':').Append((int)callable.Identity.Kind)
                    .Append(':').Append(callable.Identity.DeclaredGenericArity);
                break;
            case TemplateTargetIdentity.Type type:
                key.Append("T:").Append(TypeContractFingerprintBuilder.EncodeClosedUse(new ClosedModuleTypeUse(type.Identity, ModuleNullability.Oblivious)));
                break;
        }
        foreach (var argument in request.TypeArguments)
            AppendKey(key.Append('|'), argument);
        return key.ToString();
    }

    private static ClosedModuleTypeUse SymbolOwner(SymbolIdentity identity) => identity.Owner switch
    {
        SymbolOwnerIdentity.Type type => new ClosedModuleTypeUse(type.Definition, ModuleNullability.Oblivious),
        SymbolOwnerIdentity.Namespace scope => new ClosedModuleTypeUse(
            new ModuleTypeIdentity.Nominal(scope.Module, scope.Path, "<namespace>", 0), ModuleNullability.Oblivious),
        _ => throw new NotSupportedException("Unknown symbol owner."),
    };

    private static void AppendKey(StringBuilder key, ModuleTypeReference type)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (type)
        {
            case ModuleTypeReference.Closed closed:
                key.Append(TypeContractFingerprintBuilder.EncodeClosedUse(closed.Type));
                break;
            case ModuleTypeReference.GenericParameter parameter:
                key.Append("G(").Append((int)parameter.OwnerKind).Append(',').Append(parameter.Ordinal).Append(',').Append((int)parameter.Nullability).Append(')');
                break;
            case ModuleTypeReference.Constructed constructed:
                key.Append("K(").Append(TypeContractFingerprintBuilder.EncodeClosedUse(new ClosedModuleTypeUse(constructed.Definition, ModuleNullability.Oblivious)))
                    .Append(',').Append((int)constructed.Nullability);
                foreach (var argument in constructed.Arguments)
                    AppendKey(key.Append(','), argument);
                key.Append(')');
                break;
            case ModuleTypeReference.Function function:
                key.Append("P(").Append((int)function.Nullability);
                AppendKey(key.Append(','), function.ReturnType);
                foreach (var parameter in function.Parameters)
                    AppendKey(key.Append(',').Append((int)parameter.Passing).Append((int)parameter.Mutability), parameter.Type);
                key.Append(')');
                break;
            case ModuleTypeReference.Array array:
                key.Append("A(").Append((int)array.Nullability).Append(',');
                AppendKey(key, array.Element);
                key.Append(')');
                break;
            default:
                throw new NotSupportedException($"No request key for {type.GetType().Name}.");
        }
    }

    // ---- templates and type templates ----------------------------------------

    // Every template, after the closed functions: callable templates have
    // their own table, so closed function indices are unchanged.
    public void AddTemplates()
    {
        for (var index = 0; index < program.Templates.Length; index++)
        {
            var template = program.Templates[index];
            ValidateTemplate(index, template);
            var emitter = new FunctionEmitter(program, template, this, PreservesDebugLocals && program.StatesVariables);
            var compiled = emitter.Emit();
            TemplateVariables.Add(emitter.Variables);
            var added = Builder.AddTemplate(new TemplateBody(compiled.Identity, compiled.Signature, TemplateParameters(template), compiled.Body));
            if (added.Value != (uint)index)
                throw new InvalidOperationException("Templates must be added in program order.");
        }
    }

    private void ValidateTemplate(int index, IrFunction template)
    {
        if (ClassArity(template) + template.TypeParameterCount == 0)
            throw new NotSupportedException(
                $"Template {index} ('{template.Name}') has no type parameters: a closed function belongs in ExecutableProgram.Functions.");
        switch (template.Kind)
        {
            case IrFunctionKind.Constructor or IrFunctionKind.Method when template.Owner is null:
                throw new NotSupportedException($"Template '{template.Name}' is a {template.Kind} with no owning class.");
            case IrFunctionKind.Constructor when template.TypeParameterCount != 0:
                throw new NotSupportedException($"A constructor cannot declare type parameters of its own ('{template.Name}').");
            case IrFunctionKind.Closure:
            {
                var environment = template.Owner is { } owner ? program.Classes[owner] : null;
                if (environment is null || environment.ClosureBody != index ||
                    environment.TypeParameterCount != template.TypeParameterCount)
                    throw new NotSupportedException(
                        $"Generic closure body '{template.Name}' must be its environment's ClosureBody and declare exactly " +
                        "the environment's type parameters (CMP-GENERICS-015).");
                break;
            }
        }
    }

    // Each generic class's type template. A closed class cannot derive from
    // a generic class (question 1); a generic class's base is
    // closed or a constructed generic class (ModuleEmitter.GenericBases.cs).
    public void AddTypeTemplates()
    {
        for (var index = 0; index < program.Classes.Length; index++)
        {
            var @class = program.Classes[index];
            if (@class.TypeParameterCount == 0 || @class.ImportedDefinition is not null)
                continue;   // a closed class over an instantiation is a closed class (ModuleEmitter.GenericsCompleteness.cs)
            Builder.AddTypeTemplate(TypeTemplate(index, @class));
        }
        foreach (var definition in program.InterfaceTemplates)
        {
            Builder.InternType(definition.Identity);
            foreach (var @base in definition.BaseInterfaces)
                TypeTable.Intern(Builder, @base);
            foreach (var member in definition.Members)
            {
                TypeTable.Intern(Builder, member.Identity);
                TypeTable.Intern(Builder, member.Signature);
            }
            Builder.AddTypeTemplate(definition);
        }
    }

    private TypeTemplateDefinition.Class TypeTemplate(int index, IrClass @class)
    {
        var parameters = Enumerable.Range(0, @class.TypeParameterCount)
            .Select(static ordinal => new GenericParameterDeclaration(GenericParameterOwnerKind.Type, (uint)ordinal))
            .ToImmutableArray();
        var forwarded = ForwardedClassParameters(@class.TypeParameterCount);

        IrClass? baseClass = null;
        ModuleTypeReference? baseType = null;
        if (@class.Base is { } baseIndex)
        {
            if (@class.IsCell || @class.ClosureBody is not null)
                throw new NotSupportedException($"A generic cell or closure environment has no base ('{@class.Name}').");
            baseClass = program.Classes[baseIndex];
            baseType = IsGenericClass(baseIndex) ? GenericBaseReference(@class) : ClassReference(baseIndex);
        }
        if (baseType is not null)
            TypeTable.Intern(Builder, baseType);

        // The layout recipe lists the class's own fields; the base's come
        // from the base's layout.
        var inherited = baseClass?.Fields.Length ?? 0;
        if (@class.Fields.Length < inherited)
            throw new NotSupportedException($"Class '{@class.Name}' lists fewer fields than its base.");
        var fields = ImmutableArray.CreateBuilder<TypeTemplateField>();
        for (var field = inherited; field < @class.Fields.Length; field++)
        {
            var declared = @class.Fields[field];
            if (declared.Type.Kind == IrTypeKind.FunctionTypeParameter)
                throw new NotSupportedException($"Field '{declared.Name}' of '{@class.Name}' is typed by a function's type parameter.");
            var type = FieldReference(declared.Type);
            TypeTable.Intern(Builder, type);
            fields.Add(new TypeTemplateField((uint)(field - inherited), declared.Name, type, FieldStorage(declared.Type), IsMutable: declared.IsMutable));
        }

        var methods = ImmutableArray.CreateBuilder<TypeTemplateClassMethod>();
        for (var template = 0; template < program.Templates.Length; template++)
        {
            var method = program.Templates[template];
            if (method.IsCallOnly || method.Owner != index || method.Kind is not (IrFunctionKind.Constructor or IrFunctionKind.Method))
                continue;
            var signature = Signature(method);
            TypeTable.Intern(Builder, signature);
            methods.Add(new TypeTemplateClassMethod(FunctionIdentity(method), signature, TemplateParameters(method),
                new TypeTemplateMethodBody.Template(FunctionIdentity(method))));
        }

        var vtable = ImmutableArray.CreateBuilder<TypeTemplateVTableEntry>();
        if (baseClass is not null && @class.VTable.Length < baseClass.VTable.Length)
            throw new NotSupportedException($"Class '{@class.Name}' has fewer dispatch slots than its base.");
        for (var slot = 0; slot < @class.VTable.Length; slot++)
        {
            var entry = @class.VTable[slot];
            if (entry == IrClass.InheritedSlot)
            {
                if (baseClass is null || slot >= baseClass.VTable.Length)
                    throw new NotSupportedException($"Slot {slot} of '{@class.Name}' inherits from a base that has no such slot.");
                if (baseClass.TypeParameterCount > 0)
                {
                    vtable.Add(InheritedFromGenericBase(index, slot));
                    continue;
                }
                var inheritedMethod = program.Functions[baseClass.VTable[slot]];
                var inheritedSignature = Signature(inheritedMethod);
                TypeTable.Intern(Builder, inheritedSignature);
                vtable.Add(new TypeTemplateVTableEntry((uint)slot, inheritedSignature,
                    new CallableBindingRecipe.Closed(FunctionIdentity(inheritedMethod))));
                continue;
            }
            if ((uint)entry >= (uint)program.Templates.Length)
                throw new NotSupportedException($"Slot {slot} of generic class '{@class.Name}' names no template.");
            var method = program.Templates[entry];
            if (method.Kind != IrFunctionKind.Method || method.Owner != index)
                throw new NotSupportedException(
                    $"Slot {slot} of generic class '{@class.Name}' must name one of its own methods, or IrClass.InheritedSlot.");
            if (method.TypeParameterCount != 0)
                throw new NotSupportedException(
                    $"Generic method '{method.Name}' cannot be virtual: a dispatch slot binds one instantiation (CMP-GENERICS-014(2)).");
            var signature = Signature(method);
            RequireBaseSlotSignature(index, @class, slot, signature);
            TypeTable.Intern(Builder, signature);
            vtable.Add(new TypeTemplateVTableEntry((uint)slot, signature,
                new CallableBindingRecipe.Template(CallableRequest(method, forwarded))));
        }

        CallableBindingRecipe? closureBody = null;
        if (@class.ClosureBody is { } body)
        {
            if ((uint)body >= (uint)program.Templates.Length || program.Templates[body].Kind != IrFunctionKind.Closure)
                throw new NotSupportedException($"Generic closure environment '{@class.Name}' must name a closure-body template.");
            closureBody = new CallableBindingRecipe.Template(CallableRequest(program.Templates[body], forwarded));
        }

        // The class's own entry replaces the one it would inherit, as ShapeDispatch has it.
        var ownShapes = @class.Conformances.Select(conformance => ShapeView(conformance.Shape).RuntimeForm()).ToHashSet(StringComparer.Ordinal);
        ownShapes.UnionWith(NearerInterfaces(index));   // listed below, as that base has them
        var ownInterfaces = @class.Implementations.Select(implementation => Reference(implementation.Interface)).OfType<ModuleTypeReference.Closed>()
            .Select(static type => type.Type.Identity).ToHashSet();
        var interfaces = ImportedInterfaceSlots(index).Where(entry =>
            !(entry.Type is ModuleTypeIdentity.Shape shape && ownShapes.Contains(shape.RuntimeForm()) || ownInterfaces.Contains(entry.Type))).Select(entry => new TypeTemplateInterfaceDispatch(
            new ModuleTypeReference.Closed(new ClosedModuleTypeUse(entry.Type, ModuleNullability.NonNullable)),
            entry.Signatures, [.. entry.Slots.Select(slot =>
            {
                if (slot.Direct is not { } direct)
                    return vtable[slot.VirtualSlot].Implementation;
                _ = Import(direct);
                return new CallableBindingRecipe.Closed(direct.Identity);
            })])).ToImmutableArray();
        foreach (var implementation in @class.Implementations)
        {
            var methodsForSlots = implementation.Slots.Select((slot, ordinal) =>
                implementation.ClosedSlots.Contains(ordinal) ? program.Functions[slot] : program.Templates[slot]).ToArray();
            var signatures = methodsForSlots.Select(Signature).ToImmutableArray();
            foreach (var signature in signatures)
                TypeTable.Intern(Builder, signature);
            if (implementation.Interface.IsForeign)
                CheckForeignImplementation(index, implementation, ContractSignatures(methodsForSlots, signatures));
            interfaces = interfaces.Add(new TypeTemplateInterfaceDispatch(Reference(implementation.Interface), signatures,
                [.. methodsForSlots.Select((method, ordinal) => implementation.ClosedSlots.Contains(ordinal)
                    ? (CallableBindingRecipe)new CallableBindingRecipe.Closed(FunctionIdentity(method))
                    : new CallableBindingRecipe.Template(CallableRequest(method, forwarded)))]));
        }
        foreach (var conformance in @class.Conformances)
        {
            var shape = ShapeView(conformance.Shape);
            if (shape.Slots.Length != conformance.Slots.Length)
                throw new NotSupportedException($"Class '{@class.Name}' has an incomplete interface listing for '{shape.DebugName}'.");
            var bindings = ImmutableArray.CreateBuilder<CallableBindingRecipe>();
            foreach (var slot in shape.Slots)
            {
                var target = conformance.Slots[slot.Index];
                var isClosed = conformance.ClosedSlots.Contains(slot.Index);
                var functions = isClosed ? program.Functions : program.Templates;
                if ((uint)target >= (uint)functions.Length || functions[target] is not { } method ||
                    !(isClosed ? method.Owner is { } owner && DerivesFrom(index, owner) : method.Owner == index) ||
                    method.Kind != IrFunctionKind.Method || method.TypeParameterCount != 0 ||
                    method.ReturnType != slot.Result || !method.Parameters.Select(p => p.Type).SequenceEqual(slot.Parameters))
                    throw new NotSupportedException($"Class '{@class.Name}' has an invalid interface binding for '{slot.Member}'.");
                bindings.Add(isClosed ? new CallableBindingRecipe.Closed(FunctionIdentity(method)) : new CallableBindingRecipe.Template(CallableRequest(method, forwarded)));
            }
            interfaces = interfaces.Add(new TypeTemplateInterfaceDispatch(ShapeInterfaceReference(conformance.Shape),
                [.. shape.Slots.Select(SlotSignature)], bindings.ToImmutable()));
        }
        var listed = interfaces.Select(static entry => (entry.Interface as ModuleTypeReference.Closed)?.Type.Identity)
            .OfType<ModuleTypeIdentity.Shape>().Select(static shape => shape.RuntimeForm()).ToHashSet(StringComparer.Ordinal);
        foreach (var (shape, signatures, slots) in GenericBaseInterfaces(index))   // ModuleEmitter.Shapes.cs
        {
            if (listed.Add(shape.RuntimeForm()))
                interfaces = interfaces.Add(new TypeTemplateInterfaceDispatch(
                    new ModuleTypeReference.Closed(new ClosedModuleTypeUse(shape, ModuleNullability.NonNullable)), signatures,
                    [.. slots.Select(slot => slot is { } own ? vtable[own].Implementation : CallableBindingRecipe.Inherited.Instance)]));
        }
        foreach (var entry in interfaces)
            TypeTable.Intern(Builder, entry.Interface);

        return new TypeTemplateDefinition.Class(
            classIdentities[index],
            parameters,
            baseType,
            [.. interfaces.Select(entry => entry.Interface)],
            new TypeTemplateLayoutRecipe(HeaderSize, 4, fields.ToImmutable()),
            methods.ToImmutable(),
            vtable.ToImmutable(),
            interfaces,
            closureBody)
        {
            IsCell = @class.IsCell,
        };
    }

    // Every closed instantiation the module names becomes a root, so the VM
    // stamps it at load (CMP-GENERICS-002, -013(2)).
    public void AddInstantiationRoots()
    {
        foreach (var constructed in closedConstructedTypes)
        {
            var definition = (ModuleTypeIdentity.Nominal)constructed.Definition;
            Request(new InstantiationRequest(new TemplateTargetIdentity.Type(definition),
                [.. constructed.Arguments.Select(static argument => (ModuleTypeReference)new ModuleTypeReference.Closed(argument))]));
        }
        foreach (var root in roots)
            Builder.AddInstantiationRoot(root);
    }
}

// Refuses a module whose instantiations cannot close: a generic definition
// that, through a chain of uses, instantiates itself at an argument built
// from its own parameter (polymorphic recursion, `f<T>` calling
// `f<Box<T>>`, or a class `Box<T>` with a field of type `Box<Box<T>>`). The
// VM would stamp until an instantiation budget ran out and fail the load
// (VM-GEN-004, RMOD-TEMPLATE-003); the backend refuses it when it compiles.
//
// The check is ECMA-335's finite-closure rule over the module image, so it
// sees every use any IR node produced: a node per (definition, type
// parameter), an edge from a parameter to each argument position it occurs
// in, marked expanding when the argument is more than the parameter itself,
// and a refusal when an expanding edge lies on a cycle.
public static class GenericExpansion
{
    private readonly record struct Node(TemplateTargetIdentity Definition, GenericParameterDeclaration Parameter);

    public static void Check(ModuleImage image)
    {
        var parameters = new Dictionary<TemplateTargetIdentity, ImmutableArray<GenericParameterDeclaration>>();
        foreach (var template in image.Templates)
            parameters[Callable(template.Identity)] = template.Parameters;
        foreach (var template in image.TypeTemplates)
            parameters[Type(template.Identity)] = template.Parameters;
        if (parameters.Count == 0)
            return;

        var edges = new Dictionary<Node, List<(Node To, bool Expanding)>>();
        void Use(TemplateTargetIdentity from, TemplateTargetIdentity target, ImmutableArray<ModuleTypeReference> arguments)
        {
            if (!parameters.TryGetValue(target, out var targetParameters) || targetParameters.Length != arguments.Length)
                return;
            for (var position = 0; position < arguments.Length; position++)
            {
                foreach (var occurrence in Parameters(arguments[position]))
                {
                    var node = new Node(from, occurrence);
                    if (!edges.TryGetValue(node, out var list))
                        edges[node] = list = [];
                    var exact = arguments[position] is ModuleTypeReference.GenericParameter parameter &&
                        parameter.OwnerKind == occurrence.OwnerKind && parameter.Ordinal == occurrence.Ordinal;
                    list.Add((new Node(target, targetParameters[position]), !exact));
                }
            }
        }
        void Uses(TemplateTargetIdentity from, ModuleTypeReference? type)
        {
            if (type is null)
                return;
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            switch (type)
            {
                case ModuleTypeReference.Constructed constructed:
                    if (constructed.Definition is ModuleTypeIdentity.Nominal nominal)
                        Use(from, Type(nominal), constructed.Arguments);
                    foreach (var argument in constructed.Arguments)
                        Uses(from, argument);
                    break;
                case ModuleTypeReference.Function function:
                    Uses(from, function.ReturnType);
                    foreach (var parameter in function.Parameters)
                        Uses(from, parameter.Type);
                    break;
                case ModuleTypeReference.Array array:
                    Uses(from, array.Element);
                    break;
            }
        }
        void ClassOnlyUses(TemplateTargetIdentity from, ModuleTypeReference type)
        {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            if (!Parameters(type).Any(static parameter => parameter.OwnerKind == GenericParameterOwnerKind.Function))
            {
                Uses(from, type);
                return;
            }
            switch (type)
            {
                case ModuleTypeReference.Constructed constructed:
                    foreach (var argument in constructed.Arguments)
                        ClassOnlyUses(from, argument);
                    break;
                case ModuleTypeReference.Function function:
                    foreach (var parameter in function.Parameters)
                        ClassOnlyUses(from, parameter.Type);
                    ClassOnlyUses(from, function.ReturnType);
                    break;
                case ModuleTypeReference.Array array:
                    ClassOnlyUses(from, array.Element);
                    break;
            }
        }
        void SignatureUses(TemplateTargetIdentity from, FunctionSignature signature)
        {
            foreach (var parameter in signature.Parameters)
                Uses(from, parameter.Type);
            Uses(from, signature.ReturnType);
        }
        void RequestUse(TemplateTargetIdentity from, InstantiationRequestId id)
        {
            var request = image.Instantiations[id];
            Use(from, request.Template, request.TypeArguments);
            foreach (var argument in request.TypeArguments)
                Uses(from, argument);
        }
        void RecipeUse(TemplateTargetIdentity from, CallableBindingRecipe? recipe)
        {
            if (recipe is CallableBindingRecipe.Template template)
                RequestUse(from, template.Request);
        }

        foreach (var template in image.Templates)
        {
            var from = Callable(template.Identity);
            SignatureUses(from, template.Signature);
            foreach (var slot in template.Body.Frame.Registers.Concat(template.Body.Frame.Locals))
                Uses(from, slot.SemanticType);
            foreach (var patch in template.Body.Patches)
            {
                if (patch is BodyPatchSite.ConstTid constTid)
                    Uses(from, constTid.Type);
                else if (patch is BodyPatchSite.CallTemplate call)
                    RequestUse(from, call.Request);
                else if (patch is BodyPatchSite.VirtualTemplate virtualCall)
                    RequestUse(from, virtualCall.Request);   // the introducing template; its overrides below
            }
            foreach (var evidence in template.Body.IndirectCalls)
            {
                Uses(from, evidence.DispatchType);
                SignatureUses(from, evidence.Signature);
            }
        }
        // A virtual generic call reaches every override of its slot at the call's own arguments:
        // an edge from each binding's own parameters to the next binding's below.
        foreach (var (from, to) in GenericSlotForwards(image))
        {
            var fromParameters = parameters.GetValueOrDefault(Callable(from.Identity));
            var toParameters = parameters.GetValueOrDefault(Callable(to.Identity));
            if (fromParameters.IsDefault || toParameters.IsDefault)
                continue;
            var own = Math.Min(from.Identity.DeclaredGenericArity, to.Identity.DeclaredGenericArity);
            for (var ordinal = 0u; ordinal < own; ordinal++)
            {
                var node = new Node(Callable(from.Identity), new GenericParameterDeclaration(GenericParameterOwnerKind.Function, ordinal));
                if (!edges.TryGetValue(node, out var list))
                    edges[node] = list = [];
                list.Add((new Node(Callable(to.Identity), new GenericParameterDeclaration(GenericParameterOwnerKind.Function, ordinal)), false));
            }
        }
        foreach (var template in image.TypeTemplates.OfType<TypeTemplateDefinition.Class>())
        {
            var from = Type(template.Identity);
            Uses(from, template.BaseType);
            foreach (var @interface in template.Interfaces)
                Uses(from, @interface);
            foreach (var field in template.Layout.Fields)
                Uses(from, field.Type);
            // The loader stamps each listed fixed method (including the constructor)
            // at the class arguments, even without a vtable or interface entry.
            foreach (var method in template.Methods)
            {
                if (method.Identity.DeclaredGenericArity == 0 && method.Body is TypeTemplateMethodBody.Template body)
                    Use(from, Callable(body.Definition), [.. template.Parameters.Select(p =>
                        (ModuleTypeReference)new ModuleTypeReference.GenericParameter(p.OwnerKind, p.Ordinal, ModuleNullability.NonNullable))]);
                else if (method.Identity.DeclaredGenericArity != 0)
                {
                    // The loader resolves each part of a listed generic method's signature that
                    // names no function parameter when it stamps the class (VM-GEN-004).
                    foreach (var parameter in method.Signature.Parameters)
                        ClassOnlyUses(from, parameter.Type);
                    ClassOnlyUses(from, method.Signature.ReturnType);
                }
            }
            foreach (var entry in template.VTable)
                RecipeUse(from, entry.Implementation);
            foreach (var entry in template.InterfaceDispatch)
                foreach (var binding in entry.MethodsBySlot)
                    RecipeUse(from, binding);
            RecipeUse(from, template.ClosureBody);
        }
        var interfaces = new HashSet<ModuleTypeIdentity.Nominal>();
        foreach (var template in image.TypeTemplates.OfType<TypeTemplateDefinition.Interface>())
        {
            interfaces.Add(template.Identity);
            var from = Type(template.Identity);
            foreach (var @base in template.BaseInterfaces)
                Uses(from, @base);
            foreach (var member in template.Members)
                SignatureUses(from, member.Signature);
        }

        // Tarjan's strongly connected components; an expanding edge inside one
        // is an unbounded instantiation.
        var index = 0;
        var order = new Dictionary<Node, int>();
        var low = new Dictionary<Node, int>();
        var component = new Dictionary<Node, int>();
        var stack = new Stack<Node>();
        var onStack = new HashSet<Node>();
        var components = 0;
        void Visit(Node node)
        {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            order[node] = low[node] = index++;
            stack.Push(node);
            onStack.Add(node);
            foreach (var (to, _) in edges.GetValueOrDefault(node) ?? [])
            {
                if (!order.TryGetValue(to, out var visited))
                {
                    Visit(to);
                    low[node] = Math.Min(low[node], low[to]);
                }
                else if (onStack.Contains(to))
                {
                    low[node] = Math.Min(low[node], visited);
                }
            }
            if (low[node] != order[node])
                return;
            Node member;
            do
            {
                member = stack.Pop();
                onStack.Remove(member);
                component[member] = components;
            }
            while (member != node);
            components++;
        }
        foreach (var node in edges.Keys.ToArray())
        {
            if (!order.ContainsKey(node))
                Visit(node);
        }
        foreach (var (from, list) in edges)
        {
            foreach (var (to, expanding) in list)
            {
                if (expanding && component.TryGetValue(to, out var target) && component[from] == target)
                    throw new NotSupportedException(
                        $"Generic definition {Describe(from.Definition, interfaces)} instantiates {Describe(to.Definition, interfaces)} at a type built from its own " +
                        "type parameter, in a cycle: the instantiations never close (polymorphic recursion). The VM would refuse the load " +
                        "when an instantiation budget ran out (VM-GEN-004); the backend refuses it now.");
            }
        }
    }

    // Each class's generic slot binding and the binding of the same slot in its base, both local
    // method templates (GENERIC_DISPATCH).
    private static IEnumerable<(TemplateBody From, TemplateBody To)> GenericSlotForwards(ModuleImage image)
    {
        foreach (var (classType, slots) in image.GenericDispatch)
        {
            if (image.Types[classType] is not ModuleTypeIdentity.Nominal nominal)
                continue;
            var baseType = image.DispatchTables.TryGetValue(classType, out var table) ? table.BaseType :
                image.TypeTemplates.OfType<TypeTemplateDefinition.Class>().FirstOrDefault(candidate => candidate.Identity == nominal)?.BaseType switch
                {
                    ModuleTypeReference.Constructed constructed => image.Types.Select((type, index) => (type, index))
                        .Where(pair => pair.type == constructed.Definition).Select(static pair => (ModuleTypeId?)new ModuleTypeId(pair.index + 1)).FirstOrDefault(),
                    _ => null,
                };
            if (baseType is null || !image.GenericDispatch.TryGetValue(baseType.Value, out var baseSlots))
                continue;
            for (var slot = 0; slot < Math.Min(slots.Length, baseSlots.Length); slot++)
            {
                if (slots[slot] is GenericSlotBinding.Template own && baseSlots[slot] is GenericSlotBinding.Template inherited)
                    yield return (image.Templates[(int)inherited.Index.Value], image.Templates[(int)own.Index.Value]);
            }
        }
    }

    private static TemplateTargetIdentity.Callable Callable(SymbolIdentity identity) => new(identity);

    private static TemplateTargetIdentity.Type Type(ModuleTypeIdentity.Nominal identity) => new(identity);

    private static string Describe(TemplateTargetIdentity target, HashSet<ModuleTypeIdentity.Nominal> interfaces) => target switch
    {
        TemplateTargetIdentity.Callable { Identity: var identity } =>
            $"function '{(identity.Owner is SymbolOwnerIdentity.Type type ? type.Definition.Name + "." : "")}{identity.Name}'",
        TemplateTargetIdentity.Type type => $"{(interfaces.Contains(type.Identity) ? "interface" : "class")} '{type.Identity.Name}'",
        _ => throw new ArgumentOutOfRangeException(nameof(target)),
    };

    private static IEnumerable<GenericParameterDeclaration> Parameters(ModuleTypeReference type)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        return type switch
        {
            ModuleTypeReference.GenericParameter parameter => [new GenericParameterDeclaration(parameter.OwnerKind, parameter.Ordinal)],
            ModuleTypeReference.Constructed constructed => constructed.Arguments.SelectMany(Parameters),
            ModuleTypeReference.Function function => function.Parameters.Select(static parameter => parameter.Type)
                .Append(function.ReturnType).SelectMany(Parameters),
            ModuleTypeReference.Array array => Parameters(array.Element),
            _ => [],
        };
    }
}
