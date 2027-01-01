using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: CMP-HIL-017(4). The two
        // modules have separate symbol slots. Only the private bind
        // operation uses numeric selectors. Resolve them in the object's
        // module, then compare real keys by identity, never by description.
        private static readonly string[] ProtocolSymbols =
            ["Symbol.iterator", "Symbol.asyncIterator", "Symbol.dispose", "Symbol.asyncDispose"];

        private IrExpression BindSymbol(IrExpression source, string name)
        {
            var index = Array.IndexOf(ProtocolSymbols, name);
            if (index < 0) throw new NotYetException(name);
            return DispatchKey(KeyAction.Bind, source, WellKnown(name), null, selector: Num(index));
        }

        // spec: TS-TOKEN-006(13). Look up the symbol on the actual
        // object, even if a narrower view leaves the method out.
        internal IrFunction BindProtocol(int index, IrShape view, Place site, bool send)
        {
            here = site;
            var source = Get(Local("this", IrType.Of(index)));
            var selector = Get(Local("key", Any));
            IrLocal? resolved = null;
            IrExpression Matches(IrExpression name)
            {
                if (send || name.Type == IrType.String) return Eq(selector, Fit(name, Any));
                if (resolved == null)
                {
                    resolved = Local("symbol", Any);
                    IrExpression key = selector;
                    for (int i = 0; i < ProtocolSymbols.Length; i++)
                        key = Cond(Eq(selector, Fit(Num(i), Any)), Fit(WellKnown(ProtocolSymbols[i]), Any), key);
                    body.Add(Set(resolved, key));
                }
                return Eq(Get(resolved), Fit(name, Any));
            }
            var fields = owner.classes[index].Fields;
            for (int i = 0; i < fields.Length; ++i)
            {
                var field = fields[i];
                if (field.Type.Kind != IrTypeKind.Function || FieldKey(source, i, field) is not { } name) continue;
                if (name.Type == IrType.String && !ProtocolName(field.Name)) continue;
                var method = FieldRead(source, i, field, here.ToString());
                var bound = new FunctionLowering(owner, function) { here = here }.BoundCall(source, method, null, null, send ? 1 : 0);
                body.Add(IrCode.If(Matches(name), Return(Fit(bound, Any))));
            }
            if (owner.slots.TryGetValue(index, out var methods))
                // spec: TS-TOKEN-004(10). Computed keys compare at run time.
                // Look on the derived prototype before its ancestors.
                for (var i = methods.Count - 1; i >= 0; --i)
                {
                    var method = methods[i];
                    if (method.Kind is not (FunctionKind.Method or FunctionKind.Getter) || owner.abstractMethods.Contains(method)) continue;
                    if (method.Key is not Operand.MemberKey && !ProtocolName(method.Member)) continue;
                    var name = method.Key is Operand.MemberKey computed ? SavedKey(computed) : KeyName(method.Member!);
                    // spec: CMP-HIL-019(2). GetMethod reads a getter once,
                    // before the resource body, and retains its receiver.
                    if (method.Kind == FunctionKind.Getter)
                    {
                        var value = Invoke(method, source, [], owner.virtualSlots[index][i]);
                        body.Add(IrCode.If(Matches(name), Return(BindCopied(source, BoxResult(value), send))));
                        continue;
                    }
                    var bound = new FunctionLowering(owner, function) { here = here }.BoundCall(source, null, method,
                        owner.virtualSlots[index][i], send ? 1 : 0);
                    body.Add(IrCode.If(Matches(name), Return(Fit(bound, Any))));
                }
            body.Add(Return(new IrExpression.Null(Any)));
            return new(view.DebugName, IrFunctionKind.Method, index, 1, [.. locals], Any, [.. body]);
        }

        private static bool ProtocolName(string? name) => name is "[Symbol.dispose]" or "[Symbol.asyncDispose]" or
            "[Symbol.iterator]" or "[Symbol.asyncIterator]" or "next" or "return" or "throw";

        // A symbol copied by rest or spread is a value, not a
        // membership flag. Save it before the body can replace it.
        private IrExpression.Let BindCopied(IrExpression receiver, IrExpression value, bool send)
        {
            var saved = Local("method", Any);
            var bound = new FunctionLowering(owner, function) { here = here }.BoundCall(receiver, Get(saved), null, null, send ? 1 : 0);
            return new(saved, value, Cond(new IrExpression.IsNull(Get(saved)), Get(saved), Fit(bound, Any)));
        }

        // GetMethod happens at acquisition. Keep both the receiver and the
        // function it had then, even if the body writes a new function.
        private IrExpression.Closure BoundCall(IrExpression source, IrExpression? member, Function? method, int? slot, int count)
        {
            var id = owner.Reserve();
            var env = owner.classes.Count;
            List<IrField> fields = [new("receiver", source.Type)];
            if (member != null) fields.Add(new("method", member.Type));
            owner.classes.Add(new($"<>bound{id}", null, [.. fields], [], ClosureBody: id));
            var self = Get(Local("this", IrType.Of(env)));
            var target = new IrExpression.GetField(self, 0, source.Type);
            IrExpression[] args = [.. Enumerable.Range(0, count).Select(i => Get(Local("argument" + i, Any)))];
            var call = member == null ? Invoke(method!, target, args, slot) :
                member.Type == Any ? OpenMethodCall(target, new IrExpression.GetField(self, 1, Any), args) :
                WithReceiver(target, new IrExpression.GetField(self, 1, member.Type), args);
            body.Add(Return(BoxResult(call)));
            owner.functions[id] = new($"<>bound{id}", IrFunctionKind.Closure, env, args.Length, [.. locals], Any, [.. body]);
            return new(env, member == null ? [source] : [source, member], BoundSignature(args.Length).Index);
        }

        private IrType BoundSignature(int count) => owner.Signature([.. Enumerable.Repeat(Any, count)], Any);

        private IrExpression OpenMethodCall(IrExpression receiver, IrExpression value, IrExpression[] args)
        {
            var signature = BoundSignature(args.Length);
            IrExpression call = Apply(new IrExpression.Narrow(value, signature), args);
            if (args.Length == 0)
            {
                // A value-returning function is callable through a void
                // signature too. Prefer the signature that keeps its result.
                var empty = owner.Signature([], IrType.Void);
                call = Cond(new IrExpression.HasType(value, signature), call,
                    BoxResult(Apply(new IrExpression.Narrow(value, empty), [])));
            }
            return MemberCall(receiver, value, args, call, null);
        }

        private IrExpression CallBound(IrLocal method, IrExpression? argument = null) =>
            argument is null ? Apply(new IrExpression.Narrow(Get(method), owner.Signature([], Any)), []) :
                Apply(new IrExpression.Narrow(Get(method), owner.Signature([Any], Any)), [argument]);
    }
}
