using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests.Profiling;

public sealed class RepresentationBranchTests
{
    // Ordinary code beside such a branch.
    [Theory]
    [InlineData("LB-206", """
        class G<T> { constructor(readonly x: T) {} }
        const H = G;
        console.log(new H(3).x);
        """, "3\n")]
    [InlineData("LB-206", """
        let b: boolean = true;
        function take(x: unknown): void { console.log(typeof x); }
        class Q<T> { constructor(readonly x: T) {} m(): T | string { return this.x; } }
        b ? new Map<string, number>() : "s";
        void (b ? new Map<string, number>() : "s");
        take(b ? new Map<string, number>() : "s");
        const xs: unknown[] = [b ? new Map<string, number>() : "s"];
        new Q(new Map<string, number>()).m();
        console.log(xs.length);
        """, "object\n1\n")]
    [InlineData("LB-251", """
        const p = Promise.resolve(1);
        const [x, ...r] = [1, p, "s"];
        console.log(x, r.length);
        """, "1 2\n")]
    [InlineData("LB-329", """
        function* g(): Generator<number, string, unknown> { yield 1; return "a"; }
        const it = g();
        const { value, done } = it.next();
        const { value: last, done: ended } = it.next();
        const { value: none = "none" } = it.next();
        console.log(value, done, last, ended, none);
        """, "1 false a true none\n")]
    [InlineData("LB-361", """
        interface O { a: number; b: string }
        function f(o: O, k: keyof O): void { console.log(o[k]); }
        f({ a: 1, b: "x" }, "a");
        f({ a: 1, b: "x" }, "b");
        """, "1\nx\n")]
    [InlineData("LB-509", """
        class A { constructor(readonly c: { made: typeof A } | null) {} static make(c: typeof A): A { return new c(null); } }
        console.log(A.make(A).c === null, new A({ made: A }).c !== null);
        """, "true true\n")]
    [InlineData("LB-122", """
        let n: number | undefined;
        n ?? new Map<string, number>();
        n ?? console.log("absent");
        n = 1;
        n ?? console.log("absent");
        function f(y: number): void { console.log(y ?? "none"); }
        f(n);
        """, "absent\n1\n")]
    [InlineData("LB-185", """
        class A { m(): void { console.log("a"); } n(): Map<string, number> { return new Map<string, number>(); } }
        class B { m(): number { console.log("b"); return 1; } n(): number { console.log("n"); return 1; } }
        function f(x: A | B): void { x.m(); x.n(); }
        f(new A());
        f(new B());
        """, "a\nb\nn\n")]
    [InlineData("LB-194", """
        class A { a: () => number = () => 1; get g(): (x: number) => number { return x => x + 1; } }
        class B { a: () => number = () => 2; g: (x: number) => number = x => x; }
        function f(x: A | B | undefined): void { console.log(x?.a(), x?.g(1)); }
        f(new A());
        f(new B());
        f(undefined);
        """, "1 2\n2 1\nundefined undefined\n")]
    // Each literal takes its binder from the target signature.
    [InlineData("LB-628", """
        interface I { m<T>(x: T): T }
        const i: I = { m: x => x };
        console.log(i.m(1), i.m("two"));
        """, "1 two\n")]
    [InlineData("LB-628", """
        interface I { f: <T>(x: T) => T }
        const i: I = { f(x) { return x; } };
        console.log(i.f(1), i.f("two"));
        """, "1 two\n")]
    [InlineData("LB-247", """
        function f(x: Uint8Array | number[], i: number): void { console.log(x[0], x.length, x[i] ?? 9); }
        f([4], 1);
        f(new Uint8Array(2), 1);
        function g(x: Uint8Array | string): void { console.log(x[0], x.length); }
        g("ab");
        """, "4 1 9\n0 2 0\na 2\n")]
    public async Task OrdinaryCodeWorks(string branch, string source, string expected)
    {
        var level = branch == "LB-247" ? Toolchain.Level3.Value : Toolchain.Level4.Value;
        var run = await Toolchain.RunAtLevelAsync(level, source, branch);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput.Replace("\r\n", "\n", StringComparison.Ordinal));
    }
}
