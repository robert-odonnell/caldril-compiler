using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class TypeSyntaxParityTests
{
    [Fact]
    public void MemberRangesIncludeOnlyWrittenSeparators()
    {
        const string text = "interface I { x: number /* leading */ ; f(): void, [k: string]: unknown; readonly\n y: string }";
        var members = Assert.Single(Parse(text).Statements()).MembersList!;
        Assert.Equal([Kind.PropertySignature, Kind.MethodSignature, Kind.IndexSignature, Kind.PropertySignature, Kind.PropertySignature],
            members.Select(m => m.Kind));
        Assert.Equal([" x: number /* leading */ ;", " f(): void,", " [k: string]: unknown;", " readonly", "\n y: string"],
            members.Select(m => text[m.Pos..m.End]));
    }

    [Fact]
    public void MappedTypeUsesTheSignTokenAndPreservesTrailingMembers()
    {
        const string text = "type X<T> = { -readonly [K in keyof T]+?: T[K]; extra: string; }";
        var map = Assert.Single(Parse(text).Statements()).Type()!;
        Assert.Equal(Kind.MappedType, map.Kind);
        Assert.Equal(Kind.MinusToken, map.ReadonlyTokenSlot!.Kind);
        Assert.Equal(text.IndexOf('-') + 1, map.ReadonlyTokenSlot.End);
        Assert.Equal(Kind.PlusToken, map.QuestionTokenSlot!.Kind);
        Assert.Equal(text.IndexOf('+') + 1, map.QuestionTokenSlot.End);
        Assert.Equal("extra", Assert.Single(map.MembersList!).Name()!.Text);
        Assert.Same(map, map.Children[^1].Parent);
    }

    [Fact]
    public void TupleQuestionMarkIsOnlyOptionalAtTheTopLevelOfANonRestElement()
    {
        var elements = Assert.Single(Parse("type X = [string?, ...string[]?, x: number?, y: ...string[]];").Statements()).Type()!.ElementsList!;
        Assert.Equal(Kind.OptionalType, elements[0].Kind);
        Assert.Equal(Kind.RestType, elements[1].Kind);
        Assert.Equal(Kind.JSDocNullableType, elements[1].Type()!.Kind);
        Assert.Equal(Kind.OptionalType, elements[2].Type()!.Kind);
        Assert.Equal(Kind.RestType, elements[3].Type()!.Kind);
    }

    [Fact]
    public void TypeQueryImportAndSplitAngleBracketsKeepTheirPositions()
    {
        const string text = "type Q = typeof default; type X = import('m').Box<<T>(x:T) => T>;";
        var file = Parse(text);
        Assert.True(file.Flags.HasFlag(NodeFlags.PossiblyContainsDynamicImport));
        Assert.Equal("default", file.Statements()[0].Type()!.Expression()!.Text);
        var function = Assert.Single(SymbolLocator.Preorder(file), n => n.Kind == Kind.FunctionType);
        Assert.Equal("<T>(x:T) => T", text[function.Pos..function.End]);
    }

    [Theory]
    [InlineData("type T = ?string;", "TS17020")]
    [InlineData("type T = string!;", "TS17019")]
    [InlineData("type T = *;", "TS8020")]
    [InlineData("type T = unique number;", "TS1005")]
    [InlineData("type T = { [K in 'x']: number; y: string };", "TS7061")]
    [InlineData("type T = [x: number?];", "TS5086")]
    [InlineData("type T = [x: ...string[]];", "TS5087")]
    [InlineData("type T = asserts this is string;", "TS1228")]
    [InlineData("type T = typeof default;", "TS2304")]
    [InlineData("function f(x: break) {}", "TS2304")]
    public async Task TypesDiagnosedByTheCheckerStillProduceTreesAndCannotCompile(string text, string code)
    {
        Assert.Single(Parse(text).Statements());
        var analysis = TypeScriptCompiler.Analyze([new("a.ts", text + " const later = 1;")]);
        Assert.Contains(analysis.Diagnostics.Items, d => d.ExternalCode == code);
        Assert.Contains(analysis.Symbols, s => s.Name == "later");
        var result = await Toolchain.CompileAsync(text);
        Assert.Null(result.Image);
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.Message.StartsWith("Internal error", StringComparison.Ordinal));
    }

    private static SourceFile Parse(string text)
    {
        var diagnostics = new DiagnosticBag();
        var source = new SourceId(1);
        var tree = SyntaxParser.Parse(source, text, diagnostics);
        Assert.NotNull(tree);
        Assert.Empty(diagnostics.Freeze().Items);
        return AstBuilder.Build("a.ts", text, tree);
    }
}
