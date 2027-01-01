namespace Caldril.TypeScript.Frontend.Tests;

public sealed class CaptureCreationTests
{
    [Fact]
    public async Task AssignedCellsAreSharedAcrossClosuresAndBlockFunctions()
    {
        const string source = """
            function make(flag: boolean): () => number {
              let count: number;
              try {
                if (flag) count = 12; else count = 4;
              } finally { console.log("finally"); }
              const first = () => () => count;
              {
                function read(): number { return count; }
                const late = read;
                count++;
                return () => first()() + late();
              }
            }
            function delayed(): number {
              let number: number;
              const marker = (number = 6);
              function read(): number { return marker + number; }
              return read();
            }
            console.log(make(true)(), make(false)(), delayed());
            """;
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("finally\nfinally\n26 10 12\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // A binding's initializer may call a closure over it, which stops as a module binding's early read does.
    [Theory]
    [InlineData("function g(): number { const x: number = hold(() => x); return x; } console.log(g());", "FirstValue before declaration of x")]
    [InlineData("function g(): number { let x: number = hold(() => x = 2); return x; } console.log(g());", "FirstValue before declaration of x")]
    [InlineData("const x: number = [1].map(() => x)[0]; console.log(x);", "'x' is read before its declaration has run (FirstValue)")]
    [InlineData("class Reader { value(): number { return x; } } const x: number = new Reader().value(); console.log(x);", "'x' is read before its declaration has run (FirstValue)")]
    public async Task AReadInTheBindingsOwnInitializerStops(string source, string message)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, "function hold(f: () => number): number { return f(); }\n" + source, expectedTrap: "NullDeref");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains(message, run.StandardError);
        Assert.Equal("", run.StandardOutput);
    }

    [Fact]
    public async Task AClosureKeptByTheBindingsInitializerReadsItLater()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function keep(f: () => number): { read: () => number; n: number } { return { read: f, n: 4 }; }
            function g(): number {
              const kept: { read: () => number; n: number } = keep(() => kept.n);
              const later = () => kept.n + 1;
              return kept.read() + later();
            }
            async function wait(): Promise<number> {
              const x: number = await Promise.resolve(3);
              const f = () => x;
              return f();
            }
            console.log(g());
            await wait().then(n => { console.log(n); });
            """);
        Assert.Equal((0, "9\n3\n"), (run.ExitCode, run.StandardOutput.Replace("\r\n", "\n")));
    }

    // A closure captures the cell, which can be assigned
    // after creation. Exercise both paths through the conditional assignment.
    [Theory]
    [InlineData("const early = () => () => x; x = 3; return () => x + early()();", "6 6")]
    [InlineData("if (flag) x = 3; const early = () => x; x = 4; return early;", "4 4")]
    [InlineData("x = 3; function early(): number { return x; } return early;", "3 3")]
    public async Task ClosuresReadTheValueAtInvocation(string body, string expected)
    {
        var source = "function f(flag: boolean): () => number { let x: number; " + body + " } console.log(f(false)(), f(true)());";
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal(expected + "\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Theory]
    [InlineData("function f(flag: boolean): () => number { let x: number; try { if (flag) throw new Error(); x = 3; } catch {} return () => x; } console.log(f(false)()); f(true)();", "3\n")]
    [InlineData("function g(k: number): number { switch (k) { case 1: let x: number; const f = () => x; const r = f(); x = 1; return r; default: return 0; } } g(1);")]
    [InlineData("function g(k: number): number { switch (k) { default: let x: { n: number }; const f = () => x.n; const r = f(); x = { n: 1 }; return r; } } g(1);")]
    [InlineData("function g(k: number): number { switch (k) { case 1: let x: number; function f(): number { return x; } const r = f(); x = 1; return r; default: return 0; } } g(1);")]
    [InlineData("const k: number = 1; switch (k) { case 1: let x: number; const f = () => x; console.log(f()); x = 1; }", "", "'x' is read before it is assigned (FirstValue)")]
    [InlineData("{ let x: number; const f = () => x; console.log(f()); x = 1; }", "", "'x' is read before it is assigned (FirstValue)")]
    [InlineData("function g(): number { for (let x: number; ;) { const f = () => x; const r = f(); x = 1; return r; } } g();")]
    public async Task AReadBeforeAssignmentTrapsInEveryScope(string source, string expectedOutput = "", string reason = "FirstValue of x")
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, expectedTrap: "NullDeref");
        Assert.NotEqual(0, run.ExitCode);
        Assert.StartsWith("trap NullDeref: main.ts:", run.StandardError, StringComparison.Ordinal);
        Assert.Contains(reason, run.StandardError, StringComparison.Ordinal);
        Assert.Equal(expectedOutput, run.StandardOutput.Replace("\r\n", "\n"));
    }

    // A function of a clause or of a top-level block that is used before the 'const' it reads.
    [Theory]
    [InlineData("function g(k: number): number { switch (k) { case 1: const r = f(); const x = 5; function f(): number { return x; } return r; default: return 0; } } g(1);", "FirstValue before declaration of x")]
    [InlineData("{ console.log(h()); const y = 2; function h(): number { return y; } }", "'y' is read before its declaration has run (FirstValue)")]
    public async Task AHoistedFunctionTrapsWhenItReadsAnUninitializedBinding(string source, string reason)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level4.Value, source, expectedTrap: "NullDeref");
        Assert.Equal((1, ""), (run.ExitCode, run.StandardOutput));
        Assert.Contains(reason, run.StandardError);
    }

    // A destructured name belongs to its clause too.
    [Fact]
    public async Task ADestructuredNameIsNotUsedInAnotherClause()
    {
        var compilation = await Toolchain.CompileAsync("function g(k: number): number { switch (k) { case 0: const [x] = [3] as const; return x; case 1: const f = () => x; return f() ?? 8; default: return 0; } } console.log(g(1));");
        Assert.Null(compilation.Image);
        Assert.True(Assert.Single(compilation.Diagnostics.Items).Matches("Using 'x' from another switch clause is not in Caldril at level 4."));
    }

    [Fact]
    public async Task ACaptureAfterAssignmentIsBuiltInEveryScope()
    {
        const string source = """
            function g(k: number): number {
              let y: number; y = 1;
              switch (k) {
                case 1: let x: number; x = 2; const f = () => x; x = 4; return f();
                case 2: function h(): number { return y; } y = 5; return h();
                case 3: const { a, b: [c] } = { a: 1, b: [2] as [number] }; const s = () => a + c; return s();
                default: let z: number | undefined; const u = () => z; z = 7; return u() ?? 0;
              }
            }
            function loop(): number { for (let x: number; ;) { x = 8; const f = () => x; return f(); } }
            console.log(g(1), g(2), g(3), g(4), loop());
            { let x: number; x = 3; const f = () => x; x = 9; console.log(f()); }
            """;
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal("4 5 3 7 8\n9\n", run.StandardOutput.Replace("\r\n", "\n"));
    }
}
