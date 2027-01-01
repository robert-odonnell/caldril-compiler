using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.Shapes;
using static Caldril.Backend.Ir.IrCode;
using Operand = Caldril.Hil.Operand;
using Op = Caldril.Hil.Op;
using Variable = Caldril.Hil.Variable;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-ASSIGN-027(4). A sequence can pass a chunk or a pair
    // to its callback through an erased item slot. Check it on entry.
    private readonly HashSet<Variable> checkedInputs = [];
    private readonly Dictionary<(View, string), Function> handlerFields = [];
    private readonly List<(Variable, Function)> callbacks = [];
    private readonly List<(Variable Parameter, Variable Binding)> passedBindings = [];
    private readonly HashSet<Variable> returnsUndefined = [];
    private readonly Dictionary<Variable, Function> namedCallbacks = [];
    private readonly Dictionary<Variable, TypeRef> forwarded = [];
    private readonly Dictionary<Variable, Hil.HilShapes.Predicate?> callbackPredicates = [];

    // spec: VM-VER-017(3). A listener passed straight through to
    // a generic method keeps its identity. Choose the receiving
    // signature before planning the listener's own parameter.
    private void PlanCallback(Variable formal, Operand actual)
    {
        // spec: TS-FUNCTION-009(20). The only call to this
        // helper passes a variadic function. Keep its entry even
        // when the helper calls it from a nested function.
        if (actual.TypeOf.Shape?.Value.Arms.ToArray() is
                [Hil.HilShapes.Callable { Rest: true, Parameters: [var pack] }] &&
            pack.Arms.ToArray() is [Sequence { Item: var item }] && item == Ty.Unknown &&
            !formal.Changes && !formal.IsRest && !Defaults(formal) && !DefaultInput(formal) &&
            formal.Type.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Callable { Rest: false }] &&
            !formal.Owner.IsGenerator && formal.Owner.Class == null &&
            AllOps.Count(x => x.Op.Target is Target.One called && called.Function == formal.Owner) == 1 &&
            AllOps.Where(x => x.Op.Uses.Contains(new Operand.Named(formal))).All(x =>
                x.Op is { Target: Target.Value { Held: Operand.Named { Variable: var fn } } } && fn == formal))
            forwarded[formal] = actual.TypeOf;
        if (actual is Operand.Code { Function: { IsGenerator: false } callback })
            callbacks.Add((formal, callback));
        else if (actual is Operand.Named { Variable.Kind: VariableKind.Const } saved)
            passedBindings.Add((formal, saved.Variable));
        if (actual is Operand.Named { Variable: { Kind: VariableKind.Parameter, Changes: false, IsCaptured: false } p } &&
            formal.Type.Shape?.Value.Arms.ToArray() is
                [Hil.HilShapes.Callable { Rest: false, Parameters: [var input], Result: var result }] &&
            input == Ty.Unknown && (result == Ty.Undefined || result == Ty.Unknown) &&
            p.Type.Shape?.Value.Arms.ToArray() is
                [Hil.HilShapes.Callable { Rest: false, Parameters: [var eventType], Result: var output }] &&
            (eventType == Ty.Object || eventType.Arms.ToArray() is [View { ClassName: null, Tail.Kind: TailKind.Open }]) &&
            output == result && !Defaults(p) && !DefaultInput(p) &&
            StepsOf(p.Owner).Count(s => s.Uses.Contains(actual)) == 1)
            forwarded[p] = formal.Type;
    }

    // spec: TS-VALUE-011(21). An importer can appear before the
    // defining module. Resolve its callback after seeing all bindings.
    // A declared void result may only supply a value if we know it.
    private void BoundCallbacks()
    {
        // spec: TS-FUNCTION-012(5). A const alias can give the
        // same listener another declared type. Keep its proof of
        // an undefined result through each immutable name.
        foreach (var (_, op) in AllOps)
            if (op is { Kind: OpKind.Store, Variable: { Kind: VariableKind.Const } alias,
                        Operands: [Operand.Named { Variable.Kind: VariableKind.Const } source] } &&
                namedCallbacks.TryGetValue(source.Variable, out var original) &&
                alias.Type.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Callable])
                namedCallbacks.TryAdd(alias, original);
        foreach (var (parameter, binding) in passedBindings)
            if (namedCallbacks.TryGetValue(binding, out var callback))
            {
                callbacks.Add((parameter, callback));
                if (!callback.IsAsync && callback.Result.Only(Kinds.Undefined) && GivesUndefined(callback) &&
                    parameter.Type.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Callable { Result: var result }] &&
                    result == Ty.Unknown)
                {
                    undefinedResults.Add(callback);
                    returnsUndefined.Add(binding);
                }
            }
        // spec: CMP-HIL-004(4). A generic predicate's type argument is
        // erased in its body. Use the concrete callback's target only
        // when all supplied predicates agree on that target.
        foreach (var (parameter, callback) in callbacks)
            if (callback.Result.Shape?.Value is Hil.HilShapes.Predicate predicate &&
                !callbackPredicates.TryAdd(parameter, predicate) && callbackPredicates[parameter] is { } earlier &&
                (earlier.Position != predicate.Position || earlier.Target != predicate.Target))
                callbackPredicates[parameter] = null;
    }

    // spec: TS-ASSIGN-027(4). A callback in a record can receive
    // the same erased array as a directly supplied callback.
    private void PlanMembers(Variable formal, Op literal)
    {
        if (formal.Type.Shape?.Value.Arms.ToArray() is not [View view]) return;
        foreach (var part in literal.Parts)
            if (part is { Kind: PartKind.Member, Name: { } key, Value: Operand.Code { Function: { IsGenerator: false } handler } } &&
                view.Ordered.FirstOrDefault(m => m.Key.Name == key && m.Kind == MemberKind.Data) is { } member)
            {
                PlanInput(member.Type, handler);
                if (handler.Parameters.Any(checkedInputs.Contains) &&
                    literal.Result?.Type.Shape?.Value.Arms.ToArray() is [View { Tail.Kind: TailKind.Exact } layout])
                    handlerFields[(layout, key)] = handler;
            }
    }

    // spec: VM-VER-017(3). The witness calls through the field's
    // signature. Keep the erased input there too, so the witness
    // does not require exact array slots before the checked read.
    private IrType HandlerField(View layout, string key, IrType type)
    {
        if (type is not { Kind: IrTypeKind.Function, IsNullable: false } ||
            !handlerFields.TryGetValue((layout, key), out var handler)) return type;
        return callbackResults.GetValueOrDefault(handler) == Ty.Unknown
            ? FunctionType(handler) : CheckedSignature(handler, type);
    }

    private IrType CheckedSignature(Function handler, IrType type)
    {
        var signature = signatures[type.Index];
        return Signature([.. signature.Parameters.Select((p, i) =>
            i < handler.Parameters.Count && checkedInputs.Contains(handler.Parameters[i]) ? Any : p)],
            signature.Result, rest.Contains(type.Index));
    }

    // spec: VM-VER-017(3). The module slot must expose the same
    // checked parameters as an immutable local binding.
    private IrType CallbackStorage(Variable binding)
    {
        if (!exported.Contains(binding) && !forward.Contains(binding) &&
            namedCallbacks.TryGetValue(binding, out var listener) && packedListeners.Contains(listener))
            return FunctionType(listener);
        var type = AliasStorage(binding) ?? TypeOf(binding.Type);
        if (returnsUndefined.Contains(binding) && type.Kind == IrTypeKind.Function &&
            !exported.Contains(binding) && !forward.Contains(binding) && signatures[type.Index].Result == IrType.Void)
            type = Signature(signatures[type.Index].Parameters, Any, rest.Contains(type.Index));
        return type is { Kind: IrTypeKind.Function, IsNullable: false } && !exported.Contains(binding) &&
            !forward.Contains(binding) && namedCallbacks.TryGetValue(binding, out var handler) &&
            handler.Parameters.Any(checkedInputs.Contains) ? CheckedSignature(handler, type) : type;
    }

    private readonly Dictionary<Function, Ty> callbackResults = [];

    private void PlanInput(Ty? formal, Function callback)
    {
        if (formal?.Arms.Where(t => t != Ty.Undefined && t != Ty.Null).ToArray() is not [Hil.HilShapes.Callable call]) return;
        // spec: TS-PATTERN-012(29). A generic listener receives
        // the complete argument list. Keep its own closure so that
        // a later unsubscribe can compare the same function.
        if (call is { Rest: true, Parameters: [.., var pack] } &&
            pack.Arms.ToArray() is [Sequence { Item: var item }] && item == Ty.Unknown &&
            callback.Kind == FunctionKind.Arrow && !callback.Parameters.Any(p => p.IsRest) &&
            call.Parameters.SkipLast(1).All(p => p == Ty.Unknown))
        {
            packedListeners.Add(callback);
            listenerPrefix[callback] = call.Parameters.Length - 1;
            return;
        }
        // spec: TS-FUNCTION-012(16). A throwing arrow supplies no
        // result. A literal returned directly has no earlier array alias.
        if (callback is { IsAsync: true, Kind: FunctionKind.Arrow } &&
            call.Result.Arms.ToArray() is [Hil.HilShapes.Builtin { Name: "Promise", Arguments: [var outcome] }] &&
            callback.Body is [.., { Kind: var kind, Result: { } fresh }, { Kind: OpKind.Return, Operands: [var direct] }] &&
            (kind == OpKind.Array && outcome.Arms.ToArray() is [Sequence] ||
             kind == OpKind.Object && outcome.Arms.ToArray() is [View { ClassName: null }]) &&
            direct == fresh && StepsOf(callback).Count(s => s.Kind == OpKind.Return) == 1)
            callbackResults[callback] = call.Result;
        if (!callback.IsAsync && callback.Kind == FunctionKind.Arrow && call.Result != Ty.Undefined)
        {
            if (callback.Result.Shape?.Value == Ty.Never && Verifier.Ends(callback.Body) &&
                !StepsOf(callback).Any(s => s.Kind == OpKind.Return))
                callbackResults[callback] = call.Result;
            else if (callback.Body is [.., { Kind: OpKind.Array, Result: { } array },
                         { Kind: OpKind.Return, Operands: [var value] }] && value == array &&
                     call.Result.Arms.Where(t => t != Ty.Undefined && t != Ty.Null).ToArray() is [Sequence row] &&
                     callback.Result.Shape?.Value.Arms.ToArray() is [Sequence original] &&
                     (original.Item == Ty.Never || row.Item.Arms.Contains(Ty.Unknown)) &&
                     StepsOf(callback).Count(s => s.Kind == OpKind.Return) == 1)
                callbackResults[callback] = row;
            else if (callback.Result.Only(Kinds.Undefined) &&
                     (call.Result.Arms.Contains(Ty.Unknown) || call.Result.Arms.Contains(Ty.Undefined)))
                undefinedResults.Add(callback);
        }
        for (int i = 0; i < callback.Parameters.Count && i < call.Parameters.Length; i++)
        {
            var p = callback.Parameters[i];
            if (p.IsRest || p.Changes || Defaults(p) || DefaultInput(p) ||
                p.Type.Shape?.Value is not { } received) continue;
            // spec: VM-VER-017(3). Generic stages can pass a record
            // through its constraint or a union. Check the actual
            // parameter on entry, before the callback reads a member.
            // An immutable record is captured after this check. An
            // array may still require a different layout in the closure.
            var sent = call.Parameters[i];
            if (sent == received) continue;
            // spec: TS-ARRAY-018(1). A callback can keep an array
            // that the generic caller still writes after the call.
            if (received.Arms.Any(t => t is Sequence)) ShareItems(sent, received);
            var open = sent.Arms.Contains(Ty.Unknown) || sent.Arms.Contains(Ty.Object) ||
                sent.Arms.Any(t => t is View) && sent.Arms.Any(t => t is Atom { Tag: not (Kind.Undefined or Kind.Null) });
            if (received.Arms.ToArray() switch
            {
                [View { ClassName: not null }] => sent.Arms.Any(t => t is View { ClassName: null }),
                [Hil.HilShapes.Builtin { Name: "Map" or "ReadonlyMap" or "Set" or "ReadonlySet" }] => open,
                [Sequence list] => open && (!p.IsCaptured || list.Item == Ty.Unknown),
                [View { ClassName: null, Tail.Kind: TailKind.Open }] => open || sent.Arms.Any(t => t is View),
                [_, _, ..] => open && !p.IsCaptured &&
                    (received.Arms.Any(t => t is View) ||
                        sent.Arms.Contains(Ty.Unknown) && !received.Arms.Any(t => t == Ty.Null || t == Ty.Undefined)),
                [var present] when present == Ty.Object => sent.Arms.Contains(Ty.Unknown),
                _ => false,
            })
            {
                checkedInputs.Add(p);
                // spec: TS-ARRAY-018(1). A generic producer can
                // pass a writable array through a field setter. The
                // record must retain the array, including later writes.
                if (sent.Arms.Contains(Ty.Unknown) &&
                    received.Arms.ToArray() is [Sequence { Readonly: false } array] &&
                    StepsOf(callback).Any(step => step is
                        { Kind: OpKind.Write, Operands: [_, Operand.Named supplied] } && supplied.Variable == p))
                    boxedItems.Add(array.Item);
                if (received.Arms.ToArray() is [Hil.HilShapes.Builtin { Name: "Map" or "ReadonlyMap",
                    Arguments: [var key, var value] }] && value == Ty.Unknown)
                    writerKeys.Add(key);
            }
        }
    }

    // spec: TS-GENERIC-002(32). A method of a literal has no class
    // declaration. Its held signature supplies the generic array slots.
    private void ShareResult(Ty source, Ty actual)
    {
        if (source.Arms.ToArray() is [Hil.HilShapes.Builtin { Name: "Promise", Arguments: [var given] }] &&
            actual.Arms.ToArray() is [Hil.HilShapes.Builtin { Name: "Promise", Arguments: [var taken] }])
        {
            source = given;
            actual = taken;
        }
        foreach (var list in source.Arms.OfType<Sequence>())
        {
            if (list.Item.Arms.Contains(Ty.Unknown)) Box(actual);
            else if (list.Item.Arms.ToArray() is [Sequence inner] && inner.Item.Arms.Contains(Ty.Unknown))
                foreach (var row in actual.Arms.OfType<Sequence>()) Box(row.Item);
        }
    }

    private void PlanHeldCall(Op op, TypeRef result)
    {
        if (op.Held?.TypeOf.Shape?.Value.Arms.Where(t => t != Ty.Undefined && t != Ty.Null).ToArray() is not [Hil.HilShapes.Callable method]) return;
        // spec: TS-ASSIGN-027(3). A generic method may return a
        // tuple row, or put the same array behind a promise.
        if (result.Shape?.Value is { } actual) ShareResult(method.Result, actual);
        for (var i = 0; i < op.Parts.Count && i < method.Parameters.Length; ++i)
        {
            if (op.Parts[i].Kind != PartKind.Item) break;
            if (method.Parameters[i].Arms.ToArray() is [Sequence { Item: var item }] && item == Ty.Unknown)
                Box(op.Parts[i].Value.TypeOf.Shape?.Value);
        }
    }

    private sealed partial class FunctionLowering
    {
        private void ReceiveInput(Variable parameter)
        {
            var actual = Get(variables[parameter]);
            var place = TypeOf(parameter.Type);
            var view = place.IsArray && ReadsItems(new Operand.Named(parameter))
                ? ArrayItemsView(actual, IrType.ArrayOf(Any))
                : Fit(actual, place, place.IsArray && ReadsOnly(parameter));
            variables[parameter] = Local(parameter.Name, view.Type);
            body.Add(Set(variables[parameter], view));
        }
    }
}
