namespace Caldril.Hil;

// Whether a program is well formed: every value is made before it is used and on every path to it, and every
// name it uses means something. It does not say that the program means what its source does.
public static class Verifier
{
    // spec: CMP-HIL-003(4)
    public static IReadOnlyList<string> Check(Program program) => Check(program, null);

    // Each dependency was checked against its own imports at publication or
    // decode. A client may name its functions without rechecking their bodies.
    public static IReadOnlyList<string> Check(Program program, IReadOnlySet<Function>? imports)
    {
        List<string> wrong = [.. program.Differences];
        var functions = program.Functions.ToHashSet();
        bool Known(Function function) => functions.Contains(function) || imports?.Contains(function) == true;
        foreach (var twice in program.Functions.GroupBy(static f => (f.File, f.At, f.Kind)).Where(static same => same.Count() > 1))
            wrong.Add($"@{twice.First().Name} ({twice.Key.At}): is there {twice.Count()} times");
        foreach (var f in program.Functions.Where(static f => f.Kind == FunctionKind.Module && f.Captures.Count > 0))
            wrong.Add($"@{f.Name} ({f.At}): captures {string.Join(", ", f.Captures)}, and nothing is around it");
        foreach (var f in program.Functions)
        {
            var made = new HashSet<int>();
            var labels = new Stack<string>();
            Block(f.Body, []);
            continue;

            void Fail(Op op, string message) => wrong.Add($"@{f.Name} ({op.At}): {op.Kind} {message}");

            void Block(List<Op> ops, HashSet<int> known)
            {
                var here = new HashSet<int>(known);
                foreach (var op in ops)
                {
                    if (op.Request is { } request && (op.Kind != OpKind.Import || op.Name == null || op.Operands.Count != 0 ||
                        !program.Modules.Any(module => module.File == f.File && module.Requests.Contains(request))))
                        Fail(op, "does not name a static import of its module");
                    if (op.Kind == OpKind.Import && op.Detail is not (null or "defer" or "source")) Fail(op, "unknown import phase");
                    foreach (var use in op.Uses)
                        switch (use)
                        {
                            case Operand.Temp t when !here.Contains(t.Id): Fail(op, $"uses {t} where it is not made on every path"); break;
                            case Operand.Code c when !Known(c.Function): Fail(op, $"names a function that is not in the program: {c}"); break;
                            case Operand.Named n when n.Variable.Owner != f && !f.Captures.Contains(n.Variable) && n.Variable.Owner.Kind != FunctionKind.Module:
                                Fail(op, $"uses '{n}' of @{n.Variable.Owner.Name} without capturing it"); break;
                        }
                    if (op.Variable is { } v && op.Kind is OpKind.Load or OpKind.Store && v.Owner != f && !f.Captures.Contains(v) && v.Owner.Kind != FunctionKind.Module)
                        Fail(op, $"uses '{v}' of @{v.Owner.Name} without capturing it");
                    if (op.Target is Target.One one && !Known(one.Function)) Fail(op, $"calls a function that is not in the program: {one}");
                    if (op.Kind is OpKind.Break or OpKind.Continue && !labels.Contains(op.Name!)) Fail(op, $"leaves '{op.Name}', which it is not in");
                    if (op.Kind == OpKind.If && op.Result is not null && op.Regions.Any(static r => !Ends(r.Body))) Fail(op, "is worth a value, and a side of it gives none");
                    if (op.Detail == "direct eval" && (op.Kind != OpKind.Call || !f.HasDirectEval || op.Operands.Count != 0)) Fail(op, "is not a direct eval call");
                    if (op.Detail == "statement" && (op.Kind != OpKind.Give || f.Kind != FunctionKind.Module || op.Operands.Count != 1)) Fail(op, "is not a statement value");
                    if (op.Kind == OpKind.Await && !f.IsAsync && f.Kind != FunctionKind.Module) Fail(op, "is not in an async function");
                    if (op.Kind is OpKind.Yield or OpKind.YieldAll && !f.IsGenerator) Fail(op, "is not in a generator");
                    var label = op.Kind switch { OpKind.Loop or OpKind.Switch or OpKind.Label => op.Name, OpKind.ForEach => op.Detail, _ => null };
                    if (label is not null) labels.Push(label);
                    var inner = here;
                    if (op.Item is { } item) (inner = [.. here]).Add(item.Id);
                    // What the test of a loop makes is there in its body, which runs after it.
                    foreach (var region in op.Regions)
                    {
                        Block(region.Body, inner);
                        if (op.Kind == OpKind.Loop && region.Role == "test")
                            foreach (var t in region.Body.Select(static o => o.Result).OfType<Operand.Temp>()) inner.Add(t.Id);
                    }
                    if (label is not null) labels.Pop();
                    if (op.Result is { } result && !made.Add(result.Id)) Fail(op, $"makes {result} again");
                    if (op.Result is { } r) here.Add(r.Id);
                }
            }
        }
        return wrong;
    }

    // Whether a region gives its value where it ends, or its end is not reached. A Give is worth something to the operation
    // whose region it stands in, and to none further out: an If whose sides give is a value, which has to be given on.
    public static bool Ends(List<Op> body) => body is [.., { Kind: OpKind.Give, Detail: not "statement" }] || IsLeft(body);

    private static bool IsLeft(List<Op> body) => body.Count > 0 && body[^1] is var last && (last.Kind is OpKind.Return or OpKind.Throw or OpKind.Break or OpKind.Continue ||
        last.Kind == OpKind.If && last.Regions.Count == 2 && last.Regions.All(static region => IsLeft(region.Body)));
}
