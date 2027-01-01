using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using Caldril.TypeScript.Frontend.Syntax;

namespace Caldril.TypeScript.Frontend.Tests.Binding;

// The AST adapter and the ported binder on small sources, independent of the upstream
// checkout: positions as upstream counts them, flags the adapter computes, the kinds the
// grammar does not separate, and the symbol tables the binder fills.
public sealed class AstAndBinderTests
{
    [Fact]
    public void ReplacingANameKeepsItsPlaceAsTheScopeGrows()
    {
        var table = new SymbolTable();
        for (var i = 0; i < 12; i++)
        {
            table.Set($"key{i}", new Symbol(SymbolFlags.Property, "value"));
            var replacement = new Symbol(SymbolFlags.Property, "other");
            table.Set($"key{i / 2}", replacement);
            Assert.Equal(i + 1, table.Count);
            Assert.Same(replacement, table.Get($"key{i / 2}"));
            Assert.Equal(Enumerable.Range(0, i + 1).Select(n => $"key{n}"), table.All().Select(pair => pair.Key));
            Assert.Null(table.Get("absent"));
        }
    }

    [Fact]
    public void PackedChildrenKeepTheirOwnOrderAndCanStillBeEdited()
    {
        static Node Access(Node receiver, Node name, bool reverse)
        {
            var node = new Node(Kind.PropertyAccessExpression, 0, 3) { ExpressionSlot = receiver, NameSlot = name };
            node.Children.Add(reverse ? name : receiver);
            node.Children.Add(reverse ? receiver : name);
            return node;
        }

        var a = new Node(Kind.Identifier, 0, 1) { Text = "a" };
        var b = new Node(Kind.Identifier, 2, 3) { Text = "b" };
        var first = Access(a, b, false);
        var second = Access(a, b, true);
        var root = new Node(Kind.Block, 0, 3);
        root.Children.AddRange([first, second]);
        var bound = new Node.BoundNodes();
        bound.Pack(root);
        Assert.Same(second, root.Children[1]);
        Assert.Same(a, first.Children[0]);
        Assert.Same(b, second.Children[0]);
        Assert.Same(a, second.ExpressionSlot);
        Assert.Same(b, first.NameSlot);
        first.NameSlot = a;
        first.Children.RemoveAt(0);
        Assert.Same(b, first.Children[0]);
        Assert.Same(b, second.NameSlot);
        Assert.Same(first, root.Children[0]);
    }

    [Fact]
    public void TextStaysWithANodeAsItsChildrenChange()
    {
        var node = new Node(Kind.Identifier, 0, 1) { Text = "first" };
        var children = node.Children;
        Node[] expected = [.. Enumerable.Range(1, 8).Select(i => new Node(Kind.Identifier, i, i + 1))];
        foreach (var child in expected.Reverse())
            children.Insert(0, child);
        Assert.Equal("first", node.Text);
        Assert.Equal(expected, children.AsSpan().ToArray());
        node.Text = "second";
        children.Clear();
        Assert.Equal("second", node.Text);
        children.AddRange(expected.Take(3));
        children.RemoveAt(1);
        Assert.True(children.Remove(expected[0]));
        Assert.Same(expected[2], children.FirstOrDefault());
        children[0] = expected[0];
        Assert.Same(expected[0], children[0]);
        children.RemoveAt(0);
        Assert.Empty(children);
        Assert.Equal("second", node.Text);
    }

    private static SourceFile Bind(string source, string fileName = "test.ts")
    {
        var diagnostics = new DiagnosticBag();
        var tree = SyntaxParser.Parse(new SourceId(1), source, diagnostics);
        Assert.False(diagnostics.HasErrors, string.Join("\n", diagnostics.Freeze().Items.Select(static d => d.Message)));
        var file = AstBuilder.Build(fileName, source, tree!);
        Binder.BindSourceFile(file);
        return file;
    }

    private static Node Find(Node root, Kind kind, string? name = null) =>
        SymbolLocator.Preorder(root).First(node => node.Kind == kind && (name is null || node.Name()?.Text == name));

    [Fact]
    public void BindingTheSameSourceAgainPreservesIdentityAndDiagnostics()
    {
        var file = Bind("export async function run() {} let name = 1; let name = 2;");
        var locals = file.Locals();
        var symbol = file.Symbol()!.Exports!.Get("run");
        Assert.NotNull(symbol);
        Assert.True((file.Flags & NodeFlags.HasAsyncFunctions) != 0);
        Assert.Equal(2, file.BindDiagnostics.Count);
        Binder.BindSourceFile(file);
        Assert.Same(locals, file.Locals());
        Assert.Same(symbol, file.Symbol()!.Exports!.Get("run"));
        Assert.Equal(2, file.BindDiagnostics.Count);
    }

    [Theory]
    [InlineData("declare function run(): Promise<void>;")]
    [InlineData("async function* run() { yield 1; }")]
    [InlineData("async function run(): Promise<void>;")]
    public void AsyncFlagRequiresAnImplementedNonGenerator(string source) =>
        Assert.False((Bind(source).Flags & NodeFlags.HasAsyncFunctions) != 0);

    [Fact]
    public void BaselineNamesOfMergedTypeParametersStayUnqualified()
    {
        var library = Bind("interface Box<T> { value: T; }", "lib.d.ts");
        var file = Bind("interface Box<T> { second: T; }");
        var checker = new Caldril.TypeScript.Frontend.Checking.Checker([library, file], new());
        var name = Find(file, Kind.TypeParameter, "T").Name()!;
        var symbol = checker.GetSymbolAtLocationOf(name);
        Assert.NotNull(symbol);
        Assert.Equal("Symbol(T, Decl(lib.d.ts, --, --), Decl(test.ts, 0, 14))",
            new SymbolLocator(file, checker).Render(symbol, name));
    }

    [Fact]
    public void PositionsIncludeLeadingTriviaAsUpstreamCountsThem()
    {
        var file = Bind("let x = 0\n\n// c\nfunction f() {}\n");
        var declaration = Find(file, Kind.VariableDeclaration);
        Assert.Equal(3, declaration.Pos);           // after `let`, before the space
        Assert.Equal(9, declaration.End);
        var function = Find(file, Kind.FunctionDeclaration);
        Assert.Equal(9, function.Pos);              // the end of the previous token
        Assert.Equal(0, Find(file, Kind.VariableStatement).Pos);
    }

    [Fact]
    public void ParentsFlagsAndModifiersAreComputed()
    {
        var file = Bind("export const a = 1;\nlet b;\nclass C { static s = 1; private p?: number; }");
        var list = Find(file, Kind.VariableDeclarationList);
        Assert.Equal(NodeFlags.Const, list.Flags & NodeFlags.BlockScoped);
        Assert.True(Utilities.HasSyntacticModifier(Find(file, Kind.VariableStatement), ModifierFlags.Export));
        Assert.Same(list, Find(file, Kind.VariableDeclaration, "a").Parent);
        var property = Find(file, Kind.PropertyDeclaration, "s");
        Assert.True(Utilities.IsStatic(property));
        Assert.Equal(Kind.QuestionToken, Find(file, Kind.PropertyDeclaration, "p").PostfixToken()!.Kind);
        Assert.NotNull(file.ExternalModuleIndicator);
    }

    // Valid sources of public repositories that this parser refused, or read as comparisons: a word after a dot that can
    // also be a keyword, type arguments of any length, and `<` after `!` or in a type in brackets in TSX.
    [Theory]
    [InlineData("a.ts", "f<a.get>(1);", nameof(Kind.CallExpression))]
    [InlineData("a.ts", "f<typeof a.set>().x;", nameof(Kind.CallExpression))]
    [InlineData("a.ts", "f<keyof typeof a.using>();", nameof(Kind.CallExpression))]
    [InlineData("a.ts", "f<import('x').of>();", nameof(Kind.CallExpression))]
    [InlineData("a.ts", "const f = (x: Parameters<typeof http.get>[1], y?: A.constructor) => 1;", nameof(Kind.ArrowFunction))]
    [InlineData("a.ts", "f<a | type.b>();", nameof(Kind.CallExpression))]
    [InlineData("a.ts", "const f = (a: x & get, b: type | of) => 1;", nameof(Kind.ArrowFunction))]
    [InlineData("a.ts", "f<[LONG]>();", nameof(Kind.CallExpression))]
    [InlineData("a.ts", "class A extends f<{ LONG }>()('a') {}", nameof(Kind.CallExpression))]
    [InlineData("a.tsx", "const b = a.x! < c! ? 1 : 2;", nameof(Kind.ConditionalExpression))]
    [InlineData("a.tsx", "const c = f as unknown as (<T>(x: T) => T);", nameof(Kind.FunctionType))]
    [InlineData("a.tsx", "const d = x ? (<b>text</b>) : as(<i>text</i>);", nameof(Kind.JsxElement))]
    public void WhatWasRefusedBefore(string path, string source, string kind)
    {
        source = source.Replace("[LONG]", "[" + string.Join(", ", Enumerable.Repeat("1", 1500)) + "]", StringComparison.Ordinal).Replace("LONG", string.Concat(Enumerable.Range(0, 1500).Select(static at => $"m{at}: string; ")), StringComparison.Ordinal);
        var diagnostics = new DiagnosticBag();
        var tree = SyntaxParser.Parse(new SourceId(1), source, diagnostics, path: path)!;
        Assert.Empty(diagnostics.Freeze().Items);
        Assert.Contains(SymbolLocator.Preorder(AstBuilder.Build(path, source, tree)), node => node.Kind.ToString() == kind);
    }

    // The comment belongs to the statement, and the line that names the program to run is none.
    [Fact]
    public void ADocCommentAfterTheFirstLineOfAScriptIsNoticed()
    {
        const string source = "#!/usr/bin/env node\n/** What it does. */\nimport 'x';";
        var file = AstBuilder.Build("a.ts", source, SyntaxParser.Parse(new SourceId(1), source, new DiagnosticBag())!);
        Assert.True(file.Statements()[0].Flags.HasFlag(NodeFlags.HasJSDoc));
    }

    // A name of the program can begin with any letter, and none of them marks a name of the compiler's own.
    [Fact]
    public void AMemberThatBeginsWithThornIsOne() => Assert.False("\u00FE".StartsWith(InternalSymbolName.Prefix, StringComparison.Ordinal));

    // parser.go, tryParseConstructorDeclaration: a name in quotes is the constructor only with its parenthesis right after it.
    [Theory]
    [InlineData("'constructor'() {}", true)]
    [InlineData("'constructor'?() {}", false)]
    [InlineData("'constructor'<T>() {}", false)]
    public void AQuotedConstructorIsOneOnlyWithItsParenthesis(string member, bool isConstructor)
    {
        var source = $"class A {{ {member} }}";
        var tree = SyntaxParser.Parse(new SourceId(1), source, new DiagnosticBag())!;
        Assert.Equal(isConstructor, SymbolLocator.Preorder(AstBuilder.Build("a.ts", source, tree)).Any(static node => node.Kind == Kind.Constructor));
    }

    [Fact]
    public void TheAdapterSeparatesKindsTheGrammarDoesNot()
    {
        var file = Bind("let a: number; let b: N.T<string>; class K { constructor(public q: string) {} m() {} }\nconst o = { x, y: 1, z() {} };\nfor (i = 0, j = 1; i < 2; i++) {}");
        Assert.Equal(Kind.NumberKeyword, Find(file, Kind.VariableDeclaration, "a").Type()!.Kind);
        var reference = Find(file, Kind.VariableDeclaration, "b").Type()!;
        Assert.Equal(Kind.TypeReference, reference.Kind);
        Assert.Equal(Kind.QualifiedName, reference.Name()!.Kind);
        Assert.Equal(Kind.StringKeyword, reference.TypeArguments().Single().Kind);
        Assert.Single(SymbolLocator.Preorder(file), static node => node.Kind == Kind.Constructor);
        Assert.Single(SymbolLocator.Preorder(file), static node => node.Kind == Kind.ShorthandPropertyAssignment);
        Assert.Equal(Kind.CommaToken, Find(file, Kind.ForStatement).InitializerSlot!.OperatorTokenSlot!.Kind);
    }

    [Fact]
    public void WithPreservesItsExpressionAndNestedDeclaration()
    {
        var file = Bind("with (o) { const nested = 1; } let later = 2;");
        var statement = Find(file, Kind.WithStatement);
        Assert.Equal("o", statement.Expression()!.Text);
        var block = statement.StatementSlot!;
        Assert.Same(statement, block.Parent);
        Assert.NotNull(block.Locals()!.Get("nested"));
        Assert.NotNull(file.Locals()!.Get("later"));
    }

    [Fact]
    public void DynamicImportsKeepBoundChildrenAndSourceRanges()
    {
        const string source = "const value = import((x: number) => x); const after = 2;";
        var file = Bind(source);
        var call = Find(file, Kind.CallExpression);
        Assert.Equal(Kind.ImportKeyword, call.Expression()!.Kind);
        Assert.Equal("import((x: number) => x)", source[call.Pos..call.End].TrimStart());
        var arrow = Find(call, Kind.ArrowFunction);
        Assert.Same(call, arrow.Parent);
        Assert.NotNull(arrow.Locals()!.Get("x"));
        Assert.NotNull(file.Locals()!.Get("after"));
    }

    [Fact]
    public void DecoratedDeclarationsKeepModifiersNamesAndMembers()
    {
        var file = Bind("@f(1) export class C { @d method(@p n: number) { return n; } }");
        var declaration = Find(file, Kind.ClassDeclaration);
        Assert.True(Utilities.HasSyntacticModifier(declaration, ModifierFlags.Export));
        Assert.NotNull(declaration.Symbol()!.Members!.Get("method"));
        Assert.Equal(3, SymbolLocator.Preorder(file).Count(n => n.Kind == Kind.Decorator));
        Assert.Equal("f", Find(file, Kind.CallExpression).Expression()!.Text);
    }

    [Fact]
    public void BlockScopedAndFunctionScopedDeclarationsLandInTheirContainers()
    {
        var file = Bind("function f(p) { { let inner = 1; var hoisted = 2; } }");
        var function = Find(file, Kind.FunctionDeclaration);
        Assert.NotNull(file.Locals()!.Get("f"));
        Assert.NotNull(function.Locals()!.Get("p"));
        Assert.NotNull(function.Locals()!.Get("hoisted"));
        Assert.Null(function.Locals()!.Get("inner"));
        var block = function.Body()!.Statements()[0];
        Assert.Equal(SymbolFlags.BlockScopedVariable, block.Locals()!.Get("inner")!.Flags);
    }

    [Fact]
    public void ClassMembersExportsAndParameterPropertiesAreDeclared()
    {
        var file = Bind("class C<T> { static s = 1; m() {} get g() { return 1; } set g(v) {} constructor(readonly r: number) {} }");
        var symbol = file.Locals()!.Get("C")!;
        Assert.Equal(SymbolFlags.Class, symbol.Flags);
        Assert.NotNull(symbol.Exports!.Get("s"));
        Assert.NotNull(symbol.Exports!.Get("prototype"));
        Assert.NotNull(symbol.Members!.Get("m"));
        Assert.NotNull(symbol.Members!.Get("T"));
        Assert.Equal(SymbolFlags.GetAccessor | SymbolFlags.SetAccessor, symbol.Members!.Get("g")!.Flags);
        Assert.Equal(2, symbol.Members!.Get("g")!.Declarations!.Count);
        Assert.Equal(SymbolFlags.Property, symbol.Members!.Get("r")!.Flags);
    }

    [Fact]
    public void InterfacesMergeAndConflictingDeclarationsAreReported()
    {
        var file = Bind("interface I { a: string } interface I { b: number }\nlet d = 1; let d = 2;");
        var symbol = file.Locals()!.Get("I")!;
        Assert.Equal(2, symbol.Declarations!.Count);
        Assert.NotNull(symbol.Members!.Get("a"));
        Assert.NotNull(symbol.Members!.Get("b"));
        Assert.Contains(file.BindDiagnostics, static diagnostic => diagnostic.Message == "Cannot redeclare block-scoped variable 'd'.");
    }

    [Fact]
    public void ExportedModuleMembersGetALocalAndAnExportSymbol()
    {
        var file = Bind("export function f() {}\nexport default class {}\nconst x = 1; export { x as y };");
        var module = file.Symbol()!;
        Assert.Equal(SymbolFlags.ValueModule, module.Flags);
        var local = file.Locals()!.Get("f")!;
        Assert.Equal(SymbolFlags.ExportValue, local.Flags);
        Assert.Same(module.Exports!.Get("f"), local.ExportSymbol);
        Assert.Equal(SymbolFlags.Class, module.Exports!.Get("default")!.Flags);
        Assert.Equal(SymbolFlags.Alias, module.Exports!.Get("y")!.Flags);
    }

    [Fact]
    public void TheNameResolverFollowsLexicalScopes()
    {
        var file = Bind("let x = 1;\nfunction f<T>(p: T) { let x = p; return x; }\nenum E { A, B = A }");
        var resolver = new NameResolver { Globals = file.Locals()! };
        var nodes = SymbolLocator.Preorder(file).Where(static node => node.Kind == Kind.Identifier).ToList();
        var innerX = nodes.Last(static node => node.Text == "x");             // return x
        // A function body is not a block-scoped container: its `let` is a local of the function.
        Assert.Null(Find(file, Kind.Block).Locals());
        Assert.Same(Find(file, Kind.FunctionDeclaration).Locals()!.Get("x"),
            resolver.Resolve(innerX, "x", SymbolFlags.Value, isUse: true, excludeGlobals: false));
        var typeReference = nodes.First(static node => node.Text == "T" && node.Parent!.Kind == Kind.TypeReference);
        Assert.Equal(SymbolFlags.TypeParameter, resolver.Resolve(typeReference, "T", SymbolFlags.Type, isUse: true, excludeGlobals: false)!.Flags);
        var enumReference = nodes.Last(static node => node.Text == "A");
        Assert.Equal(SymbolFlags.EnumMember, resolver.Resolve(enumReference, "A", SymbolFlags.Value, isUse: true, excludeGlobals: false)!.Flags);
        var outerX = file.Locals()!.Get("x");
        Assert.Same(outerX, resolver.Resolve(file.Statements()[0], "x", SymbolFlags.Value, isUse: true, excludeGlobals: false));
    }
}
