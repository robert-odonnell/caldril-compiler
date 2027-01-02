using Caldril.Core;
using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilAlternatives
{
    // spec: CMP-HIL-006(36). Split a private object into its data and
    // ordinary calls to the original getter and setter bodies. Give each
    // body the same explicit data parameter instead of an implicit this.
    private void DataAccessors(Op literal, Operand.Temp record)
    {
        var fields = new Dictionary<string, Kinds>(StringComparer.Ordinal);
        Dictionary<(string Name, PartKind Kind), Function> accessors = [];
        Dictionary<Function, List<Operand>> arguments = [];
        var table = Temp(Map);
        List<Op> create = [new(OpKind.New) { Target = new Target.Library("Map"), Result = table,
            Relies = Relies.FixedGlobal, At = literal.At }];
        foreach (var part in literal.Parts)
        {
            if (part.Name is not { } name || !OwnName(name)) return;
            if (part.Kind == PartKind.Member && part.Value.TypeOf.Only(Kinds.Primitive))
            {
                if (!fields.TryAdd(name, part.Value.TypeOf.Kinds)) return;
                create.Add(Call(table, "set", Temp(Map), literal.At, Key(name), part.Value));
            }
            else if (part.Kind is PartKind.Getter or PartKind.Setter &&
                part.Value is Operand.Code { Function: { Captures.Count: 0, HasDirectEval: false } body } &&
                accessors.TryAdd((name, part.Kind), body)) arguments.Add(body, []);
            else return;
        }
        if (accessors.Count == 0 || accessors.Keys.Any(k => fields.ContainsKey(k.Name))) return;
        Dictionary<Op, Op[]> proposed = new() { [literal] = [.. create] };
        if (!AllUses(record, proposed, (_, use) =>
        {
            if (use.Name is not { } name || use.Detail != null || use.Held != null || use.IsOpen) return false;
            if (use is { Kind: OpKind.Read, Relies: Relies.PlainMember, Result: { } result } &&
                fields.TryGetValue(name, out var kind) && result.Type.Kinds == kind)
            {
                proposed.Add(use, [Get(table, Key(name), use)]);
                return true;
            }
            if (use.Kind is not (OpKind.ReadAccessor or OpKind.WriteAccessor) ||
                !accessors.TryGetValue((name, use.Kind == OpKind.ReadAccessor ? PartKind.Getter : PartKind.Setter), out var body) ||
                use.Operands.Count != body.Parameters.Count + 1) return false;
            List<Part> inputs = [new(PartKind.Item, null, table)];
            foreach (var value in use.Operands.Skip(1))
            {
                inputs.Add(new(PartKind.Item, null, value));
                arguments[body].Add(value);
            }
            proposed.Add(use, [new(OpKind.Call) { Target = new Target.One(body), Parts = inputs,
                Result = use.Result ?? Temp(TypeRef.Nothing), At = use.At }]);
            return true;
        })) return;

        List<(Function Function, Variable Self, Dictionary<Op, Op[]> Changes)> bodies = [];
        foreach (var body in accessors.Values)
        {
            if (!plans.TryGetValue(body, out var plan)) return;
            var self = new Variable("<>data", VariableKind.Parameter, Map, body);
            var data = new Operand.Named(self);
            Dictionary<Op, Op[]> updates = [];
            foreach (var op in Program.Walk(body.Body))
            {
                CompilationBudget.Checkpoint();
                if (op is { Kind: OpKind.ReadAt, Relies: Relies.InRange })
                {
                    if (!SplitPosition(body, arguments[body], op)) return;
                    updates.Add(op, [new(OpKind.ReadAt) { Operands = op.Operands, Result = op.Result, At = op.At }]);
                    continue;
                }
                if (!op.Uses.Any(v => v is Operand.Named { Variable.Kind: VariableKind.This })) continue;
                if (op.Name is not { } name || !fields.TryGetValue(name, out var kind) ||
                    op.Operands[0] is not Operand.Named { Variable.Kind: VariableKind.This } ||
                    op.Relies != Relies.PlainMember || op.Detail != null) return;
                if (op.Kind == OpKind.Read && op.Result!.Type.Kinds == kind)
                    updates.Add(op, [Get(data, Key(name), op)]);
                else if (op is { Kind: OpKind.Write, Operands: [_, var input] } && input.TypeOf.Only(kind))
                    updates.Add(op, [Call(data, "set", plan.Temp(Map), op.At, Key(name), input)]);
                else return;
            }
            if (updates.Keys.Any(plan.changes.ContainsKey)) return;
            bodies.Add((body, self, updates));
        }
        if (proposed.Keys.Any(changes.ContainsKey)) return;
        foreach (var (body, self, updates) in bodies)
        {
            body.Parameters.Insert(0, self);
            body.Length++;
            plans[body].Commit(updates);
        }
        Commit(proposed);
    }

    private static bool SplitPosition(Function setter, List<Operand> assignments, Op read)
    {
        if (setter.Parameters is not [var parameter] || parameter.Changes || assignments.Count == 0 ||
            read.Operands is not [var item, var key] || !Natural(key, out var position) ||
            setter.Body is not [{ Kind: OpKind.Call, Target: Target.Library { Name: "String.split" }, Held: null,
                Operands: [Operand.Named given], Result: { } parts, Parts: [{ Kind: PartKind.Item } by] },
                { Kind: OpKind.Items, Operands: [var input], Item: { } entries }] ||
            given.Variable != parameter || parts != input || entries != item ||
            KnownKeys(by.Value) is not [{ Length: > 0 } separator]) return false;
        foreach (var assignment in assignments)
        {
            if (assignment is not Operand.Constant || KnownKeys(assignment) is not [var text]) return false;
            int offset = 0;
            for (int i = 0; i < position; i++)
            {
                CompilationBudget.Checkpoint();
                var start = text.IndexOf(separator, offset, StringComparison.Ordinal);
                if (start < 0) return false;
                offset = start + separator.Length;
            }
        }
        return true;
    }
}
