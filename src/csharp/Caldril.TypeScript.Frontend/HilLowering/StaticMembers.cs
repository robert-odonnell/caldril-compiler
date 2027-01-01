using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-CLASSVALUE-006(2)
    // Writing an inherited data property creates an own property. Until
    // then another assignment on the parent remains visible here.
    private readonly Dictionary<(Class, string), int> inherited = [];

    private int OwnStatic(Class receiver, string name, IrType type)
    {
        if (inherited.TryGetValue((receiver, name), out var known)) return known;
        var at = fields.Count;
        fields.Add(new(receiver.Name + "." + name, type) { AssignedFlag = at + 1 });
        fields.Add(new("<>set" + at, IrType.Boolean));
        return inherited[(receiver, name)] = at;
    }

    private sealed partial class FunctionLowering
    {
        // spec: TS-CLASS-027(12). The inherited getter and setter use
        // the receiver. Only the declaring constructor has the private slot.
        private static bool MissingStaticSlot(Class receiver, Class declared, string name) =>
            receiver != declared && declared.Fields.Exists(f => f.IsStatic && f.IsAccessor && f.Name == name);

        private IrExpression GetStatic(Class receiver, Class declared, string name, int slot, Class? start = null)
        {
            var field = owner.fields[slot];
            if (MissingStaticSlot(receiver, declared, name))
            {
                body.Add(owner.TypeError(Text("Invalid accessor receiver")));
                return FieldRead(State, slot, field, here.ToString());
            }
            var current = start ?? receiver;
            if (current == declared) return FieldRead(State, slot, field, here.ToString());
            var own = owner.OwnStatic(current, name, field.Type);
            return Cond(new IrExpression.GetField(State, own + 1, IrType.Boolean),
                new IrExpression.GetField(State, own, field.Type), GetStatic(owner.Parent(current)!, declared, name, slot));
        }

        private void SetStatic(Class receiver, Class declared, string name, int slot, IrExpression value)
        {
            var field = owner.fields[slot];
            if (MissingStaticSlot(receiver, declared, name))
            {
                body.Add(owner.TypeError(Text("Invalid accessor receiver")));
                return;
            }
            var own = receiver == declared ? slot : owner.OwnStatic(receiver, name, field.Type);
            body.AddRange(FieldWrite(State, own, owner.fields[own], Fit(value, field.Type)));
            RememberStatic(receiver, name, own);
        }

        private IrExpression StaticField(Op op, IrExpression constructor)
        {
            var write = op.Kind is OpKind.Write or OpKind.WriteAccessor;
            var type = write ? Any : TypeOf(op.Result!.Type);
            return Dispatch(constructor, write ? ClassAction.Set : ClassAction.Get, op.Name!,
                write ? [Value(op.Operands[1])] : [], type);
        }

        private static IrExpression? ClassMember(Class c, string name) => name switch
        {
            "name" => Text(c.Called),
            "length" => Num(c.Functions.Find(f => f.Kind == FunctionKind.Constructor)?.Length ?? 0),
            _ => null,
        };

        // spec: TS-CLASSVALUE-006(4)
        private IrExpression StaticCall(Op op, IrExpression[] args, IrExpression? spread) =>
            Dispatch(Value(op.Operands[0]), spread is null ? ClassAction.Call : ClassAction.SpreadCall, op.Name!,
                spread is null ? args : [spread], op.Result is null ? Any : TypeOf(op.Result.Type));

        private IrExpression? StaticOperation(Class receiver, ClassAction action, string name, IrExpression[] args)
        {
            var spread = action == ClassAction.SpreadCall ? Fit(args[0], IrType.ArrayOf(Any)) : null;

            // spec: TS-CLASSVALUE-006(4). A call request is offered to every
            // constructor, including unrelated classes with a data field of
            // the same name. Only a function can supply this entry.
            IrExpression? CallField(IrExpression field)
            {
                if (field.Type.Kind != IrTypeKind.Function) return null;
                var callee = Fit(field, field.Type.NonNull());
                return spread is null ? Apply(callee, args) : SpreadApply(callee, spread);
            }

            for (var c = receiver; c is not null; c = owner.Parent(c))
            {
                if (owner.localStatics.TryGetValue((c, name), out var local))
                {
                    var field = LocalStatic(receiver, c, name, action, local, args);
                    return action is ClassAction.Call or ClassAction.SpreadCall ? CallField(field) : field;
                }
                if (owner.statics.TryGetValue((c, name), out var slot))
                {
                    if (action == ClassAction.Get) return GetStatic(receiver, c, name, slot);
                    if (action is ClassAction.Call or ClassAction.SpreadCall)
                        return CallField(GetStatic(receiver, c, name, slot));
                    SetStatic(receiver, c, name, slot, args[0]);
                    return new IrExpression.Null(Any);
                }
                var kind = action switch
                {
                    ClassAction.Get => FunctionKind.Getter,
                    ClassAction.Set => FunctionKind.Setter,
                    _ => FunctionKind.Method,
                };
                if (c.Functions.Find(f => f.IsStatic && f.Member == name && f.Kind == kind) is { } method)
                {
                    here = method.At;
                    var call = Invoke(method, null, args, through: receiver, spread: spread);
                    if (call.Type != IrType.Void) return call;
                    body.Add(Do(call));
                    return new IrExpression.Null(Any);
                }
                if (action is ClassAction.Get or ClassAction.Set && StaticAccessor(c, name))
                {
                    if (action == ClassAction.Set) body.Add(CannotWrite(name));
                    return new IrExpression.Null(Any);
                }
                if (action == ClassAction.Get &&
                    c.Functions.Find(f => f.IsStatic && f.Member == name && f.Kind == FunctionKind.Method) is { } declared)
                    return Declaration(declared, Any);
            }
            return action == ClassAction.Get ? ClassMember(receiver, name) : null;
        }
    }
}
