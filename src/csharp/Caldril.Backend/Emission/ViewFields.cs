using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.Backend.Emission;

internal sealed partial class ModuleEmitterContext
{
    private Dictionary<string, List<(int Class, IrConformance Entry)>>? viewLayouts;
    private HashSet<int>? extendedClasses;
    private bool externalViews;
    private readonly HashSet<string> linkedViews = [];

    // spec: VM-LOAD-016(1). Group by the runtime identity, including
    // other declarations of the same view. Only a leaf can be tested
    // without also admitting a subclass with an overriding getter.
    private void IndexViewLayouts()
    {
        viewLayouts = [];
        extendedClasses = [];
        externalViews = program.Exports != null;
        foreach (var reference in program.References)
        {
            if (!reference.Image.References.IsEmpty) externalViews = true;
            foreach (var shape in reference.Image.Types.OfType<ModuleTypeIdentity.Shape>())
                linkedViews.Add(shape.RuntimeForm());
        }
        for (int i = 0; i < program.Classes.Length; ++i)
        {
            var layout = program.Classes[i];
            if (layout.Base is { } parent) extendedClasses.Add(parent);
            if (!layout.Implementations.IsEmpty) externalViews = true;
            foreach (var entry in layout.Conformances)
            {
                var key = ShapeInterface(entry.Shape).RuntimeForm();
                if (!viewLayouts.TryGetValue(key, out var group)) viewLayouts.Add(key, group = []);
                group.Add((i, entry));
            }
        }
    }

    public List<(int Class, ushort Slot, IrType Storage)>? ViewFields(int shape, IrShapeSlot slot, out bool closed)
    {
        if (viewLayouts == null) IndexViewLayouts();
        var key = ShapeInterface(shape).RuntimeForm();
        closed = !externalViews && !linkedViews.Contains(key);
        if (!viewLayouts!.TryGetValue(key, out var layouts) || layouts.Count > 3)
            return null;
        List<(int, ushort, IrType)> fields = [];
        foreach (var (id, entry) in layouts)
        {
            if (extendedClasses!.Contains(id) || program.Classes[id].ImportedDefinition != null ||
                IsGenericClass(id) || HasGenericAncestor(id) || slot.Index >= entry.Slots.Length ||
                (uint)entry.Slots[slot.Index] >= (uint)program.Functions.Length ||
                program.Functions[entry.Slots[slot.Index]] is not
                {
                    Kind: IrFunctionKind.Method, Owner: var owner, ParameterCount: 0, ImportedMember: null,
                    Body: [IrStatement.Return { Value: { } result }],
                } || owner is not { } holder || !DerivesFrom(id, holder) || result.Type != slot.Result)
                return null;
            // A base's reader serves its subclasses, which keep the field in its place.
            // spec: VM-VAL-008(3). A reference can be returned through
            // object without boxing. Keep the precise field register
            // until the widening move the getter would have made.
            if (result is IrExpression.Inject { Carrier.Kind: IrTypeKind.Object, Value.Type.IsReference: true } inject)
                result = inject.Value;
            if (result is not IrExpression.GetField { Target: IrExpression.Local { Source.Index: 0 } } read ||
                read.Target.Type != IrType.Of(holder)) return null;
            fields.Add((id, FieldSlot(id, read.Field), read.Type));
        }
        return fields;
    }
}

internal sealed partial class FunctionEmitter
{
    // spec: VM-EXEC-015. The cast checks and unwraps the receiver.
    // An unknown layout in an open program still uses the original
    // interface slot. Never cache the object or the value of its field.
    private Register ReadViewField(IrExpression target, int shape, IrShapeSlot slot,
        List<(int Class, ushort Slot, IrType Storage)> layouts, bool closed)
    {
        var receiver = Value(target);
        var result = Acquire(slot.Result);
        var end = code.CreateLabel();
        for (int i = 0; i < layouts.Count; ++i)
        {
            var (id, field, storage) = layouts[i];
            var witness = context.ClassReference(id);
            var last = closed && i == layouts.Count - 1;
            var next = last ? end : code.CreateLabel();
            if (!last)
            {
                var holds = RuntimeTest(witness, receiver);
                code.EmitBranchFalse(holds, next);
                Release(holds);
            }
            var instance = CheckedCast(new IrExpression.Narrow(target, IrType.Of(id)), witness, receiver);
            var value = storage == slot.Result ? result : Acquire(storage);
            if (storage.IsWide) code.EmitLoadField64(value, instance, field);
            else code.EmitLoadField(value, instance, field);
            if (storage != slot.Result)
            {
                code.EmitMove(result, value);
                Release(value);
            }
            Release(instance);
            if (last) break;
            code.EmitBranch(end);
            code.MarkLabel(next);
        }
        if (!closed)
        {
            callWindows.Add(new((int)receiver.Value, 1));
            var frame = new RegisterCallWindow(receiver, result);
            interfaceCalls.Add((code.EmitCallInterfaceWindow(frame, (uint)slot.Index, rawReceiver: true), shape, slot));
        }
        code.MarkLabel(end);
        Release(receiver);
        return result;
    }
}
