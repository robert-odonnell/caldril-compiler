namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ProfileAuditTests
{
    [Theory]
    [InlineData("class C {} C.prototype;", "a static member without a field")]
    [InlineData("class C {} const Alias = C; Alias['prototype'];", "a static member without a field")]
    [InlineData("class C { static f() { return 1; } } class D extends C {} D.f = () => 2;", "Replacing a method at run time")]
    [InlineData("class C<T> { f(x: T) { return x; } } const c = new C<number>(); c.f = n => n;", "Replacing a method at run time")]
    public async Task RefusesAtTheSource(string source, string message)
    {
        var diagnostics = await CompileDiagnostics.CheckAsync(source);
        var refusal = Assert.Single(diagnostics.Items.Where(d => d.IsError));
        Assert.Contains(message, refusal.Message, StringComparison.Ordinal);
        Assert.True(refusal.Span.End > refusal.Span.Start);
    }

    [Theory]
    [InlineData("function f() { return new.target; } f();")]
    [InlineData("function f() { return (new.target); } f();")]
    public async Task RefusesNewTargetInCalledFunctions(string source)
    {
        var diagnostics = await CompileDiagnostics.CheckAsync(source);
        Assert.Contains(diagnostics.Items, d => d.IsError && d.Message.Contains("cannot yet compile `new.target`", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("declare class C {}")]
    [InlineData("declare enum E { A }")]
    [InlineData("declare function f<T>(v: T): T;")]
    public async Task UnusedDeclarationsNeedNoRuntimeValue(string source)
    {
        var run = await Toolchain.CompileAndRunAsync(source + "\nconsole.log('ok');");
        Assert.Equal("", run.StandardError);
        Assert.Equal("ok\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("console.log([10, 9, 1].sort().join(','));", "1,10,9")]
    [InlineData("console.log([true, false].sort(undefined).join(','));", "false,true")]
    [InlineData("function f<T extends number | string>(xs: T[]) { xs.sort(); } const xs = [9,10]; f(xs); console.log(xs.join(','));", "10,9")]
    [InlineData("function f(xs: number[], cmp?: (a: number, b: number) => number) { xs.sort(cmp); } const xs = [9,10]; f(xs); console.log(xs.join(',')); f(xs, (a,b) => a-b); console.log(xs.join(','));", "10,9\n9,10")]
    public async Task SupportedFormsRun(string source, string expected)
    {
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }

    [Fact]
    public async Task AComputedMemberDiagnosticUsesTheWellKnownSymbolName()
    {
        var diagnostics = await CompileDiagnostics.CheckAsync("""
            interface S { [Symbol.iterator](): Generator<number>; [Symbol.asyncIterator]?(): AsyncGenerator<number>; }
            class Plain implements S { *[Symbol.iterator](): Generator<number> { yield 1; } }
            class Both implements S {
              *[Symbol.iterator](): Generator<number> { yield 2; }
              async *[Symbol.asyncIterator](): AsyncGenerator<number> { yield 3; }
            }
            async function* read(s: S): AsyncGenerator<number> { yield* s; }
            for (const s of [new Plain(), new Both()]) read(s);
            """);
        var error = Assert.Single(diagnostics.Items, static item => item.IsError);
        Assert.Contains("at '[Symbol.asyncIterator]'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADeclaredInstanceFieldNamedPrototypeIsAnOrdinaryField()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Data {
              prototype = 3;
              read(): number { return this.prototype; }
            }
            console.log(new Data().read());
            """, nameof(ADeclaredInstanceFieldNamedPrototypeIsAnOrdinaryField));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("3\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task AbsentOperandsAreEvaluatedOnceInOrder()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function absent(): undefined { console.log("absent"); return undefined; }
            function text(): string { console.log("text"); return "a"; }
            console.log("a" + undefined);
            console.log("a" + null);
            console.log(absent() + text());
            console.log(text() + absent());
            """, nameof(AbsentOperandsAreEvaluatedOnceInOrder));
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("aundefined\nanull\nabsent\ntext\nundefineda\ntext\nabsent\naundefined\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task AnExportedMainKeepsItsSourceName()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Utilities", [], ("math.ts", "export function main(n: number) { return n + 1; }"));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { main as next } from "Utilities/math.ts";
            function main(n: number): number { return n === 0 ? next(3) : main(n - 1) + 2; }
            const f = main;
            console.log(f(2));
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("8\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task GenericMainAwaitsItsMappedTasksInOrder()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            async function main<T>(values: T[], f: (v: T) => Promise<T>): Promise<T[]> {
              return await Promise.all(values.map(v => f(v)));
            }
            console.log((await main([3, 2, 1], async n => n * 2)).join(","));
            console.log((await main(["a", "b"], async s => s + "!")).join(","));
            """, nameof(GenericMainAwaitsItsMappedTasksInOrder));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("6,4,2\na!,b!\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task AllDistinguishesVoidTasksFromTasksReturningUndefined()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            async function empty(): Promise<void> {}
            async function absent(): Promise<undefined> { return undefined; }
            const a = await Promise.all([empty()]);
            const b = await Promise.all<undefined>([absent()]);
            const c = await Promise.all<undefined>([undefined, absent()]);
            console.log(a.length, b.length, a[0] === b[0], c.length, c[0] === undefined);
            """, nameof(AllDistinguishesVoidTasksFromTasksReturningUndefined));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("1 1 true 2 true\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task MainAwaitsAGenericInterfaceAtItsInstantiatedType()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Result<T> { readonly value: T; }
            async function read<T extends number | string>(f: () => Promise<T>): Promise<Result<T>> {
              return { value: await f() };
            }
            async function main(): Promise<void> {
              const n = await read(async () => 7);
              const s = await read(async () => "ab");
              console.log(n.value + 1, s.value.length);
            }
            await main();
            """, nameof(MainAwaitsAGenericInterfaceAtItsInstantiatedType));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("8 2\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }
}
