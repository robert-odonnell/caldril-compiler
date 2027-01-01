namespace Caldril.TypeScript.Frontend.Tests;

// A class creates every field it declares, so an instance has it before anything sets it
// even through an interface. A declare-only field has no runtime presence.
public sealed class ClassPresenceTests
{
    private const string Ask = """
        interface Options { x?: number; readonly y?: string }
        function show(o: Options): void {
          const r: Options = { ...{ x: 1, y: "y" }, ...o };
          console.log("x" in o, "y" in o, r.x, r.y);
        }
        """;

    // spec: CMP-OWNERSHIP-003(2)
    [Fact]
    public Task AnUnsetFieldIsPresentAndAMissingMemberIsNot() => Prints(Ask + """

        class Both { x?: number; readonly y?: string; }
        class One { x?: number; declare readonly y?: string; }
        class Set { x?: number = 5; declare readonly y?: string; }
        show(new Both());
        show(new One());
        show(new Set());
        const one = new One();
        console.log("x" in one);
        """, "true true undefined undefined", "true false undefined y", "true false 5 y", "true");

    [Fact]
    public Task DerivedGenericAndAccessorMembersArePresent() => Prints(Ask + """

        class Base { x?: number; declare readonly y?: string; }
        class Derived extends Base { override readonly y: string | undefined = undefined; }
        class Box<T> { x?: number; declare readonly y?: string; }
        class Holder<T> { x?: number; held?: T; }
        class Named extends Box<string> { override readonly y: string | undefined = undefined; }
        class Computed { x?: number; get y(): string | undefined { return undefined; } }
        const base: Base = new Derived();
        show(base);
        show(new Box<string>());
        show(new Named());
        const holder: { held?: string } = new Holder<string>();
        console.log("held" in holder, "held" in new Holder<number>());
        """, "true true undefined undefined", "true false undefined y", "true true undefined undefined", "true true");

    // A field declared `x!: T` is there before it is assigned, and only a read of it traps.
    [Fact]
    public Task AFieldAssignedLaterIsPresent() => Prints(Ask + """
        class Late { x!: number; declare readonly y?: string; }
        const late = new Late();
        console.log("x" in late);
        interface View { readonly x?: number; readonly y?: string }
        const seen: View = late;
        console.log("x" in seen, "y" in seen);
        late.x = 3;
        console.log("x" in seen, seen.x);
        """, "true", "true false", "true 3");

    [Fact]
    public Task AnErrorHasACauseOnlyWhenItIsGiven() => Prints("""
        interface Caused { readonly cause?: unknown }
        class Failure extends Error { code?: number; }
        function show(c: Caused): void { console.log("cause" in c); }
        show(new Failure("a"));
        show(new Failure("b", { cause: "why" }));
        const f = new Failure("c");
        console.log("cause" in f, "code" in f);
        """, "false", "true", "false true");

    [Fact]
    public Task ALibraryErrorHasACauseOnlyWhenItIsGiven() => Prints("""
        interface Caused { readonly cause?: unknown }
        function seen(c: Caused): boolean { return "cause" in c; }
        function either(x: Error | number[]): boolean { return "cause" in x; }
        class Failure extends Error {}
        const failure: Error = new Failure("c", { cause: 1 });
        console.log("cause" in new Error("a"), "cause" in new Error("b", { cause: 1 }), "cause" in new RangeError("a"), "cause" in failure);
        console.log(seen(new Error("a")), seen(new Error("b", { cause: 1 })), seen(new TypeError("a")));
        console.log(either(new Error("a")), either(new Error("b", { cause: 1 })), either([1]));
        """, "false true false true", "false true false", "false true false");

    // Error's constructor asks its options whether they have a cause, so one that is undefined counts.
    [Fact]
    public Task AnErrorGivenAnUndefinedCauseHasIt() => Prints("""
        interface Caused { readonly cause?: unknown }
        function seen(c: Caused): boolean { return "cause" in c; }
        class Failure extends Error { code?: number; }
        class Bare extends Error { override readonly cause: string | undefined = undefined; }
        const held: ErrorOptions = { cause: undefined };
        const absent: string | undefined = undefined;
        console.log("cause" in new Error("a", { cause: undefined }), "cause" in new Error("a", { cause: null }), "cause" in new Error("a", {}));
        console.log("cause" in new RangeError("a", held), "cause" in new Failure("a", held), "cause" in new AggregateError([], "a", { cause: absent }));
        console.log(seen(new Error("a", held)), seen(new Failure("a", held)), seen(new Failure("a")), "cause" in new Bare("a"));
        """, "true true false", "true true true", "true true false true");

    // A write creates the property, whatever it writes.
    [Fact]
    public Task WritingACauseCreatesIt() => Prints("""
        interface Caused { cause?: unknown }
        class Failure extends Error {}
        const named = new Failure("a");
        console.log("cause" in named);
        named["cause"] = undefined;
        const error = new Error("a");
        error.cause = undefined;
        const viewed: Caused = new Error("a");
        viewed.cause = undefined;
        console.log("cause" in named, "cause" in error, "cause" in viewed, error.cause === undefined);
        """, "false", "true true true true");

    [Fact]
    public async Task AnotherProjectsErrorKnowsWhetherItWasGivenACause()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("base.ts", """
            export class Failure extends Error {}
            export function make(given: boolean): Failure { return given ? new Failure("m", { cause: undefined }) : new Failure("m"); }
            export function has(e: Error): boolean { return "cause" in e; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { Failure, has, make } from "Lib/base.ts";
            class Mine extends Failure {}
            console.log("cause" in make(true), "cause" in make(false), has(new Mine("m", { cause: undefined })), has(new Mine("m")));
            const written = make(false);
            written.cause = undefined;
            console.log("cause" in written, has(written));
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(["true false true false", "true true"], Lines(run));
    }

    [Fact]
    public Task ALibraryObjectHasTheMembersItsTypeDeclares() => Prints("""
        console.log("message" in new Error("a"), "size" in new Map<string, number>(), "length" in [1], "getTime" in new Date(0), "source" in /a/);
        """, "true true true true true");

    [Fact]
    public async Task AnImportedClassAndOneDerivedFromItAnswer()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("base.ts", """
            export interface Options { x?: number; readonly y?: string }
            export class Base { x?: number; declare readonly y?: string; }
            export class Box<T> { constructor(readonly held: T) {} }
            export function show(o: Options): string { return `${"x" in o} ${"y" in o}`; }
            export function make(): Options { return new Base(); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { type Options, Base, Box, make, show } from "Lib/base.ts";
            class Derived extends Base { override readonly y: string | undefined = undefined; }
            class Plain extends Base { other = 1; }
            class Named extends Box<string> { x?: number; declare readonly y?: string; }
            function here(o: Options): string { return `${"x" in o} ${"y" in o}`; }
            console.log(here(make()), show(make()));
            console.log(here(new Derived()), show(new Derived()));
            console.log(here(new Plain()), show(new Plain()));
            console.log(here(new Named("n")), show(new Named("n")));
            console.log("x" in new Base(), "x" in new Derived());
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(["true false true false", "true true true true", "true false true false", "true false true false", "true true"], Lines(run));
    }

    // Instances hold no bits: a class has only the fields it declares.
    [Fact]
    public async Task AClassGetsNoPresenceField()
    {
        var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, Ask + "\nclass One { x?: number; declare readonly y?: string; }\nshow(new One());");
        Assert.True(compilation.Succeeded);
        var image = compilation.Image!;
        var layout = image.TypeLayouts.Single(pair => image.Types[pair.Key] is Caldril.Modules.ModuleTypeIdentity.Nominal { Name: "One" }).Value;
        Assert.Single(layout.Fields);
    }

    private static async Task Prints(string program, params string[] lines)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, program);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(lines, Lines(run));
    }

    private static string[] Lines(ToolRun run) => run.StandardOutput.Replace("\r", "").TrimEnd().Split('\n');
}
