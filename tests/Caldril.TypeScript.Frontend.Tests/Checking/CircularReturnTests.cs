using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class CircularReturnTests
{
    // CMP-HIL-001(1). Each source is a complete program.
    // A cycle in an unused declaration still prevents module creation.
    [Theory]
    [InlineData("function recur(n: number) { return n === 0 ? 1 : recur(n - 1); }", "TS7023", "recur")]
    [InlineData("const again = () => again();", "TS7023", "again")]
    // Reduced from compiler/conflictingDeclarationsImportFromNamespace{1,2}.ts.
    [InlineData("export const pick = () => pick();", "TS7023", "pick")]
    [InlineData("export const pick = function () { return pick(); };", "TS7023", "pick")]
    [InlineData("class Box { get value() { return this.value; } }", "TS7023", "value")]
    [InlineData("function read<T>(cb: () => T): string { return 'ok'; } const result = read(() => result);", "TS7024", "() => result")]
    public async Task ARecursiveReturnFailsAnalysisAndCompilation(string text, string code, string span)
    {
        var source = new TypeScriptSourceFile("main.ts", text);
        var analysis = TypeScriptCompiler.Analyze([source]);
        var error = Assert.Single(analysis.Diagnostics.Items, d => d.ExternalCode == code);
        Assert.Equal(span, text[error.Span.Start..error.Span.End]);
        Assert.Equal(DiagnosticRefusal.None, error.Refusal);
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "program", source.Path, [], (source.Path, source.Text));
        Assert.Null(result.Image);
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.Message.Contains("Internal error", StringComparison.Ordinal));
        if (span != "recur")
        {
            var diagnostic = Assert.Single(result.Diagnostics.Items, d => d.ExternalCode == code);
            Assert.Equal(DiagnosticRefusal.None, diagnostic.Refusal);
            Assert.Equal((error.Span.Start, error.Span.End), (diagnostic.Span.Start, diagnostic.Span.End));
            if (code == "TS7023")
                Assert.Single(result.Diagnostics.Items);
        }
        else
        {
            // Both levels report the recursive return at its declaration.
            var diagnostic = Assert.Single(result.Diagnostics.Items);
            Assert.Equal(code, diagnostic.ExternalCode);
            Assert.Equal(error.Message, diagnostic.Message);
            Assert.Equal(error.Span.Start, diagnostic.Span.Start);
            var older = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "program", source.Path, [], (source.Path, source.Text));
            Assert.Null(older.Image);
            var refusal = Assert.Single(older.Diagnostics.Items);
            Assert.Equal("TS7023", refusal.ExternalCode);
            Assert.Equal(error.Message, refusal.Message);
            Assert.Equal(error.Span, refusal.Span);
            Assert.Equal(DiagnosticRefusal.None, refusal.Refusal);
        }
    }

    // compiler/circularReturnTypeThroughCallbackArgument.ts
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CallbackAndCallerHaveSeparateInferenceSites(bool noImplicitAny)
    {
        const string text = """
            declare function fan(g: () => number): number;
            export function a(n: number) {
                return fan(() => a(n));
            }
            """;
        var result = NativeProgramTests.Check(new { noLib = true, strict = true, noImplicitAny }, ("/main.ts", text));
        var cycles = result.GetProperty("diagnostics").EnumerateArray()
            .Where(row => row[1].GetInt32() is 7023 or 7024)
            .Select(row => (row[1].GetInt32(), text[row[2].GetInt32()..row[3].GetInt32()]));
        (int, string)[] expected = noImplicitAny ? [(7023, "a"), (7024, "() => a(n)")] : [];
        Assert.Equal(expected, cycles);
    }

    [Theory]
    [InlineData("function recur(n: number): number { return n === 0 ? 1 : recur(n - 1); }")]
    [InlineData("export const pick = (): number => pick();")]
    public async Task AnExplicitReturnTypeBreaksTheCycle(string text)
    {
        var source = new TypeScriptSourceFile("main.ts", text);
        Assert.Empty(TypeScriptCompiler.Analyze([source]).Diagnostics.Items);
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "program", source.Path, [], (source.Path, source.Text));
        Assert.Empty(result.Diagnostics.Items);
        Assert.NotNull(result.Image);
    }
}
