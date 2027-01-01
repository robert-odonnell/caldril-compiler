using Caldril.Backend.Ir;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private int? jsonContext;

    private sealed partial class FunctionLowering
    {
        // spec: TS-JSON-001(46). The runtime owns traversal. Only the
        // caller knows the callback's signature and receiver convention.
        private IrExpression.Closure JsonVisitor(IrExpression callback, bool revive)
        {
            var worker = new FunctionLowering(owner, function) { here = here };
            var id = owner.Reserve();
            var env = owner.classes.Count;
            owner.classes.Add(new($"<>visit{id}", null, [new("callback", callback.Type)], [], ClosureBody: id));
            var signature = owner.Signature([Any, IrType.String, Any, IrType.String.OrNull(), IrType.Boolean], Any);
            owner.functions[id] = worker.VisitJson(env, callback.Type, revive);
            return new(env, [callback], signature.Index);
        }

        private IrFunction VisitJson(int env, IrType type, bool revive)
        {
            var self = Get(Local("this", IrType.Of(env)));
            var holder = Get(Local("holder", Any));
            var key = Get(Local("key", IrType.String));
            var value = Get(Local("value", Any));
            var source = Get(Local("source", IrType.String.OrNull()));
            var root = Get(Local("root", IrType.Boolean));
            var callback = new IrExpression.GetField(self, 0, type);
            IrExpression[] args = revive ? [key, value, JsonContext(source)] : [key, value];
            IrExpression call;
            if (type.Kind == IrTypeKind.Function)
                call = WithReceiver(holder, callback, args);
            else
            {
                var signature = owner.Signature([IrType.String, Any], Any);
                call = MemberCall(holder, callback, args, Apply(new IrExpression.Narrow(callback, signature), args), null);
            }
            var result = Local("replacement", Any);
            body.Add(Set(result, BoxResult(call)));
            if (revive)
            {
                // Write through the very object passed as this. An array
                // keeps its length when the reviver drops an element.
                body.Add(IrCode.If(root, Return(Get(result))));
                var table = owner.library.MapOf(IrType.String, Any);
                var map = new IrExpression.Narrow(holder, table.Type);
                var array = new IrExpression.Narrow(holder, IrType.ArrayOf(Any));
                var index = owner.library.ParseFloat(key, true);
                body.Add(new IrStatement.If(Intrinsic(IntrinsicId.IsArray, IrType.Boolean, holder),
                    [Store(array, index, Get(result)),
                     IrCode.If(Missing(Get(result)), MarkHole(holder, index))],
                    [new IrStatement.If(Missing(Get(result)),
                        [Do(owner.library.CollectionDelete(table, map, key))],
                        [Do(owner.library.MapSet(table, map, key, Get(result)))])]));
            }
            body.Add(Return(Get(result)));
            return new($"<>visit{env}", IrFunctionKind.Closure, env, 5, [.. locals], Any, [.. body]);
        }

        // Each invocation gets its own context. A compound or changed
        // value has no source property, even under Object.keys.
        private IrExpression.InitializeObject JsonContext(IrExpression source)
        {
            if (owner.jsonContext == null)
            {
                owner.jsonContext = owner.classes.Count;
                owner.literals.Add(owner.classes.Count);
                owner.classes.Add(new IrClass("<>context", null,
                    [new("source", Any) { AssignedFlag = 1 }, new("<>present1", IrType.Boolean)], []) { IsLiteral = true });
            }
            return new(owner.jsonContext.Value, [new(0, Fit(source, Any)), new(1, Not(new IrExpression.IsNull(source)))]);
        }

        private IrExpression ParseAlias(IrExpression value, IrExpression reviver)
        {
            var callback = reviver.Type.Kind == IrTypeKind.Function ? Fit(reviver, reviver.Type.NonNull()) : Fit(reviver, Any);
            var visit = JsonVisitor(callback, true);
            var read = owner.RuntimeCall("json.ts", "parseRevived", Any, [TextOf(value), visit]);
            return Cond(Is(Fit(reviver, Any), IrTypeOfKind.Function), read, Json("JSON.parse", [value]));
        }
    }
}
