using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using CheckerType = Caldril.TypeScript.Frontend.Checking.Type;

namespace UpgradeCheck;

// Which of the two absent values a value can be.
[Flags]
internal enum Absent { None = 0, Null = 1, Undefined = 2, Both = Null | Undefined }

// What the type parameters of generic code hold: for each, the sets of absent values that some use of the
// code gives it. `first<number | null>` gives T {null}, and `first<number>` gives it nothing absent. The two
// are kept apart, so that T given null by one call and undefined by another is not taken to be both at once.
internal sealed class TypeParameters
{
    internal static readonly Absent[] Anything = [Absent.None, Absent.Null, Absent.Undefined, Absent.Both];

    private readonly Checker checker;
    private readonly Dictionary<Symbol, Dictionary<Absent, (Node At, CheckerType? From)>> given = [];
    private readonly List<(Symbol Parameter, CheckerType Argument, Node At)> uses = [];
    private readonly HashSet<CheckerType> seen = [];

    internal TypeParameters(Checker checker, IEnumerable<SourceFile> files)
    {
        this.checker = checker;
        foreach (var file in files)
            Visit(file);
        Settle();
    }

    // ---- where type parameters get their types -------------------------------------------------

    private void Visit(Node root)
    {
        var pending = new Stack<Node>([root]);
        while (pending.TryPop(out var node))
        {
            foreach (var child in node.Children)
                pending.Push(child);
            if (node.Kind is Kind.ClassDeclaration or Kind.ClassExpression or Kind.InterfaceDeclaration)
                Inherit(node);
            if (node.Kind is Kind.CallExpression or Kind.NewExpression or Kind.TaggedTemplateExpression)
                Call(node);
            if (Utilities.IsPartOfTypeNode(node) || !Utilities.IsExpressionNode(node))
                continue;
            var type = checker.GetTypeAtLocation(node);
            Instance(type, node);
            UseAsValue(node, type);
        }
    }

    private void Call(Node call)
    {
        for (var signature = checker.GetResolvedSignatureAt(call); signature is { Target: { } target }; signature = target)
            foreach (var parameter in target.TypeParameters ?? [])
                if (signature.Mapper is { } mapper)
                    Give(parameter, TypeMapper.GetMappedType(parameter, mapper), call);
    }

    // Cache<number | null>, wherever it stands in the type of an expression.
    private void Instance(CheckerType type, Node at)
    {
        if (!seen.Add(type))
            return;
        if ((type.Flags & TypeFlags.UnionOrIntersection) != 0)
        {
            foreach (var member in type.Types())
                Instance(member, at);
        }
        else if ((type.ObjectFlags & ObjectFlags.Reference) != 0 && type.Target() is InterfaceType target)
        {
            var arguments = checker.GetTypeArguments(type);
            var parameters = target.TypeParameters();
            for (var i = 0; i < parameters.Count && i < arguments.Count; i++)
            {
                Give(parameters[i], arguments[i], at);
                Instance(arguments[i], at);
            }
        }
        foreach (var argument in type.Alias?.TypeArguments ?? [])
            Instance(argument, at);
    }

    // `class Named<V> extends Cache<V>`, and a generic method that carries out one of an interface: a call
    // through the interface names the interface's own type parameter.
    private void Inherit(Node declaration)
    {
        var bases = new List<CheckerType>();
        foreach (var clause in declaration.HeritageClausesList ?? [])
            foreach (var type in clause.TypesList ?? [])
                bases.Add(checker.GetTypeFromTypeNode(type));
        for (var i = 0; i < bases.Count; i++)
        {
            Instance(bases[i], declaration);
            if ((bases[i].ObjectFlags & (ObjectFlags.ClassOrInterface | ObjectFlags.Reference)) != 0)
                bases.AddRange(checker.GetBaseTypesOf(bases[i]).Where(type => !bases.Contains(type)));
        }
        foreach (var member in declaration.MembersList ?? [])
            if (member.Kind == Kind.MethodDeclaration && member.TypeParametersList is { Count: > 0 } && member.Symbol() is { } method)
                foreach (var type in bases)
                    if (checker.GetPropertyOfType(type, method.Name) is { } inherited)
                        Link(checker.GetTypeOfSymbol(inherited), member, declaration);
    }

    // A generic function that is not called where it is named can be given anything.
    private void UseAsValue(Node node, CheckerType type)
    {
        var outer = node;
        while (outer.Parent is { Kind: Kind.ParenthesizedExpression or Kind.NonNullExpression } parent)
            outer = parent;
        if (outer.Parent is { } user && (user.Kind is Kind.CallExpression or Kind.NewExpression or Kind.TaggedTemplateExpression or Kind.ExpressionWithTypeArguments && user.Expression() == outer ||
            user.Kind == Kind.PropertyAccessExpression && user.Name() == node || user.Kind == Kind.TypeOfExpression))
            return;
        if (node.Kind is Kind.ArrowFunction or Kind.FunctionExpression)
        {
            if (node.TypeParametersList is { Count: > 0 } && checker.GetContextualTypeOf(node) is { } context)
                Link(context, node, node);
            return;
        }
        if ((type.Flags & TypeFlags.Object) == 0 || node.Kind is not (Kind.Identifier or Kind.PropertyAccessExpression or Kind.ElementAccessExpression))
            return;
        foreach (var signature in checker.GetSignaturesOfType(type, SignatureKind.Call))
            foreach (var parameter in signature.TypeParameters ?? [])
                GiveAnything(parameter, node);
    }

    // The type parameters of a function get what those of the type it is called through get.
    private void Link(CheckerType through, Node function, Node at)
    {
        var own = checker.GetSignatureFromDeclarationOf(function).TypeParameters ?? [];
        foreach (var signature in checker.GetSignaturesOfType(checker.GetNonNullableType(through), SignatureKind.Call))
            for (var i = 0; i < own.Count; i++)
            {
                if (signature.TypeParameters is { } theirs && i < theirs.Count)
                    Give(own[i], theirs[i], at);
                else
                    GiveAnything(own[i], at);
            }
    }

    private void GiveAnything(CheckerType parameter, Node at)
    {
        if (parameter.Symbol is { } symbol)
            foreach (var absent in Possible(symbol, parameter))
                Of(symbol).TryAdd(absent, (at, null));
    }

    private void Give(CheckerType parameter, CheckerType argument, Node at)
    {
        if (parameter.Symbol is { } symbol && argument.Symbol != symbol)
            uses.Add((symbol, argument, at));
    }

    private Dictionary<Absent, (Node At, CheckerType? From)> Of(Symbol parameter) =>
        given.TryGetValue(parameter, out var found) ? found : given[parameter] = [];

    // Generic code that generic code uses: until nothing new arrives.
    private void Settle()
    {
        for (var changed = true; changed;)
        {
            changed = false;
            foreach (var (parameter, argument, at) in uses)
                foreach (var held in Environments([argument], unused: false))
                    changed |= Of(parameter).TryAdd(In(argument, held), (at, argument));
        }
    }

    // ---- what a type holds ---------------------------------------------------------------------

    // Every combination of what the type parameters in these types hold, or [] where no use gives them a type.
    // `unused` asks instead what they could hold by their constraints.
    internal IEnumerable<Dictionary<Symbol, Absent>> Environments(IEnumerable<CheckerType> types, bool unused)
    {
        var parameters = new Dictionary<Symbol, CheckerType>();
        foreach (var type in types)
            Collect(type, parameters);
        IEnumerable<Dictionary<Symbol, Absent>> all = [[]];
        foreach (var (symbol, parameter) in parameters)
        {
            var held = unused ? Possible(symbol, parameter) : [.. given.GetValueOrDefault(symbol)?.Keys ?? Enumerable.Empty<Absent>()];
            all = [.. all.SelectMany(environment => held.Select(absent => new Dictionary<Symbol, Absent>(environment) { [symbol] = absent }))];
        }
        return all;
    }

    private Absent[] Possible(Symbol symbol, CheckerType parameter) =>
        checker.GetConstraintOfTypeParameterOf(parameter) is not { } constraint || constraint.Symbol == symbol ? Anything
            : In(constraint, []) is var bound ? [.. Anything.Where(absent => (absent & ~bound) == 0)] : [];

    private static void Collect(CheckerType type, Dictionary<Symbol, CheckerType> into)
    {
        if ((type.Flags & TypeFlags.UnionOrIntersection) != 0)
            foreach (var member in type.Types())
                Collect(member, into);
        else if ((type.Flags & TypeFlags.TypeParameter) != 0 && !Checker.IsThisTypeParameter(type) && type.Symbol is { } symbol)
            into.TryAdd(symbol, type);
    }

    internal Absent In(CheckerType type, Dictionary<Symbol, Absent> held)
    {
        if ((type.Flags & TypeFlags.AnyOrUnknown) != 0)
            return checker.IsErrorType(type) ? Absent.None : Absent.Both;
        if ((type.Flags & (TypeFlags.Undefined | TypeFlags.Void)) != 0)
            return Absent.Undefined;
        if ((type.Flags & TypeFlags.Null) != 0)
            return Absent.Null;
        if ((type.Flags & TypeFlags.Union) != 0)
            return type.Types().Aggregate(Absent.None, (all, member) => all | In(member, held));
        if ((type.Flags & TypeFlags.Intersection) != 0)
            return type.Types().Aggregate(Absent.Both, (all, member) => all & In(member, held));
        if ((type.Flags & TypeFlags.TypeParameter) != 0)
            return Checker.IsThisTypeParameter(type) || type.Symbol is null ? Absent.None
                : held.TryGetValue(type.Symbol, out var absent) ? absent
                : checker.GetBaseConstraintOfType(type) is { } bound && bound != type ? In(bound, held) : Absent.Both;
        if ((type.Flags & TypeFlags.Instantiable) != 0 && (type.Flags & (TypeFlags.StringLike | TypeFlags.Index)) == 0)
            return checker.GetBaseConstraintOfType(type) is { } constraint && constraint != type ? In(constraint, held) : Absent.Both;
        return Absent.None;
    }

    // Why a type parameter of these types can hold `absent`: the first use that gives it, through generic code
    // to the type that has it.
    internal string? Reason(IEnumerable<CheckerType> types, Absent absent, Func<Node, string> place)
    {
        var parameters = new Dictionary<Symbol, CheckerType>();
        foreach (var type in types)
            Collect(type, parameters);
        foreach (var symbol in parameters.Keys)
        {
            var visited = new HashSet<Symbol>();
            for (var at = symbol; visited.Add(at) && given.TryGetValue(at, out var held);)
            {
                var found = held.Where(entry => (entry.Key & absent) == absent).Select(static entry => entry.Value).FirstOrDefault();
                if (found.At is null)
                    break;
                if (found.From is null)
                    return $"'{symbol.Name}' can be anything where the function is passed on, at {place(found.At)}";
                var inner = new Dictionary<Symbol, CheckerType>();
                Collect(found.From, inner);
                if (inner.Count == 0 || (In(found.From, inner.Keys.ToDictionary(static key => key, static _ => Absent.None)) & absent) == absent)
                    return $"'{symbol.Name}' is '{checker.TypeToString(found.From)}' at {place(found.At)}";
                at = inner.Keys.First();
            }
        }
        return null;
    }
}
