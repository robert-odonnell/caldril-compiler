namespace Caldril.TypeScript.Frontend.Tests;

public sealed class StructuralCallbackTests
{
    [Fact]
    public async Task FreshCallbackUsesTheOnlyCallableUnionArm()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type Check = (s: string, n: number) => number | boolean;
            interface Rule { validate: string | Check }
            const rule: Rule = { validate: s => false };
            const check = rule.validate;
            if (typeof check === "function") console.log(check("x", 1));
            """, nameof(FreshCallbackUsesTheOnlyCallableUnionArm));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("false", run.StandardOutput.Trim());
    }

    [Fact]
    public async Task StoredCallbackIsAdaptedToItsResultCarrier()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const check = () => false;
            const rule: string | (() => number | boolean) = check;
            console.log(rule(), rule === check);
            """, "stored-callback");
        Assert.Equal("false true\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task ACallbackTakesTheArrayAtAWiderElementType()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const f = (x: number, i: number, all: readonly (number | string)[]) => x + all.length;
            class A { a = 1 } class B extends A { }
            console.log([1, 2].map(f).join(), [new B()].map((x, i, all: readonly A[]) => all[i]!.a).join());
            [1, 2].forEach((x, i, all: readonly (number | undefined)[]) => { console.log(all[i]); });
            console.log([1, 2].reduce((s, x, i, all: readonly unknown[]) => s + all.length, 0), [[1], [2]].map((x: readonly (number | string)[]) => x[0]).join());
            console.log(Array.from([[1]], (x: readonly (number | string)[]) => x.length).join());
            void Promise.resolve([1]).then((x: readonly (number | string)[]) => { console.log(x[0]); });
            """, nameof(ACallbackTakesTheArrayAtAWiderElementType));
        Assert.Equal("", run.StandardError);
        Assert.Equal("3,4 1\n1\n2\n4 1,2\n1\n1", run.StandardOutput.ReplaceLineEndings("\n").Trim());
    }

    // CMP-HIL-006(12). A wider member is safe when the callback only reads.
    [Theory]
    [InlineData("const f = (n: { a: number | string }): number => 1; console.log([{ a: 1 }].map(f).join());", "1")]
    [InlineData("class P { a = 1; } [new P()].forEach((n: { a: number | string }) => { console.log(n.a); });", "1")]
    [InlineData("class P { a = 1; } class Q { a = \"q\"; } const xs: (P | Q)[] = [new P(), new Q()]; console.log(xs.map((n: { a: number | string }) => n.a).join());", "1,q")]
    [InlineData("function g<T extends { a: number }>(xs: T[]): number { return xs.map((n: { a: number | string }) => 1).length; } console.log(g([{ a: 1 }]));", "1")]
    [InlineData("new Map([[\"k\", { a: 1 }]]).forEach((n: { a: number | string }) => { console.log(n.a); });", "1")]
    [InlineData("await Promise.resolve({ a: 1 }).then((n: { a: number | string }) => { console.log(n.a); });", "1")]
    public async Task ACallbackCanReadAWiderMember(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task ACallbackCannotWriteAnIncompatibleValue()
    {
        var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value,
            "class P { a = 1; } [new P()].forEach((n: { a: number | string }) => { n.a = 'x'; });");
        Assert.Null(compilation.Image);
        Assert.Equal("Writing or deleting a field through an incompatible type is not in Caldril at level 2. The source type is 'P' and the destination is '{ a: string | number; }' at 'a'. Write through the original type or make a separate copy.",
            Assert.Single(compilation.Diagnostics.Items).Message);
    }

    [Fact]
    public async Task ACallbackTakesTheArrayAtItsOwnElementType()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const f = (x: number | string, i: number, all: readonly number[]) => all.length + ":" + x;
            function sizes<T>(xs: T[]) { return xs.map((x, i, all: readonly T[]) => all.length); }
            console.log([1, 2].map(f).join(), sizes(["a"]).join(), [[1], [2, 3]].map((x: readonly number[]) => x.length).join());
            """, nameof(ACallbackTakesTheArrayAtItsOwnElementType));
        Assert.Equal("", run.StandardError);
        Assert.Equal("2:1,2:2 1 1,2", run.StandardOutput.Trim());
    }
}
