using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Ast;

// Questions about the shape of the AST that the profile check and lowering share.
internal static class AstQueries
{
    internal static bool IsCallee(Node node)
    {
        var outer = node;
        while (outer.Parent is { Kind: Kind.ParenthesizedExpression } wrapper)
            outer = wrapper;
        return outer.Parent is { IsCall: true } call && call.Expression() == outer && Callee(call) == node;
    }

    // What a call calls. `(o.m)(1)` is `o.m(1)`: parentheses keep the receiver. Around or before an optional
    // chain they end the chain, so what they hold is read as a value and that is called.
    internal static Node Callee(Node call)
    {
        var written = call.Expression()!;
        return SkipParentheses(written) is var inner && ((call.Flags | inner.Flags) & NodeFlags.OptionalChain) == 0 ? inner : written;
    }

    // Uninitialized bindings also need a module field for arrows and
    // function expressions. Any closure may run before the first write.
    internal static bool RequiresModuleField(Node reference, Node declaration, bool uninitialized = false) =>
        RunsLater(reference) || MadeBefore(reference, declaration) ||
        uninitialized && EnclosingFunction(reference) is not SourceFile;

    // The declaration with the body that runs for a function, method or accessor, whichever of its
    // overloads is given; null when none has one.
    internal static Node? Implementation(Symbol? symbol, Node declaration) =>
        declaration.Body() is not null ? declaration :
            symbol?.Declarations?.FirstOrDefault(other => other.Kind == declaration.Kind && other.Body() is not null);

    // A signature of a function or method that another declaration implements.
    internal static bool IsOverload(Node declaration) => declaration.Kind is Kind.FunctionDeclaration or Kind.MethodDeclaration &&
        declaration.Body() is null && Implementation(declaration.Symbol(), declaration) is not null;

    // A closure of the top-level code made before the binding is declared: it can run after
    // the declaration has (its read is then checked), so the binding cannot live in a capture
    // cell that does not exist yet.
    private static bool MadeBefore(Node node, Node declaration)
    {
        for (var current = node.Parent; current is not null and not SourceFile; current = current.Parent)
        {
            if (current.Kind is Kind.ArrowFunction or Kind.FunctionExpression && current.Pos < declaration.Pos)
                return true;
        }
        return false;
    }

    private static bool RunsLater(Node node)
    {
        for (var current = node.Parent; current is not null and not SourceFile; current = current.Parent)
        {
            if (current.Kind is Kind.FunctionDeclaration or Kind.MethodDeclaration or Kind.Constructor or Kind.GetAccessor or Kind.SetAccessor or
                Kind.PropertyDeclaration or Kind.ClassStaticBlockDeclaration)
                return true;
        }
        return false;
    }

    internal static IEnumerable<Node> FlattenLiteralSpreads(IEnumerable<Node> arguments)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        foreach (var argument in arguments)
        {
            if (argument.Kind == Kind.SpreadElement && Utilities.SkipParentheses(argument.Expression()!) is { Kind: Kind.ArrayLiteralExpression } literal)
            {
                foreach (var element in FlattenLiteralSpreads(literal.ElementsList ?? []))
                    yield return element;
            }
            else
                yield return argument;
        }
    }

    // Include default arguments and arrows sharing this receiver.
    public static bool UsesThis(Node declaration)
    {
        return Visit(declaration.Body()) || declaration.Parameters().Any(parameter => Visit(parameter.Initializer()));

        bool Visit(Node? node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            return node is not null &&
                (node.Kind == Kind.ThisKeyword && ThisContainer(node) == declaration || node.Children.Any(Visit));
        }
    }

    // A declaration's first modifier other than `export` and `default`, which say how a module
    // exports it (27-modules.md section 9) and change nothing lowering builds.
    public static Node? FirstNonModuleModifier(Node declaration) =>
        declaration.Modifiers()?.FirstOrDefault(static modifier => modifier.Kind is not (Kind.ExportKeyword or Kind.DefaultKeyword));

    // A node that owns a body lowering turns into one function: the script (the entry
    // point), a function, arrow function or function expression, a method, constructor or
    // accessor, or a class static block.
    public static bool IsFunctionBoundary(Node node) => node.Kind is
        Kind.SourceFile or Kind.FunctionDeclaration or Kind.FunctionExpression or Kind.ArrowFunction or
        Kind.MethodDeclaration or Kind.Constructor or Kind.GetAccessor or Kind.SetAccessor or Kind.ClassStaticBlockDeclaration;

    // The innermost function boundary that contains the node. A parameter belongs to its
    // function.
    public static Node EnclosingFunction(Node node) =>
        FindAncestor(node.Parent, IsFunctionBoundary) ?? GetSourceFileOfNode(node);

    // The innermost function, arrow function, method, constructor or accessor that contains
    // the node; null at the script's top level or in a static block.
    public static Node? EnclosingFunctionWithBody(Node node) =>
        EnclosingFunction(node) is { Kind: not (Kind.SourceFile or Kind.ClassStaticBlockDeclaration) } function ? function : null;

    // Upstream's getThisContainer without arrow functions: what `this` refers to at the
    // node. Arrow functions are transparent; a property declaration's initializer has the
    // instance as `this`.
    public static Node ThisContainer(Node node)
    {
        for (var current = node.Parent; current is not null; current = current.Parent)
        {
            switch (current.Kind)
            {
                case Kind.ArrowFunction:
                    continue;
                case Kind.FunctionDeclaration or Kind.FunctionExpression or Kind.MethodDeclaration or Kind.Constructor or
                    Kind.GetAccessor or Kind.SetAccessor or Kind.ClassStaticBlockDeclaration or Kind.PropertyDeclaration or
                    Kind.ModuleDeclaration or Kind.EnumDeclaration or Kind.SourceFile:
                    return current;
            }
        }
        return GetSourceFileOfNode(node);
    }

    // `get x()` or `set x(v)` of an object literal.
    public static bool IsLiteralAccessor(Node node) =>
        node.Kind is Kind.GetAccessor or Kind.SetAccessor && node.Parent?.Kind == Kind.ObjectLiteralExpression;

    // Methods, accessors and function expressions written as literal members have the
    // literal as receiver. An arrow inherits the receiver of ThisContainer.
    public static Node? LiteralReceiver(Node function)
    {
        if (function.Kind == Kind.MethodDeclaration && function.Parent?.Kind == Kind.ObjectLiteralExpression || IsLiteralAccessor(function))
            return function.Parent;
        var value = function;
        while (value.Parent?.Kind == Kind.ParenthesizedExpression)
            value = value.Parent;
        return function.Kind == Kind.FunctionExpression && value.Parent is { Kind: Kind.PropertyAssignment } property &&
            property.Initializer() == value && property.Parent?.Kind == Kind.ObjectLiteralExpression ? property.Parent : null;
    }

    // The class whose instance `this` is at the node, or null when `this` is not an
    // instance of a class declaration here (the script, a function, a static member, an
    // object literal).
    public static Node? ThisClass(Node node)
    {
        var container = ThisContainer(node);
        return container.Kind is Kind.MethodDeclaration or Kind.Constructor or Kind.PropertyDeclaration or Kind.GetAccessor or Kind.SetAccessor &&
            container.Parent is { Kind: Kind.ClassDeclaration or Kind.ClassExpression } @class && !HasStaticModifier(container)
                ? @class
                : null;
    }

    // The class declaration whose static member (a static method, accessor, field initializer or
    // block) `this` or `super` is in at the node, through arrow functions; null elsewhere. There
    // `this` is the class itself, as TypeScript types it (phase-3/03-profile.md, section 9).
    // The super(...) calls of a constructor's statement, at any depth outside another class.
    public static IEnumerable<Node> SuperCallsIn(Node node) =>
        node.Kind is Kind.ClassDeclaration or Kind.ClassExpression ? [] :
        node is { Kind: Kind.CallExpression } && node.Expression()?.Kind == Kind.SuperKeyword ? [node] : node.Children.SelectMany(SuperCallsIn);

    // What a class is generic over: the type parameters of the code around a class in a function, outermost first, then its
    // own. An instance's type names an argument for each.
    public static IReadOnlyList<Node> ClassTypeParameters(Node @class)
    {
        if (@class.Parent?.Kind == Kind.SourceFile)
            return @class.TypeParameters();
        var around = new List<IReadOnlyList<Node>> { @class.TypeParameters() };
        for (var node = @class.Parent; node is not null; node = node.Parent)
            if (node.TypeParameters() is { Count: > 0 } outer && (IsFunctionLike(node) || node.Kind is Kind.ClassDeclaration or Kind.ClassExpression))
                around.Add(outer);
        around.Reverse();
        return [.. around.SelectMany(static parameters => parameters)];
    }

    // The `return` statements of a statement, outside the functions and classes in it.
    public static IEnumerable<Node> ReturnsIn(Node node) =>
        node.Kind is Kind.ClassDeclaration or Kind.ClassExpression || IsFunctionLike(node) ? [] :
        node.Kind == Kind.ReturnStatement ? [node] : node.Children.SelectMany(ReturnsIn);

    public static Node? StaticThisClass(Node node) =>
        ThisContainer(node) is { } container && IsStatic(container) && container.Parent is { Kind: Kind.ClassDeclaration or Kind.ClassExpression } @class ? @class : null;

    // The node is a function, or has one in it.
    public static bool MakesFunction(Node node) => Utilities.IsFunctionLike(node) || node.Children.Any(MakesFunction);

    public static bool IsIterationStatement(Node node) =>
        node.Kind is Kind.ForStatement or Kind.ForInStatement or Kind.ForOfStatement or Kind.WhileStatement or Kind.DoStatement;

    public static bool IsAssignmentOperator(Kind kind) => kind is >= Kind.FirstAssignment and <= Kind.LastAssignment;

    // `=` and the compound assignments lowering supports, with the operator each applies.
    public static Kind? CompoundOperator(Kind kind) => kind switch
    {
        Kind.AmpersandEqualsToken => Kind.AmpersandToken,
        Kind.BarEqualsToken => Kind.BarToken,
        Kind.CaretEqualsToken => Kind.CaretToken,
        Kind.LessThanLessThanEqualsToken => Kind.LessThanLessThanToken,
        Kind.GreaterThanGreaterThanEqualsToken => Kind.GreaterThanGreaterThanToken,
        Kind.GreaterThanGreaterThanGreaterThanEqualsToken => Kind.GreaterThanGreaterThanGreaterThanToken,
        Kind.PlusEqualsToken => Kind.PlusToken,
        Kind.MinusEqualsToken => Kind.MinusToken,
        Kind.AsteriskEqualsToken => Kind.AsteriskToken,
        Kind.SlashEqualsToken => Kind.SlashToken,
        Kind.PercentEqualsToken => Kind.PercentToken,
        Kind.AsteriskAsteriskEqualsToken => Kind.AsteriskAsteriskToken,
        _ => null,
    };

    public static bool IsLogicalAssignment(Kind kind) => kind is Kind.AmpersandAmpersandEqualsToken or Kind.BarBarEqualsToken or Kind.QuestionQuestionEqualsToken;

    public static bool IsSupportedAssignment(Kind kind) => kind == Kind.EqualsToken || CompoundOperator(kind) is not null;

    // What an assignment's target evaluates before anything else: the object of `o.f`, the array and index of `a[i]`.
    public static IEnumerable<Node> TargetOperands(Node target) => target.Kind switch
    {
        Kind.PropertyAccessExpression => [target.Expression()!],
        Kind.ElementAccessExpression => [target.Expression()!, target.ArgumentExpression()!],
        _ => [],
    };

    // An operator that evaluates both sides, left to right, and stores nothing. A suspension in its right
    // side keeps the left one's value; `??=` and the like, which may not run their right side, are not among these.
    public static bool EvaluatesBothSides(Kind kind) => !IsSupportedAssignment(kind) && !IsLogicalAssignment(kind) &&
        kind is not (Kind.QuestionQuestionToken or Kind.AmpersandAmpersandToken or Kind.BarBarToken or Kind.CommaToken);

    // A `let` or `const` (or `using`) declaration's constness.
    public static bool IsConstant(Node declaration) =>
        (GetCombinedNodeFlags(declaration) & NodeFlags.Constant) != 0;

    public static string OperatorText(Kind kind) => kind switch
    {
        Kind.EqualsToken => "=", Kind.PlusEqualsToken => "+=", Kind.MinusEqualsToken => "-=", Kind.AsteriskEqualsToken => "*=",
        Kind.AsteriskAsteriskEqualsToken => "**=", Kind.SlashEqualsToken => "/=", Kind.PercentEqualsToken => "%=",
        Kind.LessThanLessThanEqualsToken => "<<=", Kind.GreaterThanGreaterThanEqualsToken => ">>=",
        Kind.GreaterThanGreaterThanGreaterThanEqualsToken => ">>>=", Kind.AmpersandEqualsToken => "&=", Kind.BarEqualsToken => "|=",
        Kind.CaretEqualsToken => "^=", Kind.BarBarEqualsToken => "||=", Kind.AmpersandAmpersandEqualsToken => "&&=",
        Kind.QuestionQuestionEqualsToken => "??=", Kind.BarBarToken => "||", Kind.AmpersandAmpersandToken => "&&",
        Kind.QuestionQuestionToken => "??", Kind.BarToken => "|", Kind.CaretToken => "^", Kind.AmpersandToken => "&",
        Kind.EqualsEqualsToken => "==", Kind.ExclamationEqualsToken => "!=", Kind.EqualsEqualsEqualsToken => "===",
        Kind.ExclamationEqualsEqualsToken => "!==", Kind.LessThanToken => "<", Kind.GreaterThanToken => ">",
        Kind.LessThanEqualsToken => "<=", Kind.GreaterThanEqualsToken => ">=", Kind.InstanceOfKeyword => "instanceof",
        Kind.InKeyword => "in", Kind.LessThanLessThanToken => "<<", Kind.GreaterThanGreaterThanToken => ">>",
        Kind.GreaterThanGreaterThanGreaterThanToken => ">>>", Kind.PlusToken => "+", Kind.MinusToken => "-",
        Kind.AsteriskToken => "*", Kind.SlashToken => "/", Kind.PercentToken => "%", Kind.AsteriskAsteriskToken => "**",
        Kind.CommaToken => ",", Kind.TildeToken => "~", Kind.ExclamationToken => "!", Kind.PlusPlusToken => "++",
        Kind.MinusMinusToken => "--",
        _ => kind.ToString(),
    };

    public static string ModifierText(Kind kind) => kind switch
    {
        Kind.ExportKeyword => "export", Kind.DefaultKeyword => "default", Kind.DeclareKeyword => "declare",
        Kind.AbstractKeyword => "abstract", Kind.AsyncKeyword => "async", Kind.PublicKeyword => "public",
        Kind.PrivateKeyword => "private", Kind.ProtectedKeyword => "protected", Kind.StaticKeyword => "static",
        Kind.ReadonlyKeyword => "readonly", Kind.AccessorKeyword => "accessor", Kind.OverrideKeyword => "override",
        Kind.ConstKeyword => "const", Kind.InKeyword => "in", Kind.OutKeyword => "out",
        _ => kind.ToString(),
    };

    // The modifiers a class member may carry in this compiler.
    public static bool IsSupportedMemberModifier(Kind kind) => kind is
        Kind.PublicKeyword or Kind.ProtectedKeyword or Kind.PrivateKeyword or Kind.ReadonlyKeyword or Kind.OverrideKeyword;

    // An async function declaration, method, arrow function or function expression
    // (phase-3/18-lowering-async.md).
    public static bool IsAsyncFunction(Node function) =>
        function.Kind is Kind.FunctionDeclaration or Kind.MethodDeclaration or Kind.ArrowFunction or Kind.FunctionExpression &&
        HasSyntacticModifier(function, ModifierFlags.Async);

    // A modifier this compiler supports on this member: one of those above, `async` on a
    // method (phase-3/18-lowering-async.md), or `accessor` on an instance field (an auto-accessor,
    // 03-profile.md section 10).
    public static bool IsSupportedModifierOf(Node member, Kind kind) =>
        IsSupportedMemberModifier(kind) || kind == Kind.AsyncKeyword && member.Kind == Kind.MethodDeclaration ||
        kind is Kind.AccessorKeyword or Kind.DeclareKeyword && member.Kind == Kind.PropertyDeclaration && !HasSyntacticModifier(member, ModifierFlags.Static);

    public static bool HasUnsupportedMemberModifier(Node member) =>
        member.Modifiers() is { } modifiers && modifiers.Any(modifier => !IsSupportedModifierOf(member, modifier.Kind));

    // The name of a function-like declaration for messages: the function's or method's own,
    // a constructor's class's, or null for an anonymous function.
    public static string? DisplayName(Node function) => function.Kind switch
    {
        Kind.Constructor => function.Parent?.Name()?.Text,
        Kind.FunctionDeclaration or Kind.MethodDeclaration or Kind.FunctionExpression or Kind.GetAccessor or Kind.SetAccessor =>
            function.Name() is { Kind: Kind.Identifier } name ? name.Text : null,
        _ => null,
    };

    // The statement `super(...)`, as the body of a constructor has it.
    public static bool IsSuperCallStatement(Node statement) =>
        statement is { Kind: Kind.ExpressionStatement } &&
        statement.Expression() is { Kind: Kind.CallExpression } call &&
        call.Expression() is { Kind: Kind.SuperKeyword };

    // The field a top-level `this.field = ...` (or `this["field"] = ...`) statement assigns, or null.
    public static string? AssignedField(Node statement) =>
        statement is { Kind: Kind.ExpressionStatement } &&
        statement.Expression() is { Kind: Kind.BinaryExpression } assignment &&
        assignment.OperatorTokenSlot!.Kind == Kind.EqualsToken &&
        assignment.LeftSlot is { Kind: Kind.PropertyAccessExpression or Kind.ElementAccessExpression } target &&
        target.Expression() is { Kind: Kind.ThisKeyword }
            ? target.Kind == Kind.PropertyAccessExpression
                ? target.Name() is { Kind: Kind.Identifier or Kind.PrivateIdentifier } name ? name.Text : null
                : target.ArgumentExpression() is { Kind: Kind.StringLiteral or Kind.NumericLiteral or Kind.NoSubstitutionTemplateLiteral } key ? key.Text : null
            : null;

    // The names a declaration binds, with their symbols: an identifier, or each name of a
    // binding pattern.
    internal static IEnumerable<(Node Name, Symbol Symbol)> BindingNames(Node? name)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (name)
        {
            case { Kind: Kind.Identifier, Parent: { } declaration } when declaration.Symbol() is { } symbol:
                yield return (name, symbol);
                break;
            case { Kind: Kind.ObjectBindingPattern or Kind.ArrayBindingPattern }:
                foreach (var element in name.ElementsList ?? [])
                {
                    if (element.Kind != Kind.BindingElement)
                        continue;
                    foreach (var nested in BindingNames(element.Name()))
                        yield return nested;
                }
                break;
        }
    }

    // `null`, `undefined` or `void 0`, by name; null for any other expression.
    internal static string? AbsentLiteral(Node node) => Utilities.SkipParentheses(node) switch
    {
        { Kind: Kind.NullKeyword } => "null",
        { Kind: Kind.Identifier, Text: "undefined" } or { Kind: Kind.VoidExpression, ExpressionSlot.Kind: Kind.NumericLiteral } => "undefined",
        _ => null,
    };

    // spec: TS-VALUE-007(6). `==` and `!=` as `===` and `!==`: they are accepted only where they convert neither side, or
    // compare with null or undefined (IsAbsenceTest), which is asked first.
    internal static Kind Strict(Kind op) => op switch
    {
        Kind.EqualsEqualsToken => Kind.EqualsEqualsEqualsToken,
        Kind.ExclamationEqualsToken => Kind.ExclamationEqualsEqualsToken,
        _ => op,
    };

    // Vision, allowances: `x == null` tests for both absent values and coerces nothing.
    internal static bool IsAbsenceTest(Node node) =>
        node.Kind == Kind.BinaryExpression && node.OperatorTokenSlot!.Kind is Kind.EqualsEqualsToken or Kind.ExclamationEqualsToken &&
        (AbsentLiteral(node.LeftSlot!) ?? AbsentLiteral(node.RightSlot!)) is not null;
}
