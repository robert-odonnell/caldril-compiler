namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ClassSyntaxTests
{
    // Private fields, methods, accessors and static members are the
    // class's own members, read, written, compounded and called as public ones are.
    [Fact]
    public Task PrivateMembersAreTheClassesOwn() => Output("""
        class Counter {
          #count = 0;
          #step: number;
          constructor(step: number) { this.#step = step; }
          #bump(): void { this.#count += this.#step; }
          get #doubled(): number { return this.#count * 2; }
          set #doubled(v: number) { this.#count = v / 2; }
          tick(): number { this.#bump(); this.#count++; return this.#count; }
          twice(): number { this.#doubled = this.#doubled + 4; return this.#doubled; }
          static #made = 0;
          static make(step: number): Counter { Counter.#made++; return new Counter(step); }
          static get made(): number { return Counter.#made; }
          same(other: Counter): boolean { return other.#step === this.#step; }
        }
        const c = Counter.make(3);
        console.log(c.tick(), c.tick(), c.twice(), c.same(Counter.make(3)), Counter.made);
        """, "4 8 20 true 2\n");

    // A private name is lexical. A derived class's `#x` and `#m` are
    // other members than its base's, which neither override nor hide each other: each class's
    // code reaches its own, on any object of that class.
    [Fact]
    public Task PrivateNamesAreLexical() => Output("""
        class A {
          #x = "a";
          #m(): string { return "A.m"; }
          readA(): string { return `${this.#x} ${this.#m()}`; }
          static peek(o: B): string { return o.#x; }
        }
        class B extends A {
          #x = "b";
          #m(): string { return "B.m"; }
          readB(): string { return `${this.#x} ${this.#m()}`; }
        }
        const b = new B();
        console.log(`${b.readA()} | ${b.readB()} | ${A.peek(b)}`);
        """, "a A.m | b B.m | a\n");

    // `#x in o` is the declaring class's instance test, and narrows o.
    [Fact]
    public Task PrivateBrandCheckIsTheClassTest() => Output("""
        class P {
          #v: number;
          constructor(v: number) { this.#v = v; }
          static value(o: P | Q): number { return #v in o ? o.#v : -1; }
        }
        class Sub extends P {}
        class Q { w = 5; }
        console.log(P.value(new P(7)), P.value(new Sub(8)), P.value(new Q()));
        """, "7 8 -1\n");

    // A private field is checked as any field is.
    [Fact]
    public async Task PrivateFieldReadEarlyTraps()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class A { #a = this.read(); #b = 2; read(): number { return this.#b; } }
            new A();
            """, expectedTrap: "NullDeref");
        Assert.Contains("main.ts:1:61: FirstValue of A.#b", run.StandardError, StringComparison.Ordinal);
    }

    // Outside its class a private name is
    // TypeScript's error (TS18013).
    [Fact]
    public async Task PrivateNameOutsideItsClassIsRefused()
    {
        var result = await Toolchain.CompileAsync("""
            class A { #x = 1; }
            class B { m(a: A): number { return a.#x; } }
            console.log(new B().m(new A()));
            """);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("Property '#x' is not accessible outside class 'A' because it has a private identifier", StringComparison.Ordinal));
    }

    // A library declares its private names as one `#private;`. An importer's
    // class extends the library's, and its own `#n` is another field than the library's.
    [Fact]
    public async Task PrivateNamesCrossALibraryBoundary()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Tally", [], ("tally.ts", """
            export class Tally {
              #n = 0;
              #add(k: number): void { this.#n += k; }
              bump(): number { this.#add(2); return this.#n; }
            }
            """));
        Assert.Contains("    #private;\n", lib.Module.Declarations.Single(file => file.Path == "tally.ts").Text, StringComparison.Ordinal);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [("app.ts", """
            import { Tally } from "Tally/tally.ts";
            class Mine extends Tally { #n = 10; mine(): number { return this.#n + this.bump(); } }
            const m = new Mine();
            console.log(m.mine(), m.mine());
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("12 14\n", run.StandardOutput);
    }

    // A string or numeric literal names the member its text names,
    // reached by name or by a key of literals, instance and static alike. A field
    // the constructor assigns through `this["a-b"]` is assigned there.
    [Fact]
    public Task LiteralNamedMembers() => Output("""
        class Row {
          "first name": string;
          0 = "zero";
          0x10 = true;
          "m"(): number { return 2; }
          "add one"(n: number): number { return n + 1; }
          get "full label"(): string { return `${this["first name"]}/${this[0]}`; }
          static "max size" = 10;
          static "scaled"(n: number): number { return n * Row["max size"]; }
          constructor(name: string) { this["first name"] = name; }
        }
        function pick(r: Row, k: "first name" | "full label"): string { return r[k]; }
        const r = new Row("Ada");
        r[0] += "!";
        Row["max size"]++;
        console.log(r.m(), r["add one"](4), r["full label"], r[16], pick(r, "first name"), Row["scaled"](2));
        """, "2 5 Ada/zero! true Ada 22\n");

    [Theory]
    [InlineData("class C { value; }")]
    [InlineData("class C { static value; }")]
    [InlineData("function make() { class C { value; } return new C(); } make();")]
    public async Task AFieldWithNoInferredTypeReportsImplicitAny(string source)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS7008" &&
            source[d.Span.Start..d.Span.End] == "value");
    }

    [Fact]
    public Task AConstructorCanSupplyTheFieldsType() =>
        Output("class C { value; constructor() { this.value = 42; } } console.log(new C().value);", "42\n");

    [Fact]
    public Task ALiteralCanBeSpelledAsAnInternalKey() =>
        Output("class A { \"get:x\" = 1; } console.log(new A()[\"get:x\"]);", "1\n");

    // `accessor x = v` is a getter and a setter over a field only they
    // reach. The pair is dispatched and overridden as a written pair is (a derived accessor or
    // auto-accessor takes over), reached through a view, and its field is initialized in
    // declaration order.
    [Fact]
    public Task AutoAccessorsAreAccessorPairs() => Output("""
        interface HasY { get y(): number; set y(value: number); }
        class A implements HasY {
          accessor y = 1;
          accessor label: string;
          constructor() { this.label = "a"; }
          show(): number { return this.y; }
        }
        class B extends A {
          override get y(): number { return 30; }
          override set y(v: number) { console.log(`set ${v}`); }
        }
        class C extends A { override accessor y = 2; }
        const a = new A();
        a.y++;
        a.y += 10;
        a.label += "b";
        const b: A = new B();
        b.y = 5;
        const v: HasY = new C();
        v.y = v.y + 1;
        console.log(a.y, a.label, b.show(), new C().show(), v.y);
        """, "set 5\n12 ab 30 2 3\n");

    // The field is checked as any field: a read before its initializer
    // has run traps, naming the accessor.
    [Fact]
    public async Task AutoAccessorReadEarlyTraps()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class A { accessor a: string = this.read(); accessor b = "b"; read(): string { return this.b; } }
            console.log(new A().a);
            """, expectedTrap: "NullDeref");
        Assert.Contains("A.Getter.b: FirstValue of b", run.StandardError, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("if (b) { this.x = 'a'; } else { this.x = 'b'; }", true)]
    [InlineData("if (b) { this.x = 'a'; } else if (n < 0) { throw new Error('negative'); } else { this.x = 'b'; }", true)]
    [InlineData("switch (n) { case 0: this.x = 'a'; break; case 1: this.x = 'b'; break; default: this.x = 'c'; }", true)]
    [InlineData("if (b) { this.x = 'a'; } else { n++; }", false)]
    public async Task ConstructorMustAssignPropertyOnEveryNormalExit(string body, bool assigned)
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, $$"""
            class C { x: string; constructor(b: boolean, n: number) { {{body}} } }
            console.log(new C(true, 0).x);
            """);
        if (assigned)
            Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics.Items.Select(d => d.Message)));
        else
            Assert.Equal("TS2564", Assert.Single(result.Diagnostics.Items, d => d.IsError).ExternalCode);
    }

    // An accessor whose field nothing
    // initializes is TypeScript's strict initialization error (TS2564).
    [Fact]
    public async Task AutoAccessorNeedsInitialization()
    {
        var result = await Toolchain.CompileAsync("""
            class A { accessor x: number; }
            console.log(new A().x);
            """);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("Property 'x' has no initializer and is not definitely assigned in the constructor", StringComparison.Ordinal));
    }

    // A library declares an auto-accessor as its getter and setter; an importer reads and
    // writes it through them.
    [Fact]
    public async Task AutoAccessorCrossesALibraryBoundary()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Gauge", [], ("gauge.ts", """
            export class Gauge { accessor level: number = 3; }
            """));
        Assert.Contains("    get level(): number;\n    set level(value: number);\n", lib.Module.Declarations.Single(file => file.Path == "gauge.ts").Text, StringComparison.Ordinal);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [("app.ts", """
            import { Gauge } from "Gauge/gauge.ts";
            const g = new Gauge();
            g.level *= 4;
            console.log(g.level);
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("12\n", run.StandardOutput);
    }

    // An object has an optional method when its class, or a class it
    // derives from, implements it. A read gives the bound method or the absent value, `?.`
    // calls it only when present, and a test of it narrows a later call.
    [Fact]
    public Task OptionalMethodsTestPresence() => Output("""
        class Handler { m?(n: number): number; }
        class Doubler extends Handler { override m(n: number): number { return n * 2; } }
        class Plain extends Handler {}
        class Own { m?(n: number): number { return n + 1; } }
        function run(h: Handler): string { const r = h.m?.(21); return r === undefined ? "none" : `${r}`; }
        function guarded(h: Handler): string { if (h.m) { return `${h.m(1)}`; } return "-"; }
        const f = new Doubler().m;
        const g = new Plain().m;
        console.log(`${run(new Handler())} ${run(new Doubler())} ${run(new Plain())} ${guarded(new Handler())} ${guarded(new Doubler())} ` +
          `${f(4)} ${g === undefined ? "u" : g(4)} ${new Own().m?.(1)}`);
        """, "none 42 none - 2 8 u 2\n");

    // A view of the class reaches the method its object has, or none.
    [Fact]
    public Task OptionalMethodThroughAView() => Output("""
        interface Plugin { start?(): string; }
        class Quiet implements Plugin { start?(): string; }
        class Loud extends Quiet { override start(): string { return "loud"; } }
        function boot(p: Plugin): string { return p.start?.() ?? "skip"; }
        console.log(`${boot(new Quiet())} ${boot(new Loud())}`);
        """, "skip loud\n");

    // A call that does not test presence is
    // TypeScript's error (TS2722).
    [Fact]
    public async Task OptionalMethodCallNeedsATest()
    {
        var result = await Toolchain.CompileAsync("""
            class H { m?(): number; }
            new H().m();
            """);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("Cannot invoke an object which is possibly 'undefined'", StringComparison.Ordinal));
    }

    private static async Task Output(string source, string expected, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, test);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected, run.StandardOutput.Replace("\r\n", "\n"));
    }
}
