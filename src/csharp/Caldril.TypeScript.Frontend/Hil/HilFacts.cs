using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Hil;

// The operations that can have run before a point of a function and that could change something: each one and what
// came before it, with more than one before where paths meet.
internal sealed class Past(IReadOnlyList<Op> ops, params Past[] before)
{
    // Those since the test, or since the function began where the test is not known.
    internal IEnumerable<Op> Since(Past? test)
    {
        var seen = new HashSet<Past>();
        var todo = new Stack<Past>([this]);
        while (todo.TryPop(out var at))
        {
            if (at == test || !seen.Add(at)) continue;
            foreach (var op in at.Ops) yield return op;
            foreach (var one in at.Before) todo.Push(one);
        }
    }

    private IReadOnlyList<Op> Ops { get; } = ops;
    private Past[] Before { get; } = before;
    internal static Past Start { get; } = new([]);
}

internal sealed partial class HilBuilder
{
    // A test shows a member, or a variable that other functions use, to be less than its type says. TypeScript keeps to
    // that until the function itself writes it. What else has run since is known here, and what it can write is known
    // once the whole program is.
    private readonly List<(Op Op, Past At, Past? Test, HashSet<string> Members, HashSet<Variable> Variables)> facts = [];

    private readonly List<(Function Owner, Op Call)> importedTests = [];

    private void Doubted(Op op, Node path)
    {
        HashSet<string> members = [];
        HashSet<Variable> used = [];
        var at = SkipParentheses(path);
        for (; at.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression or Kind.NonNullExpression or Kind.ParenthesizedExpression; at = at.ExpressionSlot!)
            if (at.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression)
                members.Add(at.Kind == Kind.PropertyAccessExpression ? at.NameSlot!.Text : "[]");
        if (at.Kind == Kind.Identifier && Named(at) is { } symbol && VariableOf(symbol) is { Changes: true, IsCaptured: true } variable)
            used.Add(variable);
        var test = tests.GetValueOrDefault(SourceText(path));
        // spec: CMP-HIL-005(3). `let x: number | string = ""`, a call that writes it, `typeof x === "number"`: x has no type left there,
        // and that comes from the text before the call and not from the test.
        if (test != null && wholeTests.TryGetValue(SourceText(path), out var whole) && whole.At == test &&
            checker.UnprovenRead(SkipParentheses(path)) is { } held && !checker.IsTypeAssignableTo(held, TypeAt(path)))
            test = whole.Before;
        facts.Add((op, past, test, members, used));
    }

    // Takes back every doubt that nothing in the program can bring about. The effects have been worked out.
    // spec: CMP-HIL-004(7)
    internal void Settle(Program program)
    {
        CheckStructuralStores(program);
        if (facts.Count == 0 && shown.Count == 0 && importedTests.Count == 0) return;
        // Implicit helpers run inside the implementation of operations. They
        // are not callbacks that an unknown source call can invoke. Only
        // explicit imports add runtime bodies to source flow analysis.
        if (Project?.RuntimeUnit is { } runtime)
        {
            var files = runtime.Code.Modules.ToDictionary(module => module.File, StringComparer.Ordinal);
            var clients = program.Modules.Skip(runtime.Code.Modules.Count).ToList();
            for (var i = 0; i < clients.Count; i++)
                foreach (var request in clients[i].Requests)
                    if (request.File != null && files.Remove(request.File, out var reached)) clients.Add(reached);
            program = program with { Modules = clients };
        }
        var writes = new Writes(program);
        foreach (var (op, at, test, members, used) in facts)
            if (!at.Since(test).Any(between => writes.Can(between, members, used)))
                op.Relies &= ~Relies.Unchanged;
        // spec: TS-ASSIGN-006(4). A boolean can control a branch without
        // any read using the refinement. Captured bindings can be read elsewhere.
        foreach (var (owner, call) in importedTests)
            if (call.Result?.Type.Shape?.Value is HilShapes.Predicate { Position: var position, Assertion: false } &&
                (uint)position < (uint)call.Parts.Count &&
                (call.Parts[position].Value is Operand.Constant ||
                    call.Parts[position].Value is Operand.Named { Variable: { IsCaptured: false, Changes: false } } name &&
                    !Program.Walk(owner.Body).Any(step => step.Kind == OpKind.Narrow && step.Operands.Contains(name))))
                call.Relies &= ~Relies.PredicateHolds;
        SettleReads(writes);
    }

    // Each path from here, and then what they have in common: a path that leaves does not get there.
    private Region[] Paths(bool mayDoNothing, params Func<Region>[] paths)
    {
        var before = past;
        List<Past> ends = mayDoNothing ? [before] : [];
        List<Region> made = [];
        foreach (var path in paths)
        {
            past = before;
            var region = path();
            made.Add(region);
            if (region.Body is not [.., { Kind: OpKind.Return or OpKind.Throw or OpKind.Break or OpKind.Continue }])
                ends.Add(past);
        }
        past = ends switch { [] => before, [var only] => only, _ => new([], [.. ends]) };
        return [.. made];
    }

    private static List<Op> Events(IEnumerable<Region> regions) => [.. regions.SelectMany(static region => Program.Walk(region.Body)).Where(Writes.IsEvent)];
}
