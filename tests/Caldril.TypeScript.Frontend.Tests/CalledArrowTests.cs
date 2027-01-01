using Caldril.Bytecode;

namespace Caldril.TypeScript.Frontend.Tests;

// `const f = (…) => …` that the program only calls (Lowering/Lowerer.CalledArrows.cs).
public sealed class CalledArrowTests
{
    // spec: OPCODE-006(3)
    [Fact]
    public async Task ACallOfAConstantArrowIsADirectCall()
    {
        var compilation = await Toolchain.CompileAsync("""
            const base = 10;
            let calls = 0;
            const add = (a: number, b: number) => a + b;
            const fib = (n: number): number => { calls++; return n < 2 ? n : fib(n - 1) + fib(n - 2); };
            const adder = (n: number) => (m: number) => { calls += 100; return add(n, m) + base; };
            const none = () => {};
            const twice = (f: (n: number) => number, n: number) => f(f(n));
            const inc = (n: number) => n + 1;
            none();
            console.log(add(1, 2), fib(10), adder(3)(4), twice(inc, 5), [1, 2].map(inc).join(), calls);
            """);
        Assert.NotNull(compilation.Image);
        var run = await Toolchain.RunImageAsync(compilation.Image);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("3 55 17 7 2,3 277\n", run.StandardOutput.ReplaceLineEndings("\n"));

        var names = compilation.Image.Functions.Select(static function => function.Identity.Name).ToList();
        Assert.All((string[])["add", "fib", "adder", "none", "twice"], name => Assert.Contains(name, names));
        // The callable body keeps its name even when the arrow is passed as a value.
        Assert.Single(names, name => name == "inc");
        var fib = Instructions.Of(compilation.Image.Functions.Single(static function => function.Identity.Name == "fib").Body.Code);
        Assert.Equal(2, fib.Count(static row => row.OpCode == OpCode.CallWindow));
    }

    [Fact]
    public async Task AnotherFileCallsItUnderAnyName()
    {
        var run = await Toolchain.CompileProjectAndRunAsync("app.ts",
        [
            ("lib.ts", """
                const unit = 2;
                export const scale = (n: number) => n * unit;
                export const shift = (n: number) => n + unit;
                export const held = (n: number) => n - unit;
                export const again = (n: number) => scale(shift(n));
                """),
            ("app.ts", """
                import { scale, shift as moved, held, again } from "./lib.ts";
                import * as lib from "./lib.ts";
                const table = { held };
                console.log(scale(4), moved(4), table.held(4), lib.again(4), again(1), held === table.held);
                """),
        ]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("8 6 2 12 6 true\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // spec: VM-TRAP-013
    [Theory]
    [InlineData("const first = early();")]
    [InlineData("early();")]
    public async Task ACallBeforeTheDeclarationStillTraps(string statement)
    {
        var run = await Toolchain.CompileAndRunAsync($$"""
            function early(): number { return add(1, 2); }
            {{statement}}
            const add = (a: number, b: number) => a + b;
            """, expectedTrap: "NullDeref");
        Assert.Contains("'add' is read before its declaration has run", run.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FormsThatKeepTheirClosureStillRun()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type Shout = (s: string) => string;
            const shout: Shout = s => s + "!";
            const greet = (name: string, mark = "?") => name + mark;
            const all = (...ns: number[]) => ns.length;
            const pick = ({ a }: { a: number }) => a;
            const same = <T,>(x: T): T => x;
            const later = async (n: number) => n + 1;
            const maybe = (n: number) => n;
            console.log(shout("a"), greet("b"), greet("b", "."), all(1, 2, 3), pick({ a: 4 }), same("x"), await later(1), maybe?.(3));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("a! b? b. 3 4 x 2 3\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }
}
