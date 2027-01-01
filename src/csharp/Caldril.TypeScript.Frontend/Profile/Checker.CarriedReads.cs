using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;

namespace Caldril.TypeScript.Frontend.Checking;

// A default or a literal can carry more than TypeScript says, where a function may have written the place since:
// `let x: number | undefined = undefined; xs.forEach(v => { x = v; }); emit(x ?? "none")`. To TypeScript that default
// is a string, and it can be the number. Where the place it goes to takes both, each expression on the way has the type
// of all that it may hold, and nothing is checked. Where that place relies on the narrower type, the read is checked.
internal sealed partial class Checker
{
    private readonly Dictionary<Node, Type> carriedTypes = [];
    private readonly Dictionary<Symbol, Type> carriedVariables = [];
    // The variables with a type of their own that may have started with another literal, or another object, than TypeScript says.
    private readonly Dictionary<Symbol, Type> doubtfulCopies = [];
    private bool carries;

    // The type of an expression, or of a variable, with what its reads may carry.
    internal Type CarriedTypeAt(Node node) => carriedTypes.TryGetValue(node, out var type) ? type : GetTypeAtLocation(node);
    internal Type CarriedTypeOf(Symbol symbol) => carriedVariables.TryGetValue(symbol, out var type) ? type : GetTypeOfSymbol(symbol);

    // Whether a read of the variable relies on a type that what it was given may not have. Another variable would take it
    // for the same, so a read that goes to one does.
    // spec: CMP-HIL-005(3)
    internal bool ReliesOnDoubt(Symbol variable, Node read, Type type)
    {
        if (!doubtfulCopies.TryGetValue(variable, out var held) || IsTypeAssignableTo(held, type)) return false;
        if (Outermost(read).Parent is { Kind: Kind.VariableDeclaration } or { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken }) return true;
        (carries, takesInferredPlaces) = (true, false);
        try { return !Fits(read, held, type); }
        finally { (carries, takesInferredPlaces) = (false, true); }
    }
    internal bool IsCarried(Node node) => carriedTypes.ContainsKey(node);

    // Asked once the program is checked, before it is lowered.
    // spec: CMP-HIL-005(3,4)
    internal void CarryReads(Predicate<SourceFile> isOwn, Predicate<Symbol> isWritten)
    {
        if (!KeepsNulls) return;
        Dictionary<Node, List<(Node Read, Type Held)>> places = [];
        foreach (var (read, asked) in narrowedReads.ToArray())
        {
            if (read.Parent is null || PatternPart(read) is not null || Carrier(read) is null && !IsCopied(read) ||
                GetSourceFileOfNode(read) is not { } file || !isOwn(file) || carriedTypes.ContainsKey(read)) continue;
            if (UnprovenRead(read) is not { } held || IsTypeAssignableTo(held, asked.Narrowed) && !IsKept(asked.Narrowed)) continue;
            var place = Outermost(read);
            if (!places.TryGetValue(place, out var reads)) places[place] = reads = [];
            reads.Add((read, held));
        }
        if (places.Count == 0) return;
        carries = true;
        takesInferredPlaces = false;
        try
        {
            foreach (var (place, reads) in places)
                if (!reads.Exists(one => carriedTypes.ContainsKey(one.Read))) Carry(place, reads, isWritten);
        }
        finally
        {
            (carries, takesInferredPlaces) = (false, true);
        }
    }

    private void Carry(Node place, List<(Node Read, Type Held)> reads, Predicate<Symbol> isWritten)
    {
        HashSet<Node> supposed = [];
        Dictionary<Symbol, Type> variables = [];
        List<(Symbol Variable, Node Declaration)> typedCopies = [];
        var narrowed = GetTypeAtLocation(place);
        Type? copied = null;
        foreach (var (read, held) in reads) Suppose(read, held);
        try
        {
            // The default can already have the type of all that it may hold: `x ?? 0`.
            var held = Anew(() => GetTypeAtLocation(place));
            if (IsTypeAssignableTo(held, narrowed)) return;
            if (place.Parent is { Kind: Kind.VariableDeclaration } given && given.Type() is not null && given.Name()!.Kind == Kind.Identifier && !IsSeenLater(place, held, narrowed))
                doubtfulCopies[GetSymbolOfDeclaration(given)!] = held;
            if (!Takes(place, narrowed)) return;
            foreach (var read in supposed)
                for (var at = read; at is not null; at = Carrier(at))
                    if (!carriedTypes.ContainsKey(at)) carriedTypes[at] = at == read ? supposedReads[read] : Anew(() => GetTypeAtLocation(at));
            foreach (var (variable, type) in variables) carriedVariables[variable] = type;
            copied = Anew(() => GetTypeAtLocation(place));
        }
        finally
        {
            foreach (var read in supposed) supposedReads.Remove(read);
        }
        // `const y: T = x; emit([y ?? null])`: to TypeScript y is now what x was taken for. Each place its reads go to is asked by itself.
        foreach (var (variable, declaration) in typedCopies)
            foreach (var uses in UsesOf(declaration, variable).GroupBy(Outermost))
                if (!IsTypeIdenticalTo(GetTypeOfExpression(uses.First()), GetTypeOfSymbol(variable)) && !carriedTypes.ContainsKey(uses.Key) &&
                    uses.Any(static use => Carrier(use) is not null))
                    Carry(uses.Key, [.. uses.Select(use => (use, copied!))], isWritten);

        void Suppose(Node read, Type held)
        {
            supposedReads[read] = held;
            supposed.Add(read);
        }

        bool Takes(Node at, Type typed)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            var parent = at.Parent!;
            if (parent is { Kind: Kind.VariableDeclaration } declaration && declaration.Type() is null)
                return TakesVariable(declaration, Carrier(at) is null && supposed.Contains(at));
            var given = Anew(() => GetTypeAtLocation(at));
            if (parent.Kind == Kind.VariableDeclaration && parent.Name()!.Kind == Kind.Identifier && GetSymbolOfDeclaration(parent) is { Declarations.Count: 1 } typedCopy && !isWritten(typedCopy))
                typedCopies.Add((typedCopy, parent));
            return parent.Kind switch
            {
                // The value of an assignment has the type of what it assigns.
                Kind.BinaryExpression when parent.OperatorTokenSlot!.Kind is Kind.EqualsToken => parent.Parent!.Kind == Kind.ExpressionStatement && IsSeenLater(at, given, typed),
                Kind.BinaryExpression => parent.OperatorTokenSlot!.Kind is not (Kind.CommaToken or Kind.QuestionQuestionEqualsToken or Kind.BarBarEqualsToken or Kind.AmpersandAmpersandEqualsToken),
                Kind.ExpressionStatement or Kind.VoidExpression or Kind.TypeOfExpression or Kind.ThrowStatement or Kind.IfStatement or Kind.WhileStatement or
                    Kind.DoStatement or Kind.SwitchStatement or Kind.ForStatement or Kind.CaseClause or Kind.TemplateSpan or Kind.PrefixUnaryExpression or
                    Kind.ConditionalExpression or Kind.AsExpression or Kind.TypeAssertionExpression or Kind.ReturnStatement or
                    Kind.ArrowFunction or Kind.PropertyDeclaration => true,
                Kind.VariableDeclaration => IsSeenLater(at, given, typed),
                Kind.CallExpression or Kind.NewExpression => parent.Expression() != at,
                _ => false,
            } && Fits(at, given, typed);
        }

        // A variable without a type, written once, is stored as what it is given. Every use has to take that.
        bool TakesVariable(Node declaration, bool isCopy)
        {
            if (declaration.Name() is not { Kind: Kind.Identifier } name || IsExportedVariable(declaration)) return false;
            var variable = GetSymbolOfDeclaration(declaration);
            if (variable is null || isWritten(variable) || variable.Declarations is not { Count: 1 }) return false;
            var typed = GetTypeOfSymbol(variable);
            var held = InferredWith(declaration);
            variables[variable] = held;
            var uses = UsesOf(declaration, variable);
            if (uses.Exists(use => use.Parent is { Kind: Kind.TypeQuery or Kind.QualifiedName } || !IsTypeIdenticalTo(GetTypeOfExpression(use), typed))) return false;
            // The lowering checks a plain copy where it is used.
            if (isCopy && !uses.Exists(static use => Carrier(use) is not null)) return false;
            var places = uses.Select(Outermost).Distinct().Select(at => (Place: at, Typed: GetTypeAtLocation(at))).ToList();
            foreach (var use in uses) Suppose(use, held);
            return places.TrueForAll(at => Takes(at.Place, at.Typed));
        }
    }

    // A variable or a member declared with a union has, to TypeScript, the type of what it is given from there on. A read that
    // finds another kind of value stops. One of the same kind, another literal or another object, would pass unseen.
    private bool IsSeenLater(Node value, Type held, Type typed) =>
        GetContextualTypeOf(value) is not { } place || (place.Flags & TypeFlags.Union) == 0 ||
        held.Distributed().All(arm => IsTypeAssignableTo(arm, typed) || !typed.Distributed().Any(one => KindOf(one) == KindOf(arm)));

    private static TypeFlags KindOf(Type type)
    {
        foreach (var kind in (TypeFlags[])[TypeFlags.StringLike, TypeFlags.NumberLike, TypeFlags.BooleanLike, TypeFlags.BigIntLike, TypeFlags.ESSymbolLike, TypeFlags.Undefined | TypeFlags.Void, TypeFlags.Null])
            if ((type.Flags & kind) != 0) return kind;
        return TypeFlags.Object;
    }

    private static bool IsCopied(Node read) => read.Parent is { Kind: Kind.VariableDeclaration } copy && copy.Initializer() == read && copy.Name()!.Kind == Kind.Identifier;

    // The names that stand for the variable in the function or file that declares it, types included.
    private List<Node> UsesOf(Node declaration, Symbol variable)
    {
        var name = declaration.Name()!;
        List<Node> uses = [];
        Find(FindAncestor(declaration, IsFunctionOrSourceFile)!);
        return uses;

        bool Find(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (node.Kind != Kind.Identifier) return ForEachChildAny(node, Find);
            if (node != name && node.Text == name.Text && (IsExpressionNode(node) || node.Parent is { Kind: Kind.ShorthandPropertyAssignment or Kind.TypeQuery or Kind.QualifiedName }) &&
                GetResolvedSymbol(node) == variable) uses.Add(node);
            return false;
        }
    }

    // What the reads in an expression make of its type.
    private Type Anew(Func<Type> ask)
    {
        var (outer, loops, cache) = (readsAsNarrowed, flowLoopStack, flowTypeCache);
        (readsAsNarrowed, flowLoopStack, flowTypeCache) = (true, [], null);
        try { return ask(); }
        finally { (readsAsNarrowed, flowLoopStack, flowTypeCache) = (outer, loops, cache); }
    }

    private static Node Outermost(Node node)
    {
        while (Carrier(node) is { } outer) node = outer;
        return node;
    }

    // The expression around one that passes its value on as it is, or puts it in a literal.
    private static Node? Carrier(Node node) => node.Parent switch
    {
        { Kind: Kind.ParenthesizedExpression or Kind.ArrayLiteralExpression } outer when !IsAssignmentTarget(outer) => outer,
        { Kind: Kind.ConditionalExpression } choice when choice.ConditionSlot != node => choice,
        { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.QuestionQuestionToken or Kind.BarBarToken or Kind.AmpersandAmpersandToken } join => join,
        { Kind: Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment } member when member.Name() != node || member.Kind == Kind.ShorthandPropertyAssignment =>
            member.Parent is { } literal && !IsAssignmentTarget(literal) ? literal : null,
        _ => null,
    };
}
