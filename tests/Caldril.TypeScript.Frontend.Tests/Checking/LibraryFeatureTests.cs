using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class LibraryFeatureTests
{
    private static IReadOnlyList<CheckerDiagnostic> Diagnostics(string text)
    {
        var diagnostics = new DiagnosticBag();
        var program = ParsedSources.ParseForAnalysis([new("test.ts", text)], diagnostics);
        Assert.Empty(diagnostics.Freeze().Items);
        program.Bind();
        return new Checker(program.Files, new CompilerOptions()).GetDiagnostics(program.Files[0]);
    }

    [Theory]
    [InlineData("String", "replaceAll", "es2021")]
    [InlineData("Map", "getOrInsert", "es2026")]
    [InlineData("PromiseConstructor", "allSettled", "es2020")]
    [InlineData("Uint8Array", "at", "es2022")]
    [InlineData("SymbolConstructor", "asyncDispose", "esnext")]
    public void EarliestLibraryForAnAbsentMemberPrecedesSpellingSuggestions(string type, string member, string expected)
    {
        var text = $"interface {type} {{ {member}X: number }} declare const x: {type}; x.{member};";
        var error = Assert.Single(Diagnostics(text), d => d.Code == 2550);
        Assert.Equal(text.LastIndexOf(member, StringComparison.Ordinal), error.Pos);
        Assert.Equal(member.Length, error.Length);
        Assert.Equal(expected, error.MessageArgs[2]);
    }

    [Fact]
    public void LibraryHintsDependOnTheReceiver()
    {
        Assert.Contains(Diagnostics("interface Local {} declare const s: Local; s.replaceAll;"), d => d.Code == 2339);
        Assert.Empty(Diagnostics("interface String { replaceAll: number } declare const s: String; s.replaceAll;"));
    }

    [Fact]
    public void MissingGlobalUsesTheFirstLibraryFromTheSameTable()
    {
        var error = Assert.Single(Diagnostics("declare const x: AsyncIterator;"), d => d.Code == 2583);
        Assert.Equal("es2015", error.MessageArgs[1]);
    }
}
