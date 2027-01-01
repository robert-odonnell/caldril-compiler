using Caldril.Backend.Ir;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-LINK-005(10), TS-JSON-001(55). Imported layouts
        // cannot acquire local witnesses. A subclass with its own
        // witness keeps that entry, including its additional fields.
        private void BuiltinKeys(KeyAction action, IrExpression source, IrExpression? key, IrType shape)
        {
            var names = owner.RequestedKeys(action);
            if (owner.stepType is { } step)
            {
                // spec: TS-ITERATION-007(14). The public order differs
                // from the order of the fields in the runtime class.
                var isStep = new IrExpression.InstanceOf(source, step.Index);
                if (key == null)
                    body.Add(IrCode.If(isStep, Return(ArrayOf(IrType.String, Text("value"), Text("done")))));
                else Fields(step.Index, isStep);
            }
            if (key == null) return;
            if (!owner.errors.ContainsKey("Error")) return;
            foreach (var kind in new[] { "SuppressedError", "AggregateError", "Error" })
                if (owner.errors.TryGetValue(kind, out var error))
                    Fields(error, And(new IrExpression.InstanceOf(source, error), Not(new IrExpression.HasType(source, shape))));

            void Fields(int id, IrExpression test)
            {
                var target = new IrExpression.Narrow(source, IrType.Of(id));
                var layout = owner.classes[id].Fields;
                var read = action == KeyAction.Read;
                var has = action == KeyAction.Has;
                List<IrStatement> cases = [];
                for (int i = 0; i < layout.Length; ++i)
                {
                    var field = layout[i];
                    var flag = field.AssignedFlag;
                    IrExpression present = flag is { } index ? new IrExpression.GetField(target, index, IrType.Boolean) : True;
                    var value = Fit(new IrExpression.GetField(target, i, field.Type), Any);
                    if (names == null || names.Contains(field.Name))
                        cases.Add(IrCode.If(Eq(key!, Text(field.Name)),
                            Return(read ? Cond(present, value, new IrExpression.Null(Any)) : present)));
                    if (flag != null) ++i;
                }
                if (owner.ErrorInstance(id) && (names == null || names.Contains("stack")))
                    cases.Add(IrCode.If(Eq(key!, Text("stack")), Return(read ? Fit(StackText(target), Any) : True)));
                cases.Add(Return(read ? new IrExpression.Null(Any) : has ? PrototypeKey(key!, names) : False));
                body.Add(IrCode.If(test, [.. cases]));
            }
        }
    }
}
