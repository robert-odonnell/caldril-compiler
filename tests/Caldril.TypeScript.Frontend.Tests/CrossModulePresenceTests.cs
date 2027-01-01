namespace Caldril.TypeScript.Frontend.Tests;

// An optional member is present or missing (CMP-OWNERSHIP-003) whoever made the object and whoever
// asks: another project, another isolate, or a module built before objects could answer.
public sealed class CrossModulePresenceTests
{
    private const string Library = """
        export interface Options { x?: number; label?: string }
        export class Held { x?: number; label?: string = "held"; }
        export function make(kind: string): Options {
          switch (kind) {
            case "empty": return {};
            case "given": return { x: 1 };
            case "undefined": return { x: undefined };
            case "class": return new Held();
            default: { const o: Options = {}; o.label = undefined; return o; }
          }
        }
        export function show(o: Options): string {
          const r = { ...{ x: 9, label: "d" } as Options, ...o };
          const { x, ...rest } = o;
          return `${"x" in o} ${"label" in o} ${r.x} ${r.label} ${"label" in rest}`;
        }
        export function showAll(a: Options, b: Options, c: Options, d: Options, e: Options): string {
          return [show(a), show(b), show(c), show(d), show(e)].join("\n");
        }
        """;

    private const string Missing = "false false 9 d false";
    private const string Given = "true false 1 d false";
    private const string Undefined = "true false undefined d false";
    private const string Stored = "false true 9 undefined true";
    private const string FromClass = "true true undefined held true";

    // A maker, a project that spreads what it is given, and a program: each asks about each other's.
    // spec: CMP-OWNERSHIP-003(2)
    [Fact]
    public async Task EachProjectAsksAboutTheOthersObjects()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("options.ts", Library));
        var middle = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Middle", [library], ("copy.ts", """
            import { type Options, show } from "Lib/options.ts";
            export function copy(o: Options): Options { return { ...o }; }
            export function without(o: Options): Options { const { label, ...rest } = o; return rest; }
            export function twice(o: Options): string { return show(copy(copy(o))); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library, middle], [("app.ts", """
            import { type Options, make, show } from "Lib/options.ts";
            import { copy, twice, without } from "Middle/copy.ts";
            function here(o: Options): string {
              const r = { ...{ x: 9, label: "d" } as Options, ...o };
              const { x, ...rest } = o;
              return `${"x" in o} ${"label" in o} ${r.x} ${r.label} ${"label" in rest}`;
            }
            function all(o: Options): void {
              const s = show(o);
              console.log(s, here(o) === s && here(copy(o)) === s && show(copy(o)) === s && twice(o) === s);
              console.log("label" in without(o), "x" in without(o));
            }
            for (const kind of ["empty", "given", "undefined", "class", "stored"]) all(make(kind));
            all({ x: undefined });
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal([
            Missing + " true", "false false", Given + " true", "false true", Undefined + " true", "false true",
            FromClass + " true", "false true", Stored + " true", "false false",
            Undefined + " true", "false true"], Lines(run));
    }

    // A project's own view of another's object, with an optional member the maker's type lacks or
    // requires: the class answers for the member as its own type declares it.
    [Fact]
    public async Task AnotherProjectsViewAsksForItsOwnMembers()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("ask.ts", """
            export interface Wide { readonly s?: string; readonly t?: string; readonly n: number }
            export function ask(w: Wide): string { return `${"s" in w} ${"t" in w} ${{ ...{ s: "d" }, ...w }.s}`; }
            """));
        const string source = """
            import { ask } from "Lib/ask.ts";
            interface Narrow { n: number }
            interface Loose { readonly t?: string; readonly n: number; readonly s?: string; readonly u?: number }
            const narrow: Narrow = { n: 1 };
            const loose: Loose = { n: 1 };
            const other: Loose = { n: 1, t: undefined };
            console.log(ask(narrow));
            console.log(ask(loose));
            console.log(ask(other));
            """;
        var strict = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "app.ts", [library.Module], ("app.ts", source));
        Assert.False(strict.Succeeded);
        Assert.Contains("The source type is 'Narrow' and the destination is 'Wide' at 's'", TypeScriptProjects.Describe(strict), StringComparison.Ordinal);
        // A fresh copy closes the narrow view before it crosses the call.
        // The caller can then prove that s and t really are absent.
        var copy = source.Replace("ask(narrow)", "ask({ n: narrow.n })", StringComparison.Ordinal);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", copy)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(["false false d", "false false d", "false true d"], Lines(run));
    }

    // Null, undefined and a missing member stay three things in another project.
    [Fact]
    public async Task AnotherProjectTellsNullFromUndefined()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Nulls", [], ("nulls.ts", Nulls));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { type Entry, type Kind, entry, text, pick, seen } from "Nulls/nulls.ts";
            function here(e: Entry): string { return `${"v" in e} ${e.v === null} ${e.v === undefined} ${typeof e.v}`; }
            for (const kind of ["null", "undefined", "missing"] as Kind[]) {
              const e = entry(kind), copy: Entry = { v: 1, ...e };
              console.log(text(e), here(e) === text(e), here(copy) === text(copy), copy.v);
            }
            console.log(text({ v: null }), "|", text({ v: undefined }), "|", text({}));
            console.log(pick(null), pick(undefined), pick(2), seen([null, undefined, null, 1]));
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal([
            NullText + " true true null", UndefinedText + " true true undefined", MissingText + " true true 1",
            $"{NullText} | {UndefinedText} | {MissingText}", "null 7 2 3 1",
        ], Lines(run));
    }

    private const string Nulls = """
        export interface Entry { v?: number | null }
        export type Kind = "null" | "undefined" | "missing";
        export function entry(kind: Kind): Entry {
          return kind === "null" ? { v: null } : kind === "undefined" ? { v: undefined } : {};
        }
        export function text(e: Entry): string { return `${"v" in e} ${e.v === null} ${e.v === undefined} ${typeof e.v}`; }
        export function pick(v: number | null | undefined = 7): string { return `${v}`; }
        export function seen(vs: (number | null | undefined)[]): string { return `${new Set(vs).size} ${vs.indexOf(undefined)}`; }
        export function nothing(): number | null { return null; }
        export function unset(): number | undefined { return undefined; }
        export function report(a: Entry, b: Entry, c: Entry, n: number | null, u: number | undefined): string {
          return [text(a), text(b), text(c), `${n === null} ${u === undefined} ${n} ${u} ${JSON.stringify({ n, u })}`].join("\n");
        }
        """;

    private const string NullText = "true true false object";
    private const string UndefinedText = "true false true undefined";
    private const string MissingText = "false false true undefined";

    // A copy keeps the record: the child isolate asks about objects that its parent made.
    [Fact]
    public async Task ACopyInAnotherIsolateKeepsPresence() =>
        Assert.Equal([Missing, Given, Undefined, FromClass, Stored],
            await InAChildAsync("CopiesOptions", await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "PresenceChild", [], ("options.ts", Library))));

    // Null and undefined are copied to a child as the values they are, in an object and alone.
    [Fact]
    public async Task ACopyInAnotherIsolateTellsNullFromUndefined() =>
        Assert.Equal([NullText, UndefinedText, MissingText, "true true null undefined {\"n\":null}"],
            await InAChildAsync("CopiesNulls", await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "NullChild", [], ("options.ts", Nulls))));

    // The lines a saved program prints. It makes one value of each kind with the library's functions, and prints what
    // the library says of them in an isolate whose closure captures them.
    private static async Task<string[]> InAChildAsync(string program, TypeScriptLibrary library)
    {
        var run = await LibraryObjects.RunCallerAsync(program, library);
        Assert.True(run.ExitCode == 0, run.StandardError);
        return Lines(run);
    }

    // The image resolves both literals locally. When a slot contains
    // undefined, the object's own presence still controls the spread.
    // spec: CMP-OWNERSHIP-003(3)
    [Fact]
    public async Task LinkedLiteralsKeepPresenceWhenAValueIsUndefined()
    {
        var built = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Old", [], ("options.ts", Library));
        var app = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "app.ts", [built.Module], ("app.ts", """
            import { type Options, make } from "Old/options.ts";
            function here(o: Options): string {
              const r = { ...{ x: 9, label: "d" } as Options, ...o };
              return `${"x" in o} ${"label" in o} ${r.x} ${r.label}`;
            }
            console.log(here(make("empty")));
            console.log(here(make("given")));
            console.log(here(make("undefined")));
            console.log(here({ x: undefined }));
            """));
        Assert.True(app.Succeeded, TypeScriptProjects.Describe(app));
        var run = await Toolchain.RunImageAsync(app.Image!, nameof(LinkedLiteralsKeepPresenceWhenAValueIsUndefined), []);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(["false false 9 d", "true false 1 d", "true false undefined d", "true false undefined d"], Lines(run));
    }

    private static string[] Lines(ToolRun run) => run.StandardOutput.Replace("\r", "").TrimEnd().Split('\n');
}
