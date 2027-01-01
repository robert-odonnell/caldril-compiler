using Caldril.Hil;
using Caldril.Shapes;
using Operand = Caldril.Hil.Operand;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // A function returning undefined and one returning void have the
    // same shape. Keep the actual result when calling a returned closure.
    private readonly HashSet<Function> returnedCallbacks = [];

    private void ReturnedCallback(Function factory, Function callback)
    {
        // spec: VM-VER-017(3). A returned listener may be passed on
        // through an erased input. Project its receiver in the body,
        // keeping one closure and one checked entry for every caller.
        if (!factory.IsAsync && !factory.IsGenerator && !callback.IsGenerator &&
            callback.Parameters is [{ IsRest: false, Changes: false } parameter] &&
            !Defaults(parameter) && !DefaultInput(parameter) &&
            factory.Result.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Callable { Rest: false, Parameters: [var input] } call] &&
            call.Result != Ty.Undefined && input.Arms.ToArray() is [View { ClassName: null, Tail.Kind: TailKind.Open }] &&
            StepsOf(factory).Where(op => op.Kind == OpKind.Return).ToArray() is [{ Operands: [Operand.Code] }])
        {
            checkedInputs.Add(parameter);
            callbackResults[factory] = new Hil.HilShapes.Callable([Ty.Unknown], call.Result, false);
            returnedCallbacks.Add(factory);
            return;
        }
        if (factory.IsAsync || factory.IsGenerator || factory.Class != null ||
            callback.IsAsync || callback.IsGenerator || !callback.Result.Only(Kinds.Undefined) ||
            callbackResults.ContainsKey(factory) ||
            factory.Result.Shape?.Value.Arms.ToArray() is not [Hil.HilShapes.Callable signature] ||
            signature.Result != Ty.Undefined ||
            StepsOf(factory).Where(op => op.Kind == OpKind.Return).ToArray() is not
                [{ Operands: [Operand.Code] }]) return;
        undefinedResults.Add(callback);
        callbackResults[factory] = new Hil.HilShapes.Callable(signature.Parameters, Ty.Unknown, signature.Rest);
        returnedCallbacks.Add(factory);
    }
}
