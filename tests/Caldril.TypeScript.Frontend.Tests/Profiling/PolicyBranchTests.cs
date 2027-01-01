using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests.Profiling;

public sealed class PolicyBranchTests
{
    // Even operands of the same type are subject to the loose equality ban.
    [Theory]
    [InlineData("==", "===")]
    [InlineData("!=", "!==")]
    public async Task LooseEqualityIsExcludedFromLevelTwo(string operation, string strict)
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, $"const n: number = 1; console.log(n {operation} 2);");
        Assert.Null(result.Image);
        Assert.Equal("Loose equality (`==` or `!=`) is not in Caldril at level 2. Use === or !==.", Assert.Single(result.Diagnostics.Items).Message);
        var run = await Toolchain.RunLevel4Async($"const n: number = 1; console.log(n {strict} 1, n {strict} 2);");
        Assert.Equal((0, strict == "===" ? "true false\n" : "false true\n"), (run.ExitCode, run.StandardOutput));
    }

    // Ordinary code that reached such a branch.
    [Theory]
    [InlineData("LB-030", """
        class A { n = 4; }
        function f<T>(x: T): never { throw x; }
        try { f(new Error("e")); } catch (e) { console.log(e instanceof Error && e.message); }
        try { f(new A()); } catch (e) { console.log(e instanceof A && e.n); }
        """, "e\n4\n")]
    [InlineData("LB-066", """
        class A { [Symbol.dispose](): void { console.log("disposed"); } }
        function f<T extends A>(a: T): void { a[Symbol.dispose](); }
        f(new A());
        """, "disposed\n")]
    [InlineData("LB-183", """
        const s = Symbol("a");
        console.log(typeof s, typeof s === "symbol", typeof s === "string", typeof s !== "object");
        switch (typeof s) { case "symbol": console.log("one"); }
        """, "symbol true false true\none\n")]
    [InlineData("LB-374", """
        const m = new Map([[1, "a"]]);
        const xs: number[] = [];
        xs.push?.(2);
        xs.push?.(3);
        console.log(m.get?.(1), m.get?.(1)?.length, m.get?.(2), xs.length, xs.at?.(0));
        console.log("abc".slice?.(1), (1.5).toFixed?.(0).length, (255n).toString?.(16), /a/.test?.("a"));
        function text(b: bigint | undefined): string | undefined { return b?.toString(16); }
        console.log(text(255n), text(undefined));
        """, "a 1 undefined 2 2\nbc 1 ff true\nff undefined\n")]
    [InlineData("LB-391", """
        class C { *[Symbol.iterator](): Generator<number, void, unknown> { yield 1; yield 2; } }
        function* g(): Generator<number, void, unknown> { yield 4; }
        function any(xs: Iterable<number>): number { return Math.sumPrecise(xs); }
        function held<T extends readonly number[]>(xs: T): number { return Math.sumPrecise(xs); }
        function each<T extends number>(xs: T[]): number { return Math.sumPrecise(xs); }
        console.log(any([1, 2]), any(new Set([3])), any(new Map([[4, 5]]).values()), Math.sumPrecise(new C()), Math.sumPrecise(g()));
        console.log(held([1, 2]), each([3, 4]), [[1], [2, 3]].map(Math.sumPrecise).join());
        """, "3 3 5 3 4\n3 7 1,5\n")]
    public async Task OrdinaryCodeWorks(string branch, string source, string expected)
    {
        var run = await Toolchain.CompileAndRunAsync(source, branch);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    [Fact]
    public async Task APrimitiveThrowKeepsItsValueAndOnlyTrapsIfUncaught()
    {
        const string declaration = "function f<T>(x: T): never { throw x; } ";
        var caught = await Toolchain.RunLevel4Async(declaration + "try { f(1); } catch (e) { console.log(typeof e, e); }");
        Assert.Equal("number 1", caught.StandardOutput.Trim());
        var run = await Toolchain.CompileAndRunAsync(declaration + "f(1);",
            expectedTrap: "Caldril.TypeScript.Runtime.Error");
        Assert.NotEqual(0, run.ExitCode);
        Assert.StartsWith("trap Caldril.TypeScript.Runtime.Error: Uncaught exception", run.StandardError, StringComparison.Ordinal);
    }
}
