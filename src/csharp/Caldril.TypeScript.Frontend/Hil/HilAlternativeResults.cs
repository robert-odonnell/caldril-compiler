using Caldril.Core;
using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilAlternatives
{
    // spec: CMP-HIL-006(32). Replace an over-specific return type with
    // the actual one. Only a closed application can change a signature.
    // Check all callers and their consumers before changing either side.
    private void TryResult(Op op)
    {
        if (mainFile == null || own.Modules.Count != 1 || function.Kind is not
            (FunctionKind.Function or FunctionKind.Arrow or FunctionKind.Method) || function.IsAsync ||
            op.Result is not { } result || !Returned(result)) return;
        switch (op)
        {
            case { Kind: OpKind.Narrow, Relies: Relies.Unchanged, From: { Kinds: Kinds.Number } from, Operands: [var input] }
                when Bans.Refusals(op, level).Any(b => b.Name == "a literal that a condition did not establish"):
                ReturnInput(op, input, from);
                break;
            case { Kind: OpKind.View, Relies: Relies.ViewHolds, Operands: [Operand.Named parameter] }
                when function.Body.Count == 2 && function.Parameters is [var first] && first == parameter.Variable &&
                    Bans.Refusals(op, level).Any(b => b.Name is "a required member as an optional one" or
                        "one object, two writable types" or "an optional member the source does not mention"):
                ReturnInput(op, parameter, parameter.TypeOf, identity: true);
                break;
            case { Kind: OpKind.Claim, Relies: Relies.ClaimHolds, Operands: [var number] }
                when number.TypeOf.Only(Kinds.Number) &&
                    Bans.Refusals(op, level).Any(b => b.Name == "a number as one of an enum"):
                ReturnInput(op, number, Number);
                break;
            case { Kind: OpKind.Call, Target: Target.Library { Name: "JSON.stringify" }, Held: null,
                    Parts: [{ Kind: PartKind.Item }], Relies: Relies.LibraryHolds | Relies.FixedGlobal }
                when Bans.Refusals(op, level).Any():
                var actual = Temp(Optional(TypeRef.Textual));
                ChangeResult(actual.Type, new()
                {
                    [op] = [new(OpKind.Call) { Target = op.Target, Name = op.Name, Relies = Relies.FixedGlobal,
                        Operands = op.Operands, Parts = op.Parts, Result = actual, At = op.At }],
                    [uses[result][0]] = [Return(actual, uses[result][0].At)],
                });
                break;
            case { Kind: OpKind.Read, Name: "length", Relies: Relies.None, Operands: [Operand.Temp text] }
                when definitions.GetValueOrDefault(text) is { Kind: OpKind.Read, Name: { } name,
                    Relies: Relies.PlainMember | Relies.Unchanged, Operands: [var receiver],
                    From: { Kinds: Kinds.String | Kinds.Number } original } earlier &&
                    Bans.Refusals(earlier, level).Any() && uses[text].Count == 1 && text.Type.Only(Kinds.String):
                ReadLength(op, earlier, name, receiver, original);
                break;
        }
    }

    private static Op Return(Operand value, Place at) => new(OpKind.Return) { Operands = [value], At = at };

    private bool Returned(Operand result) => uses.GetValueOrDefault(result) is [{ Kind: OpKind.Return }];

    private void ReturnInput(Op op, Operand input, TypeRef actual, bool identity = false)
    {
        var ret = uses[op.Result!][0];
        ChangeResult(actual, new() { [op] = [], [ret] = [Return(input, ret.At)] }, identity);
    }

    // The old test may have been invalidated by a call. Read once again
    // and test that value. A number has no length property.
    private void ReadLength(Op read, Op earlier, string name, Operand receiver, TypeRef original)
    {
        var value = Temp(original);
        var kind = Temp(TypeRef.Textual);
        var text = Temp(TypeRef.Boolean);
        var narrowed = Temp(TypeRef.Textual);
        var length = Temp(Number);
        var result = Temp(Optional(Number));
        var at = read.At;
        var ret = uses[read.Result!][0];
        ChangeResult(result.Type, new()
        {
            [earlier] = [new(OpKind.Read) { Name = name, Operands = [receiver], Relies = Relies.PlainMember, Result = value, At = earlier.At }],
            [read] = [
                new(OpKind.TypeOf) { Operands = [value], Result = kind, At = at },
                new(OpKind.Same) { Name = "===", Operands = [kind, Key("string")], Result = text, At = at },
                new(OpKind.If) { Operands = [text], Result = result, At = at, Regions = [
                    new("then", [
                        new(OpKind.Narrow) { Operands = [value], From = original, Result = narrowed, At = at },
                        new(OpKind.Read) { Name = "length", Operands = [narrowed], Result = length, At = at },
                        Give(length, at)]),
                    new("else", [Give(Operand.Undefined, at)])] }],
            [ret] = [Return(result, ret.At)],
        });
    }

    private void ChangeResult(TypeRef actual, Dictionary<Op, Op[]> body, bool identity = false)
    {
        if (actual.Shape == null || body.Keys.Any(changes.ContainsKey) || function.Captures.Count != 0 ||
            function.Body.Count == 0 || own.Modules[0].Functions.FirstOrDefault(f => f.Kind == FunctionKind.Module) is not { } entry ||
            !plans.TryGetValue(entry, out var caller) || entry.HasDirectEval) return;
        var code = new Operand.Code(function);
        Dictionary<Op, Op[]> proposed = [];
        Operand.Named? alias = null;
        if (caller.uses.TryGetValue(code, out var stores))
        {
            if (stores is not [{ Kind: OpKind.Store, Variable: { Kind: VariableKind.Const, IsCaptured: false,
                Changes: false } binding }] || !caller.declarations.TryGetValue(binding, out var declaration)) return;
            alias = new(binding);
            if (caller.uses.TryGetValue(alias, out var usesOfName) &&
                usesOfName.Any(s => s.Target is not Target.Value v || v.Held != alias)) return;
            // Keep a live binding at an application export, but give it the
            // implementation's signature. Libraries have no closed call set.
            if (binding.Type.Shape?.Value.Arms.ToArray() is not [HilShapes.Callable signature]) return;
            var callable = new TypeRef("(" + string.Join(", ", function.Parameters.Select(p => p.Type.Text)) + ") => " + actual.Text,
                Kinds.Function) { Shape = new(() => new HilShapes.Callable(signature.Parameters, actual.Shape.Value, signature.Rest)
                    { Generic = signature.Generic }) };
            var local = new Variable(binding.Name, VariableKind.Const, callable, entry);
            proposed[declaration] = [new(OpKind.Declare) { Variable = local, At = declaration.At }];
            proposed[stores[0]] = [new(OpKind.Store) { Operands = [code], Variable = local, At = stores[0].At }];
        }
        if (own.Modules[0].Globals.Any(g => g.Value == alias || g.Value == code)) return;
        int calls = 0;
        foreach (var (owner, use) in own.Ops)
        {
            CompilationBudget.Checkpoint();
            if (owner != entry && use.Uses.Any(v => v == code || v == alias)) return;
            if (function.Kind == FunctionKind.Method && use.Kind == OpKind.Read && use.Name == function.Member) return;
            if (use.Target is not Target.One one || one.Function != function)
            {
                if (use.Target is Target.OneOf many && many.Functions.Contains(function))
                {
                    if (many.Functions.Count != 1 || many.And != null) return;
                }
                else if (alias == null || use.Target is not Target.Value through || through.Held != alias) continue;
            }
            if (owner != entry || use is not { Kind: OpKind.Call, Detail: null, Held: null, Result: { } previous } ||
                use.Parts.Any(p => p.Kind != PartKind.Item)) return;
            var type = actual;
            if (identity)
            {
                if (use.Parts is not [var supplied]) return;
                type = supplied.Value.TypeOf;
            }
            var output = caller.Temp(type);
            if (!caller.ObserveResult(use, previous, output, identity, proposed)) return;
            proposed[use] = [new(OpKind.Call) { Target = use.Target is Target.Value ?
                new Target.Value(new Operand.Named(proposed[stores![0]][0].Variable!)) : use.Target,
                Name = use.Name, Operands = use.Operands, Parts = use.Parts, Result = output, Relies = use.Relies, At = use.At }];
            calls++;
        }
        if (calls == 0 || proposed.Keys.Any(caller.changes.ContainsKey)) return;
        if (alias != null)
        {
            var exports = own.Modules[0].Exports;
            for (var i = 0; i < exports.Count; i++)
                if (exports[i].Value == alias) exports[i] = exports[i] with { Value = new Operand.Named(proposed[stores![0]][0].Variable!) };
        }
        function.Result = actual;
        caller.Commit(proposed);
        Commit(body);
    }

    private bool ObserveResult(Op call, Operand previous, Operand.Temp actual, bool identity, Dictionary<Op, Op[]> proposed)
    {
        if (identity)
        {
            var source = call.Parts[0].Value;
            var original = source;
            if (source is Operand.Named name && Private(name.Variable) &&
                definitions.GetValueOrDefault(source) is { Kind: OpKind.Store, Operands: [var value] }) original = value;
            if (definitions.GetValueOrDefault(original) is not { } literal || !Literal(literal) ||
                uses[source].Any(use => use != call && use.Kind != OpKind.Same)) return false;
            return AllUses(previous, proposed, (held, use) =>
            {
                if (use is { Kind: OpKind.Same, Operands: [var a, var b] } && (a == source || b == source))
                    proposed.Add(use, [new(OpKind.Same) { Name = use.Name, Operands = [a == held ? actual : a, b == held ? actual : b],
                        Result = use.Result, At = use.At }]);
                else if (use is { Kind: OpKind.Read, Name: { } name, Detail: null, Relies: Relies.PlainMember, Result: { } result } &&
                    literal.Parts.Any(p => p.Name == name && p.Value.TypeOf.Only(result.Type.Kinds)))
                    proposed.Add(use, [new(OpKind.Read) { Operands = [actual], Name = name, Relies = Relies.PlainMember,
                        Result = result, At = use.At }]);
                else return false;
                return true;
            });
        }
        if (uses.GetValueOrDefault(previous) is [{ Kind: OpKind.ReadAt, Operands: [Operand.Whole space, _],
                Relies: Relies.InRange, Result: { } index } read] && space.Space.Kind == SpaceKind.Enum)
        {
            var optional = Temp(Optional(TypeRef.Textual));
            if (!Observe(index, optional, proposed)) return false;
            proposed.Add(read, [new(OpKind.ReadAt) { Operands = [space, actual], Result = optional,
                Detail = HilBuilder.OrAbsent, At = read.At }]);
            return true;
        }
        return Observe(previous, actual, proposed);
    }
}
