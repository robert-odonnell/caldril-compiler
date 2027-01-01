using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

// spec: TS-ASSIGN-016, TS-ASSIGN-017, TS-PATTERN-002
// A variable declared `let x;` or with `[]` alone. TypeScript types a read of it by the assignments that reach the read
// in the code around the declaration, and takes no notice of one that other code makes. So no other code may make one,
// and no other file reads such a variable.
internal sealed partial class Checker
{
    // The names that assign each such variable, by the file that declares it.
    private readonly Dictionary<SourceFile, Dictionary<Symbol, List<Node>>> evolvingWrites = [];

    // The variable without a type of its own that the name reads.
    private Symbol? EvolvingVariableOf(Node name) =>
        name.Kind == Kind.Identifier && GetResolvedSymbol(name) is { ValueDeclaration.Kind: Kind.VariableDeclaration } symbol && GetTypeOfSymbol(symbol) == autoType ? symbol : null;

    // spec: CMP-HIL-006(15). A subtype dropped from the read type can
    // still hold a narrower writable member. Keep each reaching type,
    // including the narrowing tests between its assignment and the use.
    internal Type? EvolvingReceiver(Node read)
    {
        if (EvolvingVariableOf(read) is not { } local) return null;
        var held = HeldType(null, read, autoType, UndefinedType, CodeAround(local.ValueDeclaration!), keepAll: true);
        return (held.Flags & TypeFlags.Union) != 0 ? GetNonNullableType(held) : null;
    }

    private List<Node> EvolvingWrites(Symbol variable)
    {
        var file = GetSourceFileOfNode(variable.ValueDeclaration!)!;
        if (!evolvingWrites.TryGetValue(file, out var writes))
        {
            evolvingWrites[file] = writes = [];
            Collect(file);
        }
        return writes.GetValueOrDefault(variable) ?? [];

        void Collect(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (node.Kind == Kind.Identifier && GetAssignmentTargetKind(node) != AssignmentKind.None && EvolvingVariableOf(node) is { } assigned)
            {
                if (!writes.TryGetValue(assigned, out var names))
                    writes[assigned] = names = [];
                names.Add(node);
            }
            foreach (var child in node.Children)
                Collect(child);
        }
    }

    // What an assignment stores.
    private Type EvolvingWriteType(Node name)
    {
        var target = name;
        while (target.Parent is { Kind: Kind.ParenthesizedExpression } parentheses)
            target = parentheses;
        return GetAssignmentTargetKind(name) == AssignmentKind.Compound ? GetBaseTypeOfLiteralType(GetTypeOfExpression(target.Parent!)) :
            StoredInEvolving(name, GetWidenedLiteralType(GetAssignedType(target)));
    }

    // The original literal type for each widened type given by a declaration.
    private readonly Dictionary<Type, Type> literalOf = [];

    private readonly HashSet<Symbol> addedByWidening = [];

    private bool IsAddedByWidening(Type type, string name) => GetPropertyOfType(type, name) is { } member && addedByWidening.Contains(member);

    // spec: TS-ASSIGN-016(5)
    // `"a" in l[0] ? l[0].a : l[0].b`: until a declaration takes them, TypeScript has the types of the literals as they are
    // written, so an object that has an `a` is not the `{ b: string }`. `const x = l[0]` takes them: `x` is of
    // `{ a: number; b?: undefined } | { a?: undefined; b: string }`, and `x.a` can be undefined.
    private bool ReadsOpenLiterals(Node reference)
    {
        while (reference.Kind is Kind.ElementAccessExpression or Kind.PropertyAccessExpression or Kind.ParenthesizedExpression or Kind.NonNullExpression)
            reference = reference.Expression()!;
        return reference.Kind == Kind.Identifier && GetResolvedSymbol(reference) is { ValueDeclaration.Kind: Kind.VariableDeclaration } variable && GetTypeOfSymbol(variable) is var type &&
            (type == autoType || type == autoArrayType);
    }

    private readonly Dictionary<Symbol, Dictionary<Node, WideningContext>> evolvingLiterals = [];
    private readonly Dictionary<(WideningContext, Type), Type> storedInEvolving = [];

    // spec: TS-ASSIGN-016(5)
    // The type at which such a variable holds a value that it is assigned. TypeScript keeps the types of object literals
    // open until a declaration takes them, and gives each then the members of the others that reach that place:
    // `const w = x` is of `{ a: number; b?: undefined } | { a?: undefined; b: string }`. An object has one layout, so
    // each literal has from the start the members of all the literals that some read may find in its place.
    // Only their names are asked for, which are written there: a value may itself read the variable.
    private Type StoredInEvolving(Node name, Type assigned)
    {
        // `[]` alone stays the list that its writes give a type.
        if ((assigned.ObjectFlags & ObjectFlags.RequiresWidening) == 0 || GetElementTypeOfArrayType(assigned) is { Flags: var element } && (element & TypeFlags.Never) != 0)
            return assigned;
        if (AssignedExpression(name) is not { } value || !LiteralsOf(value).Any() || EvolvingVariableOf(name) is not { } variable)
            return Opened(GetWidenedType(assigned));
        if (!evolvingLiterals.TryGetValue(variable, out var contexts))
            evolvingLiterals[variable] = contexts = LiteralContexts(variable);
        if (!contexts.TryGetValue(name, out var context))
            return Opened(GetWidenedType(assigned));
        if (!storedInEvolving.TryGetValue((context, assigned), out var stored))
            storedInEvolving[(context, assigned)] = stored = Opened(GetWidenedTypeWithContext(assigned, context));
        return stored;
    }

    // The type that such a variable holds an object literal at, and the one that a declaration gives it.
    private readonly Dictionary<Type, Type> openLiterals = [];
    private readonly Dictionary<Type, Type> openedLiterals = [];

    // spec: TS-ASSIGN-016(5)
    // The type that a declaration gives a literal says less than the literal's own, which stands for both in a union. TypeScript
    // makes the declaration's last, and so finds it first. Here it can be made earlier, when the value of a variable is asked for.
    private void LeaveOutClosed(List<Type> types)
    {
        if (types.Exists(type => IsObjectLiteralType(type) || IsOpenLiteral(type)))
            types.RemoveAll(closed => literalOf.TryGetValue(closed, out var literal) && types.Exists(type => type != closed &&
                (openLiterals.GetValueOrDefault(type) == closed || IsObjectLiteralType(type) && GetRegularTypeOfObjectLiteral(type) == GetRegularTypeOfObjectLiteral(literal))));
    }

    private bool IsOpenLiteral(Type type) => openLiterals.ContainsKey(type);

    // spec: TS-ASSIGN-016(5)
    // `[x, w]` for an `x` that is assigned `{ a: 1 }` and a `w` of `{ a: number; b: string }`: until a declaration takes the
    // literal, TypeScript knows that its object has no `b`, so a list of both keeps both types. The type that `x` has here has its
    // final members, and still says that.
    private Type Opened(Type type)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (openedLiterals.TryGetValue(type, out var known))
            return known;
        var opened = type;
        if ((type.Flags & TypeFlags.Union) != 0)
        {
            var members = SameMap(type.Types(), Opened);
            if (members != type.Types())
                opened = GetUnionTypeEx(members, UnionReduction.Literal, null, null);
        }
        else if (IsArrayType(type))
        {
            var elements = SameMap(GetTypeArguments(type), Opened);
            if (elements != GetTypeArguments(type))
                opened = CreateTypeReference(type.Target()!, [.. elements]);
        }
        else if (literalOf.ContainsKey(type))
        {
            var members = new SymbolTable();
            foreach (var member in GetPropertiesOfObjectType(type))
                members.Set(member.Name, (member.Flags & SymbolFlags.Property) != 0 && GetTypeOfSymbol(member) is var given && Opened(given) is var inner && inner != given ? CreateSymbolWithType(member, inner) : member);
            opened = NewAnonymousType(type.Symbol, members, null, null, [.. GetIndexInfosOfType(type)]);
            opened.ObjectFlags |= type.ObjectFlags & (ObjectFlags.JSLiteral | ObjectFlags.NonInferrableType) | ObjectFlags.ContainsObjectOrArrayLiteral;
            openLiterals[opened] = type;
        }
        return openedLiterals[type] = opened;
    }

    private readonly Dictionary<(Type, WideningContext), Type> withSiblings = [];

    // spec: TS-ASSIGN-016(5)
    // `a.push(...b)`: the items of `b` were given the members of each other, and get those of the items of `a` in the same way
    // when a declaration takes the list of both.
    private Type WithSiblings(Type closed, WideningContext context)
    {
        if (withSiblings.TryGetValue((closed, context), out var known)) return known;
        var missing = GetPropertiesOfContext(context).Where(member => GetPropertyOfType(closed, member.Name) is null).ToList();
        if (missing.Count == 0) return withSiblings[(closed, context)] = closed;
        var members = new SymbolTable();
        foreach (var member in GetPropertiesOfObjectType(closed)) members.Set(member.Name, member);
        foreach (var member in missing) members.Set(member.Name, GetUndefinedProperty(member));
        var result = NewAnonymousType(closed.Symbol, members, null, null, [.. GetIndexInfosOfType(closed)]);
        result.ObjectFlags |= closed.ObjectFlags & (ObjectFlags.JSLiteral | ObjectFlags.NonInferrableType);
        literalOf[result] = literalOf[closed];
        return withSiblings[(closed, context)] = result;
    }

    // The members of the literals that each assignment of the variable is read together with.
    private Dictionary<Node, WideningContext> LiteralContexts(Symbol variable)
    {
        var writes = EvolvingWrites(variable);
        var group = writes.ToDictionary(static write => write, static write => write);
        var declaring = FindAncestor(variable.ValueDeclaration, IsFunctionOrSourceFile);
        var reads = new List<Node>();
        // Another function, or another file, may read what any assignment stored, and may write between any two places.
        var isShared = IsExported(variable) || writes.Any(write => FindAncestor(write, IsFunctionOrSourceFile) != declaring);
        if (writes.Count > 1 && !isShared)
            Collect(declaring!);
        if (isShared)
            foreach (var write in writes)
                Join(writes[0], write);
        else
            foreach (var read in reads)
                JoinReaching(read);
        var contexts = new Dictionary<Node, WideningContext>();
        foreach (var together in writes.GroupBy(Find))
        {
            var context = LiteralContextOf([.. together.Select(AssignedExpression).OfType<Node>().SelectMany(LiteralsOf)], null, "");
            foreach (var write in together)
                contexts[write] = context;
        }
        return contexts;

        void Collect(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (node.Kind == Kind.Identifier && node.Text == variable.Name && !IsRightSideOfQualifiedNameOrPropertyAccess(node) && (IsExpressionNode(node) || node.Parent!.Kind is Kind.ShorthandPropertyAssignment or Kind.ExportSpecifier or Kind.ExportAssignment) &&
                (GetAssignmentTargetKind(node) != AssignmentKind.Definite || AssignedExpression(node)?.Parent!.OperatorTokenSlot!.Kind is not (null or Kind.EqualsToken)) && EvolvingVariableOf(node) == variable)
            {
                reads.Add(node);
                isShared |= FindAncestor(node, IsFunctionOrSourceFile) != declaring || node.Parent!.Kind is Kind.ExportSpecifier or Kind.ExportAssignment;
            }
            foreach (var child in node.Children)
                Collect(child);
        }

        Node Find(Node write)
        {
            while (group[write] != write)
                write = group[write];
            return write;
        }

        void Join(Node one, Node other) => group[Find(other)] = Find(one);

        // `x ??= value` keeps what the variable holds where it does not store the value, so a read finds either.
        void JoinReaching(Node read)
        {
            Node? first = null;
            var seen = new HashSet<FlowNode>();
            var pending = new Stack<FlowNode>();
            Push(GetFlowNodeOfNode(read));
            while (pending.TryPop(out var flow))
            {
                if ((flow.Flags & FlowFlags.Assignment) != 0 && flow.Node is { } written && group.ContainsKey(written))
                {
                    Join(first ??= written, written);
                    continue;
                }
                Push(flow.Antecedent);
                for (var path = flow.Antecedents; path is not null; path = path.Next)
                    Push(path.Flow);
                if ((flow.Flags & FlowFlags.ReduceLabel) != 0 && flow.Node is FlowReduceLabelData reduced)
                    for (var path = reduced.Antecedents; path is not null; path = path.Next)
                        Push(path.Flow);
            }

            void Push(FlowNode? flow)
            {
                if (flow is not null && seen.Add(flow))
                    pending.Push(flow);
            }
        }
    }

    private static bool IsExported(Symbol variable) => (GetCombinedModifierFlags(variable.ValueDeclaration!) & ModifierFlags.Export) != 0 || variable.ExportSymbol is not null;

    // `value` in `x = value`.
    private static Node? AssignedExpression(Node name)
    {
        while (name.Parent is { Kind: Kind.ParenthesizedExpression } parentheses)
            name = parentheses;
        return name.Parent is { Kind: Kind.BinaryExpression } assignment && assignment.LeftSlot == name &&
            assignment.OperatorTokenSlot!.Kind is Kind.EqualsToken or Kind.QuestionQuestionEqualsToken or Kind.BarBarEqualsToken or Kind.AmpersandAmpersandEqualsToken &&
            !IsDestructuringDefault(assignment) ? assignment.RightSlot : null;
    }

    private static bool IsDestructuringDefault(Node assignment) =>
        assignment.Parent!.Kind == Kind.ArrayLiteralExpression && IsDestructuringAssignmentTarget(assignment.Parent) ||
        assignment.Parent.Kind == Kind.PropertyAssignment && IsDestructuringAssignmentTarget(assignment.Parent.Parent!);

    // The object literals that an expression may give as its value.
    private static IEnumerable<Node> LiteralsOf(Node value)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        while (PassesOn(value) || IsConstAssertion(value))
            value = value.Expression()!;
        return value.Kind switch
        {
            Kind.ObjectLiteralExpression => [value],
            Kind.ConditionalExpression => [.. LiteralsOf(value.WhenTrueSlot!), .. LiteralsOf(value.WhenFalseSlot!)],
            Kind.BinaryExpression when value.OperatorTokenSlot!.Kind is Kind.QuestionQuestionToken or Kind.BarBarToken or Kind.AmpersandAmpersandToken =>
                [.. LiteralsOf(value.LeftSlot!), .. LiteralsOf(value.RightSlot!)],
            Kind.BinaryExpression when value.OperatorTokenSlot!.Kind == Kind.CommaToken => LiteralsOf(value.RightSlot!),
            _ => [],
        };
    }

    // The members of object literals, and those of the literals in them, as getPropertiesOfContext lists them from types.
    private WideningContext LiteralContextOf(List<Node> literals, WideningContext? parent, string name)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var context = new WideningContext { Parent = parent, PropertyName = name, Siblings = [], ResolvedProperties = [] };
        var nested = new Dictionary<string, List<Node>>(StringComparer.Ordinal);
        foreach (var literal in literals.Where(static literal => literal.PropertiesList!.All(static member => member.Kind != Kind.SpreadAssignment)))
            foreach (var member in literal.PropertiesList!)
            {
                if (!HasBindableName(member) || GetSymbolOfDeclaration(member) is not { } symbol)
                    continue;
                if (!nested.TryGetValue(symbol.Name, out var inner))
                {
                    nested[symbol.Name] = inner = [];
                    context.ResolvedProperties.Add(symbol);
                }
                if (member.Kind == Kind.PropertyAssignment)
                    inner.AddRange(LiteralsOf(member.Initializer()!));
            }
        foreach (var (member, inner) in nested)
            (context.ChildContexts ??= new(StringComparer.Ordinal))[member] = LiteralContextOf(inner, context, member);
        return context;
    }

    // The type at which an object or array literal, or a join of some, is built that such a variable is assigned, alone or
    // inside another literal. Null for any other expression.
    internal Type? PlaceInEvolving(Node expression)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (expression.Kind is not (Kind.ObjectLiteralExpression or Kind.ArrayLiteralExpression or Kind.ConditionalExpression or Kind.BinaryExpression) && !PassesOn(expression) && !IsConstAssertion(expression) ||
            expression.Parent is not { } parent)
            return null;
        if (PassesOn(parent) || IsConstAssertion(parent) || PassesContext(parent, expression) && parent.Kind is Kind.ConditionalExpression or Kind.BinaryExpression)
            return PlaceInEvolving(parent);
        switch (parent.Kind)
        {
            case Kind.BinaryExpression when parent.RightSlot == expression && SkipParentheses(parent.LeftSlot!) is { Kind: Kind.Identifier } name && AssignedExpression(name) == expression && !IsEmptyArrayLiteral(expression) &&
                (GetTypeOfExpression(expression).ObjectFlags & ObjectFlags.RequiresWidening) != 0 && EvolvingVariableOf(name) is not null:
                return EvolvingWriteType(name);
            case Kind.PropertyAssignment when parent.Parent is { Kind: Kind.ObjectLiteralExpression } literal && PlaceInEvolving(literal) is { } owner &&
                HasBindableName(parent) && GetSymbolOfDeclaration(parent) is { } symbol:
                return GetTypeOfPropertyOfContextualTypeEx(GetNonNullableType(owner), symbol.Name, ValueSymbolLinksOf(symbol).NameType) is { } slot ? GetNonNullableType(slot) : null;
            case Kind.ArrayLiteralExpression when PlaceInEvolving(parent) is { } array:
                var elements = parent.ElementsList!;
                return GetContextualTypeForElementExpression(GetNonNullableType(array), elements.IndexOf(expression), elements.Count,
                    elements.FindIndex(static element => element.Kind == Kind.SpreadElement), elements.FindLastIndex(static element => element.Kind == Kind.SpreadElement));
            default:
                return null;
        }
    }

    // The function, class field, namespace or file whose code the node runs with. TypeScript follows a static block and a
    // function that is called where it is written as part of the code around them.
    internal static Node CodeAround(Node node) => FindAncestor(node.Parent, static n => IsSourceFile(n) || IsModuleBlock(n) || IsPropertyDeclaration(n) ||
        IsFunctionLike(n) && (GetImmediatelyInvokedFunctionExpression(n) is null || n.AsteriskTokenSlot is not null || (n.ModifierFlags() & ModifierFlags.Async) != 0))!;

    // spec: TS-ASSIGN-017(1)
    // `console.log(last)` takes any value, so what it is given is read as `unknown` where a function that TypeScript does not follow
    // assigns `last`. The slot holds the value that was stored, whatever TypeScript takes it for there.
    private bool IsPrinted(Node name)
    {
        var used = name;
        while (used.Parent is { Kind: Kind.ParenthesizedExpression } around)
            used = around;
        return used.Parent is { Kind: Kind.CallExpression } call && call.Expression() != used && call.Expression() is { Kind: Kind.PropertyAccessExpression } called &&
            called.Expression() is { Kind: Kind.Identifier, Text: "console" } console && GetResolvedSymbol(console).ValueDeclaration is { } declared && GetSourceFileOfNode(declared)!.IsDeclarationFile;
    }

    private readonly Dictionary<Symbol, bool> unseenWrites = [];

    // As UnseenWrite says, without asking for the type of any variable: this is asked while types are being found.
    private bool HasUnseenWrite(Symbol variable)
    {
        if (!unseenWrites.TryGetValue(variable, out var known))
            unseenWrites[variable] = known = variable.ValueDeclaration is { } declaration && Writes(GetSourceFileOfNode(declaration)!, CodeAround(declaration));
        return known;

        bool Writes(Node node, Node around) => node.Kind == Kind.Identifier && node.Text == variable.Name && GetAssignmentTargetKind(node) != AssignmentKind.None &&
            CodeAround(node) != around && GetResolvedSymbol(node) == variable || node.Children.Any(child => Writes(child, around));
    }
}
