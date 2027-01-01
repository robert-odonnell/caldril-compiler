using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// spec: CMP-HIL-001. TypeScript's own checks for a path that returns nothing, a
// clause that falls through, code nothing reaches and a label nothing names are on.
public sealed class UpstreamCheckTests
{
    [Theory]
    [InlineData("function f(x: number) { if (x > 1) return 1; }", "TS7030", "f")]
    [InlineData("function f(x: number): number | undefined { if (x > 1) return 1; }", "TS7030", "number | undefined")]
    [InlineData("switch (1 + 1) { case 1: console.log(1); case 2: console.log(2); }", "TS7029", "case 1:")]
    [InlineData("function f() { return 1; console.log(2); }", "TS7027", "console.log(2);")]
    [InlineData("while (true) { } console.log(1);", "TS7027", "console.log(1);")]
    [InlineData("unused: for (;;) { break; }", "TS7028", "unused")]
    public async Task ACheckRefusesTheProgram(string source, string code, string at)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal((code, DiagnosticRefusal.None), (error.ExternalCode, error.Refusal));
        Assert.StartsWith(at, source[error.Span.Start..], StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhatTheChecksAllowCompiles()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function size(n: number): string {
                switch (n) {
                    case 0:
                    case 1: return "small";
                    case 2: { console.log("two"); break; }
                    default: return "big";
                }
                return "middle";
            }
            function report(n: number): void { if (n > 1) return; console.log("one"); }
            function fail(): never { throw new Error("never"); }
            function pick(n: number): number { if (n > 0) return n; fail(); }
            outer: for (const a of [1, 2]) for (const b of [1, 2]) { if (b > a) continue outer; console.log(a, b); }
            report(1); report(2);
            console.log(size(0), size(1), size(2), size(3), pick(4));
            """);
        Assert.Equal("1 1\n2 1\n2 2\none\ntwo\nsmall small middle big 4\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }
}
