namespace Caldril.TypeScript.Frontend.Tests;

// Writes through an unnarrowed union.
public sealed class UnionWriteTests
{
    // spec: CMP-HIL-006(12,13)
    [Theory]
    [InlineData("function put(k: keyof P) { const p: P = make(); p[k] = 42; } put('y');")]
    [InlineData("function put(p: P, k: keyof P) { p[k] = 42; } put(make(), 'y');")]
    public async Task AFactoryResultKeepsItsOwnFieldTypes(string write)
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, """
            interface P { x: number | string; y: number | string }
            function make() { return { x: 1, y: "" }; }

            """ + write);
        Assert.Contains(result.Diagnostics.Items, d => d.IsError && d.Message.Contains("through an incompatible type"));
    }

    // spec: CMP-HIL-005(5)
    [Fact]
    public async Task LinkedReadAfterNullishAssignment()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level2, "Parts", [], ("lib.ts", """
            export class A { n = 1; }
            export class B { n = 2; }
            let held: (A | B)[] | null = null;
            export function pick(i: number): A | B {
                held ??= [new A(), new B()];
                return held[i];
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level2, [library], [("app.ts", """
            import { pick } from "Parts/lib.ts";
            console.log(pick(1) === pick(1), pick(0) === pick(1));
            """)]);
        Assert.Equal("true false\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // Every member declares a writable `x` that the value fits: an object type, a boxed union
    // slot and a class. The receiver is evaluated once, and the member it holds is written.
    [Fact]
    public async Task AWriteReachesTheMemberTheObjectHolds()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type Plain = { kind: "plain"; x: number };
            type Loose = { kind: "loose"; x: number | string };
            class Counter { kind = "counter" as const; x = 0; }
            type Any = Plain | Loose | Counter;
            let reads = 0;
            function reset(item: Any): Any { reads++; return item; }
            const plain: Plain = { kind: "plain", x: 1 };
            const loose: Loose = { kind: "loose", x: "s" };
            const counter = new Counter();
            for (const item of [plain, loose, counter]) reset(item).x = 7;
            console.log(`${plain.x} ${loose.x} ${counter.x} ${reads}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("7 7 7 3\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // A generic class at its arguments, and a runtime error, hold the member in a field of their own.
    [Theory]
    [InlineData("class Box<T> { constructor(public v: T) {} } class C { v = 1; } const u: (Box<number> | C)[] = [new Box(2), new C()]; for (const x of u) x.v = 7; console.log(u[0].v, u[1].v);", "7 7")]
    [InlineData("class Box<T> { constructor(public v: T) {} } class C<T> { constructor(public v: T, public z = 1) {} } function f<T>(u: Box<T> | C<T>, t: T) { u.v = t; return u.v; } console.log(f(new Box(1), 5), f(new C(\"a\"), \"b\"));", "5 b")]
    [InlineData("class C { message = \"c\"; } const u: (Error | C)[] = [new Error(\"e\"), new C()]; for (const x of u) x.message = \"z\"; console.log(u[0].message, u[1].message);", "z z")]
    public async Task AWriteReachesAGenericClassAndAnError(string source, string expected)
    {
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected + "\n", run.StandardOutput.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    // The nearest invalid case: TypeScript accepts the union of the members' types, but a
    // string would land in Plain's number slot. The value must fit every member.
    [Fact]
    public async Task AValueThatDoesNotFitEveryMemberIsRefused()
    {
        var compilation = await Toolchain.CompileAsync("""
            type Plain = { kind: "plain"; x: number };
            type Text = { kind: "text"; x: string };
            function set(item: Plain | Text, value: number | string): void { item.x = value; }
            set({ kind: "plain", x: 1 }, "s");
            """);
        Assert.Null(compilation.Image);
        var error = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal("union-write", error.Rule);
        Assert.Equal("Writing member 'x' through the unnarrowed union 'Plain | Text' is not in Caldril at level 4. " +
            "Narrow the receiver first or write a value that fits every member.", error.Message);
    }
}
