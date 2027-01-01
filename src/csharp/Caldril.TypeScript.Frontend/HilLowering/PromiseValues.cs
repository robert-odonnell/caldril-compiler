using Caldril.Backend.Ir;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private static bool PromiseStatic(string name) =>
        name is "Promise.reject" or "Promise.resolve" or "Promise.all" or "Promise.allSettled" or "Promise.any" or "Promise.race";

    private sealed partial class FunctionLowering
    {
        private IrExpression Reject(IrType task, IrExpression reason)
        {
            var worker = new FunctionLowering(owner, function) { here = here };
            worker.ThrowValue(Get(worker.Local("reason", reason.Type)));
            return worker.Helper("Promise.reject", task, [reason], false);
        }

        // spec: TS-FUNCTION-009(13), TS-LIBRARY-012(2). Direct calls
        // have Promise as their receiver. Reading the function does not
        // bind it. A detached call fails before making a task or reading
        // the iterable. Keep one identity across contextual signatures.
        private IrExpression.GetField PromiseMethod(string name)
        {
            if (owner.globalConversions.TryGetValue(name, out var known))
                return new(State, known, owner.fields[known].Type);

            var env = owner.classes.Count;
            var code = owner.Reserve();
            owner.classes.Add(new("<>" + name, null, [], [], ClosureBody: code));
            var self = new IrLocal(0, "this", IrType.Of(env));
            var missing = name == "Promise.reject" ? "Value is not a constructor" : "Expected an object";
            owner.functions[code] = new("<>" + name, IrFunctionKind.Closure, env, 1,
                [self, new IrLocal(1, "value", Any)], IrType.Object, [owner.TypeError(Text(missing))]);

            // A call through a record supplies that record as the receiver.
            // It is an object, but it cannot construct the result promise.
            owner.InstallEntry(env, owner.ReceiverCall().Index, new("<>invoke", IrFunctionKind.Method, env, 2,
                [self, new IrLocal(1, "receiver", Any), new IrLocal(2, "arguments", Any)], Any,
                [owner.TypeError(Text("Value is not a constructor"))]));
            var signature = owner.Signature([Any], IrType.Object);
            var slot = owner.LibrarySlot(name, new IrExpression.Closure(env, [], signature.Index));
            return new(State, slot, signature);
        }
    }
}
