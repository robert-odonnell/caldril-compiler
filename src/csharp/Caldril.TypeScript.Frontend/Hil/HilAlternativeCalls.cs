using Caldril.Core;
using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilAlternatives
{
    private void TryUse(Op op)
    {
        switch (op)
        {
            case { Kind: OpKind.Object, Result: { } record } when
                Bans.Refusals(op, level).Any(b => b.Name == "accessors in object literals"):
                DataAccessors(op, record);
                break;
            case { Kind: OpKind.ForEach, Name: "in", Operands: [Operand.Named keys] }
                when Bans.Refusals(op, level).Any():
                KnownKeysLoop(op, keys);
                break;
            case { Kind: OpKind.View, Relies: Relies.ViewHolds, Operands: [Operand.Named thenable] }
                when Bans.Refusals(op, level).Any(b => b.Name == "a hook that the type hides"):
                ShowThen(op, thenable);
                break;
            case { Kind: OpKind.Call, Target: Target.Library { Name: "JSON.parse" }, Held: null,
                    Parts: [{ Kind: PartKind.Item, Value: Operand.Constant { Kinds: Kinds.String } json }],
                    Relies: Relies.FixedGlobal, Result: { } parsed }
                when uses.GetValueOrDefault(parsed) is [var use] &&
                    (use.Kind == OpKind.Claim && Bans.Refusals(use, level).Any() ||
                     use is { Kind: OpKind.Store, Variable: { Type.Kinds: Kinds.Any } binding } &&
                     uses.GetValueOrDefault(new Operand.Named(binding))?.Any(step => Bans.Refusals(step, level).Any()) == true):
                ParsedLiteral(op, json.Text);
                break;
            case { Kind: OpKind.View, Operands: [var argument], Relies: Relies.ViewHolds } when
                argument.TypeOf.Only(Kinds.String) && op.Name == "String" &&
                Bans.Refusals(op, level).Any(b => b.Name == "a view the algebra does not take"):
                StringParameter(op, argument);
                break;
            case { Kind: OpKind.View, Operands: [Operand.Temp receiver], Relies: Relies.ViewHolds } when
                Bans.Refusals(op, level).Any(b => b.Name is "a method given what it does not take" or
                    "a method that takes less than its place gives"):
                ResolveMethod(op, receiver);
                break;
            case { Kind: OpKind.Write, Detail: "method", Operands: [Operand.Named owner, Operand.Code callback],
                    Name: { } methodName } when Bans.Refusals(op, level).Any() && Private(owner.Variable):
                ReplaceMethod(op, owner, methodName, callback.Function);
                break;
            case { Kind: OpKind.View, Operands: [Operand.Temp literal], Relies: Relies.ViewHolds }
                when Bans.Refusals(op, level).Any(b => b.Name == "an object in the place of a class"):
                PlainMethods(op, literal);
                break;
            case { Kind: OpKind.Unary, Name: "+", Operands: [Operand.Named number], Relies: Relies.Converts }
                when Bans.Refusals(op, level).Any():
                ToPrimitive(op, number, text: false);
                break;
            case { Kind: OpKind.Text, Parts: [{ Kind: PartKind.Item, Value: Operand.Named text }], Relies: Relies.Converts }
                when Bans.Refusals(op, level).Any():
                ToPrimitive(op, text, text: true);
                break;
            case { Kind: OpKind.Call, Operands: [Operand.Named tuple] } when op.Relies.HasFlag(Relies.SameLength) &&
                Bans.Refusals(op, level).Any(b => b.Name == "a tuple whose length changes"):
                Resize(tuple);
                break;
            case { Kind: OpKind.WriteAt, Relies: Relies.NoHoles, Operands: [Operand.Named list, var index, var item] }
                when Bans.Refusals(op, level).Any() && Natural(index, out var offset) && item.TypeOf.Only(Kinds.Number):
                FillGap(op, list, offset, item);
                break;
            case { Kind: OpKind.Global, Name: "arguments", Result: { } args } when Bans.Refusals(op, level).Any():
                RestArguments(op, args);
                break;
            case { Kind: OpKind.View, Operands: [Operand.Code code], Relies: Relies.ViewHolds }
                when Bans.Refusals(op, level).Any(b => b.Name == "a function that needs more than its place gives"):
                InspectCalls(op, code.Function);
                break;
            case { Kind: OpKind.Read, Name: { } name, Operands: [var target], Detail: "method" }
                when op.Relies.HasFlag(Relies.HasObject) && Bans.Refusals(op, level).Any() &&
                    CreatedClass(target) is { } type && type.Functions.Where(f =>
                    f.Kind == FunctionKind.Method && f.Member == name && !f.IsStatic).ToArray() is [{ IsStrict: true } method]:
                InspectCalls(op, method);
                break;
            case { Kind: OpKind.View, Operands: [var instance], Relies: Relies.ViewHolds } when
                Bans.Refusals(op, level).Any(b => b.Name is "a class's accessor where the type shows data" or
                    "a new object without an optional member of its place") && CreatedClass(instance) is { } type:
                ClassReads(op, instance, type);
                break;
            case { Kind: OpKind.Call, Target: Target.Library { Name: "Object.assign" }, Detail: "function fields",
                Parts: [{ Kind: PartKind.Item, Value: Operand.Named f }, { Kind: PartKind.Item, Value: Operand.Temp data }] }
                when Bans.Refusals(op, level).Any() && Direct(op) && Private(f.Variable) && uses[f].Count == 1 &&
                    definitions.GetValueOrDefault(f) is { Operands: [Operand.Code { Function.Kind: FunctionKind.Arrow }] } &&
                    uses[data].Count == 1 && definitions.GetValueOrDefault(data) is { } fields && Literal(fields):
                FunctionFields(op, f, data, fields);
                break;
        }
    }

    private bool Private(Variable variable) => variable is { Kind: VariableKind.Const, IsCaptured: false, Changes: false }
        && !exposed.Contains(variable) && variable.Owner == function;

    private void Commit(Dictionary<Op, Op[]> proposed)
    {
        if (proposed.Keys.Any(changes.ContainsKey)) return;
        foreach (var (op, steps) in proposed) changes.Add(op, steps);
    }

    // Walk every private alias and remove the intermediate declarations
    // only when every consumer accepted the alternative representation.
    private bool AllUses(Operand root, Dictionary<Op, Op[]> proposed, Func<Operand, Op, bool> consume)
    {
        Queue<Operand> pending = new();
        pending.Enqueue(root);
        while (pending.TryDequeue(out var value))
        {
            if (!uses.TryGetValue(value, out var readers)) continue;
            foreach (var op in readers)
            {
                CompilationBudget.Checkpoint();
                if (op is { Kind: OpKind.Store, Variable: { } local, Relies: Relies.None, Detail: null }
                    && Private(local) && declarations.TryGetValue(local, out var declaration))
                {
                    if (!proposed.TryAdd(declaration, []) || !proposed.TryAdd(op, [])) return false;
                    pending.Enqueue(new Operand.Named(local));
                }
                else if (proposed.ContainsKey(op) || !consume(value, op)) return false;
            }
        }
        return true;
    }

    // spec: CMP-HIL-006(26). A sole untouched rest parameter is an
    // independently allocated snapshot of the same argument sequence.
    private void RestArguments(Op op, Operand args)
    {
        if (function.Kind != FunctionKind.Function || function.SharesArguments ||
            function.Parameters is not [{ IsRest: true, IsCaptured: false, Changes: false } rest] ||
            uses.ContainsKey(new Operand.Named(rest)) || uses.GetValueOrDefault(args) is not [var read] ||
            read is not { Held: null, Detail: null, Relies: Relies.PlainMember }) return;
        var array = new Operand.Named(rest);
        Dictionary<Op, Op[]> proposed = new() { [op] = [] };
        if (read is { Kind: OpKind.Read, Name: "length" })
            proposed.Add(read, [new(OpKind.Read) { Name = "length", Operands = [array], Result = read.Result, At = read.At }]);
        else if (read is { Kind: OpKind.ReadAt, Operands: [_, var key], Result: { } item } && Natural(key, out int index) &&
            uses.GetValueOrDefault(item) is [{ Kind: OpKind.Binary, Name: "+", Operands: [var prefix, var end] } join] &&
            prefix.TypeOf.Only(Kinds.String) && end == item && ScalarArguments(index))
        {
            var value = Temp(Unknown);
            var text = Temp(TypeRef.Textual);
            proposed.Add(read, [new(OpKind.ReadAt) { Operands = [array, key], Detail = HilBuilder.OrAbsent, Result = value, At = read.At }]);
            proposed.Add(join, [Convert("String", value, text, join.At),
                new(OpKind.Binary) { Name = "+", Detail = "text", Operands = [prefix, text], Result = join.Result, At = join.At }]);
        }
        else return;
        Commit(proposed);
    }

    private bool ScalarArguments(int index)
    {
        var code = new Operand.Code(function);
        if (!function.IsDeclared || own.Modules.Any(m => m.Exports.Any(e => e.Value == code) || m.Globals.Any(g => g.Value == code))) return false;
        var called = false;
        foreach (var (_, step) in own.Ops)
        {
            CompilationBudget.Checkpoint();
            if (step.Uses.Contains(code) || step.Space?.Exports.Any(e => e.Value == code) == true) return false;
            if (step.Target is not Target.One target || target.Function != function) continue;
            called = true;
            if (step.Parts.Any(p => p.Kind != PartKind.Item) || index < step.Parts.Count &&
                !step.Parts[index].Value.TypeOf.Only(Kinds.String | Kinds.Boolean | Kinds.Number | Kinds.BigInt | Kinds.Absent)) return false;
        }
        return called;
    }

    // spec: CMP-HIL-006(26). For a pure parameter inspection, supply
    // undefined for an omitted parameter or for a detached strict receiver.
    private void InspectCalls(Op op, Function body)
    {
        if (body.IsAsync || body.IsGenerator || body.Parameters.Any(p => p.IsRest) ||
            body.Body is not [{ Kind: OpKind.TypeOf, Operands: [Operand.Named input], Result: { } result },
                { Kind: OpKind.Return, Operands: [var returned] }] || returned != result) return;
        int parameter = body.Parameters.IndexOf(input.Variable);
        if (parameter < 0 && input.Variable.Kind != VariableKind.This) return;
        Dictionary<Op, Op[]> proposed = new() { [op] = [] };
        if (AllUses(op.Result!, proposed, (held, call) =>
        {
            if (call is not { Kind: OpKind.Call, Target: Target.Value target, Operands: [], Held: null,
                Relies: Relies.None, Detail: null } || target.Held != held || call.Parts.Any(p => p.Kind != PartKind.Item)) return false;
            var arg = parameter >= 0 && parameter < call.Parts.Count ? call.Parts[parameter].Value : Operand.Undefined;
            proposed.Add(call, [new(OpKind.TypeOf) { Operands = [arg], Result = call.Result, At = call.At }]);
            return true;
        })) Commit(proposed);
    }

    private Class? CreatedClass(Operand value)
    {
        if (value is Operand.Named local && Private(local.Variable) &&
            definitions.GetValueOrDefault(value) is { Kind: OpKind.Store, Operands: [var made] }) value = made;
        if (definitions.GetValueOrDefault(value) is not { Kind: OpKind.New, Target: Target.OneOf
            { And: null, Functions: [{ Class: { Base: null, Decorators: null, IsMadeAnew: false } type }, ..] } target }
            || type.Name != target.Method || type.Functions.Any(f => f.Kind == FunctionKind.Constructor &&
                Program.Walk(f.Body).Any(o => o.Kind == OpKind.Return && o.Operands.Count > 0))) return null;
        return type;
    }

    // spec: CMP-HIL-006(25). A concrete class read must still dispatch
    // its getter at each use, even through an apparent data property.
    private void ClassReads(Op op, Operand receiver, Class type)
    {
        Dictionary<Op, Op[]> proposed = new() { [op] = [] };
        if (AllUses(op.Result!, proposed, (_, read) =>
        {
            if (read is not { Kind: OpKind.Read, Name: { } name, Detail: null, Class: null,
                Relies: Relies.PlainMember, Result: { } result } || !OwnName(name)) return false;
            if (type.Functions.FirstOrDefault(f => !f.IsStatic && f.Kind == FunctionKind.Getter && f.Member == name) is { } getter)
            {
                if (getter.Result != result.Type) return false;
                proposed.Add(read, [new(OpKind.ReadAccessor) { Operands = [receiver], Name = name, Relies = Relies.DeclaredMember,
                    Target = new Target.OneOf(name, [getter]), Result = result, At = read.At }]);
            }
            else if (type.Fields.FirstOrDefault(f => !f.IsStatic && f.Name == name) is { } field && field.Type == result.Type)
                proposed.Add(read, [new(OpKind.Read) { Operands = [receiver], Name = name, Relies = Relies.PlainMember,
                    Result = result, At = read.At }]);
            else if (result.Type.May(Kinds.Undefined) && !type.Fields.Any(f => f.Key != null || f.Name == name) &&
                !type.Functions.Any(f => f.Key != null || f.Member == name) &&
                type.Functions.Where(f => f.Kind == FunctionKind.Constructor).SelectMany(f => f.Body)
                    .All(step => step is { Kind: OpKind.Write, Detail: "define",
                        Operands: [Operand.Named { Variable.Kind: VariableKind.This }, _] } && step.Name != name) &&
                Observe(result, Operand.Undefined, proposed))
                proposed.Add(read, []);
            else return false;
            return true;
        })) Commit(proposed);
    }

    // A function with private extra data has two uses: calls take the
    // original function and field reads take the original source object.
    private void FunctionFields(Op op, Operand callable, Operand data, Op fields)
    {
        if (fields.Parts.Any(p => p.Name is "length" or "name" or "caller" or "arguments" or "prototype")) return;
        Dictionary<Op, Op[]> proposed = new() { [op] = [] };
        if (op.Held != null) proposed.Add(definitions[op.Held], []);
        if (AllUses(op.Result!, proposed, (held, use) =>
        {
            if (use is { Kind: OpKind.Call, Target: Target.Value target, Operands: [], Held: null,
                    Relies: Relies.None, Detail: null } && target.Held == held)
                proposed.Add(use, [new(OpKind.Call) { Target = new Target.Value(callable), Parts = use.Parts,
                    Result = use.Result, At = use.At }]);
            else if (use is { Kind: OpKind.Read, Name: { } key, Relies: Relies.PlainMember, Detail: null }
                && fields.Parts.Any(p => p.Name == key))
                proposed.Add(use, [new(OpKind.Read) { Operands = [data], Name = key, Relies = Relies.PlainMember,
                    Result = use.Result, At = use.At }]);
            else return false;
            return true;
        })) Commit(proposed);
    }
}
