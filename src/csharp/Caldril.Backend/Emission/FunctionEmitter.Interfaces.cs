using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Rmod;

namespace Caldril.Backend.Emission;

// Nominal interfaces (Ir/Interfaces.cs): boxes and calls through a local interface's slots.
internal sealed partial class FunctionEmitter
{
    // MAKE_IFACE with the interface's exact witness: a box of the object, the same box when the value
    // already is one of the interface, null for null; the VM traps TypeMismatch when the object's class
    // does not implement the interface.
    private Register EmitMakeInterface(IrExpression.MakeInterface conversion)
    {
        var value = Value(conversion.Value);
        // MAKE_IFACE takes its object from a reference slot: an erased reference moves into one first.
        if (conversion.Value.Type.Kind == IrTypeKind.Handle)
        {
            var reference = Acquire(IrType.Object.OrNull());
            code.EmitMove(reference, value);
            Release(value);
            value = reference;
        }
        var witness = Acquire(Witness);
        typePatches.Add((code.EmitConstTid(witness), context.Reference(conversion.Interface.NonNull())));
        var result = Acquire(conversion.Type);
        code.EmitMakeInterface(result, value, witness);
        Release(witness);
        Release(value);
        return result;
    }

    // CMP-IR-032(4), VM-LOAD-015(1): CALL_IFACE_WINDOW on the staged box carries evidence of the
    // interface, the slot and the slot's signature.
    private void EmitInterfaceCall(IrCallee.LocalInterface callee, RegisterCallWindow frame) =>
        foreignCalls.Add((code.EmitCallInterfaceWindow(frame, (uint)callee.Slot), IndirectCallDispatchKind.Interface,
            context.InterfaceDispatchReference(callee.Index), (uint)callee.Slot, context.InterfaceSlotSignature(callee.Index, callee.Slot)));
}
