using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: CMP-HIL-009(3,4). A use is an operation, even when several
    // of its operands are the same. Keep the walk order. Temporary numbers
    // are local to a function, including when linking two libraries.
    private readonly Dictionary<Function, Dictionary<Operand, List<Op>>> usesByFunction = [];

    private readonly List<Op> noConsumers = [];

    private List<Op> Consumers(Function scope, Operand value)
    {
        if (!usesByFunction.TryGetValue(scope, out var uses))
        {
            usesByFunction.Add(scope, uses = []);
            foreach (var step in StepsOf(scope))
                foreach (var operand in step.Uses)
                {
                    if (!uses.TryGetValue(operand, out var steps)) uses.Add(operand, steps = []);
                    if (steps.Count == 0 || !ReferenceEquals(steps[^1], step)) steps.Add(step);
                }
        }
        return uses.TryGetValue(value, out var found) ? found : noConsumers;
    }

    // Lowering only reads the program, so each body is walked once and the answers that need all of it are kept.
    private readonly Dictionary<Function, Op[]> steps = [];
    private (Function Function, Op Op)[]? allOps;
    private ILookup<string?, (Function Function, Op Op)>? readsByName;
    private ILookup<Function, (Function Function, Op Op)>? callsByFunction;
    private ILookup<Function, (Function Function, Op Op)>? usesOfCode;

    private Op[] StepsOf(Function scope) =>
        steps.TryGetValue(scope, out var known) ? known : steps[scope] = [.. Program.Walk(scope.Body)];

    private (Function Function, Op Op)[] AllOps =>
        allOps ??= [.. program.Functions.SelectMany(scope => StepsOf(scope).Select(op => (scope, op)))];

    private IEnumerable<(Function Function, Op Op)> ReadsOf(string? member) =>
        (readsByName ??= AllOps.Where(static pair => pair.Op.Kind == OpKind.Read).ToLookup(static pair => pair.Op.Name))[member];

    // The calls that name the function itself.
    private IEnumerable<(Function Function, Op Op)> CallsOf(Function called) =>
        (callsByFunction ??= AllOps.Where(static pair => pair.Op.Target is Target.One)
            .ToLookup(static pair => ((Target.One)pair.Op.Target!).Function))[called];

    // The operations that have the function as a value, each once.
    private IEnumerable<(Function Function, Op Op)> UsesOfCode(Function code) =>
        (usesOfCode ??= AllOps.SelectMany(static pair => pair.Op.Uses.OfType<Operand.Code>().Select(static use => use.Function).Distinct()
            .Select(function => (Code: function, Use: pair))).ToLookup(static pair => pair.Code, static pair => pair.Use))[code];
}
