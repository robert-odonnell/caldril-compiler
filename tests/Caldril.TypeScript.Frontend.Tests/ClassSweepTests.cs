namespace Caldril.TypeScript.Frontend.Tests;

// Small programs that a sweep of generated class programs found compiled wrongly. Each row states
// what the program prints by the profile's class rules (sections 9 and 10).
public sealed class ClassSweepTests
{
    private static async Task<string> RunAsync(string source)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    // A closed class two or more classes below an instantiation (`C extends B extends A<string>`)
    // inherits a generic base's slot through a closed one. The closed class between fills the slot
    // with the base's template, and a class below may override it.
    // spec: VM-GEN-010(9)
    [Theory]
    [InlineData("m(): string { return \"A\"; }", "override m(): string { return \"D\"; }", "x.m()")]
    [InlineData("m(v: T): T { return v; }", "override m(v: string): string { return v + \"!\"; }", "x.m(\"1\")", "1 1 1!")]
    [InlineData("m(v: T): T { return v; }", "override m(v?: string): string { return v ?? \"none\"; }", "x.m(\"1\")", "1 1 1")]
    [InlineData("get g(): string { return \"A\"; }", "override get g(): string { return \"D\"; }", "x.g")]
    [InlineData("accessors", "override get g(): number { return 2; } override set g(v: number) { console.log(\"set D\", v); }", "x.g += 1", "set A 2\nset A 2\nset D 3\n2 2 3")]
    [InlineData("toString(): string { return \"A\"; }", "override toString(): string { return \"D\"; }", "`${x}`")]
    [InlineData("override kind(): string { return \"A\"; }", "override kind(): string { return \"D\"; }", "x.kind()")]
    [InlineData("#p = \"A\"; #q(): string { return this.#p; } m(): string { return this.#q(); }", "#q(): string { return \"D\"; } n(): string { return this.#q(); }", "x.m()", "A A A")]
    public async Task AClosedClassInheritsAGenericSlotThroughAClosedBase(string member, string overriding, string use, string expected = "A A D")
    {
        if (member == "accessors")
            member = "get g(): number { return 1; } set g(v: number) { console.log(\"set A\", v); }";
        var output = await RunAsync($$"""
            class Root { kind(): string { return "root"; } }
            class A<T> extends Root { {{member}} }
            class B extends A<string> { }
            class C extends B { }
            class D extends C { {{overriding}} }
            class E extends D { }
            function use(x: C): string { return String({{use}}); }
            const b: B = new B();
            const c = new C();
            const results = [b instanceof C ? "wrong" : use(c), use(new C()), use(new E())];
            console.log(results.join(" "));
            """);
        Assert.Equal(expected + "\n", output);
    }

    // A read that flow analysis narrows to undefined or null, after a method, a closure or a setter
    // gave the variable or member a value. Every operator and place that works for the
    // value it holds gets that; a place that cannot hold it traps. It never reads as undefined.
    [Theory]
    [InlineData("console.log(x.f);", "2")]
    [InlineData("console.log(`${x.f}`);", "2")]
    [InlineData("console.log(\"v\" + x.f);", "v2")]
    [InlineData("console.log(String(x.f));", "2")]
    [InlineData("console.log(typeof x.f);", "number")]
    [InlineData("console.log(x.f === undefined, x.f == null);", "false false")]
    [InlineData("take(x.f);", "3")]
    [InlineData("const u: unknown = x.f; console.log(typeof u);", "number")]
    [InlineData("const xs: (number | undefined)[] = [x.f]; console.log(xs[0]);", "2")]
    [InlineData("const y = x.f; console.log(y);", "2")]
    [InlineData("const y: number | undefined = x.f; console.log(y);", "2")]
    [InlineData("console.log(x.f ?? \"none\");", "2")]
    [InlineData("const o = { p: x.f }; console.log(o.p);", "2")]
    [InlineData("text(x.f);", null)]
    [InlineData("const xs: (string | undefined)[] = [x.f]; console.log(xs[0]);", null)]
    public async Task AReadNarrowedToAbsenceSeesALaterWrite(string use, string? expected)
    {
        foreach (var (field, absent) in new[] { ("f: number | undefined = 1;", "undefined"), ("f: number | null = 1;", "null"),
                     ("get f(): number | undefined { return 2; } set f(v: number | undefined) { }", "undefined") })
        {
            var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $$"""
                class X { {{field}} set(): void { this.f = 2; } }
                function take(v: number | null | undefined): void { console.log(v == null ? "absent" : v + 1); }
                function text(v: string | null | undefined): void { console.log(v == null ? "absent" : v); }
                const x = new X();
                x.f = {{absent}};
                x.set();
                {{(absent == "null" ? use.Replace("x.f === undefined", "x.f === null").Replace("| undefined", "| null") : use)}}
                """, expectedTrap: expected is null ? "TypeMismatch" : null);
            if (expected is not null)
                Assert.Equal(expected + "\n", run.StandardOutput.Replace("\r\n", "\n"));
            else
            {
                var reason = use.StartsWith("text(", StringComparison.Ordinal)
                    ? (field.StartsWith("get", StringComparison.Ordinal) ? "1: expected String" : $"6: Unchanged for {absent}")
                    : absent == "null" ? "31: expected String" : "36: expected String";
                Assert.Contains($"main.ts:7:{reason}", run.StandardError);
            }
        }
        Assert.Equal("7\n0\n", await RunAsync("""
            let last: number | undefined;
            [3, 7].forEach(v => { last = v; });
            console.log(last);
            let none: number | undefined;
            console.log(none ?? 0);
            """));
    }

    // Fields come before the parameters' defaults and patterns in a class with no base, and after the
    // super call, which follows them, in a derived class.
    [Theory]
    [InlineData("class A { f = t(1); constructor(p = t(2)) { t(3 + p - 2); } } new A();", "1 2 3")]
    [InlineData("class A { f = t(1); constructor(public p = t(2), q = t(p + 1)) { t(this.p + q - 1); } } new A();", "1 2 3 4")]
    [InlineData("class A { f = t(1); constructor({ p }: { p: number } = { p: t(2) }) { t(p + 1); } } new A();", "1 2 3")]
    [InlineData("class A { #f = t(1); constructor(p = t(2), readonly h = () => p) { } g(): number { return this.#f + this.h(); } } t(new A().g());", "1 2 3")]
    [InlineData("class A<T> { f = t(1); constructor(readonly v: T, p = t(2)) { } } new A<string>(\"a\");", "1 2")]
    [InlineData("class A { f = t(2); constructor(p = t(3)) { } } class B extends A { g = t(4); constructor(q = t(1)) { super(); } } new B();", "1 2 3 4")]
    [InlineData("class A { f = t(1); constructor(p = t(2)) { } } class B extends A { g = t(3); } new B();", "1 2 3")]
    [InlineData("class E extends Error { f = t(2); constructor(p = t(1)) { super(\"e\"); } } new E();", "1 2")]
    public async Task FieldsComeBeforeTheDefaultsOfAClassWithNoBase(string source, string expected) =>
        Assert.Equal(expected + " \n", await RunAsync("let line = \"\"; function t(n: number): number { line += `${n} `; return n; }\n" + source + "\nconsole.log(line);"));

    [Fact]
    public async Task AClassCapturingTheCallersParameterIsExcludedFromLevelTwo()
    {
        const string source = "function make(n: number) { class L { f = n; constructor(readonly p: number) {} } return new L(n - 1); } make(2);";
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, source);
        Assert.Null(result.Image);
        Assert.Equal("Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.",
            Assert.Single(result.Diagnostics.Items).Message);
    }

    // A library class's private method or accessor belongs to it, whatever private names a class of
    // the importing project derived from it declares.
    [Theory]
    [InlineData("#q(): number { return 1; } r(): number { return this.#q(); }", "#q(): number { return 2; } s(): number { return this.#q(); }", "1 2")]
    [InlineData("#q(): number { return 1; } r(): number { return this.#q(); }", "#q(): string { return \"x\"; } s(): string { return this.#q(); }", "1 x")]
    [InlineData("get #q(): number { return 1; } r(): number { return this.#q; }", "get #q(): number { return 2; } s(): number { return this.#q; }", "1 2")]
    [InlineData("#n = 0; get #q(): number { return this.#n; } set #q(v: number) { this.#n = v; } r(): number { this.#q = 1; return this.#q; }",
        "#n = 5; get #q(): number { return this.#n; } set #q(v: number) { this.#n = v + 1; } s(): number { this.#q = 1; return this.#q; }", "1 2")]
    public async Task ALibrarysPrivateMemberIsNotOverridden(string member, string derived, string expected)
    {
        var first = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "first", [], ("a.ts", $"export class A {{ {member} }}"));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [first], [("app.ts", $$"""
            import { A } from "first/a.ts";
            class B extends A { {{derived}} }
            class C extends B { #q(): number { return 3; } t(): number { return this.#q(); } override r(): number { return super.r(); } }
            const b = new B(); const c = new C();
            console.log(b.r(), b.s()); console.log(c.r(), c.s(), c.t());
            """)]);
        Assert.Equal($"{expected}\n{expected} 3\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // A library class's override field, or its field for an abstract one, is its base's field.
    [Fact]
    public async Task ALibrarysOverrideFieldIsItsBasesField()
    {
        var first = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "first", [], ("a.ts", """
            export class A { f = 1; g(): number { return this.f; } }
            export abstract class P { abstract name: string; text(): string { return this.name; } }
            """));
        var second = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "second", [first], ("b.ts", """
            import { A, P } from "first/a.ts";
            export class B extends A { override f = 6; }
            export class C extends B { override f = 7; }
            export class Q extends P { name = "q"; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [first, second], [("app.ts", """
            import { B, C, Q } from "second/b.ts";
            class D extends C { override f = 8; }
            const c = new C(); const q = new Q();
            console.log(new B().f, c.f, new D().f, new D().g());
            c.f = 3; c.f++;
            const { f } = c;
            console.log(c.f, c.g(), f, q.name, q.text());
            """)]);
        Assert.Equal("6 7 8 8\n4 4 4 q q\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Theory]
    [InlineData("console.log(b.size);", "1\n")]
    [InlineData("b.size = 2; console.log(b.size);", "3\n")]
    [InlineData("const { size } = b; console.log(size);", "1\n")]
    [InlineData("const { size: other } = b; console.log(other);", "1\n")]
    public async Task AnAccessorInheritedFromALibrarysInstantiationWorks(string use, string expected)
    {
        var first = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "first", [], ("a.ts",
            "export class A<T> { #n = 1; get size(): number { return this.#n; } set size(v: number) { this.#n = v + 1; } } export class B extends A<number> { }"));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [first], [("app.ts", $"import {{ B }} from \"first/a.ts\"; const b = new B(); {use}")]);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected, run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Theory]
    [InlineData("""
        abstract class A { abstract get v(): number; abstract set v(x: number); bump(): number { this.v++; return this.v; } }
        class B extends A { #v = 1; get v(): number { return this.#v; } set v(x: number) { this.#v = x * 2; } }
        class C extends B { override get v(): number { return super.v; } override set v(x: number) { super.v = x + 1; } }
        const b: A = new B(); const c: A = new C(); console.log(b.bump(), c.bump()); c.v = 5; console.log(c.v);
        """, "4 6\n12\n")]
    [InlineData("""
        abstract class A<T> { abstract set v(x: T); abstract get v(): T; put(x: T): T { this.v = x; return this.v; } }
        class B extends A<number> { n = 0; get v(): number { return this.n; } set v(x: number) { this.n = x + 1; } }
        class C<T> extends A<T[]> { l: T[] = []; get v(): T[] { return this.l; } set v(x: T[]) { this.l = [...x, ...x]; } }
        console.log(new B().put(4), new C<string>().put(["a", "b"]).join());
        """, "5 a,b,a,b\n")]
    public async Task AnAbstractSetterHasItsImplementation(string source, string expected) => Assert.Equal(expected, await RunAsync(source));

    [Theory]
    [InlineData("class A { x = 1; constructor(o?: A) { if (o !== undefined) return o; } } console.log(new A().x);", false)]
    [InlineData("class A { x = 1; constructor(o: A) { try { return (o); } finally { this.x = 2; } } }", false)]
    [InlineData("class A { x = 1; constructor(o?: A) { if (o !== undefined) return; this.x = 2; } } console.log(new A().x);", true)]
    [InlineData("class A { x = 1; constructor() { return (this); } } console.log(new A().x);", true)]
    [InlineData("class A { x: number; constructor(o: A[]) { const f = () => { return 3; }; this.x = o.map(a => { return a.x; }).length + f(); } } console.log(new A([]).x);", true)]
    public async Task AConstructorGivesTheObjectItCreates(string source, bool accepted)
    {
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [], ("app.ts", source));
        const string reason = "Returning another object from a constructor is not in Caldril at level 3.";
        Assert.Equal(!accepted, TypeScriptProjects.Messages(compilation).Any(message => message.Contains(reason, StringComparison.Ordinal)));
        Assert.Equal(accepted, compilation.Succeeded);
    }
}
