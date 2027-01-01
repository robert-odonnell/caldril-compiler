using Caldril.Backend.Ir;
using Caldril.Bytecode;

namespace Caldril.Backend.Emission;

// Records and enums (Ir/Records.cs): InitializeObject evaluates every value first, in order, then
// allocates the instance (NEW_OBJ of its exact class) and stores each value into its field's slot,
// so the instance is never seen with some of its fields written.
internal sealed partial class FunctionEmitter
{
    private Register EmitInitializeObject(IrExpression.InitializeObject initialize)
    {
        var values = initialize.Values.Select(value => Value(value.Value)).ToArray();
        var instance = NewObject(initialize.Type, context.ClassReference(initialize.Class));
        for (var index = 0; index < values.Length; index++)
        {
            var slot = context.FieldSlot(initialize.Class, initialize.Values[index].Field);
            if (initialize.Values[index].Value.Type.IsWide)
                code.EmitStoreField64(instance, slot, values[index]);
            else
                code.EmitStoreField(instance, slot, values[index]);
        }
        for (var index = values.Length - 1; index >= 0; index--)
            Release(values[index]);
        return instance;
    }

    private static int WidestInitializeObject(IrExpression.InitializeObject initialize) =>
        initialize.Values.Select(value => WidestCall(value.Value)).DefaultIfEmpty(0).Max();
}
