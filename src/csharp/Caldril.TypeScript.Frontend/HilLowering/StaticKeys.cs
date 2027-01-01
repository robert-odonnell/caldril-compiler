using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly Dictionary<Operand.MemberKey, int> staticKeys = [];

    private sealed partial class FunctionLowering
    {
        // spec: TS-TOKEN-006(8), TS-TOKEN-006(9)
        // A field definition writes its own slot. A subsequent access
        // compares the key evaluated at the class with the supplied key.
        private void StaticKey(Op op, IrExpression receiver)
        {
            var write = op.Kind == OpKind.WriteAt;
            if (write && op.Operands[1] is Operand.MemberKey stored && owner.staticKeys.TryGetValue(stored, out var slot))
            {
                var field = owner.fields[slot];
                body.AddRange(FieldWrite(State, slot, field, Fit(Value(op.Operands[2]), field.Type)));
                body.AddRange(RememberKey(stored.Class, SavedKey(stored), slot));
                return;
            }
            var key = PropertyKey(Value(op.Operands[1]));
            if (write)
            {
                var assigned = Dispatch(receiver, ClassAction.KeySet, "", [key, Value(op.Operands[2])], IrType.Boolean);
                body.Add(IrCode.If(Not(assigned), new IrStatement.Trap(TrapCode.TypeMismatch, $"{here}: KeyPresent")));
            }
            else Gives(op, Dispatch(receiver, ClassAction.KeyGet, "", [key], Any));
        }

        private void StaticKeyCases(Class receiver, IrExpression key, IrExpression? input)
        {
            for (var c = receiver; c is not null; c = owner.Parent(c))
            {
                foreach (var field in c.Fields.AsEnumerable().Reverse())
                {
                    if (!field.IsStatic || field.Name.StartsWith('#')) continue;
                    // spec: TS-LINK-009(6). A numeric or quoted field
                    // and a computed text key use the same lookup.
                    var computed = field.Key as Operand.MemberKey;
                    int slot;
                    if (computed != null) slot = owner.staticKeys[computed];
                    else if (!owner.statics.TryGetValue((c, field.Name), out slot)) continue;
                    var match = Eq(key, computed != null ? SavedKey(computed) : Fit(KeyName(field.Name), Any));
                    var name = computed == null ? field.Name : owner.fields[slot].Name;
                    if (field.IsAccessor && receiver != c)
                    {
                        body.Add(IrCode.If(match, owner.TypeError(Text("Invalid accessor receiver"))));
                        continue;
                    }
                    if (input == null)
                        body.Add(IrCode.If(match, Return(Fit(GetStatic(receiver, c, name, slot), Any))));
                    else
                    {
                        var own = receiver == c ? slot : owner.OwnStatic(receiver, name, owner.fields[slot].Type);
                        var destination = owner.fields[own];
                        body.Add(IrCode.If(match, [.. FieldWrite(State, own, destination, Fit(input, destination.Type)),
                            .. RememberKey(receiver, key, own), Return(Fit(True, Any))]));
                    }
                }
                foreach (var method in c.Functions.AsEnumerable().Reverse())
                {
                    if (!method.IsStatic || method.Key is not Operand.MemberKey declared) continue;
                    var match = Eq(key, SavedKey(declared));
                    if (input != null)
                    {
                        if (method.Kind == FunctionKind.Setter)
                            body.Add(IrCode.If(match, Do(Invoke(method, null, [input], through: receiver)), Return(Fit(True, Any))));
                    }
                    else if (method.Kind == FunctionKind.Getter)
                        body.Add(IrCode.If(match, Return(Fit(Invoke(method, null, [], through: receiver), Any))));
                    else if (method.Kind == FunctionKind.Method)
                        body.Add(IrCode.If(match, Return(Declaration(method, Any))));
                }
            }
        }
    }
}
