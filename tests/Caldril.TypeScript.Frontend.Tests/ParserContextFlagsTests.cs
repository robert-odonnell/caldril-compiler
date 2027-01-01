using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests;

// Compare the parser's flags before the binder adds flow and declaration facts.
// Expectations recorded via tsoracle against microsoft/TypeScript 502a981.
public sealed class ParserContextFlagsTests
{
    private static Node[] Nodes(string source, string path = "a.ts")
    {
        var diagnostics = new DiagnosticBag();
        var tree = SyntaxParser.Parse(new SourceId(1), source, diagnostics, path: path);
        Assert.NotNull(tree);
        Assert.Empty(diagnostics.Freeze().Items);
        return SymbolLocator.Preorder(AstBuilder.Build(path, source, tree)).ToArray();
    }

    [Fact]
    public void TypesAndNestedFunctionsResetTheOuterSignatureFlags()
    {
        const string source = """
            export async function* g(x: number) {
                const f = (x: string) => x;
                for (let i = 0; i < 2; i++) { yield await x; }
            }
            """;
        var nodes = Nodes(source);
        const NodeFlags signature = NodeFlags.AwaitContext | NodeFlags.YieldContext;
        Assert.Equal([signature, NodeFlags.None], nodes.Where(n => n.Kind == Kind.Parameter).Select(n => n.Flags));
        Assert.All(nodes.Where(n => n.Kind is Kind.NumberKeyword or Kind.StringKeyword), n => Assert.Equal(NodeFlags.None, n.Flags));
        Assert.Equal(signature, Assert.Single(nodes, n => n.Kind == Kind.YieldExpression).Flags);
        var loop = Assert.Single(nodes, n => n.Kind == Kind.ForStatement);
        Assert.Equal(signature | NodeFlags.Let, loop.Initializer()!.Flags);
        Assert.Equal(signature | NodeFlags.DisallowInContext, Assert.Single(loop.Initializer()!.Children).Flags);
        Assert.Equal(signature, loop.ConditionSlot!.Flags);
    }

    // `<<` is one token, and the function type starts inside it, where no token ends.
    [Fact]
    public void ATypeThatStartsInsideAShiftTokenHasNoDocComment()
    {
        var nodes = Nodes("/** Said here. */ type A = B<<T>() => T>;");
        Assert.True((Assert.Single(nodes, n => n.Kind == Kind.TypeAliasDeclaration).Flags & NodeFlags.HasJSDoc) != 0);
        Assert.Equal(NodeFlags.None, Assert.Single(nodes, n => n.Kind == Kind.FunctionType).Flags & NodeFlags.HasJSDoc);
    }

    [Fact]
    public void DecoratorsAndExportedClassBodiesEnterIndependentContexts()
    {
        var nodes = Nodes("@dec(x) export class C { m(p: number) {} static { const x = 1; } }");
        Assert.Equal(NodeFlags.DecoratorContext, Assert.Single(nodes, n => n.Text == "dec").Flags);
        Assert.Equal(NodeFlags.None, Assert.Single(nodes, n => n.Text == "x" && n.Parent?.Kind == Kind.CallExpression).Flags);
        Assert.Equal(NodeFlags.AwaitContext, Assert.Single(nodes, n => n.Kind == Kind.MethodDeclaration).Flags);
        Assert.Equal(NodeFlags.None, Assert.Single(nodes, n => n.Text == "p").Flags);
        Assert.Equal(NodeFlags.AwaitContext, Assert.Single(nodes, n => n.Text == "x" && n.Parent?.Kind == Kind.VariableDeclaration).Flags);
    }

    [Fact]
    public void TopLevelAwaitOnlyReparsesAnAmbiguousStatement()
    {
        var nodes = Nodes("export {}; await y; await (y); const f = async () => await (y);");
        Assert.Equal([NodeFlags.None, NodeFlags.AwaitContext, NodeFlags.AwaitContext],
            nodes.Where(n => n.Kind == Kind.AwaitExpression).Select(n => n.Flags));
        Assert.Equal(NodeFlags.None, Assert.Single(nodes, n => n.Kind == Kind.VariableStatement).Flags);
    }

    [Fact]
    public void ComputedAwaitReachesTheBinderAndCheckerInAForcedModule()
    {
        const string source = "var v = { [await]: foo }";
        var result = TypeScriptCompiler.Analyze([new("main.ts", source)]);
        Assert.Equal([("TS1262", 11, 5), ("TS2304", 11, 5), ("TS2304", 19, 3)],
            result.Diagnostics.Items.Select(d => (d.ExternalCode, d.Span.Start, d.Span.Length)));
    }

    [Theory]
    [InlineData("var v = { [await]: foo }; await(x);", Kind.Identifier)]
    [InlineData("var v = { [await]: foo }, z = await x;", Kind.Identifier)]
    [InlineData("var v = { [await]: foo, m() { return await(x); } };", Kind.Identifier)]
    [InlineData("var v = { async [await]() { return await(x); } };", Kind.Identifier)]
    [InlineData("var v = { get [await]() { return x; } };", Kind.Identifier)]
    [InlineData("var v = { [await(x)]: foo };", Kind.CallExpression)]
    [InlineData("var v = { [await x]: foo };", Kind.AwaitExpression)]
    [InlineData("var v = { [await(x)]: foo }, z = await(x);", Kind.AwaitExpression)]
    [InlineData("async function f() { var v = { [await(x)]: foo }; }", Kind.AwaitExpression)]
    public void ComputedNamesUseTheEnclosingAwaitContext(string source, object expected)
    {
        var name = Assert.Single(Nodes(source, "main.mts"), n => n.Kind == Kind.ComputedPropertyName);
        Assert.Equal((Kind)expected, Assert.Single(name.Children).Kind);
    }

    [Theory]
    [InlineData("let a = await(x), b = { [await]: foo };")]
    [InlineData("var v = { [await]: foo }, z = await(x);")]
    [InlineData("var v = { [await]: foo, a: obj.await };")]
    [InlineData("async function f() { var v = { [await]: foo }; }")]
    [InlineData("export class C { [await]() {} }")]
    [InlineData("export default { [await]: foo };")]
    [InlineData("var v = obj[await];")]
    public void AnAwaitOperatorStillNeedsAnOperand(string source)
    {
        var diagnostics = new DiagnosticBag();
        SyntaxParser.Parse(new SourceId(1), source, diagnostics, path: "main.mts");
        Assert.Equal(source.IndexOf(']'), Assert.Single(diagnostics.Freeze().Items).Span.Start);
    }

    [Fact]
    public void HostModuleDetectionPrecedesTheAwaitReparseForBothConsumers()
    {
        TypeScriptSourceFile input = new("main.ts", "await (x);");
        var diagnostics = new DiagnosticBag();
        var compile = ParsedSources.Parse([input], diagnostics);
        var analysis = ParsedSources.ParseForAnalysis([input], diagnostics);
        foreach (var file in new[] { compile.Files[0], analysis.Files[0] })
        {
            Assert.Same(file, file.ExternalModuleIndicator);
            var expression = Assert.Single(SymbolLocator.Preorder(file), n => n.Kind == Kind.AwaitExpression);
            Assert.Equal(NodeFlags.AwaitContext, expression.Flags);
        }
        var script = ParsedSources.ParseForAnalysis([input], diagnostics, AnalysisFixtures.Scripts.CompilerOptions).Files[0];
        Assert.Null(script.ExternalModuleIndicator);
        Assert.Single(SymbolLocator.Preorder(script), n => n.Kind == Kind.CallExpression);
        Assert.Empty(diagnostics.Freeze().Items);
    }

    [Theory]
    [InlineData("library.d.ts")]
    [InlineData("library.d.mts")]
    [InlineData("library.d.cts")]
    [InlineData("styles.d.css.ts")]
    public void DeclarationScriptsStayAmbientUnderForcedModuleDetection(string path)
    {
        TypeScriptSourceFile input = new(path, "declare const name: string;");
        var diagnostics = new DiagnosticBag();
        var file = ParsedSources.ParseForAnalysis([input], diagnostics).Files[0];
        Assert.True(file.IsDeclarationFile);
        Assert.Null(file.ExternalModuleIndicator);
        Assert.Empty(diagnostics.Freeze().Items);
    }

    [Theory]
    [InlineData("<div/>", Kind.JsxSelfClosingElement)]
    [InlineData("<><div/></>", Kind.JsxFragment)]
    public void AutomaticJsxRuntimeUsesTheFirstTagAsTheModuleIndicator(string jsx, object kind)
    {
        var options = new Caldril.TypeScript.Frontend.Checking.CompilerOptions { Jsx = "react-jsx" };
        var diagnostics = new DiagnosticBag();
        var parsed = ParsedSources.ParseForAnalysis([new("page.tsx", $"const view = {jsx};")], diagnostics, options);
        Assert.Equal((Kind)kind, parsed.Files[0].ExternalModuleIndicator?.Kind);
        Assert.Empty(diagnostics.Freeze().Items);
    }

    [Theory]
    [InlineData("var {await} = {await: 1};")]
    [InlineData("var [await] = [1];")]
    public void BindingIdentifiersAreNotAwaitExpressions(string statement)
    {
        var nodes = Nodes("export {}; " + statement);
        Assert.Equal(NodeFlags.None, Assert.Single(nodes, n => n.Kind == Kind.VariableStatement).Flags);
        Assert.Equal(NodeFlags.None, Assert.Single(nodes, n => n.Kind == Kind.BindingElement).Flags);
    }

    [Fact]
    public void AConditionalExtendsOperandReenablesNestedConditionalTypes()
    {
        var nodes = Nodes("type A<T> = T extends infer R | string ? R : never;");
        var flagged = nodes.Where(n => n.Flags.HasFlag(NodeFlags.DisallowConditionalTypesContext));
        Assert.Equal([Kind.UnionType, Kind.InferType, Kind.TypeParameter, Kind.Identifier], flagged.Select(n => n.Kind));
    }

    [Fact]
    public void TheReparsedNamespaceExportDoesNotInheritAmbient()
    {
        var nodes = Nodes("declare namespace Foo.Bar { const z: string; }");
        Assert.Equal(NodeFlags.Reparsed, Assert.Single(nodes, n => n.Kind == Kind.ExportKeyword).Flags);
        Assert.Equal(NodeFlags.Ambient, Assert.Single(nodes, n => n.Text == "z").Flags);
        Assert.Equal(NodeFlags.Ambient, Assert.Single(nodes, n => n.Kind == Kind.DeclareKeyword).Flags);
    }

    [Theory]
    [InlineData("theme.d.css.ts", true)]
    [InlineData("pkg\\types.d.mts", true)]
    [InlineData("dir.d.name/main.ts", false)]
    [InlineData("dir.d.name\\main.ts", false)]
    public void ArbitraryExtensionDeclarationDetectionUsesOnlyTheFileName(string path, bool declaration)
    {
        var nodes = Nodes("export interface T {}", path);
        Assert.Equal(declaration, ((SourceFile)nodes[0]).IsDeclarationFile);
        Assert.All(nodes, n => Assert.Equal(declaration, n.Flags.HasFlag(NodeFlags.Ambient)));
    }

    [Fact]
    public void NonNullJoinsAnOptionalChainOnlyWhenAnAccessFollows()
    {
        var nodes = Nodes("const y = x?.a!; const z = x?.a!.b; type T = import('pkg').T; import.meta;");
        Assert.Equal([NodeFlags.None, NodeFlags.OptionalChain], nodes.Where(n => n.Kind == Kind.NonNullExpression).Select(n => n.Flags));
        Assert.Equal(NodeFlags.PossiblyContainsDynamicImport | NodeFlags.PossiblyContainsImportMeta, nodes[0].Flags);
    }

    [Fact]
    public void TheWithContextAppliesOnlyToTheBody()
    {
        var nodes = Nodes("with (scope) { f(); }");
        Assert.Equal(NodeFlags.None, Assert.Single(nodes, n => n.Text == "scope").Flags);
        Assert.Equal(NodeFlags.InWithStatement, Assert.Single(nodes, n => n.Text == "f").Flags);
    }

    [Fact]
    public void AJsDocCommentIsNotDuplicatedOnAnExpressionStatementOrSimpleArrowParameter()
    {
        var nodes = Nodes("/** a */ (x); const f = /** b */ y => y;");
        var documented = nodes.Where(n => n.Flags.HasFlag(NodeFlags.HasJSDoc));
        Assert.Equal([Kind.ParenthesizedExpression, Kind.ArrowFunction], documented.Select(n => n.Kind));
    }

    [Fact]
    public void OnlyLeadingJsDocCommentsSetTheDeprecationHint()
    {
        const string source = """
            /** @deprecated */ export class C { /** @deprecatedX */ x: string; }
            // /** @deprecated */
            let y = 1;
            """;
        var nodes = Nodes(source);
        Assert.Equal(NodeFlags.HasJSDoc | NodeFlags.PossiblyContainsDeprecatedTag, Assert.Single(nodes, n => n.Kind == Kind.ClassDeclaration).Flags);
        Assert.Equal(NodeFlags.HasJSDoc | NodeFlags.AwaitContext, Assert.Single(nodes, n => n.Kind == Kind.PropertyDeclaration).Flags);
        Assert.Equal(NodeFlags.None, Assert.Single(nodes, n => n.Kind == Kind.VariableStatement).Flags);
    }
}
