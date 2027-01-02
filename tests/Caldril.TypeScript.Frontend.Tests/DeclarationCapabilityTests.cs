using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class DeclarationCapabilityTests
{
    // spec: CMP-HIL-006(4). A source error takes precedence over level exclusions.
    [Fact]
    public async Task InspectionStopsAtTheRecursiveReturnType()
    {
        const string source = """
            var sensor = 1;
            function sample(n: number) { return n === 0 ? 1 : sample(n - 1); }
            class Settings { static scale: number; }
            """;
        var result = await InspectAsync(source);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal("TS7023", error.ExternalCode);
        Assert.Equal("sample", source[error.Span.Start..error.Span.End]);
        Assert.Equal(DiagnosticRefusal.None, error.Refusal);
    }

    [Theory]
    [InlineData("function f(n = 1) { return n; } const saved: unknown = f; console.log(saved === f);")]
    [InlineData("function recur<T>(x:T):void { recur<T[]>([x]); }")]
    public async Task InspectionAcceptsStoredFunctionsAndGenericRecursion(string source)
    {
        var result = await InspectAsync(source);
        Assert.Null(result.Image);
        Assert.Empty(result.Diagnostics.Items);
        var compiled = await Toolchain.CompileAsync(source);
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
    }

    [Theory]
    [InlineData("function f<T>() { class C { static accessor n = 1; } }", "Defining a class inside a function")]
    [InlineData("function choose<T>(x: T): () => number; function choose<A,B>(x: A, y?: B): () => string | number { return () => 'bad'; } choose(1)();", "Relying on a return type guaranteed only by an overload")]
    public async Task InspectionChecksRepresentabilityOfDeclarationsAndValueUses(string source, string message)
    {
        var result = await InspectAsync(source);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.StartsWith(message + " is not in Caldril at level 4.", error.Message);
    }

    [Fact]
    public async Task InstanceOfDoesNotEstablishErasedGenericArguments()
    {
        const string definitions = """
            class Box<T> { constructor(readonly item: T) {} }
            class Base<T> { constructor(readonly value: T) {} }
            class Child<T> extends Base<Box<T>> { box(): Box<T> { return this.value; } }
            """;
        var annotated = await InspectAsync(definitions + """
            function read(n: Base<Box<number>>) {
                if (n instanceof Child) {
                    const child: Child<number> = n;
                    return child.value.item + child.box().item;
                }
                return 0;
            }
            """);
        var error = Assert.Single(annotated.Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.Contains("The source type is 'Child<any>' and the destination is 'Child<number>'", error.Message);

        var used = await InspectAsync(definitions + """
            class Wrap<T> extends Base<number> { constructor(readonly tag: T) { super(1); } }
            function read(n: Base<number>) { if (n instanceof Wrap) console.log(n.tag); }
            """);
        Assert.Null(used.Image);
        Assert.Empty(used.Diagnostics.Items);
    }

    [Fact]
    public async Task StaticOverloadChecksTheImplementationArraySlotBeforeLowering()
    {
        const string source = """
            class A { x = 1; }
            class D extends A { y = 2; }
            class C {
              static update(xs: D[]): void;
              static update(xs: A[]): void { xs.push(new A()); }
            }
            const ds: D[] = [new D()];
            C.update(ds);
            """;
        var error = Assert.Single((await InspectAsync(source)).Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.StartsWith("Writing 'A' into the overload's 'D[]' is not in Caldril at level 4.", error.Message);
        Assert.Equal("new A()", source[error.Span.Start..error.Span.End]);
        var matching = await InspectAsync(source.Replace("xs: D[]", "xs: A[]", StringComparison.Ordinal)
            .Replace("ds: D[]", "ds: A[]", StringComparison.Ordinal));
        Assert.False(matching.Diagnostics.HasErrors, string.Join("\n", matching.Diagnostics.Items));
    }

    [Fact]
    public async Task CallingAnOptionalFunctionDoesNotRequireStoringIt()
    {
        var result = await InspectAsync("function f(n = 1) { return n; } const answer = f();");
        Assert.Null(result.Image);
        Assert.False(result.Diagnostics.HasErrors, string.Join("\n", result.Diagnostics.Items));
    }

    [Fact]
    public async Task AnOverloadResultIsCheckedWhereItIsUsed()
    {
        const string source = """
            function select<A>(a: A): (x: A) => A;
            function select<A, B>(a: A, b: B): (x: A) => B;
            function select<A, B>(a: A, b?: B): (x: A) => A | B {
              return (x) => a;
            }
            """;
        var result = await InspectAsync(source);
        Assert.Null(result.Image);
        Assert.Empty(result.Diagnostics.Items);
        var called = await InspectAsync(source + "const s: string = select(1, 's')(1);");
        var error = Assert.Single(called.Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.StartsWith("Relying on a return type guaranteed only by an overload is not in Caldril at level 4.", error.Message);
    }

    [Fact]
    public async Task ALibraryPublishesGenericOverloads()
    {
        const string source = """
            export function pick<T>(x: T[]): T[];
            export function pick(x: number): number;
            export function pick(x: number | unknown[]): number | unknown[] { return x; }
            """;
        var project = new TypeScriptProject("Decls", [new("choice.ts", source)], null, []);
        var inspected = await Toolchain.CompileWithRuntimeAsync(project, metadataOnly: true);
        Assert.Empty(inspected.Diagnostics.Items);

        const string app = "import { pick } from 'Decls/choice.ts'; console.log(pick([1, 2]).length, pick(3) + 1);";
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Decls", [], ("choice.ts", source));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", app)]);
        Assert.Equal((0, "2 4\n"), (run.ExitCode, run.StandardOutput));

        // Level 4 does not take a result type from the overload alone.
        library = await TypeScriptProjects.LibraryAsync(TestLevel.Level4, "Decls", [], ("choice.ts", source));
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "app", "app.ts", [library.Module], ("app.ts", app));
        Assert.Null(result.Image);
        Assert.Equal(2, result.Diagnostics.Items.Length);
        Assert.All(result.Diagnostics.Items, static d => Assert.StartsWith(
            "Relying on a return type guaranteed only by an overload is not in Caldril at level 4.", d.Message, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ALibraryPublishesAReadOfADependentMember()
    {
        const string source = "type Table<E> = { [P in keyof E]: E[P][] }; export function size<E, K extends keyof E>(t: Table<E>, k: K): number { return t[k].length; }";
        var project = new TypeScriptProject("Decls", [new("events.ts", source)], null, []);
        var result = await Toolchain.CompileWithRuntimeAsync(project, metadataOnly: true);
        Assert.Empty(result.Diagnostics.Items);
    }

    private static async Task<TypeScriptCompilation> InspectAsync(string source) => await Toolchain.CompileWithRuntimeAsync(
        new TypeScriptProject("Decls", [new("input.ts", source)], "input.ts", []), metadataOnly: true);
}
