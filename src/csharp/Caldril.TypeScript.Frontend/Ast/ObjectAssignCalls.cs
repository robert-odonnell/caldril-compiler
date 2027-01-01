namespace Caldril.TypeScript.Frontend.Ast;

// spec: TS-PROFILE-004(1)
// `Object.assign` in the forms that say which members they copy, as the syntax that does the same:
//
//     Object.assign({ x: 1 }, a, { y: 2 })   { x: 1, ...a, y: 2 }
//     Object.assign(o, { a: 1, b })          ({ a: o.a, b: o.b } = { a: 1, b }, o)
//
// So the rules of a spread and of an assignment hold for them, and nothing else has to know of the call. In both forms
// every argument is evaluated before a member is written. A spread copies at once, so an argument that runs code after
// one stays a call. Any other call stays one too, and is refused: the library does not declare it (Advice).
internal static class ObjectAssignCalls
{
    // Before the file is bound, and before its nodes have parents.
    internal static void Rewrite(SourceFile file)
    {
        var calls = new List<Node>();
        var (declares, assigned) = (false, new HashSet<string>(StringComparer.Ordinal));
        var statements = new HashSet<Node>();
        var pending = new Stack<Node>([file]);
        while (pending.TryPop(out var node))
        {
            if (IsCall(node))
                calls.Add(node);
            switch (node.Kind)
            {
                case Kind.ExpressionStatement:
                    statements.Add(node.ExpressionSlot!);
                    break;
                case Kind.BinaryExpression when node.OperatorTokenSlot!.Kind is >= Kind.FirstAssignment and <= Kind.LastAssignment:
                    Names(node.LeftSlot!, assigned);
                    break;
                case Kind.ForOfStatement or Kind.ForInStatement when node.InitializerSlot is { } target:
                    Names(target, assigned);
                    break;
                case Kind.ImportSpecifier when node.NameSlot is { } imported:
                    assigned.Add(imported.Text);
                    break;
                case Kind.VariableDeclaration or Kind.Parameter or Kind.BindingElement or Kind.ClassDeclaration or Kind.FunctionDeclaration or Kind.ImportClause or
                    Kind.NamespaceImport or Kind.ModuleDeclaration or Kind.EnumDeclaration or Kind.ImportEqualsDeclaration when node.NameSlot is { Text: "Object" }:
                    declares = true;
                    break;
            }
            foreach (var child in node.Children)
                pending.Push(child);
        }
        if (declares || assigned.Contains("Object"))
            return;
        // The inner calls first: an argument can be one.
        for (var index = calls.Count - 1; index >= 0; index--)
            if (Refusal(calls[index], assigned.Contains) is null)
                Rewrite(calls[index], statements.Contains(calls[index]));
    }

    private static bool IsCall(Node node) => node is { Kind: Kind.CallExpression, QuestionDotTokenSlot: null, TypeArgumentsList: null or { Count: 0 }, ArgumentsList.Count: > 0 } &&
        node.ExpressionSlot is { Kind: Kind.PropertyAccessExpression, QuestionDotTokenSlot: null, NameSlot.Text: "assign", ExpressionSlot: { Kind: Kind.Identifier, Text: "Object" } };

    // What to write in place of a call that stays one.
    internal static string? Advice(Node call) => IsCall(call) ? Refusal(call, static _ => true) : null;

    private static string? Refusal(Node call, Func<string, bool> isAssigned)
    {
        var arguments = call.ArgumentsList!;
        if (arguments.Exists(static argument => argument.Kind == Kind.SpreadElement))
            return "Copy the members of a list of objects one object at a time, as in 'let all: Partial<T> = {}; for (const one of list) all = { ...all, ...one };'.";
        var target = Inner(arguments[0]);
        if (target.Kind == Kind.ObjectLiteralExpression)
        {
            if (target.PropertiesList!.Exists(static property => property.Kind is Kind.GetAccessor or Kind.SetAccessor))
                return "Write the accessors in an object that a spread builds, as in '{ ...source, get a() { … } }'.";
            return arguments.Skip(1).SkipWhile(IsWritten).Skip(1).Any(RunsCode)
                ? "Object.assign evaluates every argument before it copies the first. Give what an argument computes a name before the call, as in 'const more = load(); Object.assign({}, base, more)'." : null;
        }
        if (target.Kind is not (Kind.Identifier or Kind.ThisKeyword))
            return "Give the object that is changed a name first, as in 'const o = make(); Object.assign(o, { a: 1 });'.";
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (arguments.Count == 1 || !arguments.Skip(1).All(argument => IsWritten(argument) && Inner(argument).PropertiesList!.TrueForAll(property => names.Add(property.NameSlot!.Text) &&
                property.Kind is Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment && (property.InitializerSlot is not { } value || Inner(value).Kind != Kind.FunctionExpression))) || names.Count == 0)
            return "The object can have members that its type does not name, and each would be copied. Name the members to write, as in 'Object.assign(o, { a: source.a })', or make a new object, as in '{ ...o, ...source }'.";
        return target.Kind == Kind.Identifier && isAssigned(target.Text) && arguments.Skip(1).Any(RunsCode)
            ? "What the arguments run could give the variable another object. Compute the values first, or declare the variable with const." : null;
    }

    private static void Rewrite(Node call, bool isStatement)
    {
        var arguments = call.ArgumentsList!;
        var target = Inner(arguments[0]);
        if (target.Kind == Kind.ObjectLiteralExpression)
        {
            var (names, properties) = (new HashSet<string>(StringComparer.Ordinal), new List<Node>());
            foreach (var argument in arguments)
            {
                var source = Inner(argument);
                if (argument == arguments[0] || IsWritten(source) && !source.PropertiesList!.Exists(property => names.Contains(property.NameSlot!.Text)))
                {
                    properties.AddRange(source.PropertiesList!);
                    names.UnionWith(source.PropertiesList!.Select(static property => property.NameSlot?.Text ?? ""));
                    continue;
                }
                var spread = new Node(Kind.SpreadAssignment, argument.Pos, argument.End) { ReplacesMembers = true };
                spread.ExpressionSlot = Add(spread, argument);
                properties.Add(spread);
            }
            call.Become(Kind.ObjectLiteralExpression);
            call.PropertiesList = properties;
            call.Children.AddRange(properties);
            return;
        }
        var written = arguments.Skip(1).SelectMany(static argument => Inner(argument).PropertiesList!).ToList();
        var pattern = new Node(Kind.ObjectLiteralExpression, arguments[1].Pos, arguments[^1].End) { PropertiesList = [] };
        var values = new Node(Kind.ObjectLiteralExpression, arguments[1].Pos, arguments[^1].End) { PropertiesList = written };
        values.Children.AddRange(written);
        foreach (var property in written)
        {
            var name = property.NameSlot!;
            var place = new Node(Kind.PropertyAssignment, name.Pos, name.End);
            place.NameSlot = Add(place, new Node(name.Kind, name.Pos, name.End) { Text = name.Text });
            var member = new Node(Kind.PropertyAccessExpression, name.Pos, name.End);
            member.ExpressionSlot = Add(member, new Node(target.Kind, name.Pos, name.End) { Text = target.Text });
            member.NameSlot = Add(member, new Node(Kind.Identifier, name.Pos, name.End) { Text = name.Text });
            place.InitializerSlot = Add(place, member);
            pattern.PropertiesList.Add(Add(pattern, place));
        }
        var write = isStatement ? call : new Node(Kind.BinaryExpression, call.Pos, call.End);
        if (isStatement)
            call.Become(Kind.BinaryExpression);
        Fill(write, pattern, Kind.EqualsToken, values);
        if (isStatement)
            return;
        call.Become(Kind.BinaryExpression);
        Fill(call, write, Kind.CommaToken, target);
    }

    private static void Fill(Node binary, Node left, Kind @operator, Node right)
    {
        binary.LeftSlot = Add(binary, left);
        binary.OperatorTokenSlot = Add(binary, new Node(@operator, right.Pos, right.Pos));
        binary.RightSlot = Add(binary, right);
    }

    private static Node Add(Node parent, Node child)
    {
        parent.Children.Add(child);
        return child;
    }

    private static Node Inner(Node node)
    {
        while (node.Kind == Kind.ParenthesizedExpression)
            node = node.ExpressionSlot!;
        return node;
    }

    // An object written there, whose members all have a name: its members can stand where it does.
    private static bool IsWritten(Node argument) => Inner(argument) is { Kind: Kind.ObjectLiteralExpression } literal && literal.PropertiesList!.TrueForAll(static property =>
        property.Kind is Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment or Kind.MethodDeclaration && property.PostfixTokenSlot is null &&
        property.ObjectAssignmentInitializerSlot is null && property.NameSlot is { Kind: Kind.Identifier });

    private static bool RunsCode(Node node) => node.Kind switch
    {
        Kind.CallExpression or Kind.NewExpression or Kind.TaggedTemplateExpression or Kind.AwaitExpression or Kind.YieldExpression or Kind.DeleteExpression or Kind.PostfixUnaryExpression => true,
        Kind.PrefixUnaryExpression when node.OperatorKind is Kind.PlusPlusToken or Kind.MinusMinusToken => true,
        Kind.BinaryExpression when node.OperatorTokenSlot!.Kind is >= Kind.FirstAssignment and <= Kind.LastAssignment => true,
        Kind.ArrowFunction or Kind.FunctionExpression or Kind.MethodDeclaration => false,
        _ => node.Children.Exists(RunsCode),
    };

    private static void Names(Node target, HashSet<string> names)
    {
        if (target.Kind == Kind.Identifier)
            names.Add(target.Text);
        else if (target.Kind is not (Kind.PropertyAccessExpression or Kind.ElementAccessExpression or Kind.VariableDeclarationList))
            foreach (var child in target.Children)
                Names(child, names);
    }
}
