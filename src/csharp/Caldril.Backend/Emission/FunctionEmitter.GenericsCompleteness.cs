using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Backend.Emission;

// Fields of a closed class over an instantiation (ModuleEmitter.GenericsCompleteness.cs):
// a field keeps the slots and access its declaring class gives it, so an inherited type-parameter
// field is moved whole by LD_FIELD_WIDE and ST_FIELD_WIDE from closed code too (VM-GEN-008(4)).
internal sealed partial class FunctionEmitter
{
    private readonly List<(InstructionId Instruction, InstantiationRequestId Request)> virtualTemplateCalls = [];

    private IEnumerable<BodyPatchSite> VirtualTemplatePatches(AssembledBytecode assembled) =>
        virtualTemplateCalls.Select(call => (BodyPatchSite)new BodyPatchSite.VirtualTemplate(assembled.OffsetOf(call.Instruction), call.Request));

    // A virtual generic call (VM-GEN-011): CALL_VIRT with flags 1 through the
    // generic slot, a VirtualTemplate patch naming the introducing template at the dispatch
    // class's arguments and the call's own, and evidence at the slot's signature there.
    private void EmitGenericVirtualMethodCall(IrCallee.GenericVirtualMethod call, RegisterCallWindow frame, ImmutableArray<IrExpression> arguments)
    {
        if ((uint)call.Template >= (uint)program.Templates.Length)
            throw new NotSupportedException($"A virtual generic call names no template ({call.Template}).");
        var method = program.Templates[call.Template];
        if (method.Kind != IrFunctionKind.Method || method.Owner is not { } owner || method.TypeParameterCount == 0)
            throw new NotSupportedException($"'{method.Name}' is not a method with type parameters of its own.");
        var declaring = program.Classes[owner];
        if ((uint)call.Slot >= (uint)declaring.GenericSlots.Length || declaring.GenericSlots[call.Slot] != call.Template)
            throw new NotSupportedException($"Generic slot {call.Slot} of '{declaring.Name}' is not introduced by '{method.Name}'.");
        if (arguments.Length != method.ArgumentCount)
            throw new NotSupportedException($"Method '{method.Name}' takes {method.ArgumentCount} arguments with its receiver.");
        var request = context.CallableRequest(call.Template, call.TypeArguments);
        var classArity = context.ClassArity(method);
        var classArguments = call.TypeArguments[..classArity];
        var receiver = declaring.TypeParameterCount == 0
            ? context.ClassReference(owner)
            : context.ConstructedReceiver(owner, classArguments);
        var signature = context.SubstituteAll(context.Signature(method),
            [.. classArguments.Select(context.TypeArgument)], [.. call.TypeArguments[classArity..].Select(context.TypeArgument)]);
        TypeTable.Intern(context.Builder, signature);
        // RMOD-TEMPLATE-006(2): the flagged call owns one VirtualTemplate patch.
        var instruction = code.EmitCallVirtualWindow(frame, (uint)call.Slot, generic: true);
        virtualTemplateCalls.Add((instruction, request));
        genericVirtualCalls.Add((instruction, receiver, call.Slot, signature));
    }

    private Register EmitInheritedGetField(IrExpression.GetField getField)
    {
        var classIndex = getField.Target.Type.Class;
        var slot = context.GenericFieldSlot(classIndex, getField.Field);
        var declared = context.DeclaredField(classIndex, getField.Field).Type;
        var target = Value(getField.Target);
        var value = Acquire(getField.Type);
        if (declared.Kind == IrTypeKind.ClassTypeParameter)
            code.EmitLoadFieldWide(value, target, slot);
        else if (declared.IsWide)
            code.EmitLoadField64(value, target, slot);
        else
            code.EmitLoadField(value, target, slot);
        Release(target);
        return value;
    }

    private void EmitInheritedSetField(IrStatement.SetField setField)
    {
        var classIndex = setField.Target.Type.Class;
        var target = Value(setField.Target);
        var value = Value(setField.Value);
        StoreGenericField(target, program.Classes[classIndex], classIndex, setField.Field, value);
        Release(value);
        Release(target);
    }
}
