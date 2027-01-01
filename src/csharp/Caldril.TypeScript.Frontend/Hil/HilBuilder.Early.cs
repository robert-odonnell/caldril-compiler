using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

// What is read before it has a value. A field is undefined until its own line has run, and a method that a constructor calls, or a
// function that `this` is given to, can read it before. Its type does not say so, and TypeScript only looks at what the constructor reads
// itself. The same goes for a variable without a first value that a function uses, and for all that `x!: T` is said of.
internal sealed partial class HilBuilder
{
    // The reads that can come too early, and the places where an object is handed on that is not finished.
    private HashSet<Node>? early;
    // The fields that no constructor gives a value, and those that a class only says it has: `declare cause: string`.
    private readonly HashSet<Node> never = [], declaredOnly = [];

    private Relies TooEarly(Node read, Symbol? symbol)
    {
        early ??= Early();
        return early.Contains(read) || symbol is not null && never.Count > 0 && Declarations(symbol).Any(never.Contains) || symbol is not null && Declarations(symbol).Any(declaredOnly.Contains) ? Relies.FirstValue : Relies.None;
    }

    // Whether all that an object shows has a value once it is made.
    private Relies Finished(Node? @class)
    {
        early ??= Early();
        for (var seen = new HashSet<Node>(); @class is not null && seen.Add(@class); @class = Extended(@class) is { } extends ? ClassNamed(SkipParentheses(extends)) : null)
            if (@class.Members().Any(never.Contains)) return Relies.FirstValue;
        return Relies.None;
    }

    // `this` where another gets it.
    private Operand Handed(Node @this)
    {
        var whole = This(@this);
        return (early ??= Early()).Contains(@this) ? Emit(new Op(OpKind.Claim) { Operands = [whole], From = whole.TypeOf, Detail = "finished", Relies = Relies.FirstValue, At = At(@this) }, whole.TypeOf) : whole;
    }

    // Whether a value of the type is there, by what the type says.
    private bool SaysItIsThere(Type type) => (type.Flags & (TypeFlags.AnyOrUnknown | TypeFlags.Undefined | TypeFlags.Void | TypeFlags.Never)) == 0 && ((type.Flags & TypeFlags.Union) == 0 || type.Types().All(SaysItIsThere));

    private HashSet<Node> Early()
    {
        HashSet<Node> found = [];
        foreach (var file in functions.Keys.OfType<SourceFile>().ToList())
            Classes(file);
        return found;

        void Classes(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (IsClassLike(node) && !HasSyntacticModifier(node, ModifierFlags.Ambient)) new Making(this, node, found).Run();
            foreach (var child in node.Children) Classes(child);
        }
    }

    // One class while it, and then an object of it, is being made.
    private sealed class Making(HilBuilder builder, Node @class, HashSet<Node> found)
    {
        private const int Most = 100_000;
        private readonly HashSet<Node> running = [];
        private int walked;
        private bool isStatic;

        internal void Run()
        {
            var members = @class.Members();
            builder.declaredOnly.UnionWith(members.Where(member => member.Kind == Kind.PropertyDeclaration && HasSyntacticModifier(member, ModifierFlags.Ambient) && member.PostfixTokenSlot?.Kind != Kind.QuestionToken && member.Symbol() is { } symbol && builder.SaysItIsThere(builder.checker.GetTypeOfSymbol(symbol))));
            isStatic = true;
            var unset = members.Where(static member => member.Kind == Kind.PropertyDeclaration && HasSyntacticModifier(member, ModifierFlags.Static)).Where(IsSure).ToHashSet();
            if (unset.Count > 0)
            {
                foreach (var member in members)
                    if (member.Kind == Kind.ClassStaticBlockDeclaration) Statements(member.BodySlot!.Statements(), unset);
                    else if (member.Kind == Kind.PropertyDeclaration && HasSyntacticModifier(member, ModifierFlags.Static)) Field(member, unset);
                builder.never.UnionWith(unset);
            }
            isStatic = false;
            unset = Fields(@class);
            if (unset.Count == 0 && Below().All(below => Fields(below).Count == 0)) return;
            var made = Constructor(@class);
            // By the older rule these are written before the fields, and by the standard's after them.
            if (builder.options.UseDefineForClassFields == false) unset.ExceptWith(ParameterFields(@class));
            foreach (var member in members.Where(static member => member.Kind == Kind.PropertyDeclaration && !HasSyntacticModifier(member, ModifierFlags.Static)))
                Field(member, unset);
            unset.ExceptWith(ParameterFields(@class));
            if (made is not null) Statements(made.BodySlot!.Statements(), unset);
            // One that a class below has to give has its value once that is made.
            unset.RemoveWhere(static member => HasSyntacticModifier(member, ModifierFlags.Abstract));
            builder.never.UnionWith(unset);
        }

        private bool IsSure(Node field) => field.PostfixTokenSlot?.Kind != Kind.QuestionToken && !HasSyntacticModifier(field, ModifierFlags.Ambient) && field.Symbol() is { } symbol && builder.SaysItIsThere(builder.checker.GetTypeOfSymbol(symbol));

        private HashSet<Node> Fields(Node @class) => [.. @class.Members().Where(static member => member.Kind == Kind.PropertyDeclaration && !HasSyntacticModifier(member, ModifierFlags.Static)).Concat(ParameterFields(@class)).Where(IsSure)];

        private IEnumerable<Node> Below() => @class.Symbol() is { } symbol ? builder.Derived(symbol) : [];

        private void Field(Node member, HashSet<Node> unset)
        {
            if (HasSyntacticModifier(member, ModifierFlags.Abstract)) return;
            // A function that a field holds runs when it is called.
            if (member.InitializerSlot is { } first && !IsFunctionLikeDeclaration(SkipParentheses(first))) Walk(first, unset);
            if (member.InitializerSlot is not null) unset.Remove(member);
        }

        private void Statements(IReadOnlyList<Node> statements, HashSet<Node> unset)
        {
            foreach (var statement in statements) Walk(statement, unset);
        }

        // What runs on one side only: what it gives a value has none for sure afterwards.
        private HashSet<Node> Aside(Node? node, HashSet<Node> unset)
        {
            HashSet<Node> after = [.. unset];
            if (node is not null) Walk(node, after);
            return after;
        }

        private static void Join(HashSet<Node> unset, params (Node? Node, HashSet<Node> After)[] sides)
        {
            var going = sides.Where(static side => side.Node is null || !Leaves(side.Node)).Select(static side => side.After).ToList();
            if (going.Count > 0) unset.RemoveWhere(field => going.TrueForAll(after => !after.Contains(field)));
        }

        private void Walk(Node node, HashSet<Node> unset)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (++walked > Most) return;
            switch (node.Kind)
            {
                case Kind.IfStatement:
                    Walk(node.ExpressionSlot!, unset);
                    Join(unset, (node.StatementSlot, Aside(node.StatementSlot, unset)), (node.ElseStatementSlot, Aside(node.ElseStatementSlot, unset)));
                    return;
                case Kind.ConditionalExpression:
                    Walk(node.ConditionSlot!, unset);
                    Join(unset, (null, Aside(node.WhenTrueSlot, unset)), (null, Aside(node.WhenFalseSlot, unset)));
                    return;
                case Kind.BinaryExpression when node.OperatorTokenSlot!.Kind is Kind.AmpersandAmpersandToken or Kind.BarBarToken or Kind.QuestionQuestionToken:
                    Walk(node.LeftSlot!, unset);
                    Aside(node.RightSlot, unset);
                    return;
                case Kind.BinaryExpression when node.OperatorTokenSlot!.Kind == Kind.EqualsToken && Own(node.LeftSlot!) is { } field:
                    Walk(node.RightSlot!, unset);
                    unset.Remove(field);
                    return;
                case Kind.WhileStatement or Kind.ForStatement or Kind.ForInStatement or Kind.ForOfStatement or Kind.SwitchStatement:
                    foreach (var part in node.Children) Aside(part, unset);
                    return;
                case Kind.CaseClause or Kind.DefaultClause:
                    foreach (var part in node.Children) Aside(part, unset);
                    return;
                case Kind.TryStatement:
                    var parts = Parts(node);
                    HashSet<Node> before = [.. unset], tried = Aside(parts.Tried, unset);
                    if (parts.Caught is { } caught) Join(unset, (parts.Tried, tried), (caught, Aside(caught, before)));
                    else Join(unset, (parts.Tried, tried));
                    if (parts.Last is { } last) Walk(last, unset);
                    return;
                case Kind.CallExpression or Kind.NewExpression:
                    Call(node, unset);
                    return;
                case Kind.PropertyAccessExpression or Kind.ElementAccessExpression:
                    if (node.ExpressionSlot!.Kind != Kind.ThisKeyword) Walk(node.ExpressionSlot, unset);
                    if (node.Kind == Kind.ElementAccessExpression) Walk(node.ArgumentExpression()!, unset);
                    if (Own(node) is { } read && unset.Contains(read) && !(node.Parent is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken } given && given.LeftSlot == node)) found.Add(node);
                    else if (IsOwner(node.ExpressionSlot) && builder.SymbolOf(node) is { } member && (member.Flags & SymbolFlags.Accessor) != 0)
                        foreach (var getter in Declarations(member).Where(static one => one.Kind == Kind.GetAccessor && one.BodySlot is not null)) Runs(getter, unset);
                    return;
                case Kind.ThisKeyword:
                    if ((unset.Count > 0 || !isStatic && Below().Any(below => Fields(below).Count > 0)) && IsHandedOn(node, unset)) found.Add(node);
                    return;
                case Kind.ArrowFunction when node.Parent is { Kind: Kind.CallExpression or Kind.NewExpression or Kind.VariableDeclaration }:
                    // It can run at once.
                    Aside(node.BodySlot, unset);
                    return;
            }
            if (IsFunctionLikeDeclaration(node) || IsClassLike(node) || IsPartOfTypeNode(node)) return;
            foreach (var child in node.Children) Walk(child, unset);
        }

        private bool IsOwner(Node expression) => SkipParentheses(expression) is var owner && (owner.Kind == Kind.ThisKeyword ||
            isStatic && owner.Kind == Kind.Identifier && builder.Named(owner) is { } named && Declarations(named).Contains(@class));

        // The field of this object, or of the class, that the member is.
        private Node? Own(Node access)
        {
            access = SkipParentheses(access);
            if (access.Kind is not (Kind.PropertyAccessExpression or Kind.ElementAccessExpression) || !IsOwner(access.ExpressionSlot!)) return null;
            return builder.SymbolOf(access) is { } symbol ? Declarations(symbol).FirstOrDefault(static one => one.Kind is Kind.PropertyDeclaration or Kind.Parameter) : null;
        }

        private static bool IsHandedOn(Node @this, HashSet<Node> unset)
        {
            var at = @this;
            while (at.Parent is { Kind: Kind.ParenthesizedExpression or Kind.AsExpression or Kind.TypeAssertionExpression or Kind.NonNullExpression or Kind.SatisfiesExpression } around) at = around;
            return at.Parent switch
            {
                { Kind: Kind.PropertyAccessExpression or Kind.ElementAccessExpression } parent => parent.ExpressionSlot != at,
                { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: >= Kind.FirstAssignment and <= Kind.LastAssignment } kept => kept.RightSlot == at && kept.LeftSlot is not { ExpressionSlot.Kind: Kind.ThisKeyword },
                { Kind: Kind.BinaryExpression or Kind.TypeOfExpression or Kind.ReturnStatement or Kind.ExpressionStatement or Kind.PrefixUnaryExpression } => false,
                // `const { a } = this` reads what it names.
                { Kind: Kind.VariableDeclaration, NameSlot: { Kind: Kind.ObjectBindingPattern } pattern } => (pattern.ElementsList ?? []).Any(part => part.DotDotDotTokenSlot is not null || unset.Any(field => field.NameSlot?.Text == (part.PropertyNameSlot ?? part.NameSlot)?.Text)),
                { Kind: Kind.VariableDeclaration or Kind.PropertyDeclaration } => false,
                _ => true,
            };
        }

        private void Call(Node call, HashSet<Node> unset)
        {
            var callee = SkipParentheses(call.ExpressionSlot!);
            var isOwn = callee.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression && (callee.ExpressionSlot!.Kind == Kind.SuperKeyword || IsOwner(callee.ExpressionSlot));
            if (!isOwn) Walk(callee, unset);
            else if (callee.Kind == Kind.ElementAccessExpression) Walk(callee.ArgumentExpression()!, unset);
            foreach (var given in call.ArgumentsList ?? []) Walk(given, unset);
            if (isOwn && builder.SymbolOf(callee) is { } symbol)
            {
                foreach (var declared in Declarations(symbol))
                    if (declared.Kind == Kind.MethodDeclaration)
                    {
                        var bodies = callee.ExpressionSlot!.Kind == Kind.SuperKeyword ? declared.BodySlot is null ? [] : [declared] : builder.Overriding(declared);
                        List<(Node?, HashSet<Node>)> after = [.. bodies.Select(body => ((Node?)null, Runs(body, unset)))];
                        if (after.Count > 0) Join(unset, [.. after]);
                    }
                    else if (declared.InitializerSlot is { } held && SkipParentheses(held) is { Kind: Kind.ArrowFunction } function) Runs(function, unset);
            }
            // While the class itself is being made, an object of it or a function of the module can look at what it has.
            else if (isStatic && callee.Kind == Kind.Identifier && builder.Named(callee) is { } named)
            {
                if (call.Kind == Kind.NewExpression && Declarations(named).Contains(@class))
                {
                    foreach (var member in @class.Members().Where(static member => member.Kind == Kind.PropertyDeclaration && !HasSyntacticModifier(member, ModifierFlags.Static) && member.InitializerSlot is not null)) Aside(member.InitializerSlot, unset);
                    if (Constructor(@class) is { } made) Runs(made, unset);
                }
                else if (call.Kind == Kind.CallExpression && builder.Body(named) is { } function) Runs(function, unset);
            }
        }

        // What a function of the class reads and gives a value where these have none yet. An object of a class below has fields of its own too.
        private HashSet<Node> Runs(Node function, HashSet<Node> unset)
        {
            HashSet<Node> after = [.. unset];
            if (!running.Add(function)) return after;
            if (!isStatic && function.Parent is { } owner && owner != @class && IsClassLike(owner))
                foreach (var below in Below().Where(below => below == owner || owner.Symbol() is { } wider && builder.Derived(below.Symbol()!).Contains(owner))) after.UnionWith(Fields(below));
            if (after.Count > 0 && function.BodySlot is { } body) Walk(body, after);
            running.Remove(function);
            return after;
        }
    }

    // The blocks of a `try`, of its `catch` and of its `finally`.
    private static (Node Tried, Node? Caught, Node? Last) Parts(Node statement)
    {
        var blocks = statement.Children.Where(static part => part.Kind == Kind.Block).ToList();
        return (blocks[0], statement.Children.FirstOrDefault(static part => part.Kind == Kind.CatchClause)?.Children.LastOrDefault(static part => part.Kind == Kind.Block), blocks.Count > 1 ? blocks[1] : null);
    }

    // A variable that is declared without a value, and read by a function that can run before it gets one, or after `let x!: T`.
    private readonly Dictionary<Variable, Symbol> declaredAs = [];

    private Relies Unassigned(Variable variable, Node read)
    {
        if (!declaredAs.TryGetValue(variable, out var symbol) || symbol.ValueDeclaration is not { Kind: Kind.VariableDeclaration, InitializerSlot: null, NameSlot.Kind: Kind.Identifier } declared || declared.Parent is not { Parent.Kind: Kind.VariableStatement } list || HasSyntacticModifier(list.Parent, ModifierFlags.Ambient) ||
            !own.Contains(GetSourceFileOfNode(declared)!) || !SaysItIsThere(TypeOf(symbol)) || declared.PostfixTokenSlot is null && Holder(declared) == Holder(read)) return Relies.None;
        // The statement beside the declaration in which the read stands: what gives it a value before that has run.
        var block = list.Parent.Parent;
        var at = read;
        while (at.Parent is { } parent && parent != block)
        {
            if (parent.Kind == Kind.FunctionDeclaration) return Relies.FirstValue;
            at = parent;
        }
        foreach (var before in (block?.StatementsList ?? []).SkipWhile(one => one != list.Parent).TakeWhile(one => one != at))
            if (Gives(before)) return Relies.None;
        return Relies.FirstValue;

        bool Gives(Node statement) => statement.Kind switch
        {
            Kind.ExpressionStatement => SkipParentheses(statement.ExpressionSlot!) is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken, LeftSlot: { Kind: Kind.Identifier } name } && Named(name) == symbol,
            Kind.Block => statement.StatementsList!.Exists(Gives),
            Kind.IfStatement => statement.ElseStatementSlot is { } other && (Gives(statement.StatementSlot!) || Leaves(statement.StatementSlot!)) && (Gives(other) || Leaves(other)),
            Kind.TryStatement => Parts(statement) is var parts && (Gives(parts.Tried) && (parts.Caught is not { } caught || Gives(caught) || Leaves(caught)) || parts.Last is { } last && Gives(last)),
            _ => false,
        };
    }
}
