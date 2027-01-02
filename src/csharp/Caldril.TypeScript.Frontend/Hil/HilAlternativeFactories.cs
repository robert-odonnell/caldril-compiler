using Caldril.Core;
using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilAlternatives
{
    // spec: CMP-HIL-006(38). A fresh class can have state shared by
    // its constructions. Only specialize a closed data constructor over
    // Object. The fresh table is both that state and the class identity.
    private void ClassFactories()
    {
        if (own.Modules is not [var module] || module.File != mainFile) return;
        foreach (var make in function.Body)
        {
            if (make is not { Kind: OpKind.Function, Function: { Kind: FunctionKind.Arrow,
                    Parameters: [var parent], Captures: [], IsAsync: false, HasDirectEval: false, Body:
                    [{ Kind: OpKind.Declare, Variable: { Kind: VariableKind.Let, Type.Kinds: Kinds.Number } counter },
                     { Kind: OpKind.Store, Variable: { } stored, Operands: [Operand.Constant { Kinds: Kinds.Number } initial] },
                     { Kind: OpKind.Class, Class: { IsMadeAnew: true, Decorators: null, Functions: [],
                         Fields: [{ IsStatic: false, IsAccessor: false, Type.Kinds: Kinds.Number } field] } type,
                         Operands: [Operand.Named baseName], Result: { } constructed } declaration,
                     { Kind: OpKind.Return, Operands: [var result] }] } factory } ||
                stored != counter || baseName.Variable != parent || constructed != result ||
                !Bans.Refusals(declaration, level).Any(b => b.Name == "a class made in a function") ||
                module.Functions.Where(f => f.Class == type).ToArray() is not
                    [{ Kind: FunctionKind.Fields, Body:
                        [{ Kind: OpKind.Load, Variable: { } loaded, Result: { } previous },
                         { Kind: OpKind.Binary, Name: "+" or "-", Detail: "count", Operands: [var number, var delta], Result: { } updated } update,
                         { Kind: OpKind.Store, Variable: { } saved, Operands: [var counted] },
                         { Kind: OpKind.Write, Detail: "define", Operands: [Operand.Named { Variable.Kind: VariableKind.This }, var assigned] } write]
                    } fields] || loaded != counter || saved != counter || previous != number ||
                delta is not Operand.Constant { Kinds: Kinds.Number } || counted != updated || assigned != updated ||
                write.Name != field.Name || uses.GetValueOrDefault(new Operand.Code(factory)) is not
                    [{ Kind: OpKind.Store, Variable: { } binding } store] || !Private(binding)) continue;
            var maker = new Operand.Named(binding);
            if (uses.GetValueOrDefault(maker) is not { Count: > 0 } calls) continue;
            Dictionary<Op, Op[]> proposed = new() { [make] = [], [declarations[binding]] = [], [store] = [] };
            Dictionary<Operand, Operand.Temp> classes = [];
            if (!calls.All(FactoryCall)) continue;
            HashSet<Op> instances = [];
            foreach (var identity in classes.Keys)
                if (uses.TryGetValue(identity, out var users)) instances.UnionWith(users);
            if (!instances.Where(s => s.Kind == OpKind.New).All(Construct) ||
                instances.Any(s => !proposed.ContainsKey(s)) || proposed.Keys.Any(changes.ContainsKey)) continue;
            Commit(proposed);
            module.Classes.Remove(type);
            RemovePrivate(module, fields);
            RemovePrivate(module, factory);

            bool FactoryCall(Op call)
            {
                if (call is not { Kind: OpKind.Call, Target: Target.Value reference, Detail: null,
                        Parts: [{ Kind: PartKind.Item, Value: Operand.Temp input }], Result: { } value } ||
                    reference.Held != maker || !function.Body.Contains(call) ||
                    definitions.GetValueOrDefault(input) is not { Kind: OpKind.Global, Name: "Object", Relies: Relies.FixedGlobal } global ||
                    uses[input].Count != 1 || uses.GetValueOrDefault(value) is not
                        [{ Kind: OpKind.Store, Variable: { } local } assign] || !Private(local)) return false;
                var state = Temp(Map);
                if (!classes.TryAdd(new Operand.Named(local), state)) return false;
                proposed.Add(global, []);
                proposed.Add(call, [
                    new(OpKind.New) { Target = new Target.Library("Map"), Relies = Relies.FixedGlobal, Result = state, At = call.At },
                    Call(state, "set", Temp(Map), call.At, Key(field.Name), initial)]);
                proposed.Add(declarations[local], []);
                proposed.Add(assign, []);
                return true;
            }

            bool Construct(Op create)
            {
                CompilationBudget.Checkpoint();
                if (create is not { Target: Target.Value target, Parts: [], Result: { } instance } ||
                    !classes.TryGetValue(target.Held, out var state) || !function.Body.Contains(create)) return false;
                var before = Temp(Number);
                var after = Temp(Number);
                proposed.Add(create, [
                    Call(state, "get", before, create.At, Key(field.Name)),
                    new(OpKind.Binary) { Operands = [before, delta], Name = update.Name, Detail = "number", Result = after, At = create.At },
                    Call(state, "set", Temp(Map), create.At, Key(field.Name), after)]);
                // A field read sees the value at construction, even when
                // other instances have since advanced the shared counter.
                return AllUses(instance, proposed, (self, use) =>
                {
                    if (use is { Kind: OpKind.Read, Relies: Relies.PlainMember, Result: { } value } && use.Name == field.Name)
                    {
                        if (!Observe(value, after, proposed)) return false;
                        proposed.Add(use, []);
                    }
                    else if (use is { Kind: OpKind.InstanceOf, Operands: [var tested, var against] } &&
                        tested == self && classes.TryGetValue(against, out var expected))
                        proposed.Add(use, [new(OpKind.Same) { Name = "===", Operands = [state, expected], Result = use.Result, At = use.At }]);
                    else return false;
                    return true;
                });
            }
        }
    }

    private void RemovePrivate(Module module, Function unused)
    {
        module.Functions.Remove(unused);
        var removed = plans[unused];
        foreach (var step in Program.Walk(unused.Body)) removed.changes[step] = [];
    }
}
