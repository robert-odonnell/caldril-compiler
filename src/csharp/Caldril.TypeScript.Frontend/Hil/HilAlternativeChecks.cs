using Caldril.Core;
using Caldril.Hil;
using Ty = Caldril.Shapes.Ty;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilAlternatives
{
    private static readonly TypeRef TypeError = new("TypeError", Kinds.Object)
        { Shape = new(() => new HilShapes.Builtin("TypeError", [])) };

    private static TypeRef Optional(TypeRef input) => new(input.Text + " | undefined", input.Kinds | Kinds.Undefined)
        { Shape = new(() => Ty.Or(input.Shape!.Value, Ty.Undefined)) };

    private List<Op> ThrowTypeError(string message, Place at)
    {
        var error = Temp(TypeError);
        return [
            new(OpKind.New) { Target = new Target.Library("TypeError"), Parts = [new(PartKind.Item, null, Key(message))],
                Relies = Relies.FixedGlobal, Result = error, At = at },
            new(OpKind.Throw) { Operands = [error], At = at }];
    }

    // spec: CMP-HIL-006(28). A failed assertion is not itself a throw.
    // The dereference or call is. Leave evaluated arguments and surrounding
    // handlers in place, and check the current receiver at the dereference.
    private void TryCheck(Op op)
    {
        switch (op)
        {
            case { Kind: OpKind.Claim, Detail: "!", Relies: Relies.ClaimHolds, Operands: [var value], Result: { } result }
                when value.TypeOf.May(Kinds.Absent) &&
                    (value.TypeOf.Kinds & ~Kinds.Absent) == result.Type.Kinds:
                CheckedReads(op, value, result);
                break;
            case { Kind: OpKind.Read, Operands: [var receiver], Name: { } key, Detail: null, Result: { } result,
                Relies: Relies.PlainMember | Relies.Unchanged, From: { } before }
                when Bans.Refusals(op, level).Any() && before.May(Kinds.Absent) &&
                    (before.Kinds & ~Kinds.Absent) == result.Type.Kinds && Dereferenced(result):
                var current = Temp(before);
                changes.Add(op, [
                    new(OpKind.Read) { Name = key, Operands = [receiver], Result = current, Relies = Relies.PlainMember, At = op.At },
                    .. Require(current, result, op.At)]);
                break;
            case { Kind: OpKind.Claim, Operands: [var source], Result: { } claimed, Relies: Relies.ClaimHolds }
                when claimed.Type.Only(Kinds.Function) && Initial(source) is Operand.Constant && Bans.Refusals(op, level).Any():
                Dictionary<Op, Op[]> calls = new() { [op] = [] };
                if (AllUses(claimed, calls, (value, call) =>
                {
                    if (call is not { Kind: OpKind.Call, Target: Target.Value target, Operands: [], Held: null,
                        Relies: Relies.None, Detail: null } || target.Held != value || call.Parts.Any(p => p.Kind != PartKind.Item) ||
                        call.Result != null && uses.ContainsKey(call.Result)) return false;
                    calls.Add(call, [.. ThrowTypeError("Value is not callable", call.At)]);
                    return true;
                })) Commit(calls);
                break;
            case { Kind: OpKind.Try, Regions: [var body, { Role: "catch" } handler, ..] }:
                if (op.At.Origin == "legacy syntax") CatchBinding(op, handler);
                else CheckCaught(body, handler);
                break;
            case { Kind: OpKind.Call, Target: Target.One target, Held: null, Relies: Relies.OverloadHolds,
                    Detail: null, Operands: [], Result: { } returned }
                when Bans.Refusals(op, level).Any() && target.Function.Result.Kinds == Kinds.Unknown:
                var actual = Temp(target.Function.Result);
                Dictionary<Op, Op[]> overload = new()
                {
                    [op] = [new(OpKind.Call) { Target = target, Parts = op.Parts, At = op.At, Result = actual }],
                };
                if (Observe(returned, actual, overload)) Commit(overload);
                break;
            case { Kind: OpKind.Call, Target: Target.One predicate, Held: null, Relies: Relies.PredicateHolds,
                Detail: null, Operands: [], Parts: [{ Kind: PartKind.Item, Value: Operand.Named local }] }
                when Bans.Refusals(op, level).Any() && Initial(local) is Operand.Constant { Kinds: Kinds.Boolean or Kinds.Number or Kinds.BigInt }
                    && predicate.Function.Result.Kinds == Kinds.Boolean:
                TestPrimitive(op, local);
                break;
            case { Kind: OpKind.Read, Name: { } name, Detail: null, Relies: Relies.FirstValue | Relies.PlainMember,
                Result: { } early, Operands: [Operand.Named { Variable.Kind: VariableKind.This } self] }
                when Bans.Refusals(op, level).Any() && function.Class is { } owner && early.Type.Shape != null:
                var field = owner.Fields.FindIndex(f => f.Name == name && !f.IsStatic && !f.IsAccessor &&
                    f.Type == early.Type && !f.Type.May(Kinds.Undefined));
                if (field < 0) return;
                var maybe = Temp(Optional(early.Type));
                Dictionary<Op, Op[]> initial = new()
                {
                    [op] = [new(OpKind.Read) { Operands = [self], Name = name, Relies = Relies.PlainMember, Result = maybe, At = op.At }],
                };
                if (!Observe(early, maybe, initial) || initial.Keys.Any(changes.ContainsKey)) return;
                owner.Fields[field] = owner.Fields[field] with { Type = maybe.Type };
                Commit(initial);
                break;
            case { Kind: OpKind.Claim, Operands: [Operand.Temp element], Result: { } shape, Relies: Relies.ClaimHolds }
                when Bans.Refusals(op, level).Any(b => b.Name == "an object said to be a narrower one"):
                KnownElement(op, element, shape);
                break;
        }
    }

    private bool Dereferenced(Operand value) => uses.GetValueOrDefault(value) is
        [{ Kind: OpKind.Read, Detail: null, Class: null, Relies: Relies.PlainMember }];

    // spec: CMP-HIL-006(44). The assertion itself does nothing. Check
    // the saved value inside each branch or handler that actually reads it.
    private void CheckedReads(Op claim, Operand saved, Operand.Temp asserted)
    {
        // A saved method has two uses of its receiver. Establish the
        // receiver when the method is read, before evaluating any argument.
        // Lower levels can otherwise trap at the assertion before the catch.
        if (saved is Operand.Temp && uses.GetValueOrDefault(asserted) is
            [{ Kind: OpKind.Read, Name: { } name, Result: { } method, Operands: [var receiver],
                Relies: Relies.PlainMember, IsOpen: false, Detail: "method" or null, From: null, Class: null } read,
             { Kind: OpKind.Call, Held: { } held, Operands: [var self] } call] &&
            receiver == asserted && self == asserted && held == method &&
            uses.GetValueOrDefault(method) is [var consumer] && consumer == call && !changes.ContainsKey(call))
        {
            Commit(new() { [claim] = [], [read] = [.. Require(saved, asserted, read.At, name), read] });
            return;
        }
        if (!Bans.Refusals(claim, level).Any()) return;
        Dictionary<Op, Op[]> proposed = new() { [claim] = [] };
        if (AllUses(asserted, proposed, (input, read) =>
        {
            if (read is not { Kind: OpKind.Read, Operands: [var receiver], Name: { } member,
                    Detail: null, Class: null, Relies: Relies.PlainMember, IsOpen: false, From: null, Held: null } ||
                receiver != input) return false;
            var narrowed = Temp(asserted.Type);
            proposed.Add(read, [.. Require(saved, narrowed, read.At),
                new(OpKind.Read) { Name = member, Operands = [narrowed], Relies = read.Relies,
                    Result = read.Result, At = read.At }]);
            return true;
        })) Commit(proposed);
    }

    private Op[] Require(Operand value, Operand.Temp result, Place at, string? member = null)
    {
        string Message(string kind) => member == null ? $"Cannot convert {kind} to object" :
            $"Cannot read properties of {kind} (reading '{member}')";
        var absent = Temp(TypeRef.Boolean);
        var failure = ThrowTypeError(Message("undefined"), at);
        if (value.TypeOf.May(Kinds.Null))
        {
            var other = ThrowTypeError(Message("null"), at);
            var missing = Temp(TypeRef.Boolean);
            failure = value.TypeOf.May(Kinds.Undefined) ?
                [new(OpKind.Missing) { Operands = [value], Result = missing, At = at },
                 new(OpKind.If) { Operands = [missing], Regions = [new("then", failure), new("else", other)], At = at }] : other;
        }
        return [
            new(OpKind.Absent) { Operands = [value], Result = absent, At = at },
            new(OpKind.If) { Operands = [absent], Regions = [new("then", failure)], At = at },
            new(OpKind.Narrow) { Operands = [value], From = value.TypeOf, Result = result, At = at }];
    }

    // spec: CMP-HIL-006(31). In a catch, a same-name var initializer
    // assigns the catch binding. Use a distinct saved local if the outer
    // hoisted variable is never observed and no use precedes the store.
    private void CatchBinding(Op statement, Region handler)
    {
        if (!Bans.Refusals(statement, level).Any() || handler.Body is not
            [{ Kind: OpKind.Global, Name: "what was thrown" },
             { Kind: OpKind.Declare, Variable: { Kind: VariableKind.Catch, IsCaptured: false, Changes: false } caught },
             { Kind: OpKind.Store },
             { Kind: OpKind.Declare, Variable: { Kind: VariableKind.Var or VariableKind.Let,
                 IsCaptured: false, Changes: false } local } declare,
             { Kind: OpKind.Store, Operands: [Operand.Constant input] } store, ..] ||
            local.Written != caught.Written || store.Variable != local ||
            exposed.Contains(local) || uses.ContainsKey(new Operand.Named(local)) ||
            Program.Walk(handler.Body).Count(op => op.Kind == OpKind.Declare && op.Variable?.Written == caught.Written) != 2)
            return;
        var saved = new Variable(local.Name, VariableKind.Const, local.Type, function);
        Dictionary<Op, Op[]> proposed = new()
        {
            [statement] = [new(OpKind.Try) { Regions = statement.Regions, At = statement.At with { Origin = null } }],
            [declare] = [new(OpKind.Declare) { Variable = saved, At = declare.At }],
            [store] = [new(OpKind.Store) { Variable = saved, Operands = [input], At = store.At }],
        };
        if (Observe(new Operand.Named(caught), new Operand.Named(saved), proposed)) Commit(proposed);
    }

    private void CheckCaught(Region body, Region handler)
    {
        if (handler.Body is not [{ Kind: OpKind.Global, Name: "what was thrown" },
            { Kind: OpKind.Declare, Variable: { Kind: VariableKind.Catch, Changes: false } caught }, ..] ||
            uses.GetValueOrDefault(new Operand.Named(caught)) is not
            [{ Kind: OpKind.Claim, Result: { Type.Text: "Error" } error, Operands: [var value] } claim] ||
            !Bans.Refusals(claim, level).Any() || !OnlyErrors(body.Body, []) ||
            ShapeArms(error.Type) is not [HilShapes.Builtin { Name: "Error" }]) return;
        var isError = Temp(TypeRef.Boolean);
        var at = claim.At;
        changes.Add(claim, [
            new(OpKind.InstanceOf) { Operands = [value, new Operand.Outside("Error")], Relies = Relies.FixedGlobal, Result = isError, At = at },
            new(OpKind.If) { Operands = [isError], Regions = [new("then", []), new("else", [new(OpKind.Throw) { Operands = [value], At = at }])], At = at },
            new(OpKind.Narrow) { Operands = [value], From = value.TypeOf, Result = error, At = at }]);
    }

    // Reject unknown thrown values. In particular an object literal with
    // a 'name' property need not be an Error.
    private bool OnlyErrors(List<Op> body, HashSet<Function> visited)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        foreach (var step in Program.Walk(body))
        {
            CompilationBudget.Checkpoint();
            if (changes.TryGetValue(step, out var replacement) && replacement is
                ([{ Kind: OpKind.New, Target: Target.Library { Name: "TypeError" } }, { Kind: OpKind.Throw }] or
                 [{ Kind: OpKind.Call, Target: Target.Library { Name: "Map.get" } }])) continue;
            if (step.Kind is OpKind.Throw or OpKind.Await or OpKind.CallTagged or OpKind.CallSuper ||
                step.IsOpen || step.Relies.HasFlag(Relies.Converts)) return false;
            if (step.Target == null) continue;
            if (step.Target is Target.Library { Name: "Map.get" or "JSON.parse" or "Console.log" }) continue;
            if (step.Target is Target.One direct)
            {
                if (visited.Add(direct.Function) && !OnlyErrors(direct.Function.Body, visited)) return false;
                continue;
            }
            if (step.Target is Target.OneOf { And: null } known)
            {
                foreach (var callee in known.Functions)
                    if (visited.Add(callee) && !OnlyErrors(callee.Body, visited)) return false;
                continue;
            }
            return false;
        }
        return true;
    }

    // A user predicate can return true for a number. Preserve the call,
    // but use what is known about the original primitive for property reads.
    private void TestPrimitive(Op test, Operand.Named local)
    {
        Dictionary<Op, Op[]> proposed = new()
        {
            [test] = [new(OpKind.Call) { Target = test.Target, Parts = test.Parts, Result = test.Result, At = test.At }],
        };
        foreach (var use in uses[local])
        {
            if (use == test) continue;
            if (use is not { Kind: OpKind.Narrow, Result: { } narrowed, Relies: Relies.None } ||
                uses.GetValueOrDefault(narrowed) is not [{ Kind: OpKind.Read, Name: "length", Result: { } length } read] ||
                !Observe(length, Operand.Undefined, proposed)) return;
            proposed.Add(use, []);
            proposed.Add(read, []);
        }
        Commit(proposed);
    }

    private void KnownElement(Op claim, Operand.Temp item, Operand.Temp claimed)
    {
        if (definitions.GetValueOrDefault(item) is not { Kind: OpKind.ReadAt, Operands: [Operand.Named list, var key],
                Relies: Relies.None or Relies.InRange } read || !Natural(key, out var index) || !Private(list.Variable) ||
            uses[item].Count != 1 || uses[list].Any(use => use.Kind != OpKind.ReadAt) ||
            definitions.GetValueOrDefault(list) is not { Operands: [var input] } ||
            definitions.GetValueOrDefault(input) is not { Kind: OpKind.Array } array || uses[input].Count != 1 ||
            array.Parts.Any(part => part.Kind != PartKind.Item) || index >= array.Parts.Count ||
            array.Parts[index].Value is not Operand.Temp instance ||
            definitions.GetValueOrDefault(instance) is not { Kind: OpKind.New, Target: Target.OneOf
                { And: null, Functions: [{ Class: { } type }, ..] } target } || target.Method != type.Name ||
            uses.GetValueOrDefault(claimed) is not [{ Kind: OpKind.Read, Name: { } name, Relies: Relies.PlainMember,
                Result: { } result } property] || !OwnName(name)) return;
        Dictionary<Op, Op[]> proposed = new() { [read] = [], [claim] = [] };
        for (Class? current = type; current != null; current = (current.Base as Operand.Made)?.Class)
        {
            if (current.Decorators != null || current.IsMadeAnew || current.Base is not (null or Operand.Made) ||
                current.Functions.Any(f => f.Kind == FunctionKind.Constructor || f.Member == name)) return;
            if (current.Fields.Any(f => f.Key != null)) return;
            if (current.Fields.FirstOrDefault(f => !f.IsStatic && f.Name == name) is not { } field) continue;
            if (field.IsAccessor || field.Type != result.Type) return;
            proposed.Add(property, [new(OpKind.Read) { Operands = [instance], Name = name, Relies = Relies.PlainMember,
                Result = result, At = property.At }]);
            Commit(proposed);
            return;
        }
        if (!Observe(result, Operand.Undefined, proposed)) return;
        proposed.Add(property, []);
        Commit(proposed);
    }
}
