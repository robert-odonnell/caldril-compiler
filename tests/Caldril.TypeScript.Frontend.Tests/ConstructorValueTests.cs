namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ConstructorValueTests
{
    // §9. A construct signature can be stored in a field. Construction runs the
    // selected class's field initializers and constructor on each fresh instance.
    [Fact]
    public Task StoredConstructorRunsInitializers() => Output("""
        class Part { size = 2; constructor(n: number) { this.size += n; } }
        class LongPart extends Part { constructor(n: number) { super(n * 2); } }
        class Jig { part: new (n: number) => Part = Part; }
        const jig = new Jig();
        jig.part = LongPart;
        console.log(new jig.part(5).size);
        """, "12\n");

    // §9. Inference relates the construct result to T and stamps the factory.
    [Fact]
    public Task GenericFactoryInfersItsResult() => Output("""
        class Shaft { size = 6; }
        function make<T>(c: new () => T): T { return new c(); }
        console.log(make(Shaft).size);
        """, "6\n");

    // §9. Access through an exact static side evaluates the receiver before the call.
    [Fact]
    public Task StaticMethodUsesExactClass() => Output("""
        class Part { static create(): number { return 12; } }
        function get(): typeof Part { console.log("get"); return Part; }
        console.log(get().create());
        """, "get\n12\n");

    // §9. An abstract constructor can be passed but cannot be constructed.
    [Fact]
    public async Task CannotConstructAbstractValue()
    {
        var result = await Toolchain.CompileAsync("""
            abstract class Base {}
            function make(c: abstract new () => Base): Base { return new c(); }
            make(Base);
            """);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("Cannot create an instance of an abstract class", StringComparison.Ordinal));
    }

    // §9. A class has one identity across calls and collection operations.
    [Fact]
    public Task ClassIdentitySurvivesStorage() => Output("""
        class Part {}
        function identity(c: typeof Part): typeof Part { return c; }
        const parts = new Set<typeof Part>();
        parts.add(identity(Part));
        console.log(parts.has(Part), identity(Part) === Part);
        """, "true true\n");

    // §9 "A stored constructor's instance test". `x instanceof c` is the instance test of the
    // class whose constructor value c holds, a subclass's instances included; it narrows x, and
    // evaluates x before c.
    [Fact]
    public Task StoredConstructorTestsItsClass() => Output("""
        class Shape { name = "shape"; }
        class Circle extends Shape { r = 1; }
        class Square extends Shape { side = 2; }
        class Bolt extends Square { thread = 7; }
        function isA(x: Shape, c: new () => Shape): boolean { return x instanceof c; }
        function thread(xs: Shape[], c: new () => Bolt): number { for (const x of xs) { if (x instanceof c) return x.thread; } return -1; }
        function log<T>(s: string, v: T): T { console.log(s); return v; }
        const kinds: (new () => Shape)[] = [Circle, Square, Shape];
        const items = [new Circle(), new Bolt(), new Shape()];
        console.log(items.map(item => kinds.map(k => isA(item, k) ? "1" : "0").join("")).join(" "));
        console.log(thread(items, Bolt), log("left", new Circle()) instanceof log("right", Circle));
        """, "101 011 001\nleft\nright\n7 true\n");

    // §9 "A stored constructor's instance test": a library class's constructor value, read by the
    // program, tests the library's class; one the program does not name traps.
    [Fact]
    public async Task StoredLibraryConstructorTestsItsClass()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Kinds", [], ("kinds.ts", """
            export class Base { tag = 1; }
            export class Named extends Base {}
            class Hidden extends Base {}
            export function hidden(): new () => Base { return Hidden; }
            export function makeHidden(): Base { return new Hidden(); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [("app.ts", """
            import { Base, Named, hidden, makeHidden } from "Kinds/kinds.ts";
            function isBase(x: Base, c: new () => Base): boolean { return x instanceof c; }
            function isNamed(x: Base, c: new () => Named): boolean { return x instanceof c; }
            console.log(isNamed(new Named(), Named), isNamed(new Base(), Named), isBase(makeHidden(), Base));
            console.log(isBase(makeHidden(), hidden()));
            """)], expectedTrap: "TypeMismatch");
        Assert.Equal("true false true\n", run.StandardOutput);
        Assert.Contains("a constructor value of a class this program does not name", run.StandardError, StringComparison.Ordinal);
    }

    // §9 "Overloaded constructors". Where a construct signature type is expected, an
    // overloaded class's value takes that type's parameters and passes them to the
    // implementation, an omitted one absent. Each list of parameter types has one value per
    // isolate, so two reads at one type are the same value.
    [Fact]
    public Task OverloadedClassTakesTheContextsSignature() => Output("""
        class Part {
          readonly text: string;
          constructor();
          constructor(n: number);
          constructor(s: string);
          constructor(x?: string | number) { this.text = x === undefined ? "none" : typeof x === "number" ? `n${x}` : `s${x}`; }
        }
        function byNumber(c: new (n: number) => Part): string { return new c(1).text; }
        function byString(c: new (s: string) => Part): string { return new c("a").text; }
        const plain: new () => Part = Part;
        const a: new (n: number) => Part = Part;
        const b: new (n: number) => Part = Part;
        console.log(`${byNumber(Part)} ${byString(Part)} ${new plain().text} ${new a(7).text} ${a === b}`);
        """, "n1 sa none n7 true\n");

    // §8.7. The library owns the class value used for construction in the importer.
    [Fact]
    public async Task ConstructImportedClassValue()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [], ("part.ts", """
            export class Part { size: number = 7; }
            export function get(): typeof Part { return Part; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [("app.ts", """
            import { Part, get } from "Parts/part.ts";
            const f: new () => Part = Part;
            console.log(new f().size, f === get());
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("7 true\n", run.StandardOutput);
    }

    private static async Task Output(string source, string expected, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.CompileAndRunAsync(source, test);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected, run.StandardOutput.Replace("\r\n", "\n"));
    }
}
