using System.Collections.Frozen;
using System.Globalization;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using ErrorRanges = Caldril.TypeScript.Frontend.Checking.ErrorRanges;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Hil;

// What makes a file of JavaScript a SyntaxError, so that nothing in it runs (the standard's "Static Semantics: Early Errors").
//
// TypeScript finds most of it, among much that JavaScript does not mind, and tells it by a number. What it finds only in part, or with
// others that are no errors of JavaScript, is looked for here: names declared twice, and where `super` and private names can stand.
internal sealed partial class EarlyErrors
{
    // Numbers of TypeScript's messages that always are one.
    private static readonly FrozenSet<int> Always = new[]
    {
        // Statements and declarations.
        1091, 1104, 1105, 1107, 1108, 1113, 1114, 1115, 1116, 1136, 1142, 1155, 1156, 1190, 1200, 1258, 1308, 1312, 1473, 1492, 1493, 1494, 1547, 1548, 2480, 2487, 2406, 2492, 18037, 18041, 18058, 18059,
        // Parameters, patterns and what values can be given to.
        1013, 1014, 1048, 1053, 1054, 1163, 1186, 1346, 1347, 1358, 2357, 2364, 2462, 2523, 2524, 2777, 2779, 5076,
        // Classes, private names, `new.target` and `import`.
        1210, 1213, 1325, 1450, 1451, 2392, 18006, 18011, 18012, 18016, 18061, 18064,
        // Texts.
        1198,
    }.ToFrozenSet();

    // Those that are one in strict code only.
    private static readonly FrozenSet<int> Strict = new[] { 1100, 1101, 1102, 1121, 1123, 1189, 1212, 1489 }.ToFrozenSet();

    // Those of a module that asks another for a name it does not give.
    private static readonly FrozenSet<int> Missing = new[] { 1192, 2305, 2614, 2724 }.ToFrozenSet();

    private readonly SourceFile file;
    private ScriptContext? script;
    private readonly Func<Node, bool> isStrict;
    private readonly List<(Node At, string Message)> found = [];
    private readonly Stack<HashSet<string>> privates = new();
    private readonly Stack<Scope> scopes = new();

    private readonly Func<Node, int> start;

    private EarlyErrors(SourceFile file, Func<Node, int> start, Func<Node, bool> isStrict) => (this.file, this.start, this.isStrict) = (file, start, isStrict);

    // The first there is, of what TypeScript said and of what is found here.
    internal static (int Position, string Message)? Of(SourceFile file, IEnumerable<(string? Code, int Position, string Message, bool IsText)> said, Func<Node, int> start, Func<Node, bool> isStrict, Func<Node, SourceFile?> resolve, ScriptContext? script)
    {
        var checks = new EarlyErrors(file, start, isStrict) { script = script };
        if (script?.Private != null) checks.privates.Push([.. script.Private.Keys]);
        checks.Whole();
        // `"\101"` in strict code is told by the parser, which leaves it out of what it says.
        return said.Where(fault => fault.Code is ['T', 'S', .. var digits] && int.Parse(digits, CultureInfo.InvariantCulture) is var code &&
                (Always.Contains(code) && !(code == 1156 && checks.IsNameLet(fault.Position)) && (code != 1213 || isStrict(checks.NodeAt(fault.Position))) ||
                // TypeScript takes CommonJS for a module, where `await` is no name and all is strict.
                code is 1214 or 1262 && file.Format == JavaScriptFormat.Module || (Strict.Contains(code) || code is 1487 or 1488 && fault.IsText) && isStrict(checks.NodeAt(fault.Position)) || Missing.Contains(code) && checks.AsksModule(fault.Position, resolve)))
            .Select(static fault => (fault.Position, fault.Message)).Concat(checks.found.Select(one => (start(one.At), one.Message)))
            .OrderBy(static one => one.Item1).Cast<(int, string)?>().FirstOrDefault();
    }

    private Node NodeAt(int position)
    {
        Node at = file;
        while (at.Children.FirstOrDefault(child => child.Pos <= position && position < child.End) is { } inner) at = inner;
        return at;
    }

    // `if (x) let \n y`: here `let` is a name, and the statement ends after it.
    private bool IsNameLet(int position)
    {
        if (isStrict(NodeAt(position))) return false;
        var text = file.SourceText;
        if (!text.AsSpan(position).StartsWith("let")) return false;
        // A bracket continues the expression, so the line cannot end after let.
        int next = ErrorRanges.SkipTrivia(text, position + 3);
        return (next == text.Length || text[next] != '[') && LineBetween(position + 3, next);
    }

    private bool LineBetween(int from, int to) =>
        to > from && file.SourceText.AsSpan(from, to - from).ContainsAny("\r\n\u2028\u2029");

    private bool AsksModule(int position, Func<Node, SourceFile?> resolve) => FindAncestor(NodeAt(position), static node => node.Kind is Kind.ImportDeclaration or Kind.ExportDeclaration) is { ModuleSpecifierSlot: { } specifier } &&
        specifier.Parent!.ModuleAttributesSlot == null && specifier.Parent.ImportClauseSlot?.OperatorKind != Kind.SourceKeyword &&
        resolve(specifier) is { Format: JavaScriptFormat.Module };

    private void Fail(Node at, string message) => found.Add((at, message));

    // ---- names -------------------------------------------------------------------------------

    // Names that belong to a block, and whether each is a plain function. In code that is not strict two functions of a block can have one name.
    private sealed class Scope(bool isFunction)
    {
        internal bool IsFunction => isFunction;
        internal readonly Dictionary<string, bool> Lexical = new(StringComparer.Ordinal);
        internal readonly HashSet<string> Vars = new(StringComparer.Ordinal);
    }

    private static IEnumerable<Node> Names(Node pattern) => pattern.Kind == Kind.Identifier ? [pattern] : (pattern.ElementsList ?? []).Where(static element => element.NameSlot is not null).SelectMany(static element => Names(element.NameSlot!));

    private static bool IsLexical(Node list) => (list.Flags & NodeFlags.BlockScoped) != 0;

    private void Declare(Scope scope, Node name, bool isPlainFunction)
    {
        var twice = scope.Lexical.TryGetValue(name.Text, out var wasFunction) && !(isPlainFunction && wasFunction && !isStrict(name));
        if (twice || scope.Vars.Contains(name.Text)) Fail(name, $"'{name.Text}' is declared twice");
        scope.Lexical[name.Text] = isPlainFunction;
    }

    // The names that the statements of a block give to it. At the top of a function and of a script a function is like a `var`.
    private void Collect(Scope scope, IEnumerable<Node> statements, bool functionsAreVars)
    {
        foreach (var one in statements)
        {
            var statement = one;
            while (statement is { Kind: Kind.LabeledStatement, StatementSlot: { } inner }) statement = inner;
            switch (statement.Kind)
            {
                case Kind.VariableStatement when IsLexical(statement.DeclarationListSlot!):
                    foreach (var name in (statement.DeclarationListSlot!.DeclarationsList ?? []).SelectMany(static declared => Names(declared.NameSlot!))) Declare(scope, name, false);
                    break;
                case Kind.ClassDeclaration when statement.NameSlot is { } named: Declare(scope, named, false); break;
                case Kind.FunctionDeclaration when statement.NameSlot is { } named:
                    if (!functionsAreVars) Declare(scope, named, IsPlain(statement));
                    else if (!scope.Lexical.ContainsKey(named.Text)) scope.Vars.Add(named.Text);
                    else Fail(named, $"'{named.Text}' is declared twice");
                    break;
                case Kind.ImportDeclaration when statement.ImportClauseSlot is { } clause:
                    if (clause.NameSlot is { } own) Declare(scope, own, false);
                    if (clause.NamedBindingsSlot is { Kind: Kind.NamespaceImport, NameSlot: { } all }) Declare(scope, all, false);
                    else foreach (var some in clause.NamedBindingsSlot?.ElementsList ?? []) Declare(scope, some.NameSlot!, false);
                    break;
            }
        }
    }

    // A `var` is of the function around it, and passes every block in between.
    private void Var(Node name)
    {
        foreach (var scope in scopes)
        {
            if (scope.Lexical.ContainsKey(name.Text)) Fail(name, $"'{name.Text}' is declared twice");
            scope.Vars.Add(name.Text);
            if (scope.IsFunction) return;
        }
    }

    private void Within(Scope scope, Action visit)
    {
        scopes.Push(scope);
        visit();
        scopes.Pop();
    }

    // ---- the tree ----------------------------------------------------------------------------

    private readonly record struct Place(bool CanCallSuper, bool CanUseSuper);

    private void Whole()
    {
        if (file.Format == JavaScriptFormat.Script && file.ExternalModuleIndicator is { } indicator)
            Fail(indicator, "a script cannot contain module syntax");
        var top = new Scope(true);
        Collect(top, file.Statements(), file.Format != JavaScriptFormat.Module);
        Within(top, () => Visit(file.Statements(), new(script?.Derived == true, script?.Method == true)));
        // A module cannot give one name twice, nor a name that it has not.
        if (file.Format == JavaScriptFormat.Module) Exports(top);
    }

    private void Visit(IEnumerable<Node> nodes, Place place)
    {
        foreach (var node in nodes) Visit(node, place);
    }

    private void Visit(Node node, Place place)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (node.Kind)
        {
            case Kind.ClassDeclaration or Kind.ClassExpression: Class(node, place); return;
            case Kind.Block:
                Block(node.Statements(), place);
                return;
            case Kind.CaseBlock:
                var cases = new Scope(false);
                Collect(cases, (node.ClausesList ?? []).SelectMany(static clause => clause.Statements()), false);
                Within(cases, () => Visit(node.Children, place));
                return;
            case Kind.CatchClause: Catch(node, place); return;
            case Kind.YieldExpression when node.AsteriskTokenSlot is { } star:
                if (LineBetween(start(node), start(star))) Fail(star, "a line break after yield ends the expression");
                break;
            case Kind.BinaryExpression when node.OperatorTokenSlot?.Kind == Kind.InKeyword && InLoopInitializer(node):
                Fail(node, "in must be parenthesized in a loop initializer");
                break;
            case Kind.LabeledStatement when node.StatementSlot is { Kind: Kind.ClassDeclaration } ||
                node.StatementSlot is { Kind: Kind.VariableStatement, DeclarationListSlot: { } labelledList } && IsLexical(labelledList) &&
                !IsNameLet(start(labelledList)):
                Fail(node, "a lexical declaration cannot have a label");
                break;
            case Kind.DeleteExpression when isStrict(node) && SkipParentheses(node.ExpressionSlot!).Kind == Kind.Identifier:
                Fail(node, "a name cannot be deleted in strict code");
                break;
            case Kind.VariableDeclarationList when (node.Flags & NodeFlags.Using) != 0 && node.Parent is { Kind: Kind.VariableStatement, Parent: SourceFile } && file.Format == JavaScriptFormat.Script:
                Fail(node, "a using declaration at the top level requires a module");
                break;
            case Kind.ForStatement or Kind.ForInStatement or Kind.ForOfStatement:
                var head = new Scope(false);
                if (node.InitializerSlot is { Kind: Kind.VariableDeclarationList } list && IsLexical(list))
                    foreach (var name in (list.DeclarationsList ?? []).SelectMany(static declared => Names(declared.NameSlot!))) Declare(head, name, false);
                else if (node.Kind != Kind.ForStatement && node.InitializerSlot is { Kind: not Kind.VariableDeclarationList } target) Target(target, true);
                if (node.Kind == Kind.ForInStatement && node.InitializerSlot is { Kind: Kind.VariableDeclarationList } begins && (begins.DeclarationsList ?? []).FirstOrDefault(static one => one.InitializerSlot is not null) is { } given &&
                    (IsLexical(begins) || given.NameSlot!.Kind != Kind.Identifier)) Fail(given, "what a loop goes through is given a value");
                Body(node.StatementSlot, false);
                Within(head, () => Visit(node.Children, place));
                return;
            case Kind.VariableDeclarationList when !IsLexical(node):
                foreach (var name in (node.DeclarationsList ?? []).SelectMany(static declared => Names(declared.NameSlot!))) Var(name);
                break;
            case Kind.Identifier:
                if (script?.Initializer == true && node.Text == "arguments" && !IsMemberName(node) &&
                    FindAncestor(node, static at => IsFunctionLikeDeclaration(at) && at.Kind != Kind.ArrowFunction) == null)
                    Fail(node, "arguments in a field initializer");
                Name(node);
                return;
            case Kind.ReturnStatement when script != null && FindAncestor(node, IsFunctionLikeDeclaration) == null:
                Fail(node, "return outside a function");
                return;
            case Kind.WithStatement when script != null && isStrict(node):
                Fail(node, "with in strict code");
                return;
            case Kind.BinaryExpression when node.OperatorTokenSlot!.Kind == Kind.EqualsToken: Target(node.LeftSlot!, true); break;
            case Kind.NumericLiteral or Kind.BigIntLiteral:
                if (node.End < file.SourceText.Length && file.SourceText[node.End] is var after && (char.IsLetterOrDigit(after) || after is '_' or '$' or '\\')) Fail(node, "a number ends where a name begins");
                return;
            case Kind.LabeledStatement when node.StatementSlot is { Kind: Kind.FunctionDeclaration } labelled && (isStrict(node) || !IsPlain(labelled)): Fail(labelled, "a function has a label"); break;
            case Kind.IfStatement:
                foreach (var side in new[] { node.StatementSlot, node.ElseStatementSlot }) Body(side, !isStrict(node));
                break;
            case Kind.WhileStatement or Kind.DoStatement or Kind.WithStatement: Body(node.StatementSlot, false); break;
            case Kind.MetaProperty when node.NameSlot is { } part && part.End - start(part) != part.Text.Length:
                Fail(node, "a meta-property cannot have an escape");
                return;
            case Kind.MetaProperty when node.OperatorKind == Kind.ImportKeyword && node.NameSlot?.Text is "source" or "defer":
                if (node.Parent is not { Kind: Kind.CallExpression } call || call.ExpressionSlot != node ||
                    call.ArgumentsList is not { Count: 1 or 2 } args || args.Any(a => a.Kind == Kind.SpreadElement) ||
                    call.Parent is { Kind: Kind.NewExpression } create && create.ExpressionSlot == call)
                    Fail(node, "Expected an import call");
                return;
            case Kind.MetaProperty when node.OperatorKind == Kind.NewKeyword:
                if (script?.InFunction != true && FindAncestor(node, static at => IsFunctionLikeDeclaration(at) && at.Kind != Kind.ArrowFunction || at.Kind is Kind.ClassStaticBlockDeclaration or Kind.PropertyDeclaration) is null) Fail(node, "`new.target` stands outside a function");
                return;
            case Kind.PrivateIdentifier:
                Word(node);
                if (!IsMemberName(node) && !privates.Any(names => names.Contains(node.Text))) Fail(node, $"no class around has {node.Text}");
                return;
            case Kind.CallExpression when node.ExpressionSlot!.Kind == Kind.SuperKeyword:
                if (!place.CanCallSuper) Fail(node, "`super()` stands outside the constructor of a class that extends another");
                Visit(node.ArgumentsList ?? [], place);
                return;
            case Kind.PropertyAccessExpression or Kind.ElementAccessExpression when node.ExpressionSlot!.Kind == Kind.SuperKeyword:
                if (!place.CanUseSuper) Fail(node, "`super` stands outside a method");
                if (node.NameSlot is { Kind: Kind.PrivateIdentifier } hidden) Fail(hidden, "nothing private is reached through `super`");
                Visit(node.Children.Where(child => child != node.ExpressionSlot), place);
                return;
        }
        if (IsFunctionLikeDeclaration(node)) Function(node, node.Kind == Kind.ArrowFunction ? place : new(false, node.Kind is Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor), place);
        else Visit(node.Children, place);
    }

    private static bool IsPlain(Node function) => function.AsteriskTokenSlot is null && !HasSyntacticModifier(function, ModifierFlags.Async);

    private void Word(Node name)
    {
        if (char.IsWhiteSpace(file.SourceText[start(name) + 1])) Fail(name, "# and the name after it are one word");
    }

    // What a loop, an `if` or a `with` runs is a statement and no declaration. Code that is not strict can have a plain function after an `if`.
    private void Body(Node? statement, bool canBeFunction)
    {
        var inner = statement;
        while (inner is { Kind: Kind.LabeledStatement }) inner = inner.StatementSlot;
        if (inner is { Kind: Kind.FunctionDeclaration } && !(canBeFunction && inner == statement && IsPlain(inner)) || inner?.Kind == Kind.ClassDeclaration) Fail(inner, "a declaration stands where a statement has to be");
    }

    // A for initializer excludes in. Parentheses, arguments, subscripts and
    // the middle arm of a conditional start an ordinary expression again.
    private static bool InLoopInitializer(Node node)
    {
        for (var at = node; at.Parent is { } parent; at = parent)
            switch (parent.Kind)
            {
                case Kind.ForStatement: return parent.InitializerSlot == at;
                case Kind.ConditionalExpression when parent.WhenTrueSlot == at: return false;
                case Kind.BinaryExpression or Kind.ConditionalExpression or Kind.YieldExpression or
                     Kind.VariableDeclaration or Kind.VariableDeclarationList: break;
                default: return false;
            }
        return false;
    }

    private static readonly FrozenSet<string> Reserved = new[]
    {
        "break", "case", "catch", "class", "const", "continue", "debugger", "default", "delete", "do", "else", "enum", "export", "extends", "false", "finally", "for", "function", "if", "import", "in", "instanceof",
        "new", "null", "return", "super", "switch", "this", "throw", "true", "try", "typeof", "var", "void", "while", "with",
    }.ToFrozenSet();

    // A word of the language is one however it is written: `cl\u0061ss` is no name of a variable. A member can have it.
    private void Name(Node name)
    {
        var parent = name.Parent!;
        if (Reserved.Contains(name.Text) && !(parent.Kind is Kind.PropertyAccessExpression or Kind.PropertyAssignment or Kind.PropertyDeclaration or Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor or Kind.MetaProperty or Kind.JsxAttribute && parent.NameSlot == name) &&
            !(parent.Kind is Kind.BindingElement or Kind.ImportSpecifier or Kind.ExportSpecifier && parent.PropertyNameSlot == name) && !(parent.Kind is Kind.ExportSpecifier or Kind.NamespaceExport or Kind.JsxNamespacedName)) Fail(name, $"'{name.Text}' is a word of the language");
        if (name.Text is "yield" or "await" && IsMeantAsOperator(name)) Fail(name, $"'{name.Text}' is no name here");
        if (name.Text is "eval" or "arguments" && parent.Kind is Kind.ImportSpecifier or Kind.ImportClause or Kind.NamespaceImport && parent.NameSlot == name) Fail(name, $"'{name.Text}' cannot be the name of an import");
    }

    // `yield` in a generator and `await` in what is async are operators.
    private static bool IsMeantAsOperator(Node name)
    {
        var parent = name.Parent!;
        if (parent.Kind is Kind.PropertyAccessExpression or Kind.PropertyAssignment or Kind.PropertyDeclaration or Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor or Kind.MetaProperty && parent.NameSlot == name ||
            parent.Kind is Kind.BindingElement or Kind.ImportSpecifier or Kind.ExportSpecifier && parent.PropertyNameSlot == name) return false;
        // The name of a declared function is of the code around it. The body of an arrow function begins anew, and its parameters do not.
        var below = name;
        for (var at = parent.Kind == Kind.FunctionDeclaration && parent.NameSlot == name ? parent.Parent : parent; at is not null; (below, at) = (at, at.Parent))
        {
            if (at.Kind == Kind.ClassStaticBlockDeclaration) return name.Text == "await";
            if (!IsFunctionLikeDeclaration(at) || below == at.NameSlot && below.Kind == Kind.ComputedPropertyName) continue;
            if (name.Text == "yield" ? at.AsteriskTokenSlot is not null : HasSyntacticModifier(at, ModifierFlags.Async)) return true;
            if (at.Kind != Kind.ArrowFunction || below == at.BodySlot) return false;
        }
        return false;
    }

    // What `=` and a loop can give a value to: a name, a member, and lists and objects of such. A list or an object in brackets is none.
    private void Target(Node target, bool isPattern)
    {
        var bare = SkipParentheses(target);
        switch (bare.Kind)
        {
            case Kind.Identifier:
                if (bare.Text is "eval" or "arguments" && isStrict(bare)) Fail(bare, $"'{bare.Text}' is given a value");
                break;
            case Kind.PropertyAccessExpression or Kind.ElementAccessExpression: break;
            // `f() = 1` throws when it is reached, where code is not strict.
            case Kind.CallExpression when !isStrict(bare): break;
            case Kind.ArrayLiteralExpression when isPattern && bare == target:
                var items = bare.ElementsList ?? [];
                foreach (var item in items)
                    if (item.Kind == Kind.SpreadElement)
                    {
                        if (item != items[^1] || item.ExpressionSlot is { Kind: Kind.BinaryExpression }) Fail(item, "the rest comes last, and has no default");
                        else Target(item.ExpressionSlot!, true);
                    }
                    else if (item.Kind != Kind.OmittedExpression) WithDefault(item);
                break;
            case Kind.ObjectLiteralExpression when isPattern && bare == target:
                var members = bare.PropertiesList ?? [];
                foreach (var member in members)
                    if (member.Kind == Kind.SpreadAssignment)
                    {
                        if (member != members[^1] || SkipParentheses(member.ExpressionSlot!).Kind is not (Kind.Identifier or Kind.PropertyAccessExpression or Kind.ElementAccessExpression)) Fail(member, "the rest comes last, and is one name or member");
                    }
                    else if (member.Kind == Kind.PropertyAssignment) WithDefault(member.InitializerSlot!);
                    else if (member.Kind == Kind.ShorthandPropertyAssignment) Target(member.NameSlot!, false);
                    else Fail(member, "a method stands in a pattern");
                break;
            default: Fail(target, "it cannot be given a value"); break;
        }

        void WithDefault(Node item) => Target(item is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken } ? item.LeftSlot! : item, true);
    }

    private static bool IsMemberName(Node name) => name.Parent is { Kind: Kind.PropertyDeclaration or Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor } member && member.NameSlot == name;

    private void Block(IReadOnlyList<Node> statements, Place place)
    {
        var scope = new Scope(false);
        Collect(scope, statements, false);
        Within(scope, () => Visit(statements, place));
    }

    private void Function(Node node, Place inside, Place outside)
    {
        // The key of a method is worked out around it.
        if (node.NameSlot is { Kind: Kind.ComputedPropertyName } key) Visit(key, outside);
        else if (node is { Kind: Kind.FunctionDeclaration or Kind.FunctionExpression, NameSlot: { } called }) Name(called);
        var parameters = node.Parameters().SelectMany(static parameter => Names(parameter.NameSlot!)).ToList();
        var isSimple = node.Parameters().All(static parameter => parameter is { NameSlot.Kind: Kind.Identifier, InitializerSlot: null, DotDotDotTokenSlot: null });
        if (!isSimple || node.Kind is not (Kind.FunctionDeclaration or Kind.FunctionExpression) || isStrict(node.BodySlot ?? node))
            foreach (var twice in parameters.GroupBy(static name => name.Text).Where(static same => same.Count() > 1)) Fail(twice.Last(), $"there are two parameters {twice.Key}");
        var body = new Scope(true);
        if (node.BodySlot is { Kind: Kind.Block } block)
        {
            Collect(body, block.Statements(), true);
            foreach (var name in parameters)
                if (body.Lexical.ContainsKey(name.Text)) Fail(name, $"'{name.Text}' is declared twice");
        }
        Within(body, () =>
        {
            Visit(node.Parameters().SelectMany(static parameter => parameter.Children), inside);
            if (node.BodySlot is { Kind: Kind.Block } statements) Visit(statements.Statements(), inside);
            else if (node.BodySlot is { } value) Visit(value, inside);
        });
    }

    private void Catch(Node node, Place place)
    {
        var block = node.Children.First(static child => child.Kind == Kind.Block);
        var scope = new Scope(false);
        if (node.VariableDeclarationSlot?.NameSlot is { } pattern)
        {
            // In `catch (e)` a `var` of the block can have the name too.
            if (pattern.Kind != Kind.Identifier) foreach (var name in Names(pattern)) Declare(scope, name, false);
            foreach (var name in Names(pattern))
                if (Inside(block).Contains(name.Text)) Fail(name, $"'{name.Text}' is declared twice");
            Visit(pattern.Children, place);
        }
        Within(scope, () => Visit(block, place));

        HashSet<string> Inside(Node of)
        {
            // What it declares twice is said when it is visited.
            var (own, before) = (new Scope(false), found.Count);
            Collect(own, of.Statements(), false);
            found.RemoveRange(before, found.Count - before);
            return [.. own.Lexical.Keys];
        }
    }

    private void Class(Node node, Place place)
    {
        var extends = node.HeritageClausesList?.FirstOrDefault(static clause => clause.OperatorKind == Kind.ExtendsKeyword);
        if (node.NameSlot is { } called) Name(called);
        if (extends is not null) Visit(extends.Children, place);
        var names = new HashSet<string>(StringComparer.Ordinal);
        // A getter and its setter share a name where both are static or neither is.
        foreach (var same in node.Members().Where(static member => member.NameSlot is { Kind: Kind.PrivateIdentifier }).GroupBy(static member => member.NameSlot!.Text))
        {
            var members = same.ToList();
            if (members.Count > 1 && !(members.Count == 2 && members.Select(static member => member.Kind).Order().SequenceEqual([Kind.GetAccessor, Kind.SetAccessor]) && HasSyntacticModifier(members[0], ModifierFlags.Static) == HasSyntacticModifier(members[1], ModifierFlags.Static)))
                Fail(members[^1], $"{same.Key} is declared twice");
            names.Add(same.Key);
        }
        privates.Push(names);
        foreach (var member in node.Members())
        {
            if (member.NameSlot is { Kind: Kind.PrivateIdentifier } hidden) Word(hidden);
            var isStatic = HasSyntacticModifier(member, ModifierFlags.Static);
            if (member.NameSlot is { Kind: Kind.Identifier or Kind.StringLiteral, Text: var text } && (isStatic && text == "prototype" || member.Kind == Kind.PropertyDeclaration && text == "constructor")) Fail(member, $"no member can be called '{text}' here");
            if (member.NameSlot is null or { Kind: Kind.Identifier or Kind.StringLiteral, Text: "constructor" } && !isStatic &&
                (member.Kind is Kind.GetAccessor or Kind.SetAccessor || member.Kind is Kind.Constructor or Kind.MethodDeclaration && !IsPlain(member))) Fail(member, "a constructor is a plain method");
            switch (member.Kind)
            {
                case Kind.Constructor: Function(member, new(extends is not null, true), place); break;
                case Kind.PropertyDeclaration:
                    if (member.NameSlot is { Kind: Kind.ComputedPropertyName } key) Visit(key, place);
                    if (member.InitializerSlot is { } initial)
                    {
                        if (UsesArguments(initial)) Fail(initial, "`arguments` stands in a field");
                        Within(new(true), () => Visit(initial, new(false, true)));
                    }
                    break;
                case Kind.ClassStaticBlockDeclaration:
                    if (UsesArguments(member.BodySlot!)) Fail(member, "`arguments` stands in a static block");
                    var scope = new Scope(true);
                    Collect(scope, member.BodySlot!.Statements(), true);
                    Within(scope, () => Visit(member.BodySlot!.Statements(), new(false, true)));
                    break;
                default: Visit(member, place); break;
            }
        }
        privates.Pop();
    }

    // `arguments` itself, and not in a function that has its own.
    private static bool UsesArguments(Node node)
    {
        if (node is { Kind: Kind.Identifier, Text: "arguments" })
            return node.Parent is not { } parent || parent.LabelSlot != node && !(parent.NameSlot == node && parent.Kind is (Kind.PropertyAccessExpression or Kind.PropertyAssignment or Kind.PropertyDeclaration or Kind.MethodDeclaration));
        return !(IsFunctionLikeDeclaration(node) && node.Kind != Kind.ArrowFunction) && node.Children.Any(UsesArguments);
    }

    // ---- what a module gives -----------------------------------------------------------------

    private void Exports(Scope top)
    {
        var given = new HashSet<string>(StringComparer.Ordinal);
        void Give(string name, Node at)
        {
            if (!given.Add(name)) Fail(at, $"it gives '{name}' twice");
        }
        foreach (var statement in file.Statements())
            if (statement.Kind == Kind.ExportAssignment) Give("default", statement);
            else if (statement.Kind == Kind.ExportDeclaration)
            {
                if (statement.ExportClauseSlot is { Kind: Kind.NamespaceExport } all) Give((all.NameSlot ?? all.Children[0]).Text, all);
                foreach (var one in statement.ExportClauseSlot?.ElementsList ?? [])
                {
                    Give(one.NameSlot!.Text, one);
                    var own = one.PropertyNameSlot ?? one.NameSlot!;
                    if (statement.ModuleSpecifierSlot is null && (own.Kind != Kind.Identifier || !top.Lexical.ContainsKey(own.Text) && !top.Vars.Contains(own.Text))) Fail(one, $"there is no '{own.Text}' to give");
                }
            }
            else if (HasSyntacticModifier(statement, ModifierFlags.Export))
                if (HasSyntacticModifier(statement, ModifierFlags.Default)) Give("default", statement);
                else if (statement.Kind == Kind.VariableStatement)
                    foreach (var name in (statement.DeclarationListSlot!.DeclarationsList ?? []).SelectMany(static one => Names(one.NameSlot!))) Give(name.Text, name);
                else if (statement.NameSlot is { } named) Give(named.Text, named);
    }
}
