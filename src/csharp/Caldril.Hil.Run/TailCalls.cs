namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private sealed record TailCall(object? Function, object? Receiver, object?[] Arguments);

    private readonly HashSet<Op> tails = TailPositions(program);

    // A return may forward the result of a branch. Never bypass a handler,
    // iterator close or resource disposal that must run after the call.
    private static HashSet<Op> TailPositions(Program program)
    {
        HashSet<Op> result = [];
        foreach (var f in program.Functions)
            if (f.IsStrict && !f.IsGenerator && !f.IsAsync &&
                f.Kind is FunctionKind.Function or FunctionKind.Arrow or FunctionKind.Method or FunctionKind.Getter or FunctionKind.Setter)
                FindReturns(f.Body, false);
        return result;

        void FindReturns(List<Op> body, bool forwarded)
        {
            for (int i = 0; i < body.Count; i++)
            {
                var op = body[i];
                bool returned = i + 1 < body.Count && op.Result != null &&
                    (body[i + 1].Kind == OpKind.Return || forwarded && body[i + 1].Kind == OpKind.Give) &&
                    body[i + 1].Operands is [var value] && value == op.Result;
                if (returned && op.Kind is OpKind.Call or OpKind.CallTagged) result.Add(op);
                if (op.Kind is OpKind.Scope or OpKind.ForEach or OpKind.Items) continue;
                foreach (var region in op.Regions)
                {
                    if (op.Kind == OpKind.Try && region.Role != "finally" &&
                        (region.Role != "catch" || Branch(op, "finally") != null)) continue;
                    FindReturns(region.Body, returned && op.Kind == OpKind.If);
                }
            }
        }
    }
}
