using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Modules;

namespace Caldril.Backend.Emission;

// Nominal interfaces (Ir/Interfaces.cs): each interface of the program is a nominal type of the
// module, which its values' slots, its boxes' witnesses and its calls' evidence name; each
// implementation is an itable in its class's dispatch table.
internal sealed partial class ModuleEmitterContext
{
    private ImmutableArray<ModuleTypeReference> interfaceReferences = [];

    private void InternInterfaces()
    {
        interfaceReferences = [.. program.Interfaces.Select(@interface => (ModuleTypeReference)
            new ModuleTypeReference.Closed(new ClosedModuleTypeUse(new ModuleTypeIdentity.Nominal(program.Identity,
                new ModuleNamespace(@interface.Namespace.IsDefault ? [] : @interface.Namespace), @interface.Name, 0),
                ModuleNullability.NonNullable)))];
        foreach (var reference in interfaceReferences)
            TypeTable.Intern(Builder, reference);
        // An exported interface states its slots' types, whether or not a class of the module fills them.
        foreach (var index in program.Exports?.Interfaces ?? [])
            for (var slot = 0; slot < program.Interfaces[index].Slots.Length; slot++)
                InterfaceSlotSignature(index, slot);
    }

    private ModuleTypeReference InterfaceReference(IrType type) =>
        (uint)type.Index < (uint)interfaceReferences.Length
            ? interfaceReferences[type.Index]
            : throw new NotSupportedException($"There is no interface {type.Index}.");

    // spec: VM-LAYOUT-008
    // An applied slot uses the exact types for substitution checks and call evidence.
    public FunctionSignature InterfaceSlotSignature(int @interface, int slot)
    {
        var type = program.Interfaces[@interface].Slots[slot];
        var signature = type.ContractSignature ?? new FunctionSignature(
            [.. type.Parameters.Select(parameter => new ModuleParameterType(Reference(parameter), ModulePassStyle.Value, ModuleMutability.Immutable))],
            type.StatesShape ? ShapeReference(type.Result) : Reference(type.Result));
        TypeTable.Intern(Builder, signature);
        return signature;
    }

    // A result a contract states as its exact shape. A function's own signature and its dispatch
    // entry state the storage, object.
    private ModuleTypeReference.Closed ShapeReference(IrType result) => result is { IsShape: true, IsNullable: false }
        ? new ModuleTypeReference.Closed(new ClosedModuleTypeUse(ShapeInterface(result.Index), ModuleNullability.NonNullable))
        : throw new NotSupportedException($"The result {result} is not a shape to state.");

    public ModuleTypeReference InterfaceDispatchReference(int @interface)
    {
        var reference = InterfaceReference(IrType.InterfaceOf(@interface));
        TypeTable.Intern(Builder, reference);
        return reference;
    }

    // The class's itables for its nominal interfaces, each slot bound to its function with that
    // function's signature, as the MIR back half's emitter binds them. The verifier checked each
    // local interface's slots (CMP-IR, nominal interfaces); a linked module's interface is checked
    // against its contract here.
    private ImmutableArray<ModuleInterfaceDispatch> NominalDispatch(int @class)
    {
        var dispatch = ImmutableArray.CreateBuilder<ModuleInterfaceDispatch>();
        foreach (var implementation in program.Classes[@class].Implementations)
        {
            var signatures = implementation.Slots.Select(slot => Signature(program.Functions[slot])).ToImmutableArray();
            foreach (var signature in signatures)
                TypeTable.Intern(Builder, signature);
            if (implementation.Interface.IsForeign)
                CheckForeignImplementation(@class, implementation, ContractSignatures(implementation.Slots.Select(slot => program.Functions[slot]), signatures));
            var reference = implementation.Interface.IsInterface
                ? InterfaceReference(implementation.Interface)
                : Reference(implementation.Interface.NonNull());
            TypeTable.Intern(Builder, reference);
            dispatch.Add(new ModuleInterfaceDispatch(
                TypeTable.Intern(Builder, ((ModuleTypeReference.Closed)reference).Type.Identity),
                signatures,
                [.. implementation.Slots.Select(DispatchTarget)]));
        }
        return dispatch.ToImmutable();
    }

    private ImmutableArray<FunctionSignature> ContractSignatures(IEnumerable<IrFunction> functions, ImmutableArray<FunctionSignature> signatures) =>
        [.. functions.Zip(signatures, (function, signature) =>
            function.StatesShape ? signature with { ReturnType = ShapeReference(function.ReturnType) } : signature)];

    // A linked module's interface: one function per slot its contract names, each with the slot's
    // contract signature.
    private void CheckForeignImplementation(int @class, IrImplementation implementation, ImmutableArray<FunctionSignature> signatures)
    {
        var foreign = ForeignType(implementation.Interface);
        if (!foreign.IsInterface || foreign.IsNativeInterface)
            throw new NotSupportedException($"Class '{program.Classes[@class].Name}' implements '{foreign.Definition.Name}', which is not a nominal interface.");
        var slots = foreign.Export.Descriptor.Methods.Where(static method => method.InterfaceSlot is not null)
            .OrderBy(static method => method.InterfaceSlot!.Value).ToList();
        if (slots.Count != signatures.Length)
            throw new NotSupportedException($"Class '{program.Classes[@class].Name}' gives {signatures.Length} functions for the {slots.Count} slots of '{foreign.Definition.Name}'.");
        var arguments = ArgumentReferences(foreign.Arguments, foreign.ContractArguments);
        for (var index = 0; index < slots.Count; index++)
            if (slots[index].InterfaceSlot != (uint)index || !SameSignature(
                    arguments.IsEmpty ? slots[index].Signature : Substitute(slots[index].Signature, arguments), signatures[index]))
                throw new NotSupportedException($"Slot {index} of '{foreign.Definition.Name}' on '{program.Classes[@class].Name}' is not implemented with its contract signature.");
    }
}
