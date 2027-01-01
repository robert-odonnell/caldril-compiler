namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private readonly Dictionary<Op, int[]> release = LastUses(program);

    // A use in a nested region keeps an outer value through the entire
    // enclosing step. In particular the loop may need it on another turn.
    private static Dictionary<Op, int[]> LastUses(Program program)
    {
        Dictionary<Op, int[]> result = [];
        foreach (var module in program.Modules)
        foreach (var function in module.Functions)
        {
            Dictionary<int, (int Depth, Op Last)> values = [];
            List<Op> path = [];
            Visit(function.Body);
            if (function == module.Start)
            {
                foreach (var export in module.Exports)
                    if (export.Value is Operand.Temp t) values.Remove(t.Id);
                foreach (var binding in module.Globals)
                    if (binding.Value is Operand.Temp t) values.Remove(t.Id);
            }
            foreach (var group in values.GroupBy(pair => pair.Value.Last))
                result[group.Key] = [.. group.Select(pair => pair.Key)];

            void Use(Operand? operand)
            {
                if (operand is Operand.Temp t && values.TryGetValue(t.Id, out var lifetime))
                    values[t.Id] = (lifetime.Depth, path[lifetime.Depth]);
            }

            void Visit(List<Op> body, bool loopTest = false)
            {
                int depth = path.Count;
                foreach (var op in body)
                {
                    path.Add(op);
                    foreach (var operand in op.Uses) Use(operand);
                    if (op.Item is { } item) values[item.Id] = (depth, op);
                    foreach (var region in op.Regions)
                    {
                        Use(region.Test);
                        Visit(region.Body, op.Kind == OpKind.Loop && region.Role == "test");
                    }
                    // The body and update can read values produced by the test.
                    if (op.Result is { } made)
                        values[made.Id] = loopTest ? (depth - 1, path[depth - 1]) : (depth, op);
                    path.RemoveAt(depth);
                }
            }
        }
        return result;
    }

    // Disposal also runs on a return or throw, after a suspended step resumes.
    private readonly struct LastUse(Frame frame, int[]? ids) : IDisposable
    {
        public void Dispose()
        {
            if (ids != null)
                foreach (int id in ids) frame.Temps.Remove(id);
        }
    }
}
