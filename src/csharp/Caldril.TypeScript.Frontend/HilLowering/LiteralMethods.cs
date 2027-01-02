using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-CLASS-028(5), TS-FUNCTION-009(13)
    // A literal keeps the method value. Copying it to another object
    // changes the receiver of a call, without changing its captures.
    private int? receiverCall;
    private bool? hasLiteralMethods;

    private bool HasLiteralMethods => hasLiteralMethods ??= program.Functions.Any(NeedsReceiver) ||
        AllOps.Any(pair => pair.Op is { Kind: OpKind.Global, Name: { } name } && PromiseStatic(name));

    private static bool NeedsReceiver(Function f) => f.Class is null &&
        (f.Kind is FunctionKind.Getter or FunctionKind.Setter || f.Kind is FunctionKind.Function or FunctionKind.Method &&
        f.UsesReceiver());

    private IrType ReceiverCall()
    {
        if (receiverCall is { } known) return IrType.ShapeOf(known);
        var view = DispatchView("<>invoke", 2, true);
        receiverCall = view.Index;
        return view;
    }

    private sealed partial class FunctionLowering
    {
        private IrLocal? receiverArgument;

        // The ordinary closure entry and the member entry call the same
        // body. Only the latter supplies a receiver.
        private IrFunction LiteralMethod(Environment env)
        {
            var shape = owner.ReceiverCall();
            var code = new FunctionLowering(owner, function) { environment = env };
            var method = owner.Reserve();
            owner.functions[method] = code.Lower(withReceiver: true);
            var slot = owner.Reserve();
            var entry = new FunctionLowering(owner, function) { here = function.At };
            owner.functions[slot] = entry.MemberEntry(env, method);
            owner.AttachEntry(env.Index, shape.Index, slot);
            var closure = Get(Local("function", IrType.Of(env.Index)));
            // spec: TS-PATTERN-006(36). The closure exposes the
            // tuple positions. Only its body packs the rest array.
            var inputs = owner.signatures[env.Signature.Index].Parameters;
            var hasRest = owner.rest.Contains(env.Signature.Index);
            var args = inputs.Select((t, i) => Get(hasRest && i == inputs.Length - 1 ? Pack(t.NonNull(), "argument") : Local("argument", t))).ToArray();
            var result = owner.Result(function);
            var call = IrCode.Call(method, result, [closure, new IrExpression.Null(Any), .. args]);
            return new(function.Name, IrFunctionKind.Closure, env.Index, args.Length, [.. locals], result,
                result == IrType.Void ? [.. body, Do(call), new IrStatement.Return(null)] : [.. body, Return(call)]);
        }

        internal IrFunction MemberEntry(Environment env, int method, bool passReceiver = true)
        {
            var closure = Get(Local("function", IrType.Of(env.Index)));
            var receiver = Get(Local("receiver", Any));
            var pack = Get(Local("arguments", Any));
            // spec: TS-PATTERN-012(29). A listener unpacks its
            // arguments inside the closure, just once.
            var supplied = Fit(pack, IrType.ArrayOf(Any));
            IrExpression[] args = owner.listenerPrefix.TryGetValue(function, out var prefix) && prefix == 0 ? [supplied] :
                Unpack(supplied, owner.signatures[env.Signature.Index].Parameters.ToArray(), owner.rest.Contains(env.Signature.Index));
            var call = IrCode.Call(method, owner.Result(function),
                passReceiver ? [closure, receiver, .. args] : [closure, .. args]);
            body.Add(Return(BoxResult(call)));
            return new("<>invoke", IrFunctionKind.Method, env.Index, 2, [.. locals], Any, [.. body]);
        }

        private IrExpression BoxResult(IrExpression value) => value.Type == IrType.Void ?
            new IrExpression.Sequence([Do(value)], new IrExpression.Null(Any)) : Fit(value, Any);

        private IrExpression WithReceiver(IrExpression receiver, IrExpression callee, IrExpression[] args, IrExpression? spread = null)
        {
            // spec: TS-CLASS-028(6). A held property can be a class
            // method even in a program without any literal methods.
            if (!owner.HasLiteralMethods && owner.byName.Count == 0)
                return spread is null ? Apply(callee, args) : SpreadApply(callee, spread);
            var held = Local("called", callee.Type);
            body.Add(Set(held, callee));
            var ordinary = spread is null ? Apply(Get(held), args) : SpreadApply(Get(held), spread);
            return MemberCall(receiver, Fit(Get(held), Any), args, ordinary, spread);
        }

        private IrExpression CallMember(IrExpression receiver, string name, IrExpression[] args, IrType? propertyType = null)
        {
            var member = owner.views[receiver.Type.Index].Member(name) ??
                throw new NotYetException("a call without a member in the view");
            // spec: TS-FUNCTION-007(29). A view describes the declared
            // parameters. Pass the positions supplied at this call.
            var called = member.Kind == IrShapeMemberKind.Method && member.Parameters.Length != args.Length
                ? owner.Project(Fit(receiver, Any), owner.UnionCall(name, args.Length), here) : receiver;
            var ordinary = Through(called, name, args);
            // A local method witness
            // calls the current field with its real receiver and packing.
            // A separate fixed-signature read could reject a rest method.
            if (!owner.HasLiteralMethods || propertyType == null &&
                member.Kind == IrShapeMemberKind.Method) return ordinary;
            // spec: TS-PATTERN-006(20). A function property already
            // describes the rest slot. Only a method needs a signature.
            var signature = propertyType is { Kind: IrTypeKind.Function } known ? known :
                owner.Signature(member.DeclaredParameters, member.Declared ?? member.Type);
            var property = owner.MethodProperty(name, signature);
            var instance = Fit(receiver, Any);
            var source = owner.Project(instance, property, here);
            var held = Local("called", Any);
            // spec: CMP-HIL-011(2), CMP-HIL-012(4). A verified method
            // slot need not publish a separate function-valued property.
            // Probe that optional entry only for receiver-aware dispatch.
            IrExpression read = new IrExpression.ShapeGet(source, name, Any);
            if (member.Kind == IrShapeMemberKind.Method)
                read = Cond(new IrExpression.HasType(instance, property), read, new IrExpression.Null(Any));
            body.Add(Set(held, read));
            return MemberCall(receiver, Get(held), args, ordinary, null);
        }

        private IrExpression MemberCall(IrExpression receiver, IrExpression value, IrExpression[] args,
            IrExpression ordinary, IrExpression? spread)
        {
            var shape = owner.ReceiverCall();
            var pack = spread ?? ArrayOf(Any, [.. args.Select(v => Fit(v, Any))]);
            var call = new IrExpression.ShapeCall(new IrExpression.Narrow(value, shape), "<>invoke",
                [Fit(receiver, Any), Fit(pack, Any)], Any);
            // spec: TS-CLASS-028(6). Keep the ordinary result in its
            // declared storage. Only the receiver call needs unboxing.
            var method = new IrExpression.HasType(value, shape);
            if (ordinary.Type == IrType.Number || ordinary.Type == IrType.Boolean || ordinary.Type == IrType.String)
                return Cond(method, Fit(call, ordinary.Type), ordinary);
            var result = Cond(method, call, BoxResult(ordinary));
            return ordinary.Type == IrType.Void ? result : Fit(result, ordinary.Type);
        }
    }
}
