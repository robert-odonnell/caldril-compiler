using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly Dictionary<(string Name, int Count), IrType> unionCalls = [];
    private readonly HashSet<int> heldRest = [];

    // spec: TS-OBJECT-001(6), TS-VALUE-011(1). Arguments are evaluated
    // once. Each implementation checks its inputs and boxes its own
    // result, including undefined when the method returns nothing.
    private IrType UnionCall(string name, int count)
    {
        if (unionCalls.TryGetValue((name, count), out var known)) return known;
        // spec: CMP-HIL-007(5). Reserve the same call view in
        // the shared layout before any later signature is allocated.
        var view = DispatchView(name, count, true);
        return unionCalls[(name, count)] = view;
    }

    private sealed partial class FunctionLowering
    {
        // spec: TS-CLASS-028(3). Keep the read even when the method
        // is followed by a call. The absence test uses that very value.
        private readonly HashSet<int> heldMethods = [];

        private Function? Implementation(Operand source, string name)
        {
            if (Resolve(source) is Operand.Made made)
            {
                for (var c = made.Class; c != null; c = owner.Parent(c))
                    if (c.Functions.Find(f => f.IsStatic && f.Member == name && f.Kind == FunctionKind.Method) is { } method)
                        return method;
            }
            else if (source is not Operand.Outside && source.TypeOf.Shape != null &&
                TypeOf(source.TypeOf) is { Kind: IrTypeKind.Class } type && owner.slots.TryGetValue(type.Index, out var slots))
                return slots.Find(f => f.Member == name && f.Kind == FunctionKind.Method);
            return null;
        }

        private bool ReadMethodValue(Op op)
        {
            if (op is not { Kind: OpKind.Read, Name: { } name, Operands: [var source], Result: { } result })
                return false;
            // spec: TS-FUNCTION-009(32). A pattern can ask whether
            // the method exists before requiring a callable value.
            if (op.Relies.HasFlag(Relies.HasObject) && source.TypeOf.Shape?.Value.Arms.OfType<Caldril.Shapes.View>()
                .Any(v => v.Ordered.Any(m => m.Key.Name == name && m.Optional)) == true &&
                owner.StepsOf(function).Any(s => s.Kind == OpKind.Missing && s.Operands.Contains(result)) &&
                TypeOf(result.Type) is { Kind: IrTypeKind.Function } wanted)
            {
                var instance = Fit(Receiver(source), Any);
                var shape = owner.MethodProperty(name, wanted.NonNull());
                var observed = new IrExpression.ShapeGet(owner.Project(instance, shape, here), name, Any);
                Gives(op, Cond(new IrExpression.HasType(instance, shape), observed, new IrExpression.Null(Any)), keepStorage: true);
                return true;
            }
            // spec: TS-GENERIC-006(3). An erased tuple result can
            // be backed by scalar slots. Check the list when the
            // result is used instead of demanding boxed storage here.
            if (op.Relies.HasFlag(Relies.HasObject) && result.Type.Shape != null &&
                TypeOf(result.Type) is { Kind: IrTypeKind.Function, IsNullable: false } fn &&
                owner.signatures[fn.Index] is { Result: { IsArray: true } list } signatureOf &&
                list.ElementType() == Any &&
                owner.StepsOf(function).Where(s => s.Uses.Contains(result)).ToArray() is
                    [{ Kind: OpKind.Store, Variable: { } local }] && DirectCalls(local) &&
                MethodValue(op, owner.Signature(signatureOf.Parameters, Any, owner.rest.Contains(fn.Index))) is { } reader)
            {
                localValues.Add(result);
                Gives(op, reader, keepStorage: true);
                return true;
            }
            if (op.Detail != "method" && !op.Relies.HasFlag(Relies.HasObject) &&
                result.Type.Shape?.Value.Arms.ToArray() is not [Hil.HilShapes.Callable]) return false;
            if (RequestReceiver(op) is { } responder && MethodValue(op, TypeOf(result.Type)) is { } answer)
            {
                Gives(op, Worker("<>response", [IrType.String], IrType.String, [responder, answer],
                    (code, held, args) => code.WithReceiver(held[0], held[1], args)), keepStorage: true);
                return true;
            }
            // spec: TS-FUNCTION-009(22). A callback can see positions
            // beyond the selected overload. Keep the implementation arity.
            if (!methods.Contains(result.Id) && result.Type.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Callable signature] &&
                Implementation(source, name) is { } implementation && implementation.Parameters.Count > signature.Parameters.Length &&
                MethodValue(op, owner.FunctionType(implementation)) is { } callback)
            {
                Gives(op, callback, keepStorage: true);
                return true;
            }
            if (op.Detail != "method") return false;
            // spec: TS-FUNCTION-009(23). Identity and typeof also
            // observe the same prototype function as an alias does.
            if (!methods.Contains(result.Id) && !op.Relies.HasFlag(Relies.HasObject) &&
                result.Type.Shape?.Value.Arms.OfType<Hil.HilShapes.Callable>().Any() == true &&
                PrototypeMethod(op, TypeOf(result.Type)) is { } prototype)
            {
                Gives(op, prototype);
                return true;
            }
            if (source.TypeOf.Shape is null || source is Operand.Outside) return false;
            var type = TypeOf(source.TypeOf).NonNull();
            if (type.IsShape && owner.views[type.Index].Member(name) is
                { Kind: IrShapeMemberKind.Property, Declared.Kind: IrTypeKind.Function } property)
            {
                // spec: TS-STATIC-010(6). A local literal still has
                // its actual field type. Keep it through the read.
                if (LocalRead(op) && methods.Contains(result.Id))
                {
                    Member(op);
                    heldMethods.Add(result.Id);
                    return true;
                }
                // An immediate call keeps the
                // rest convention of the function in the actual field.
                if (!property.IsOptional && property.Declared is { IsNullable: false } declared &&
                    owner.rest.Contains(declared.Index) && MethodRead(op)) return true;
                var receiver = Receiver(source);
                var read = new IrExpression.ShapeGet(Fit(receiver, type), name, property.Type);
                Gives(op, read, keepStorage: true);
                heldMethods.Add(result.Id);
                return true;
            }
            if (!methods.Contains(result.Id) && result.Type.Shape?.Value == Caldril.Shapes.Ty.Function &&
                type.Kind == IrTypeKind.Class && owner.slots.TryGetValue(type.Index, out var slots) &&
                slots.Find(m => m.Member == name && m.Kind == FunctionKind.Method) is { } method &&
                MethodValue(op, owner.FunctionType(method)) is { } value)
            {
                // spec: TS-FUNCTION-009(20). The implementation accepts
                // the calls of all the overloads.
                Gives(op, value, keepStorage: true);
                return true;
            }
            return false;
        }

        // spec: CMP-HIL-012(4)
        private bool CallHeld(Op op)
        {
            if (op.Target is not Target.Through || op.Held is not Operand.Temp held ||
                !heldMethods.Contains(held.Id) || op.Operands is not [var source]) return false;
            var receiver = Receiver(source);
            var value = results[held.Id];
            var spread = SpreadArguments(op);
            var args = spread == null ? Arguments(op) : [];
            if (optionalMethods.Contains(held.Id))
            {
                var fail = new IrExpression.Trap(Any, Caldril.Bytecode.TrapCode.TypeMismatch, $"{here}: expected a method");
                Gives(op, MemberCall(receiver, value, args, fail, spread));
                return true;
            }
            // spec: TS-FUNCTION-007(29), TS-CLASS-028(3). An argument
            // may replace the field. Only the saved closure knows whether
            // its last array is a rest parameter.
            if (value.Type.Kind == IrTypeKind.Object && TypeOf(held.Type) is { Kind: IrTypeKind.Function } type &&
                owner.rest.Contains(type.Index))
            {
                owner.heldRest.Add(type.Index);
                var fail = new IrExpression.Trap(Any, Caldril.Bytecode.TrapCode.TypeMismatch, $"{here}: expected a rest function");
                var call = MemberCall(receiver, value, args, fail, spread);
                Gives(op, Cond(Is(value, IrTypeOfKind.Function), call, fail));
                return true;
            }
            var callee = value.Type.Kind == IrTypeKind.Function ? Receiver(held) : Fit(value, TypeOf(held.Type).NonNull());
            var ordinary = spread == null ? Apply(callee, args) : SpreadApply(callee, spread);
            Gives(op, MemberCall(receiver, Fit(value, Any), args, ordinary, spread));
            return true;
        }

        // spec: TS-CLASS-028(6). A detached call still has no this.
        // A call through an object supplies this to the original method.
        private void AddReceiverEntry(int env)
        {
            here = function.At;
            Local("function", IrType.Of(env));
            var receiver = Get(Local("receiver", Any));
            var pack = Get(Local("arguments", Any));
            var call = Invoke(function, receiver, [], spread: Fit(pack, IrType.ArrayOf(Any)));
            body.Add(Return(BoxResult(call)));
            var entry = new IrFunction("<>invoke", IrFunctionKind.Method, env, 2, [.. locals], Any, [.. body]);
            owner.InstallEntry(env, owner.ReceiverCall().Index, entry);
        }
    }
}
