namespace Caldril.TypeScript.Frontend.Tests;

// Exercise const aliases of a class in construction, static calls and instanceof tests.
public sealed class ClassAliasTests
{
    private static async Task<string> RunAsync(string source, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.CompileAndRunAsync(source, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    // An alias of a class of the program, an alias of an alias through parentheses, one annotated
    // `typeof C`, and one declared in a function: static members, `new` and `instanceof` through each.
    [Fact]
    public async Task AnAliasIsAnotherNameOfItsClass()
    {
        var output = await RunAsync("""
            class Point {
              static count = 0;
              constructor(readonly x: number, readonly y: number) {
                Point.count++;
              }
              static origin(): Point {
                return new Point(0, 0);
              }
              sum(): number {
                return this.x + this.y;
              }
            }
            class Labelled extends Point {}
            const P = Point;
            const Q = (P);
            const L: typeof Labelled = Labelled;
            function make(): Point {
              return new Q(2, 3);
            }
            const o = P.origin();
            const p = make();
            console.log(`${o.sum()} ${p.sum()} ${P.count} ${Q.count}`);
            const l = new L(1, 1);
            console.log(`${l instanceof P} ${p instanceof L} ${l.sum()}`);
            function inner(): number {
              const Local = Point;
              return Local.origin().x + Local.count;
            }
            console.log(inner());
            """);
        Assert.Equal("0 5 2 2\ntrue false 2\n4\n", output);
    }

    // The corpus's std-text: an alias of a library's class, read through a namespace import,
    // which a function of the file uses.
    [Fact]
    public async Task AnAliasOfALibraryClassIsUsedByAFunctionAndAnotherFile()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Chars", [], ("ascii.ts", """
            export class Text {
                static isAsciiAlpha(code: number): boolean { return (code | 32) >= 97 && (code | 32) <= 122; }
                static isAsciiDigit(code: number): boolean { return code >= 48 && code <= 57; }
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library],
        [
            ("app.ts", """
                import { ascii, letters } from "./text.ts";
                console.log(letters("a1 b2 c3!"));
                console.log(ascii.isAsciiDigit(55));
                """),
            ("text.ts", """
                import * as chars from "Chars/ascii.ts";
                export const ascii = chars.Text;
                export function letters(text: string): number {
                  let n = 0;
                  for (const ch of text) {
                    if (ascii.isAsciiAlpha(ch.codePointAt(0) ?? 0)) n++;
                  }
                  return n;
                }
                """),
        ]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("3\ntrue\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // §§8.7 and 9. A façade's const aliases the original constructor and static
    // owner across file and project boundaries. It still declares only a value.
    [Fact]
    public async Task ExportedAliasResolvesToTheOriginalClass()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Shapes", [], ("point.ts", """
            export class Point { static n = 1; }
            """), ("facade.ts", """
            import { Point } from "./point.ts";
            export const P = Point;
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [("app.ts", """
            import { P } from "Shapes/facade.ts";
            import { Point } from "Shapes/point.ts";
            function isPoint(value: unknown): boolean { return value instanceof P; }
            P.n++;
            console.log(P === Point, Point.n, isPoint(new P()));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("true 2 true\n", run.StandardOutput);
        var invalid = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [lib.Module], ("app.ts", """
            import { P } from "Shapes/facade.ts";
            const point: P = new P();
            """));
        Assert.Contains("TS2749", TypeScriptProjects.Describe(invalid), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("class A {} class B extends A {} const D: typeof A = B; console.log(new D() instanceof A);", "is another class than the type 'typeof A' names")]
    public async Task AnExactClassAnnotationRequiresItsClass(string source, string message)
    {
        var diagnostics = await CompileDiagnostics.CheckAsync(source);
        Assert.True(diagnostics.HasErrors);
        Assert.Contains(diagnostics.Items, diagnostic => diagnostic.Message.Contains(message, StringComparison.Ordinal));
    }
}
