using Caldril.TypeScript.Frontend.Findings;
using System.Collections.Immutable;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend;

// `var` written as `let`. The two differ in where the name is known, in what a read before the
// declaration gives, and in whether each turn of a loop has a variable of its own. The repair is
// offered where every use of the names stays in the declaration's block, and keeps the program's
// meaning where none of the other differences can show.
internal sealed class VariableRepairs(Func<Node, Symbol?> symbolOf, SourceSpans spans)
{
    // What one function, or a file outside its functions, declares and names; nested functions included.
    private sealed class Names
    {
        public readonly Dictionary<string, List<Node>> Uses = new(StringComparer.Ordinal);
        public readonly Dictionary<string, List<Node>> Functions = new(StringComparer.Ordinal);
        // The names that `var` declares in this function itself.
        public readonly Dictionary<string, List<Node>> Declarations = new(StringComparer.Ordinal);
    }

    private readonly Dictionary<Node, Names> byContainer = new(ReferenceEqualityComparer.Instance);

    public ImmutableArray<DiagnosticFix> Of(Node list)
    {
        var statement = list.Parent!;
        if ((list.Flags & NodeFlags.Ambient) != 0 || (statement.ModifierFlags() & ModifierFlags.Ambient) != 0 ||
            Scope(list) is not { } scope || list.DeclarationsList is not { Count: > 0 } declarations)
            return [];
        var container = Container(list);
        var names = NamesOf(container);
        var preserves = (statement.ModifierFlags() & ModifierFlags.Export) == 0 && scope.Kind != Kind.CaseBlock;
        // Another file of an import cycle can call a function of this one before it runs.
        var mayBeEntered = scope.Kind == Kind.SourceFile && scope.Statements().Any(static node => node.ModuleSpecifierSlot?.Text.StartsWith('.') == true);
        var isRepeated = Utilities.FindAncestor(list.Parent, node => node == container || AstQueries.IsIterationStatement(node)) is { } loop && loop != container;
        foreach (var declaration in declarations)
        {
            var isSet = declaration.Initializer() is not null || statement.Kind is Kind.ForOfStatement or Kind.ForInStatement;
            foreach (var name in BoundNames(declaration.Name()!))
            {
                var all = names.Declarations[name.Text];
                var others = all.Where(other => other != name).ToList();
                // Another `var` of the name is a variable of its own only where it is set first and neither block holds the other.
                if (others.Any(other => Scope(ListOf(other)) is not { } its || Holds(its, scope) || Holds(scope, its)))
                    return [];
                var uses = names.Uses.GetValueOrDefault(name.Text, []).Where(use => IsOf(use, all)).ToList();
                if (uses.Any(use => !Holds(scope, use) && !others.Any(other => Holds(Scope(ListOf(other))!, use))))
                    return [];
                var own = uses.Where(use => Holds(scope, use)).ToList();
                var isCaptured = own.Any(use => Container(use) != container);
                preserves &= (others.Count == 0 || isSet) && !(isRepeated && (isCaptured || !isSet)) && !(mayBeEntered && isCaptured) &&
                    !IsReachedBefore(name.Text, own, declaration, scope, names);
            }
        }
        var start = spans.Of(list);
        return [new("Declare with 'let'.", [new(start with { Length = "var".Length }, "let")]) { Name = RepairNames.Let, PreservesMeaning = preserves }];
    }

    // Whether code that runs in the block before the variable is set can read or write it: it names the variable, or
    // a function that does, directly or through other functions.
    private static bool IsReachedBefore(string name, List<Node> uses, Node declaration, Node scope, Names names)
    {
        if (uses.All(use => use.Pos >= declaration.End && Container(use) == Container(declaration)))
            return false;
        var reached = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<Node>();
        var list = declaration.Parent!;
        foreach (var other in list.DeclarationsList!.TakeWhile(other => other != declaration))
            pending.Push(other);
        if (declaration.Initializer() is { } initializer)
            pending.Push(initializer);
        if (list.Parent!.Kind is Kind.ForOfStatement or Kind.ForInStatement)
            pending.Push(list.Parent.Expression()!);
        // A function runs only where something names it.
        foreach (var statement in StatementsOf(scope).Where(statement => statement.End <= list.Pos && statement.Kind != Kind.FunctionDeclaration))
            pending.Push(statement);
        while (pending.TryPop(out var node))
        {
            CompilationBudget.Checkpoint();
            if (IsUse(node) && reached.Add(node.Text))
            {
                if (node.Text == name)
                    return true;
                foreach (var function in names.Functions.GetValueOrDefault(node.Text, []))
                    pending.Push(function.Body()!);
            }
            foreach (var child in node.Children)
                pending.Push(child);
        }
        return false;
    }

    private static IEnumerable<Node> StatementsOf(Node scope) =>
        scope.Kind == Kind.CaseBlock ? (scope.ClausesList ?? []).SelectMany(static clause => clause.Statements()) : scope.Statements();

    private Names NamesOf(Node container)
    {
        if (byContainer.TryGetValue(container, out var names))
            return names;
        byContainer.Add(container, names = new());
        var pending = new Stack<Node>(container.Children);
        while (pending.TryPop(out var node))
        {
            CompilationBudget.Checkpoint();
            if (IsUse(node))
                Add(names.Uses, node.Text, node);
            else if (node.Kind == Kind.FunctionDeclaration && node.Body() is not null && node.Name() is { } name)
                Add(names.Functions, name.Text, node);
            else if (node.Kind == Kind.VariableDeclarationList && (node.Flags & NodeFlags.BlockScoped) == 0 && Container(node) == container)
            {
                foreach (var bound in node.DeclarationsList!.SelectMany(static declaration => BoundNames(declaration.Name()!)))
                    Add(names.Declarations, bound.Text, bound);
            }
            foreach (var child in node.Children)
                pending.Push(child);
        }
        return names;

        static void Add(Dictionary<string, List<Node>> lists, string name, Node node)
        {
            if (!lists.TryGetValue(name, out var list))
                lists.Add(name, list = []);
            list.Add(node);
        }
    }

    // Any identifier that is not the name of a declaration or a member. `{ x }` names a variable too.
    private static bool IsUse(Node node) => node.Kind == Kind.Identifier && node.Parent is { } parent &&
        (parent.Kind == Kind.ShorthandPropertyAssignment ||
            !Utilities.IsDeclarationName(node) && !Utilities.IsRightSideOfQualifiedNameOrPropertyAccess(node) && parent.PropertyName() != node);

    // A use of another variable with the name is not one of these. When in doubt it is.
    private bool IsOf(Node use, List<Node> declared) =>
        use.Parent!.Kind == Kind.ShorthandPropertyAssignment || symbolOf(use)?.ValueDeclaration is not { } declaration ||
        declared.Any(name => name.Parent == declaration);

    private static IEnumerable<Node> BoundNames(Node name) => name.Kind == Kind.Identifier ? [name]
        : (name.ElementsList ?? []).Where(static element => element.Name() is not null).SelectMany(static element => BoundNames(element.Name()!));

    private static Node ListOf(Node name) => Utilities.FindAncestor(name, static node => node.Kind == Kind.VariableDeclarationList)!;

    // The block that a `let` in the list's place belongs to; none where only a statement can stand.
    private static Node? Scope(Node list) => list.Parent switch
    {
        { Kind: Kind.ForStatement or Kind.ForOfStatement or Kind.ForInStatement } loop => loop,
        { Kind: Kind.VariableStatement, Parent: { Kind: Kind.Block or Kind.SourceFile or Kind.ModuleBlock } block } => block,
        { Kind: Kind.VariableStatement, Parent: { Kind: Kind.CaseClause or Kind.DefaultClause } clause } => clause.Parent,
        _ => null,
    };

    private static Node Container(Node node) => Utilities.FindAncestor(node.Parent, static ancestor => Utilities.IsFunctionLike(ancestor) ||
        ancestor.Kind is Kind.ClassStaticBlockDeclaration or Kind.PropertyDeclaration or Kind.ModuleBlock or Kind.SourceFile)!;

    private static bool Holds(Node outer, Node inner) => Utilities.FindAncestor(inner, node => node == outer) is not null;
}
