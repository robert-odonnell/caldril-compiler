namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    // A nested direct eval can read names that do not occur in its code.
    // A lazy arguments object may still need the original arguments and
    // parameter cells through an arrow, long after its parent returned.
    private readonly HashSet<Function> closedScopes = ClosedScopes(program);

    private static HashSet<Function> ClosedScopes(Program program)
    {
        HashSet<Function> scopes = [.. program.Functions.Where(f => f.Kind != FunctionKind.Module)];
        foreach (var function in program.Functions)
            if (function.HasDirectEval || Program.Walk(function.Body).Any(op =>
                op.Name == "arguments" || op.Variable?.Written == "arguments" ||
                op.Uses.Any(value => value is Operand.Outside { Name: "arguments" })))
                for (Function? outer = function; outer != null; outer = outer.Within)
                    scopes.Remove(outer);
        return scopes;
    }

    private void LeaveFrame(Frame frame)
    {
        if (frame.Code.Kind != FunctionKind.Module) frame.Temps.Clear();
        if (!closedScopes.Contains(frame.Code)) return;
        foreach (var variable in frame.Cells.Keys)
            if (!variable.IsCaptured)
                frame.Cells.Remove(variable);
    }
}
