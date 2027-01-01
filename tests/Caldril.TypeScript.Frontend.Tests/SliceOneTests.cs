namespace Caldril.TypeScript.Frontend.Tests;

public sealed class SliceOneTests
{
    private static async Task<string> RunAsync(string source)
    {
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    [Fact]
    public async Task FunctionsRecurseAndReturnNumbers()
    {
        var output = await RunAsync("""
            function fib(n: number): number {
              if (n < 2) {
                return n;
              }
              return fib(n - 1) + fib(n - 2);
            }
            console.log(fib(20));
            """);
        Assert.Equal("6765\n", output);
    }

    [Fact]
    public async Task NumbersAreBinary64()
    {
        var output = await RunAsync("""
            console.log(0.1 + 0.2);
            console.log(1 / 3);
            console.log(2 ** 10);
            console.log(-7 % 3);
            console.log(7 / 2);
            console.log(2 ** 53 + 1);
            console.log(1e21);
            console.log(0xff + 0b101 + 0o17);
            console.log(1_000_000);
            """);
        Assert.Equal("0.30000000000000004\n0.3333333333333333\n1024\n-1\n3.5\n9007199254740992\n1e+21\n275\n1000000\n", output);
    }

    // Negative zero has no sign in any notation. A smaller number that rounds to zero keeps its own.
    [Theory]
    [InlineData("toFixed(1)", "0.0 -0.0")]
    [InlineData("toPrecision(3)", "0.00 -1.00e-9")]
    [InlineData("toExponential(2)", "0.00e+0 -1.00e-9")]
    public async Task NegativeZeroHasNoSignInAnyNotation(string call, string expected) =>
        Assert.Equal(expected + "\n", await RunAsync($"const small = -1e-9; console.log((0 * -1).{call}, small.{call});"));

    // Console output preserves the sign of zero.
    [Fact]
    public async Task NumbersPrintInTheProfilesNotation()
    {
        Assert.Equal("123456789012345680000\n1e+21\n1e-7\n-0.5\n-0\n",
            (await Toolchain.RunLevel4Async("""
                console.log(123456789012345680000);
                console.log(10 ** 21);
                console.log(1 / 10000000);
                console.log(-1 / 2);
                console.log(-0);
                """)).StandardOutput);
    }

    [Fact]
    public async Task LoopsBreakAndContinueAndForStepsRunOnContinue()
    {
        var output = await RunAsync("""
            let total = 0;
            for (let i = 0; i < 10; i++) {
              if (i === 7) continue;
              if (i === 9) break;
              total += i;
            }
            console.log(total);
            let x = 100;
            while (true) {
              x = x / 2;
              if (x < 1) break;
            }
            console.log(x);
            let count = 0;
            for (;;) { count++; if (count === 3) { break; } }
            console.log(count);
            """);
        Assert.Equal("29\n0.78125\n3\n", output);
    }

    [Fact]
    public async Task BooleansStringsAndOperatorsBehaveAsWritten()
    {
        var output = await RunAsync("""
            function describe(n: number): string {
              return n % 2 === 0 ? "even" : "odd";
            }
            const greeting = "hello" + ", " + "world";
            console.log(greeting);
            console.log(greeting === "hello, world");
            console.log(greeting !== "hello, world");
            console.log(describe(3) + "/" + describe(4));
            function flag(value: boolean): boolean { return value; }
            const t = flag(true);
            const f = flag(false);
            console.log(t && !f);
            console.log(f || f);
            console.log(t === f);
            console.log(t !== f);
            let s = "a";
            s += "b";
            console.log(s);
            """);
        Assert.Equal("hello, world\ntrue\nfalse\nodd/even\ntrue\nfalse\nfalse\ntrue\nab\n", output);
    }

    [Fact]
    public async Task ShortCircuitSkipsTheRightOperand()
    {
        var output = await RunAsync("""
            function loud(value: boolean): boolean {
              console.log("evaluated");
              return value;
            }
            console.log(false && loud(true));
            console.log(true || loud(true));
            console.log(true && loud(false));
            """);
        Assert.Equal("false\ntrue\nevaluated\nfalse\n", output);
    }

    [Fact]
    public async Task BlockScopedDeclarationsShadowAndVoidFunctionsReturnEarly()
    {
        var output = await RunAsync("""
            function report(n: number): void {
              if (n > 1) {
                console.log("big");
                return;
              }
              console.log("small");
            }
            const x = 1;
            {
              const x = 2;
              console.log(x);
            }
            console.log(x);
            report(5);
            report(0);
            """);
        Assert.Equal("2\n1\nbig\nsmall\n", output);
    }

    [Theory]
    [InlineData("let n = 1; if (n) { console.log(n); }", "1")]
    [InlineData("let n = 1; const a = n && 2; console.log(a);", "2")]
    [InlineData("function f(): void { } console.log(\"n=\" + f());", "n=undefined")]
    public async Task ConditionsAndConcatenationUseJavaScriptConversions(string source, string expected) =>
        Assert.Equal(expected + "\n", await RunAsync(source));

    [Theory]
    [InlineData("function same(n: number | string) { return n == 1; }", "Loose equality (`==` or `!=`) is not in Caldril at level 4. Use === or !==.")]
    [InlineData("const c = 1; c = 2;", "because it is a constant")]
    [InlineData("console.log(missing);", "Cannot find name 'missing'")]
    // (With `if (true)`, TypeScript and this compiler both find the end unreachable.)
    [InlineData("function f(c: boolean): number { if (c) { return 1; } }", "lacks ending return statement")]
    [InlineData("function f(n: number): number { return n; } f(\"x\");", "not assignable to parameter of type 'number'")]
    [InlineData("function f(n: number): number { return n; } f();", "Expected 1 arguments, but got 0")]
    [InlineData("let s: string = 1;", "not assignable to type 'string'")]
    [InlineData("break;", "within an enclosing iteration or switch statement")]
    [InlineData("return;", "within a function body")]
    // `const t = true` has the literal type `true`, so TypeScript refuses comparing it with a `false`.
    [InlineData("const t = true; const f = false; console.log(t === f);", "the types 'true' and 'false' have no overlap")]
    public async Task ProgramsOutsideTheSliceAreRefusedAtTheirSource(string source, string message)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, diagnostic => diagnostic.Message.Contains(message, StringComparison.Ordinal));
    }
}
