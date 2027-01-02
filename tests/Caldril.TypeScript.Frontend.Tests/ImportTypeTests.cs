using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// An import type names a type of another file where it is
// written: the project's resolver finds the file, and nothing of the file runs.
public sealed class ImportTypeTests
{
    private const string Shapes = """
        export interface Point { x: number; y: number }
        export class Box<T> { constructor(readonly item: T) {} }
        export type Metre = number;
        export const origin = { x: 0, y: 0 };
        """;

    [Fact]
    public async Task AnImportTypeNamesATypeAndRunsNothing()
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [], [
            ("app.ts", """
                const p: import("./lib/shapes.ts").Point = { x: 1, y: 2 };
                function sum(q: import("./lib/shapes").Point, m: import("./lib/shapes.ts").Metre): number { return q.x + q.y + m; }
                function first(b: import("./lib/shapes.ts").Box<import("./lib/shapes.ts").Point> | null): number { return b === null ? -1 : b.item.x; }
                let copy: typeof import("./lib/shapes.ts").origin = { x: 3, y: 4 };
                console.log(sum(p, 3), first(null), copy.x);
                """),
            ("lib/shapes.ts", Shapes)]);
        Assert.Equal("6 -1 3\n", run.StandardOutput);
    }

    // Nothing orders the effects of a file that only import types name, so such a file may have none.
    // spec: VM-LOAD-018(5)
    [Fact]
    public async Task AnImportTypeAddsNoInitializationOrder()
    {
        const string app = "const p: import('./shapes.ts').Point = { x: 1, y: 2 }; console.log(p.x);";
        var refused = await Toolchain.CompileProjectAsync("app.ts", ("app.ts", app), ("shapes.ts", "console.log('ran');\n" + Shapes));
        Assert.Null(refused.Image);
        Assert.StartsWith("'shapes.ts' does something when it is loaded, but the program 'app.ts' does not import it", Assert.Single(refused.Diagnostics.Items).Message, StringComparison.Ordinal);
        var run = await Toolchain.CompileProjectAndRunAsync("app.ts", [("app.ts", app), ("shapes.ts", Shapes)]);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("", run.StandardError);
        Assert.Equal("1\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task ACycleOfImportTypesOrdersNothing()
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [], [
            ("app.ts", """import { a } from "./a.ts"; import { b } from "./b.ts"; console.log(a.next === null, b.next === null);"""),
            ("a.ts", """export interface A { next: import("./b.ts").B | null } export const a: A = { next: null };"""),
            ("b.ts", """export interface B { next: import("./a.ts").A | null } export const b: B = { next: null };""")]);
        Assert.Equal("true true\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("const p: import('./missing.ts').Point | null = null; console.log(p === null);", "TS2307", "The project lists the files app.ts, shapes.ts.")]
    [InlineData("function f<T>(x: T): import('Absent/a.ts').Point[] { return []; } console.log(f(1).length);", "TS2307", "The project lists the files app.ts, shapes.ts.")]
    [InlineData("const p: import('./shapes.ts').Missing | null = null; console.log(p === null);", "TS2694", "")]
    [InlineData("const p: import('./shapes.ts') | null = null; console.log(p === null);", "TS1340", "")]
    public async Task AnAbsentReferenceNamesTheMissingTypeAndAvailableFiles(string source, string code, string advice)
    {
        var result = await Toolchain.CompileProjectAsync("app.ts", ("app.ts", source), ("shapes.ts", Shapes));
        Assert.Null(result.Image);
        // spec: CMP-SOURCE-009(1). One mistake is one diagnostic, and the advice is a note on it.
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal((code, DiagnosticRefusal.None), (error.ExternalCode, error.Refusal));
        if (advice.Length != 0)
            Assert.Equal(advice, Assert.Single(error.Notes).Message);
    }

    // A library's declarations name its own files by its identity.
    [Fact]
    public async Task ALibraryPublishesItsImportTypes()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Shapes", [], ("area.ts", """
            export interface Named { at: import("./shapes.ts").Point; rest: import("./shapes.ts").Box<import("./shapes.ts").Point>[] }
            export function area(p: import("./shapes.ts").Point, all: Map<string, import("./shapes.ts").Point>): import("./shapes.ts").Metre { return p.x * p.y + all.size; }
            """), ("shapes.ts", Shapes));
        var user = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Uses", [library], ("use.ts", """
            export function twice(p: import("Shapes/shapes.ts").Point): number { return 2 * p.x; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library, user], [("app.ts", """
            import { area, type Named } from "Shapes/area.ts";
            import { twice } from "Uses/use.ts";
            const named: Named = { at: { x: 2, y: 3 }, rest: [] };
            const p: import("Shapes/shapes.ts").Point = named.at;
            console.log(area(p, new Map<string, import("Shapes/shapes.ts").Point>()), twice(p), named.rest.length);
            """)]);
        Assert.Equal("6 4 0\n", run.StandardOutput);
    }
}
