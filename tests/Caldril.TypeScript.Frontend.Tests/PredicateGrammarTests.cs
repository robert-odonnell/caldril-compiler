using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class PredicateGrammarTests
{
    [Theory]
    [InlineData("declare function check(await: unknown): asserts await is string;", "check(x); return x;")]
    [InlineData("declare function check(await: unknown): await is string;", "if (check(x)) return x; return null;")]
    public void ScriptPredicateResolvesItsParameterAndNarrowsTheCaller(string signature, string body)
    {
        var text = $"{signature} function read(x: unknown) {{ {body} }}";
        var result = TypeScriptCompiler.Analyze([new("a.ts", text)], AnalysisFixtures.Scripts);
        Assert.False(result.Diagnostics.HasErrors, string.Join("\n", result.Diagnostics.Items));
        var parameter = Assert.Single(result.Symbols, symbol => symbol.Name == "await");
        Assert.Same(parameter, result.SymbolAt("a.ts", text.LastIndexOf("await", StringComparison.Ordinal)));
        Assert.Equal("string", result.TypeAt("a.ts", text.LastIndexOf('x'))?.Display);
    }

    [Theory]
    [InlineData("await")]
    [InlineData("yield")]
    [InlineData("implements")]
    public void ScriptOnlyPredicateNamesAreRefusedInRillModules(string name)
    {
        var text = $"declare function check({name}: unknown): asserts {name} is string;";
        var (tree, file) = Parse(text);
        var diagnostics = new DiagnosticBag();
        ProfileFixture.CheckSyntax(new SourceId(1), text, tree, file, diagnostics);
        Assert.Contains(diagnostics.Freeze().Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Span.Start == text.LastIndexOf(name, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("type asserts = string; interface A { f(): asserts\n next(): void; }")]
    [InlineData("type asserts = string; interface A { f(): asserts\n private(): void; }")]
    [InlineData("interface A { f(): this\n is(): void; }")]
    public void PredicateLookaheadDoesNotConsumeTheNextMember(string text)
    {
        var nodes = SymbolLocator.Preorder(Parse(text).File).ToList();
        Assert.Equal(2, nodes.Count(n => n.Kind == Kind.MethodSignature));
        Assert.DoesNotContain(nodes, n => n.Kind == Kind.TypePredicate);
    }

    private static (SyntaxTree Tree, SourceFile File) Parse(string text)
    {
        var source = new SourceId(1);
        var diagnostics = new DiagnosticBag();
        var tree = SyntaxParser.Parse(source, text, diagnostics);
        Assert.NotNull(tree);
        Assert.Empty(diagnostics.Freeze().Items);
        return (tree, AstBuilder.Build("a.ts", text, tree));
    }
}
