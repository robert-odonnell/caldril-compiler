namespace Caldril.TypeScript.Frontend.Tests;

// `void e` evaluates e and is undefined.
public sealed class VoidOperatorTests
{
    private const string Functions = """
        async function later(n: number): Promise<number> { await Promise.resolve(0); console.log("ran", n); return n; }
        function f(): void { console.log("f"); }
        function g(): number { console.log("g"); return 1; }

        """;

    [Fact]
    public async Task AStatementEvaluatesItsOperand()
    {
        await Output("""
            void later(1);
            void later(2).then(n => console.log("then", n));
            void 0; void f(); void g(); void (void f());
            let i = 0;
            void i++; void (i += 5); void (i = i * 2);
            void (i > 0 ? f() : g());
            const o: { a?: { b(): number } } = {};
            void o.a?.b(); void o;
            for (let j = 0; j < 2; void j++) console.log(j);
            console.log(i);
            """, "f\ng\nf\nf\n0\n1\n12\nran 1\nran 2\nthen 2\n");
    }

    [Fact]
    public async Task AFunctionBodyDiscardsItsValue()
    {
        await Output("""
            const run = () => void later(1);
            const callback: () => void = () => void g();
            const typed: (n: number) => undefined = n => void n;
            function nothing(): void { return void g(); }
            function absent(): undefined { return void f(); }
            function generic<T>(x: T): T | undefined { return void x; }
            console.log(run(), typed(1), absent(), generic(3));
            callback(); nothing();
            [1, 2].forEach(n => void console.log(n));
            """, "f\nundefined undefined undefined undefined\ng\ng\n1\n2\nran 1\n");
    }

    [Fact]
    public async Task ItsValueIsUndefined()
    {
        await Output("""
            const u: undefined = void 0;
            let s: string | undefined = "a";
            s = void g();
            const o: { a?: number } = { a: void 0 };
            const xs: (number | undefined)[] = [1, void g()];
            class C { static s = void f(); x: number | undefined = void 0; }
            console.log(u === undefined, s ?? "none", o.a === undefined, xs.length, typeof void 0, `${void 0}`, C.s, new C().x);
            console.log(void f() === undefined);
            """, "g\ng\nf\ntrue none true 2 undefined undefined undefined undefined\nf\ntrue\n");
    }

    // `void 0` is written where `undefined` is.
    [Fact]
    public async Task VoidZeroIsTheUndefinedLiteral()
    {
        await Output("""
            function size(x?: string): number { if (x !== void 0) return x.length; return -1; }
            function either(x: number | null): boolean { return x === null || x === void 0; }
            console.log(size("abc"), size(), size(void 0), either(null), either(2));
            void later(5).then(void 0, void 0);
            """, "3 -1 -1 true false\nran 5\n");
    }

    [Fact]
    public async Task ItsOperandMaySuspend()
    {
        await Output("""
            async function main(): Promise<void> { void await later(1); const x = void await later(2); console.log(x); }
            function* numbers(): Generator<number, void, number> {
                void (yield 1);
                const z = void (yield 2);
                console.log(z);
                void console.log(yield 3);
                return void 0;
            }
            const it = numbers();
            for (let step = it.next(0); step.done !== true; step = it.next(7)) console.log(step.value);
            async function* later2(): AsyncGenerator<number> { void (yield 4); void await later(5); }
            async function read(): Promise<void> { for await (const n of later2()) console.log(n); }
            void main().then(() => void read());
            """, "1\n2\nundefined\n3\n7\nran 1\nran 2\nundefined\n4\nran 5\n");
    }

    // A task that fails and that nothing awaits ends the program, and `void` hides nothing.
    [Fact]
    public async Task AnImplicitDiscardIsRefused()
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value,
            "async function bad(): Promise<void> { throw new Error('lost'); } bad();");
        Assert.Null(result.Image);
        Assert.Equal("Ignoring a promise without handling it is not in Caldril at level 2. Await the promise or use void to mark an intentional discard.",
            Assert.Single(result.Diagnostics.Items).Message);
    }

    [Theory]
    [InlineData("void bad();")]
    [InlineData("const run = () => void bad(); run();")]
    public async Task ADiscardedFailureIsReported(string discard)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, "async function bad(): Promise<void> { throw new Error(\"lost\"); }\n" + discard,
            nameof(ADiscardedFailureIsReported), expectedTrap: "Caldril.TypeScript.Runtime.Error");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains("Caldril.TypeScript.Runtime.Error: lost", run.StandardError, StringComparison.Ordinal);
        Assert.Contains("faulted and was never joined", run.StandardError, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("const x: number = void 0;", "Type 'undefined' is not assignable to type 'number'.")]
    [InlineData("function f(): string { return void 0; }", "Type 'undefined' is not assignable to type 'string'.")]
    [InlineData("void missing;", "Cannot find name 'missing'.")]
    public async Task ItsTypeIsUndefinedAndItsOperandIsChecked(string source, string message)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, item => item.Message == message);
    }

    private static async Task Output(string source, string expected, [System.Runtime.CompilerServices.CallerMemberName] string name = "")
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Functions + source, name);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput.Replace("\r\n", "\n", StringComparison.Ordinal));
    }
}
