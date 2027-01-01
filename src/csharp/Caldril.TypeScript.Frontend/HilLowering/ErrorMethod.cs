using Caldril.Backend.Ir;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-FUNCTION-009(13). Error.prototype.toString is one
        // function. A detached read succeeds. Calling it without an
        // object throws inside the caller's try.
        private IrExpression.GetField ErrorMethod()
        {
            const string name = "Error.prototype.toString";
            if (owner.globalConversions.TryGetValue(name, out var slot))
                return new(State, slot, owner.fields[slot].Type);

            var env = owner.classes.Count;
            var id = owner.Reserve();
            owner.classes.Add(new(name, null, [], [], ClosureBody: id));
            var self = new IrLocal(0, "this", IrType.Of(env));
            owner.functions[id] = new(name, IrFunctionKind.Closure, env, 0, [self], IrType.String,
                [owner.TypeError(Text("Expected an object"))]);
            var signature = owner.Signature([], IrType.String);
            slot = owner.LibrarySlot(name, new IrExpression.Closure(env, [], signature.Index));
            var worker = new FunctionLowering(owner, function) { here = here };
            owner.InstallEntry(env, owner.ReceiverCall().Index, worker.ErrorReceiver(env));
            return new(State, slot, signature);
        }

        private IrFunction ErrorReceiver(int env)
        {
            Local("function", IrType.Of(env));
            var receiver = Get(Local("receiver", Any));
            Local("arguments", Any);
            var obj = Or(Is(receiver, IrTypeOfKind.Object), Is(receiver, IrTypeOfKind.Function));
            body.Add(IrCode.If(Or(new IrExpression.IsNull(receiver), Or(IsSymbol(receiver), Not(obj))),
                owner.TypeError(Text("Expected an object"))));
            IrExpression Part(string key, string fallback)
            {
                var field = Local("field", Any);
                body.Add(Set(field, OpenProperty(KeyAction.Read, receiver, Text(key))));
                var part = Local(key, IrType.String);
                body.Add(Set(part, Cond(Missing(Get(field)), Text(fallback), TextOf(Get(field)))));
                return Get(part);
            }
            var name = Part("name", "Error");
            var message = Part("message", "");
            var text = Cond(Eq(name, Text("")), message, Cond(Eq(message, Text("")), name,
                Concat(Concat(name, Text(": ")), message)));
            body.Add(Return(Fit(text, Any)));
            return new("<>invoke", IrFunctionKind.Method, env, 2, [.. locals], Any, [.. body]);
        }
    }
}
