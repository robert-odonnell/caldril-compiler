using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilAlternatives
{
    // spec: CMP-HIL-006(29). A patch on one fresh instance can be
    // represented by a local callback when no other code sees the patch.
    // A second instance still uses the declared method.
    private void ReplaceMethod(Op write, Operand.Named receiver, string name, Function callback)
    {
        if (callback.Kind != FunctionKind.Arrow || callback.IsAsync || callback.IsGenerator ||
            !function.Body.Contains(write) || definitions.GetValueOrDefault(receiver) is not { Operands: [var input] } ||
            uses.GetValueOrDefault(input) is not [_] ||
            definitions.GetValueOrDefault(input) is not { Kind: OpKind.New, Target: Target.OneOf { And: null } constructor } ||
            own.Modules.SelectMany(m => m.Classes).FirstOrDefault(c => c.Name == constructor.Method) is not
                { Base: null, Decorators: null, IsMadeAnew: false } type ||
            type.Functions.Any(f => f.Kind == FunctionKind.Constructor) || type.Fields.Count != 0 ||
            !type.Functions.Any(f => f.Kind == FunctionKind.Method && !f.IsStatic && f.Member == name)) return;
        Dictionary<Op, Op[]> proposed = new() { [write] = [] };
        var installed = false;
        foreach (var use in uses[receiver])
        {
            if (use == write) { installed = true; continue; }
            if (!function.Body.Contains(use) || use.Name != name || use.Operands is not [var obj] || obj != receiver) return;
            if (use is { Kind: OpKind.Read, Detail: "method", Result: { } saved } &&
                uses.GetValueOrDefault(saved) is [{ Kind: OpKind.Call, Held: { } held }] && held == saved)
            {
                if (installed) proposed.Add(use, []);
                continue;
            }
            if (use is not { Kind: OpKind.Call, Detail: null } ||
                use.Held != null && (!definitions.TryGetValue(use.Held, out var load) ||
                    proposed.ContainsKey(load) != installed)) return;
            if (!installed) continue;
            proposed.Add(use, [new(OpKind.Call) { Target = new Target.One(callback), Parts = use.Parts,
                Result = use.Result, At = use.At }]);
        }
        Commit(proposed);
    }

    // Class syntax in a type annotation does not install a prototype.
    // Dispatch the method supplied by the literal on the literal itself.
    private void PlainMethods(Op view, Operand.Temp instance)
    {
        if (definitions.GetValueOrDefault(instance) is not { Kind: OpKind.Object, Relies: Relies.None } literal ||
            literal.Parts.Any(p => p.Kind is not (PartKind.Method or PartKind.Member) || p.Name == "__proto__") ||
            uses[instance].Count != 1) return;
        Dictionary<Op, Op[]> proposed = new() { [view] = [] };
        if (AllUses(view.Result!, proposed, (value, use) =>
        {
            if (use is { Kind: OpKind.Call, Name: { } name, Held: null, Operands: [var self],
                    Relies: Relies.DeclaredMember, Detail: null } && self == value &&
                literal.Parts.Where(p => p.Name == name).ToArray() is [{ Kind: PartKind.Method, Value: Operand.Code code }] &&
                code.Function.Result == use.Result?.Type)
                proposed.Add(use, [new(OpKind.Call) { Target = new Target.OneOf(name, [code.Function]), Name = name,
                    Operands = [instance], Parts = use.Parts, Result = use.Result, Relies = Relies.DeclaredMember, At = use.At }]);
            else if (use is { Kind: OpKind.InstanceOf, Operands: [var operand, Operand.Made type], Relies: Relies.None } &&
                operand == value)
                proposed.Add(use, [new(OpKind.InstanceOf) { Operands = [instance, type], Result = use.Result, At = use.At }]);
            else return false;
            return true;
        })) Commit(proposed);
    }

    // A conversion can run code. A literal's immutable arrow hooks are
    // already evaluated, so call the first applicable hook once at this use.
    private void ToPrimitive(Op op, Operand.Named value, bool text)
    {
        if (!Private(value.Variable) || definitions.GetValueOrDefault(value) is not { Operands: [var input] } ||
            uses.GetValueOrDefault(input) is not [_] ||
            definitions.GetValueOrDefault(input) is not { Kind: OpKind.Object, Relies: Relies.None } literal ||
            literal.Parts.Any(p => p.Kind != PartKind.Member || p.Name == "__proto__") ||
            uses[value].Any(use => use is not ({ Kind: OpKind.Text } or { Kind: OpKind.Unary, Name: "+" }))) return;
        var method = text ? "toString" : "valueOf";
        if (literal.Parts.FirstOrDefault(p => p.Name == method).Value is Operand.Code
            { Function: { Kind: FunctionKind.Arrow, Parameters: [], IsAsync: false, IsGenerator: false } hook } &&
            hook.Result.Only(text ? Kinds.String : Kinds.Number))
            changes.Add(op, [new(OpKind.Call) { Target = new Target.One(hook), Result = op.Result, At = op.At }]);
        else if (text && Literal(literal) && literal.Parts.All(p => p.Name is not ("toString" or "valueOf")))
            changes.Add(op, [Convert("String", value, op.Result!, op.At)]);
    }

    // spec: CMP-HIL-006(30). Start the work at the original statement.
    // An entry module can join its local, non-rejecting jobs after its
    // synchronous statements. Never suspend the caller at the drop site.
    private void JoinAtExit()
    {
        if (function.Kind != FunctionKind.Module || mainFile != function.File || own.Modules.Count != 1 ||
            function.Body.Count == 0 || function.IsAsync || function.Body[^1].Regions.Count != 0 ||
            function.Body.Any(op => op.Kind is OpKind.Return or OpKind.Throw)) return;
        List<Op> waits = [];
        foreach (var call in function.Body)
        {
            if (call is not { Kind: OpKind.Call, Target: Target.Value { Held: Operand.Named name }, Held: null,
                    Detail: "dropped" or "dropped with void", Result: { } promise, Operands: [], Parts: [] } ||
                !Bans.Refusals(call, level).Any() || !Private(name.Variable) || changes.ContainsKey(call) ||
                definitions.GetValueOrDefault(name) is not { Kind: OpKind.Store, Operands: [Operand.Code
                    { Function: { IsAsync: true, IsGenerator: false, Parameters: [] } job }] } ||
                !job.Body.All(SafeStep)) continue;
            changes.Add(call, [new(OpKind.Call) { Target = call.Target, At = call.At, Result = promise,
                StartsFiber = call.StartsFiber, Reaches = call.Reaches }]);
            waits.Add(new(OpKind.Await) { Operands = [promise], At = call.At, Result = Temp(TypeRef.Nothing) });
        }
        if (waits.Count == 0) return;
        var last = function.Body[^1];
        changes[last] = [.. changes.GetValueOrDefault(last) ?? [last], .. waits];
        function.IsAsync = true;

        bool SafeStep(Op step)
        {
            if (step is { Kind: OpKind.Await, Operands: [Operand.Constant] }) return true;
            if (step is not { Kind: OpKind.Call, Target: Target.Library { Name: "Array.push" }, Held: null,
                    Operands: [Operand.Named { Variable: { Kind: VariableKind.Const, Changes: false } local } array],
                    Relies: Relies.DeclaredMember } || local.Owner != function ||
                step.Parts.Any(p => p.Kind != PartKind.Item || p.Value is not Operand.Constant) ||
                definitions.GetValueOrDefault(array) is not { Operands: [var made] } ||
                definitions.GetValueOrDefault(made) is not { Kind: OpKind.Array, Parts: [] } ||
                uses.GetValueOrDefault(made) is not [_]) return false;
            // The array is captured by the job and possibly a reporter.
            // Neither may expose it or change the method being called.
            return plans.Values.All(plan => !plan.uses.TryGetValue(array, out var reads) ||
                reads.All(op => op is { Kind: OpKind.Call, Operands: [var receiver], Held: null,
                    Target: Target.Library { Name: "Array.push" or "Array.join" }} &&
                    receiver == array && op.Parts.All(p => p.Kind == PartKind.Item && p.Value != array)));
        }
    }
}
