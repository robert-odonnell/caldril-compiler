using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// Function expressions, arrow functions and shared binding capture.
public sealed class SliceThreeTests
{
    private static async Task<string> RunAsync(string source)
    {
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    [Fact]
    public async Task EachCallOfAFactoryGetsItsOwnBinding()
    {
        var output = await RunAsync("""
            function makeCounter(start: number): () => number {
              let count = start;
              return () => { count += 1; return count; };
            }
            const a = makeCounter(10);
            const b = makeCounter(100);
            console.log(a());
            console.log(a());
            console.log(b());
            """);
        Assert.Equal("11\n12\n101\n", output);
    }

    // Closures and their declaring scope share one location: a read-only
    // closure sees a later reassignment, and a closure's write is seen
    // outside it.
    [Fact]
    public async Task ClosuresShareTheBindingNotACopyOfIt()
    {
        var output = await RunAsync("""
            let shared = 1;
            const read = (): number => shared;
            const bump = (by: number): void => { shared += by; };
            bump(5);
            console.log(read());
            shared = 42;
            console.log(read());
            console.log(shared);
            function capturesParameter(n: number): () => number {
              const reader = () => n;
              n = n * 2;
              return reader;
            }
            console.log(capturesParameter(4)());
            """);
        Assert.Equal("6\n42\n42\n8\n", output);
    }

    // A `let` in a for loop's head is a new binding on each turn; a closure
    // made in one turn keeps that turn's value.
    [Fact]
    public async Task ALoopHeadLetIsANewBindingOnEachTurn()
    {
        var output = await RunAsync("""
            let first: () => number = () => -1;
            let last: () => number = () => -1;
            for (let i = 0; i < 3; i++) {
              if (i === 0) { first = () => i; }
              last = () => i;
            }
            console.log(first());
            console.log(last());
            """);
        Assert.Equal("0\n2\n", output);
    }

    [Fact]
    public async Task AConstantClosureCanCallItselfThroughItsBinding()
    {
        var output = await RunAsync("""
            const fact: (n: number) => number = (n) => n <= 1 ? 1 : n * fact(n - 1);
            console.log(fact(10));
            """);
        Assert.Equal("3628800\n", output);
    }

    [Fact]
    public async Task FunctionsAreValuesAndParametersTakeTheirTypesFromContext()
    {
        var output = await RunAsync("""
            function twice(f: (x: number) => number, x: number): number { return f(f(x)); }
            function inc(x: number): number { return x + 1; }
            console.log(twice(inc, 5));
            console.log(twice((x) => x * 3, 2));
            console.log(twice(x => x - 1, 0));
            const named: (x: number) => number = inc;
            console.log(named(41));
            const outer = (x: number) => (y: number) => (z: number) => x + y + z;
            console.log(outer(1)(2)(3));
            const block = function (s: string): string { return s + s; };
            console.log(block("ab"));
            """);
        Assert.Equal("7\n18\n-2\n42\n6\nabab\n", output);
    }

    [Fact]
    public async Task AClosureInAMethodCapturesThis()
    {
        var output = await RunAsync("""
            class Acc {
              sum: number = 0;
              handler: (n: number) => void;
              constructor() { this.handler = (n) => { this.sum += n; }; }
              adder(): (n: number) => void { return (n) => { this.sum += n * 10; }; }
            }
            const acc = new Acc();
            const add = acc.adder();
            add(3);
            acc.handler(4);
            console.log(acc.sum);
            """);
        Assert.Equal("34\n", output);
    }

    // spec: VM-RELOC-001(2)
    [Fact]
    public async Task CaptureCellsHaveLayoutMarkersAndOrdinaryFlags()
    {
        var withCell = await Toolchain.CompileAsync("function make(n: number) { const f = () => ++n; return f; } const held = make(1); console.log(held(), held());");
        var withoutCell = await Toolchain.CompileAsync("const f = (x: number) => x; console.log(f(1));");
        Assert.Equal(3, ModuleContentDigest.Serialize(Assert.IsType<ModuleImage>(withCell.Image))[6]);
        Assert.Contains(withCell.Image!.TypeLayouts.Values, static layout => layout.IsCell);
        Assert.Equal(3, ModuleContentDigest.Serialize(Assert.IsType<ModuleImage>(withoutCell.Image))[6]);
        ModuleContentDigest.Serialize(withCell.Image);
    }

    [Theory]
    // The checker reports an unannotated parameter with no contextual type as TypeScript does
    // under the profile's strict options (noImplicitAny).
    [InlineData("const f = (x) => x;", "TS7006: Parameter 'x' implicitly has an 'any' type.")]
    [InlineData("const f = (x: number) => x; f(\"s\");", "not assignable to parameter of type 'number'")]
    [InlineData("const n = 1; n();", "This expression is not callable.")]
    [InlineData("const f: (x: number) => string = (x) => x;", "Type 'number' is not assignable to type 'string'")]
    // TypeScript gives `g` a recursive function type, which lowering cannot represent.
    [InlineData("let g = () => g;", "Caldril cannot yet compile an unguarded recursive type.")]
    public async Task FunctionErrorsAreReportedAtTheirSource(string source, string message)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, diagnostic => diagnostic.Matches(message));
    }
}
