using Caldril.TypeScript.Frontend;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.Hil.Tests;

// What several views, or all of a program's compiles, share.
public sealed partial class VmTests
{
    // spec: CMP-HIL-011(3)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task ViewsShareTheirReaders(int level)
    {
        var app = ImageOf(AtLevel(level, """
            class Box {
              constructor(readonly n: number) {}
              get twice(): number { return this.n * 2; }
              show(): string { return "box " + this.n; }
              toJSON(): { n: number } { return { n: this.n + 1 }; }
            }
            class Plain {
              constructor(readonly n: number) {}
              get twice(): number { return this.n * 2; }
              show(): string { return "plain " + this.n; }
            }
            class More extends Plain { extra = "e"; constructor(n: number) { super(n); } override show(): string { return "more " + this.n; } }
            interface Filter { readonly limit?: number; name?: string; kinds?: readonly string[]; }
            interface Other { limit?: number; tag?: string; }
            interface Wide { n?: number; extra?: string; other?: boolean; }
            function text(v: unknown): string { const t: string | undefined = JSON.stringify(v); return t === undefined ? "undef" : t; }
            const all: unknown[] = [new Box(1), new Plain(2), new More(3), { a: 1 }];
            for (const v of all) console.log(text(v));
            console.log(JSON.stringify({ x: new More(4), y: [new Box(5)] }));
            for (const v of all) if (typeof v === "object" && v !== null) console.log(Object.keys(v).join(","), text(Object.entries(v)), text(Object.values(v)));
            for (const v of all) if (typeof v === "object" && v !== null && "show" in v) console.log("show", typeof v.show, "twice" in v);
            function isF(x: unknown): x is Filter { return typeof x === "object" && x !== null; }
            function isO(x: unknown): x is Other { return typeof x === "object" && x !== null; }
            function isW(x: unknown): x is Wide { return typeof x === "object" && x !== null; }
            function f(y: unknown): string { return isF(y) ? String(y.limit) + "/" + String(y.name) : "no"; }
            function g(y: unknown): string { return isO(y) ? String(y.limit) + "/" + String(y.tag) : "no"; }
            function h(y: unknown): string { return isW(y) ? String(y.n) + "/" + String(y.extra) + "/" + String(y.other) : "no"; }
            console.log(f({ limit: 3 }), f({ name: "q" }), g({ limit: 4, tag: "t" }), g({ other: 1 }));
            for (const v of all) console.log(h(v), f(v));
            const w = { limit: 1, name: "z" }; const u: unknown = w;
            if (isF(u)) u.name = "changed";
            if (isO(u)) u.limit = 9;
            console.log(JSON.stringify(w));
            """));
        await CheckLinkedOutput(app, "{\"n\":2}\n{\"n\":2}\n{\"n\":3,\"extra\":\"e\"}\n{\"a\":1}\n{\"x\":{\"n\":4,\"extra\":\"e\"},\"y\":[{\"n\":6}]}\nn [[\"n\",1]] [1]\nn [[\"n\",2]] [2]\nn,extra [[\"n\",3],[\"extra\",\"e\"]] [3,\"e\"]\na [[\"a\",1]] [1]\nshow function true\nshow function true\nshow function true\n3/undefined undefined/q 4/t undefined/undefined\n1/undefined/undefined undefined/undefined\n2/undefined/undefined undefined/undefined\n3/e/undefined undefined/undefined\nundefined/undefined/undefined undefined/undefined\n{\"limit\":9,\"name\":\"changed\"}\n");
    }

    // spec: CMP-HIL-015(1)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task ANamedMethodIsStillRead(int level)
    {
        var app = ImageOf(AtLevel(level, """
            class Plain { constructor(readonly n: number) {} show(): string { return "plain " + this.n; } hide(): string { return "h"; } }
            function read<T extends object, K extends keyof T>(o: T, k: K): T[K] { return o[k]; }
            const p = new Plain(2);
            console.log(JSON.stringify(p));
            const keys: (keyof Plain)[] = ["show", "n", "hide"];
            for (const k of keys) console.log(k, typeof read(p, k));
            """));
        await CheckLinkedOutput(app, "{\"n\":2}\nshow function\nn number\nhide function\n");
    }

    // spec: TS-JSON-001(46), CMP-HIL-015(1)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task DataReadsLeaveMethodsOut(int level)
    {
        var app = ImageOf(AtLevel(level, """
            class Plain { constructor(readonly n: number) {} show(): string { return "plain " + this.n; } }
            class Loud extends Plain { constructor(n: number) { super(n); } override show(): string { return "loud"; } }
            const v: unknown = Math.random() < 2 ? new Loud(2) : 5;
            console.log(JSON.stringify([v]), JSON.stringify([v], (k, x: unknown) => typeof x === "function" ? "fn" : x), JSON.stringify([v], ["0", "n", "show"]));
            if (typeof v === "object" && v !== null && "show" in v && typeof v.show === "function") console.log("callable");
            """));
        await CheckLinkedOutput(app, "[{\"n\":2}] [{\"n\":2}] [{\"n\":2}]\ncallable\n");
    }

    // spec: CMP-HIL-011(3)
    [Fact]
    public void AMethodThatIsOnlyListedIsNotInTheImage()
    {
        var app = ImageOf(AtLevel(3, """
            interface A { a?: number; b?: string; c?: boolean; d?: number }
            interface B { a?: number; b?: string; c?: boolean; e?: number }
            interface C { a?: number; b?: string; c?: boolean; f?: number }
            function isA(x: unknown): x is A { return typeof x === "object" && x !== null; }
            function isB(x: unknown): x is B { return typeof x === "object" && x !== null; }
            function isC(x: unknown): x is C { return typeof x === "object" && x !== null; }
            class Plain { constructor(readonly n: number) {} unused(): string { return "never called"; } }
            const v: unknown = new Plain(1);
            if (isA(v)) console.log(String(v.a));
            if (isB(v)) console.log(String(v.b));
            if (isC(v)) console.log(String(v.c));
            const text: string | undefined = JSON.stringify(v);
            console.log(text === undefined ? "" : text);
            """));
        var names = app.Image.Functions.Select(static f => (Owner: f.Identity.Owner.ToString(), f.Identity.Name)).ToArray();
        Assert.DoesNotContain(names, static f => f.Name.StartsWith("<>method", StringComparison.Ordinal));
        // A property's reader comes before its writer. One reader serves every field that Plain lacks.
        Assert.Single(names, static f => f.Owner!.Contains("Name = Plain", StringComparison.Ordinal) &&
            f.Name.StartsWith("<>view", StringComparison.Ordinal) && (f.Name[^1] - '0') % 2 == 0);
    }

    // spec: CMP-HIL-011(3), VM-LOAD-016(1)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task ABaseServesItsSubclassesViews(int level)
    {
        var app = ImageOf(AtLevel(level, """
            interface N { n: number }
            interface M { n: number; k?: string }
            class A { constructor(public n: number) {} }
            class B extends A { m = 1; constructor(n: number) { super(n); } }
            class C extends B { k = "own"; constructor(n: number) { super(n); } }
            function bump(x: N): number { x.n += 1; return x.n; }
            function more(x: N): number { x.n += 10; return x.n; }
            function show(x: M): string { return String(x.n) + (x.k === undefined ? "-" : x.k); }
            const c = new C(1); const b = new B(2); const a = new A(3);
            console.log(bump(b), more(c), bump(c), more(a), bump(a), more(b));
            console.log(show(c), show({ n: 5 }), b.n, a.n);
            """));
        await CheckLinkedOutput(app, "3 11 12 13 14 13\n12own 5- 13 14\n");
    }

    // The publishing check leaves the pack out, so the pack itself must be clean.
    // spec: CMP-HIL-001(5)
    [Fact]
    public void TheDeclarationPackHasNoErrorOfItsOwn()
    {
        var analysis = HilCompiler.Check([new("main.ts", "export const one = 1;")], HilTests.Library.Value, HilCompiler.Ordinary, 100, TypeScriptCompiler.UnlimitedAllocation, null!, TestContext.Current.CancellationToken);
        Assert.True(new CheckedProgram(analysis.Language, [.. analysis.ProjectFiles], library: new HashSet<Caldril.TypeScript.Frontend.Ast.SourceFile>()).Complete().IsAccepted);
    }

    // spec: CMP-HIL-001(5)
    [Theory]
    [InlineData("export const one = 1;", false)]
    [InlineData("export interface Array<T> { more: T }", false)]
    [InlineData("export {}; declare global { interface Mine { size: number } }", false)]
    [InlineData("export {}; declare global { interface Array<T> { more: T } }", true)]
    public void AnAdditionToThePackIsSeen(string text, bool merged)
    {
        var analysis = HilCompiler.Check([new("main.ts", text)], HilTests.Library.Value, HilCompiler.Ordinary, 100, TypeScriptCompiler.UnlimitedAllocation, null!, TestContext.Current.CancellationToken);
        var checker = analysis.Language;
        checker.MergeModuleAugmentations();
        Assert.Equal(merged, checker.IsMergedInto(checker.Files.Except(analysis.ProjectFiles).ToHashSet()));
    }
}
