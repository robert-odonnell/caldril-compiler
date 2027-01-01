namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private async Task<Completion> Control(Frame env, Op op)
    {
        Region? Region(string role) => op.Regions.FirstOrDefault(r => r.Role == role);
        var body = Region("body");
        Completion result = Normal(U);
        switch (op.Kind)
        {
            case OpKind.Loop:
                var test = Region("test");
                var update = Region("update");
                bool first = true;
                var turn = env.Block();
                var names = env.Cells.Keys.Where(v => v.IsPerTurn).ToArray();
                // The initializer and the first test have separate bindings too.
                foreach (var v in names) turn.Cells[v] = new(Load(env, v));
                // A loop with no declarations or closures can use the same environment on every turn.
                bool reuse = !names.Any(v => v.IsCaptured) && !Program.Walk([op]).Any(step => step.Kind is OpKind.Declare or OpKind.Function or OpKind.Class or OpKind.Object);
                var inner = turn.Block();
                while (true)
                {
                    Tick();
                    if (test != null && (!first || op.Regions[0] == test))
                    {
                        var condition = await Block(turn, test.Body);
                        if (condition.Abrupt) return condition;
                        if (!Truth(condition.Value)) return Normal(U);
                    }
                    first = false;
                    result = await Block(inner, body!.Body);
                    if (result.Abrupt && !result.Targets(OpKind.Continue, op.Name)) break;
                    if (!reuse)
                    {
                        var next = env.Block();
                        foreach (var v in names) next.Cells[v] = new(Load(turn, v));
                        turn = next;
                        inner = turn.Block();
                    }
                    if (update != null && (result = await Block(turn, update.Body)).Abrupt) return result;
                }
                break;
            case OpKind.Try:
                result = await Block(env.Block(), body!.Body);
                if (result.Throws && Region("catch") is { } handler)
                {
                    var frame = env.Block();
                    frame.Caught = result.Value;
                    if (frame.Statement != null) frame.Statement.Value = U;
                    result = await Block(frame, handler.Body);
                }
                if (Region("finally") is { } last)
                {
                    var cleanup = env.Block();
                    if (cleanup.Statement != null) cleanup.Statement = new(U);
                    var final = await Block(cleanup, last.Body);
                    if (final.Abrupt && env.Statement != null) env.Statement.Value = cleanup.Statement!.Value;
                    if (final.Abrupt) return final;
                }
                return result;
            case OpKind.Label:
                result = await Block(env.Block(), body!.Body);
                if (result.Label == null) return result;
                break;
            case OpKind.With:
                var scope = env.Block();
                scope.With = Box(Value(env, op.Operands[0]));
                return await Block(scope, body!.Body);
            case OpKind.Switch:
                var x = Value(env, op.Operands[0]);
                var block = env.Block();
                int startAt = op.Regions.Count;
                object? computed = U;
                for (int i = 0; i < op.Regions.Count; i++)
                {
                    var r = op.Regions[i];
                    if (r.Role == "default") startAt = i;
                    else if (r.Role == "test")
                    {
                        result = await Block(block, r.Body);
                        if (result.Abrupt) return result;
                        computed = result.Value;
                    }
                    else if (Same(x, r.Test == null ? computed : Value(block, r.Test))) { startAt = i; break; }
                }
                foreach (var r in op.Regions.Skip(startAt))
                    if (r.Role != "test" && (result = await Block(block, r.Body)).Abrupt) break;
                break;
        }
        return result.Targets(OpKind.Break, op.Name) ? Normal(U) : result;
    }

    private Obj? With(Frame env, string name, Variable? variable = null) =>
        With(env, name, variable, out _);

    private Obj? With(Frame env, string name, Variable? variable, out Variable? caught)
    {
        caught = null;
        for (Frame? e = env; e != null; e = e.Parent)
        {
            // A var in a catch clause declares in the outer scope but assigns
            // through the catch parameter when the names coincide.
            if (variable?.Kind == VariableKind.Var && e.CatchParameter is { } parameter && parameter.Written == name)
            {
                caught = parameter;
                break;
            }
            // A var binding exists on entry, even before its first store.
            if (variable != null && (e.Cells.ContainsKey(variable) ||
                e.Code == variable.Owner && e.Parent?.Code != e.Code)) break;
            if (e.With is { } obj && Has(obj, name) &&
                !(Get(obj, Sym("unscopables")) is Obj hidden && Truth(Get(hidden, name)))) return obj;
        }
        return null;
    }

    private async ValueTask<Completion> Block(Frame env, List<Op> ops)
    {
        try { return await Statements(env, ops); }
        catch (Thrown e) { return Failure(e); }
    }
}
