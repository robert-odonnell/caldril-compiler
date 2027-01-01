using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Core;
using Caldril.Modules;

namespace Caldril.Backend.Emission;

// Shape interfaces and their ITABLES entries (Ir/Shapes.cs).
//
// - Each view is a program-wide shape identity, TYPES kind 8:
//   its members' names, exact static types, readonly and optional flags. It
//   is unowned: every identity of one runtime form (the view's key) is one
//   runtime interface in every module, so equal shapes from two modules
//   convert by a move, and its slot contract comes from the identity, never
//   from a first contributor (VM-LOAD-016). A member type that refers back
//   into the view's own cycle of shapes (`interface Node { next: Node }`) is
//   the cycle unfolded from the view: a shape already on the path is a
//   back-reference to it, TYPES kind 9, so the contract keeps
//   the exact member type, and the runtime form is unchanged (`object`).
// - Each IrConformance is one ModuleInterfaceDispatch in its class's dispatch
//   table, with the slots' signatures and functions. The loader checks each
//   function's signature against its slot, and every itable against the
//   identity's contract.
// - Every ToShape is checked here against the conformances: the conversion
//   moves a handle, so a class that does not list the target would be a
//   frontend bug, refused before anything runs.
internal sealed partial class ModuleEmitterContext
{
    private Dictionary<int, ModuleTypeIdentity.Shape>? shapeIdentities;
    private int shapeIdentityDepth;
    private int[]? shapeComponents;
    private Dictionary<int, HashSet<string>>? shapeKeysByClass;
    private Dictionary<int, HashSet<int>>? shapeViewsByClass;

    // The view's shape identity, interned with its components and the
    // built-ins its derived slots carry.
    public ModuleTypeIdentity.Shape ShapeInterface(int shape)
    {
        shapeIdentities ??= [];
        if (shapeIdentities.TryGetValue(shape, out var known))
            return known;
        var view = ShapeView(shape);
        ModuleTypeIdentity.Shape identity;
        shapeIdentityDepth++;
        try
        {
            identity = UnfoldedShape(shape, [shape], new ShapeExpansion(), shapeIdentityDepth);
            emittedTypes.Check(identity);
        }
        catch (ResourceLimitException limit) when (limit.SourceSpan == SourceSpan.None)
        {
            throw new ResourceLimitException($"The shape type '{view.DebugName}' cannot be represented. {limit.Message}")
            {
                SourceSpan = view.SourceSpan,
            };
        }
        finally
        {
            shapeIdentityDepth--;
        }
        shapeIdentities.Add(shape, identity);
        Builder.InternType(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Object));
        Builder.InternType(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Void));
        if (view.Members.Any(static member => member.Kind == IrShapeMemberKind.Method && member.IsOptional))
            Builder.InternType(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Boolean));
        TypeTable.Intern(Builder, identity);
        // The runtime form the VM derives must be the key the backend checked.
        if (identity.RuntimeForm() != view.RuntimeForm())
            throw new NotSupportedException($"The shape {view.Key} does not keep its key as an identity ({identity.RuntimeForm()}).");
        return identity;
    }

    private static ShapeMemberFlags Flags(IrShapeMember member) =>
        (member.IsOptional ? ShapeMemberFlags.Optional : ShapeMemberFlags.None) |
        (member.IsReadonly ? ShapeMemberFlags.Readonly : ShapeMemberFlags.None);

    // A view's identity unfolded along `path`, the views being spelled from the root (innermost
    // last): each member at its exact type.
    private sealed class ShapeExpansion
    {
        // The root itself is one node. Every recursive use adds at least one,
        // including a back-reference and a reference to a cached shape.
        private int nodes = 1;

        public static void CheckDepth(int depth)
        {
            if (depth > TypeLimits.Nesting)
                throw new ResourceLimitException($"Type nesting exceeds the limit of {TypeLimits.Nesting}.");
        }

        public void Add(int depth)
        {
            CheckDepth(depth);
            if (++nodes > TypeLimits.ExpandedSize)
                throw new ResourceLimitException($"Expanded type size exceeds the limit of {TypeLimits.ExpandedSize} nodes.");
        }
    }

    private ModuleTypeIdentity.Shape UnfoldedShape(int shape, List<int> path, ShapeExpansion expansion, int depth)
    {
        ShapeExpansion.CheckDepth(depth);
        var view = ShapeView(shape);
        return ModuleTypeIdentity.Shape.Create(view.Members.Select(member => (member.Kind == IrShapeMemberKind.Property
            ? new ShapeMember(member.ContractName, ShapeMemberKind.Property, Flags(member),
                ContractUse(member.Declared ?? member.Type, path, expansion, depth + 1), [])
            : new ShapeMember(member.ContractName, ShapeMemberKind.Method, member.IsOptional ? ShapeMemberFlags.Optional : ShapeMemberFlags.None,
                ContractUse(member.Declared ?? member.Type, path, expansion, depth + 1),
                [.. (member.DeclaredParameters.IsDefaultOrEmpty ? member.Parameters : member.DeclaredParameters)
                    .Select(parameter => ContractUse(parameter, path, expansion, depth + 1))])) with
            { KeyKind = member.KeyKind }).ToArray());
    }

    // A member's exact type in the identity: a view on the path is a back-reference to it (its
    // innermost occurrence; depth 0 is the view whose member this is); a view in the root's cycle
    // is unfolded in place; a view in another cycle is its own identity; and a function type keeps
    // its parameters' and result's exact types.
    private ClosedModuleTypeUse ContractUse(IrType type, List<int> path, ShapeExpansion expansion, int depth)
    {
        expansion.Add(depth);
        var nullability = type.IsNullable ? ModuleNullability.Nullable : ModuleNullability.NonNullable;
        switch (type.Kind)
        {
            case IrTypeKind.Shape when path.LastIndexOf(type.Index) is var position and >= 0:
                return new ClosedModuleTypeUse(new ModuleTypeIdentity.ShapeRecursion((uint)(path.Count - 1 - position)), nullability);
            case IrTypeKind.Shape when ShapeComponent(type.Index) == ShapeComponent(path[0]):
            {
                path.Add(type.Index);
                var unfolded = UnfoldedShape(type.Index, path, expansion, depth);
                path.RemoveAt(path.Count - 1);
                return new ClosedModuleTypeUse(unfolded, nullability);
            }
            case IrTypeKind.Shape:
                return new ClosedModuleTypeUse(ShapeInterface(type.Index), nullability);
            case IrTypeKind.Function when !type.IsNullable:
                var function = program.FunctionTypes[type.Index];
                return new ClosedModuleTypeUse(new ModuleTypeIdentity.Function(
                    ContractUse(function.Result, path, expansion, depth + 1),
                    [.. function.Parameters.Select(parameter =>
                        new ClosedModuleParameterType(ContractUse(parameter, path, expansion, depth + 1), ModulePassStyle.Value, ModuleMutability.Immutable))]),
                    nullability);
            default:
                return ((ModuleTypeReference.Closed)Reference(type)).Type;
        }
    }

    // The strongly connected component of shapes a view belongs to, over the
    // views its members' exact types name (Tarjan, in view order).
    private int ShapeComponent(int shape)
    {
        if (shapeComponents is null)
        {
            var count = program.Shapes.Length;
            var components = new int[count];
            var index = new int[count];
            var low = new int[count];
            var onStack = new bool[count];
            var stack = new Stack<int>();
            var next = 1;
            var component = 0;
            Array.Fill(index, 0);
            void Visit(int view, int depth)
            {
                ShapeExpansion.CheckDepth(depth);
                index[view] = low[view] = next++;
                stack.Push(view);
                onStack[view] = true;
                foreach (var target in Mentions(view))
                {
                    if (index[target] == 0)
                    {
                        Visit(target, depth + 1);
                        low[view] = Math.Min(low[view], low[target]);
                    }
                    else if (onStack[target])
                    {
                        low[view] = Math.Min(low[view], index[target]);
                    }
                }
                if (low[view] != index[view])
                    return;
                int member;
                do
                {
                    member = stack.Pop();
                    onStack[member] = false;
                    components[member] = component;
                } while (member != view);
                component++;
            }
            for (var view = 0; view < count; view++)
            {
                if (index[view] == 0)
                    Visit(view, 1);
            }
            shapeComponents = components;
        }
        return shapeComponents[shape];
    }

    private IEnumerable<int> Mentions(int shape)
    {
        IEnumerable<int> Of(IrType type) => type.Kind switch
        {
            IrTypeKind.Shape => [type.Index],
            IrTypeKind.Function => program.FunctionTypes[type.Index].Parameters.SelectMany(Of)
                .Concat(Of(program.FunctionTypes[type.Index].Result)),
            _ => [],
        };
        foreach (var member in ShapeView(shape).Members)
        {
            foreach (var target in Of(member.Declared ?? member.Type))
                yield return target;
            foreach (var parameter in member.DeclaredParameters.IsDefault ? [] : member.DeclaredParameters)
            {
                foreach (var target in Of(parameter))
                    yield return target;
            }
        }
    }

    // The interface as an exact type: what CONST_TID, TYPE_TEST and the call
    // evidence name.
    public ModuleTypeReference ShapeInterfaceReference(int shape) =>
        new ModuleTypeReference.Closed(new ClosedModuleTypeUse(ShapeInterface(shape), ModuleNullability.NonNullable));

    public IrShape ShapeView(int shape) =>
        shape >= 0 && shape < program.Shapes.Length
            ? program.Shapes[shape]
            : throw new NotSupportedException($"No shape {shape}: the program has {program.Shapes.Length}.");

    public FunctionSignature SlotSignature(IrShapeSlot slot) => new(
        [.. slot.Parameters.Select(parameter => new ModuleParameterType(Reference(parameter), ModulePassStyle.Value, ModuleMutability.Immutable))],
        Reference(slot.Result));

    // The class's itables, one per conformance, after checking each slot
    // function's owner and signature.
    private ImmutableArray<ModuleInterfaceDispatch> ShapeDispatch(int @class)
    {
        var declared = program.Classes[@class].Conformances;
        var dispatch = ImmutableArray.CreateBuilder<ModuleInterfaceDispatch>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var own = program.Classes[@class].Implementations.Select(implementation => implementation.Interface.IsInterface
                ? InterfaceReference(implementation.Interface) : Reference(implementation.Interface.NonNull()))
            .OfType<ModuleTypeReference.Closed>().Select(static type => type.Type.Identity).ToHashSet();
        foreach (var conformance in declared)
        {
            var view = ShapeView(conformance.Shape);
            if (!keys.Add(view.RuntimeForm()))
                throw new NotSupportedException($"Class '{program.Classes[@class].Name}' lists shape {view.Key} twice.");
            if (conformance.Slots.Length != view.Slots.Length)
                throw new NotSupportedException($"Class '{program.Classes[@class].Name}' gives {conformance.Slots.Length} functions for the {view.Slots.Length} slots of {view.Key}.");
            var signatures = ImmutableArray.CreateBuilder<FunctionSignature>();
            for (var index = 0; index < view.Slots.Length; index++)
            {
                var slot = view.Slots[index];
                var function = conformance.Slots[index] is var target && target >= 0 && target < program.Functions.Length
                    ? program.Functions[target]
                    : throw new NotSupportedException($"No function {conformance.Slots[index]} for slot {index} of {view.Key}.");
                if (function.Kind != IrFunctionKind.Method || function.Owner is not { } owner || !DerivesFrom(@class, owner) || function.TypeParameterCount != 0 ||
                    function.ReturnType != slot.Result || !function.Parameters.Select(static parameter => parameter.Type).SequenceEqual(slot.Parameters))
                    throw new NotSupportedException(
                        $"Function '{function.Name}' cannot implement slot {index} ({slot.Kind} {slot.Member}) of {view.Key} on '{program.Classes[@class].Name}': it must be a method of the class or a base, with the slot's signature.");
                var signature = SlotSignature(slot);
                TypeTable.Intern(Builder, signature);
                signatures.Add(signature);
            }
            dispatch.Add(new ModuleInterfaceDispatch(
                Builder.InternType(ShapeInterface(conformance.Shape)),
                signatures.ToImmutable(),
                [.. conformance.Slots.Select(DispatchTarget)]));
        }
        var nearer = NearerInterfaces(@class);
        foreach (var (identity, signatures, slots) in ImportedInterfaceSlots(@class))
        {
            if (identity is ModuleTypeIdentity.Shape further && nearer.Contains(further.RuntimeForm()))
                continue;
            // The class's own entry replaces the one it would inherit, as an override does.
            if (identity is ModuleTypeIdentity.Shape shape && !keys.Add(shape.RuntimeForm()) || own.Contains(identity))
                continue;
            var id = TypeTable.Intern(Builder, identity);
            dispatch.Add(new ModuleInterfaceDispatch(id, signatures,
                [.. slots.Select(slot => slot.Direct is { } direct ? new ModuleDispatchTarget.Imported(Import(direct)) :
                    DispatchTarget(program.Classes[@class].VTable[slot.VirtualSlot]))]));
        }
        foreach (var (shape, signatures, slots) in GenericBaseInterfaces(@class))
        {
            if (!keys.Add(shape.RuntimeForm()))
                continue;
            dispatch.Add(new ModuleInterfaceDispatch(TypeTable.Intern(Builder, shape), signatures,
                [.. slots.Select(slot => slot is { } index && program.Classes[@class].VTable[index] is var target && target != IrClass.InheritedSlot
                    ? DispatchTarget(target) : ModuleDispatchTarget.Inherited.Instance)]));
        }
        return dispatch.ToImmutable();
    }

    // spec: VM-GEN-010(7), (9). A generic class lists an interface for all of its instantiations,
    // and a class over one of them repeats the list, also where it cannot be viewed as the
    // interface itself (`G extends B<number>`, when only `B<string>` is). Such an entry binds what
    // the base binds: a slot of the class's own table, by its index, or the base's adapter (null).
    private IEnumerable<(ModuleTypeIdentity.Shape Type, ImmutableArray<FunctionSignature> Signatures, int?[] Slots)> GenericBaseInterfaces(int index, bool belowClosedImport = false)
    {
        for (var current = program.Classes[index].Base; current is { } parent; current = program.Classes[parent].Base)
        {
            if (belowClosedImport && program.Classes[parent].ImportedDefinition is { Body: ExportedTypeBody.Closed })
                yield break;
            if (!IsGenericClass(parent))
                continue;
            foreach (var conformance in program.Classes[parent].Conformances)
            {
                var signatures = ShapeView(conformance.Shape).Slots.Select(SlotSignature).ToImmutableArray();
                yield return (ShapeInterface(conformance.Shape), signatures, new int?[signatures.Length]);
            }
            if (program.Classes[parent].ImportedDefinition is not { Body: ExportedTypeBody.Template } export ||
                program.References.First(r => r.Identity == export.Type.Module).Image.TypeTemplates.OfType<TypeTemplateDefinition.Class>()
                    .FirstOrDefault(candidate => candidate.Identity == export.Type) is not { } template)
                continue;
            foreach (var entry in template.InterfaceDispatch)
            {
                if (entry.Interface is not ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Shape shape })
                    continue;
                foreach (var signature in entry.Signatures)
                    TypeTable.Intern(Builder, signature);
                yield return (shape, entry.Signatures, [.. entry.MethodsBySlot.Select(recipe =>
                    template.VTable.FirstOrDefault(slot => slot.Implementation == recipe) is { } own ? (int?)own.Slot : null)]);
            }
        }
    }

    // The interfaces that a generic base lists below the closed library class whose entries ImportedInterfaceSlots gives:
    // the nearest base's entry is the one that the class repeats. spec: VM-GEN-010(9)
    private HashSet<string> NearerInterfaces(int index) =>
        GenericBaseInterfaces(index, belowClosedImport: true).Select(static entry => entry.Type.RuntimeForm()).ToHashSet(StringComparer.Ordinal);

    // A subclass repeats the interface entries supplied by its imported base. A method
    // entry follows its virtual slot, including an override compiled in this module.
    private sealed record InterfaceTarget(int VirtualSlot, IrCallee.Imported? Direct);

    private IEnumerable<(ModuleTypeIdentity Type, ImmutableArray<FunctionSignature> Signatures, InterfaceTarget[] Slots)> ImportedInterfaceSlots(int index)
    {
        for (var current = program.Classes[index].Base; current is { } parent; current = program.Classes[parent].Base)
        {
            if (program.Classes[parent].ImportedDefinition is not { Body: ExportedTypeBody.Closed closed } export)
                continue;
            var image = program.References.First(r => r.Identity == export.Type.Module).Image;
            if (!image.DispatchTables.TryGetValue(closed.Type, out var table))
                continue;
            foreach (var entry in table.Interfaces)
            {
                var slots = entry.Methods.Select(target =>
                {
                    var slot = table.VTable.IndexOf(target);
                    if (slot >= 0)
                        return new InterfaceTarget(slot, null);
                    // An accessor or carrier adapter lives in the base module. Its body
                    // already performs any virtual call and checks the field's own flag.
                    var identity = target switch
                    {
                        ModuleDispatchTarget.Local local => image.Functions[(int)local.Function.Value].Identity,
                        ModuleDispatchTarget.Imported imported => image.Imports[(int)imported.Import.Value].Target,
                        _ => null,
                    };
                    var callable = identity?.Owner is SymbolOwnerIdentity.Type owner
                        ? program.References.FirstOrDefault(r => r.Identity == owner.Definition.Module)?.Image.Contract.Callables
                            .FirstOrDefault(c => c.Identity == identity && c.Parameters.IsEmpty) : null;
                    if (callable is null)
                        throw new ImportedClassContractException($"The interface adapter of '{export.Type.Name}' has no exported callable identity.");
                    return new InterfaceTarget(-1, new IrCallee.Imported(callable.Identity, callable.Signature));
                }).ToArray();
                foreach (var signature in entry.Signatures)
                    TypeTable.Intern(Builder, signature);
                yield return (image.Types[entry.InterfaceType], entry.Signatures, slots);
            }
            yield break;
        }
    }

    // A fixed base argument can exclude a whole subclass family, including a
    // generic subclass with unrelated parameters of its own.
    private bool CanOccupyInstance(int candidate, IrConstructedType instance)
    {
        var arguments = ForwardedClassParameters(program.Classes[candidate].TypeParameterCount);
        while (candidate != instance.Class)
        {
            var current = program.Classes[candidate];
            arguments = [.. BaseArgumentReferences(current).Select(a => Substitute(a, arguments))];
            candidate = current.Base!.Value;   // DerivesFrom already found this ancestor
        }
        return arguments.Zip(instance.Arguments.Select(TypeArgument)).All(static pair => CanBeEqual(pair.First, pair.Second));
    }

    // Whether some type arguments make the two types one: `U[]` can be `number[]`, never `string`.
    // The frontend's conformance closure asks the same question (Lowerer.Shapes.cs).
    private static bool CanBeEqual(ModuleTypeReference left, ModuleTypeReference right)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        if (left is ModuleTypeReference.GenericParameter || right is ModuleTypeReference.GenericParameter)
            return true;
        if (left is ModuleTypeReference.Closed && right is ModuleTypeReference.Closed)
            return SameReference(left, right);
        return (Parts(left), Parts(right)) is ({ } a, { } b) && a.Definition.Equals(b.Definition) &&
            a.Arguments.Length == b.Arguments.Length && a.Arguments.Zip(b.Arguments).All(static pair => CanBeEqual(pair.First, pair.Second));

        // A function type is not taken apart: it can equal any other function type.
        static (object Definition, ModuleTypeReference[] Arguments)? Parts(ModuleTypeReference type) => type switch
        {
            ModuleTypeReference.Array array => ("array", [array.Element]),
            ModuleTypeReference.Function => ("function", []),
            ModuleTypeReference.Constructed constructed => (constructed.Definition, [.. constructed.Arguments]),
            ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Array array } => ("array", [new ModuleTypeReference.Closed(array.Element)]),
            ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Function } => ("function", []),
            ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Constructed constructed } =>
                (constructed.Definition, [.. constructed.Arguments.Select(static argument => new ModuleTypeReference.Closed(argument))]),
            _ => null,
        };
    }

    // Refuses a structural conversion the conformances do not cover: every
    // class a value of the source can be an instance of must list the
    // target's key. A class source's occupants are it and its subclasses; a
    // view's are the classes whose conformances name the view. Views of one
    // key share an interface, so a conversion between them needs nothing.
    // The VM's CALL_IFACE stays the safety boundary: an occupant the frontend
    // missed traps at its first access, never reads another layout.
    public bool IsTestedView(int from, int to) => program.TestedViews.Contains((from, to));

    public void CheckShapeConversion(IrType source, IrType target)
    {
        if (!target.IsShape || source.IsNullable && !target.IsNullable)
            throw new NotSupportedException($"ToShape cannot convert {source} to {target}.");
        var key = ShapeView(target.Index).Key;
        if (shapeKeysByClass is null || shapeViewsByClass is null)
        {
            shapeKeysByClass = [];
            shapeViewsByClass = [];
            for (var index = 0; index < program.Classes.Length; index++)
            {
                var conformances = program.Classes[index].Conformances;
                shapeKeysByClass[index] = [.. conformances.Select(conformance => ShapeView(conformance.Shape).Key)];
                shapeViewsByClass[index] = [.. conformances.SelectMany(static conformance => conformance.Views.Append(conformance.Shape))];
            }
        }
        switch (source.Kind)
        {
            case IrTypeKind.Class:
            case IrTypeKind.Constructed:
                var sourceClass = source.Kind == IrTypeKind.Class ? source.Class : program.ConstructedTypes[source.Index].Class;
                for (var index = 0; index < program.Classes.Length; index++)
                {
                    if (!DerivesFrom(index, sourceClass) || shapeKeysByClass[index].Contains(key))
                        continue;
                    if (source.Kind == IrTypeKind.Constructed && !CanOccupyInstance(index, program.ConstructedTypes[source.Index]))
                        continue;
                    throw new NotSupportedException(
                        $"Class '{program.Classes[index].Name}' does not conform to shape {key}, so '{program.Classes[sourceClass].Name}' cannot be converted to it.");
                }
                break;
            case IrTypeKind.Shape:
                var sourceKey = ShapeView(source.Index).Key;
                if (sourceKey == key)
                    break;
                foreach (var (index, occupied) in shapeViewsByClass)
                {
                    if (occupied.Contains(source.Index) && !shapeKeysByClass[index].Contains(key))
                        throw new NotSupportedException(
                            $"Class '{program.Classes[index].Name}' occupies the view '{ShapeView(source.Index).DebugName}' ({sourceKey}) but does not conform to {key}, so the conversion is not proven.");
                }
                break;
            case IrTypeKind.Foreign:
                CheckForeignShapeConversion(source, target);   // ModuleEmitter.Exports.cs
                break;
            default:
                throw new NotSupportedException($"ToShape cannot convert a {source.Kind} to a shape; narrow it (Narrow) instead.");
        }
    }
}
