namespace Caldril.TypeScript.Frontend.Tests;

public sealed class AnalysisLibrarySemanticsTests
{
    [Fact]
    public void RegexLiteralsUseTheSelectedStringSignatures()
    {
        const string library = """
            interface Array<T> { length: number; [n: number]: T; }
            interface ReadonlyArray<T> { readonly length: number; readonly [n: number]: T; }
            interface Boolean {} interface Function {} interface CallableFunction extends Function {}
            interface NewableFunction extends Function {} interface IArguments {} interface Number {}
            interface Object {} interface RegExp {}
            interface RegExpMatchArray extends Array<string> { index?: number; }
            interface String {
                match(pattern: RegExp): RegExpMatchArray | null;
                replace(pattern: RegExp, replacer: (substring: string, ...args: any[]) => string): string;
                split(pattern: RegExp): readonly string[];
            }
            """;
        const string text = """
            const matches = "abc".match(/a/g);
            const offset = matches?.index;
            const replaced = "abc".replace(/(a)/, (whole, capture) => capture.toUpperCase());
            const pieces = "abc".split(/,/);
            """;
        var analysis = TypeScriptCompiler.Analyze([new("a.ts", text)], new TypeScriptAnalysisOptions([new("es.d.ts", library)]));
        Assert.Empty(analysis.Diagnostics.Items);
        string? Display(string name) => analysis.TypeAt("a.ts", text.IndexOf(name, StringComparison.Ordinal))?.Display;
        Assert.Equal("RegExpMatchArray | null", Display("matches"));
        Assert.Equal("number | undefined", Display("offset"));
        Assert.Equal("any", Display("capture"));
        Assert.Equal("readonly string[]", Display("pieces"));
    }

    [Fact]
    public void IsArrayKeepsTheDeclaredArrayAlternative()
    {
        const string text = """
            function choose<T>(items: T | number[]) {
                if (Array.isArray(items)) {
                    const narrowed = items;
                    return narrowed;
                }
                return items;
            }
            """;
        var analysis = TypeScriptCompiler.Analyze([new("a.ts", text)]);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.Equal("number[]",
            analysis.TypeAt("a.ts", text.IndexOf("narrowed", StringComparison.Ordinal))?.Display);
    }

    [Fact]
    public async Task DateConcatenationIsValidOnlyInAnalysis()
    {
        const string text = """
            const date: Readonly<Date> = new Date(0);
            const label = "date " + date;
            let more = "";
            more += date;
            """;
        var analysis = TypeScriptCompiler.Analyze([new("a.ts", text)]);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.Equal("string", analysis.TypeAt("a.ts", text.IndexOf("label", StringComparison.Ordinal))?.Display);
        var compiled = await Toolchain.CompileWithRuntimeAsync(new("p", [new("a.ts", text)], "a.ts", []));
        Assert.Null(compiled.Image);
        Assert.Contains(compiled.Diagnostics.Items, d => d is { ExternalCode: null, Refusal: Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile });
    }
}
