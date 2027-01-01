namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class ExecutionRegressionTests
{
    [Fact]
    public async Task AThreeClauseForLoopRunsItsParts()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function main(): number {
              let count: number = 0;
              let i: number = 10;
              for (i = 0; i < 5; i++) {
                count += 2;
              }
              for (;;) {
                break;
              }
              return count + i;
            }
            const result = main();
            if (result !== 15) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task ForOfVisitsEachElement()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function main(): number {
              let sum: number = 0;
              for (const x of [1, 2, 3]) {
                sum += x;
              }
              return sum;
            }
            const result = main();
            if (result !== 6) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task AnF64IndexThatIsAnIntegerIndexes()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function main(): number {
              const xs: number[] = [10, 20, 30];
              let at: number = 2;
              return xs[at];
            }
            const result = main();
            if (result !== 30) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task AnObjectLiteralBuildsTheRecordItsContextExpects()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Point { readonly x: number; readonly y: number; }
            interface Segment { readonly from: Point; readonly to: Point; readonly name: string; }

            function length(s: Segment): number {
              const dx = s.to.x - s.from.x;
              const dy = s.to.y - s.from.y;
              return Math.sqrt(dx * dx + dy * dy);
            }

            function origin(): Point { return { y: 0, x: 0 }; }

            function main(): number {
              const segments: Segment[] = [
                { name: "a", from: origin(), to: { x: 3, y: 4 } },
                { to: { y: 1, x: 1 }, from: { x: 1, y: 0 }, name: "b" },
              ];
              let total = 0;
              for (const s of segments) total += length(s);
              let last: Point = origin();
              last = { x: total, y: 0 };
              return last.x as number;
            }
            const result = main();
            if (result !== 6) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task APropertyReadIsAFieldOrAParameterlessCall()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Named { readonly name: string; readonly size: number; }
            function main(): number {
              const xs: number[] = [4, 5, 6];
              const named: Named = { name: "abcd", size: 10 };
              return xs.length + named.name.length + named.size;
            }
            const result = main();
            if (result !== 17) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task AReservedWordCanNameAProperty()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Input { readonly name: string; readonly default: number; }
            function main(): number {
              const input: Input = { name: "spurT", default: 8 };
              return input.default as number;
            }
            const result = main();
            if (result !== 8) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task ClosuresFunctionTypesDestructuringAndObjectTypesExecute()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type Point = { readonly x: number; readonly y: number; };
            enum Mode { First, Second = 3, Third }
            function apply(f: (x: number) => number, x: number): number { return f(x); }
            function main(): number {
                const offset = 4;
                const point: Point = { x: 2, y: 3 };
                const { x, y: second } = point;
                const [first, , third] = [1, 2, 3];
                const double = (n: number): number => n * 2;
                const add = function(n: number): number { return n + offset; };
                console.log(`${apply(n => double(n) + add(n), x)}:${second}:${first + third}`);
                return (2 ** 3) as number;
            }
            const result = main();
            if (result !== 8) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("10:3:4", run.StandardOutput.Trim());
    }

    [Fact]
    public async Task ClassesConstructAndCallInstanceAndStaticMethods()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Counter {
                value: number = 0;
                constructor(value: number) { this.value = value; }
                add(delta: number): number { this.value += delta; return this.value; }
                static seed(): number { return 4; }
            }
            function main(): number {
                const counter = new Counter(Counter.seed());
                return counter instanceof Counter ? counter.add(3) as number : 99;
            }
            const result = main();
            if (result !== 7) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task PropertyInterfacesExtendAndMethodInterfacesDispatch()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Base { readonly x: number; }
            interface Point extends Base { readonly y: number; }
            interface Value { get(): number; }
            class Constant implements Value { get(): number { return 5; } }
            function read(value: Value): number { return value.get(); }
            function main(): number {
                const point: Point = { x: 2, y: 3 };
                return (point.x + point.y + read(new Constant())) as number;
            }
            const result = main();
            if (result !== 10) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task SatisfiesChecksWithoutConvertingOrNarrowingTheValue()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Base { base(): number { return 1; } }
            class Derived extends Base { own(): number { return 3; } }
            function main(): number {
                const input: number = 4;
                const numberCheck: number = input satisfies number;
                const derived = new Derived() satisfies Base;
                return numberCheck + derived.own();
            }
            const result = main();
            if (result !== 7) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task GenericPropertyInterfacesSubstituteThroughMultipleBases()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Value<T> { readonly value: T; }
            interface Values<U> extends Value<U[]> { readonly name: string; }
            interface NamedValues extends Values<number> { readonly count: number; }
            function main(): number {
                const item: NamedValues = {value: [2, 3], name: "x", count: 2};
                return (item.value[0] + item.value[1] + item.count) as number;
            }
            const result = main();
            if (result !== 7) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task ObjectLiteralValuesAreEvaluatedInSourceOrder()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const order: number[] = []; function note(n: number): number { order.push(n); return n; }
            const pair = { second: note(2), first: note(1) };
            console.log(order.join(",")); console.log(pair.first, pair.second);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("2,1\n1 2", run.StandardOutput.TrimEnd());
    }

    [Fact]
    public async Task ObjectLiteralMistakesAreDiagnosed()
    {
        var result = await Toolchain.CompileAsync("""
            interface Pair { x: number; y: number; } const bad: Pair = { x: 1 };
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains('y', StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task AConditionalHasOneResultTypeAndEvaluatesOneResult()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            let calls = 0; function tick(n: number): number { ++calls; return n; }
            function pick(b: boolean): number { return b ? tick(1) : tick(2); }
            console.log(pick(true), pick(false), calls);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("1 2 2", run.StandardOutput.TrimEnd());
    }

    [Fact]
    public async Task NumberNullComparisonsPreserveTheValue()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function present(n: number): number { return n != null ? n : 99; } console.log(present(3));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("3", run.StandardOutput.TrimEnd());
    }

    [Fact]
    public async Task ATryWhoseEveryPathReturnsEndsTheFunction()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function read(b: boolean): number { try { if (b) throw new Error("x"); return 2; } catch { return 3; } }
            console.log(read(false), read(true));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("2 3", run.StandardOutput.TrimEnd());
    }

    [Fact]
    public async Task SpreadsThatDoNotFitAreRefused()
    {
        var result = await Toolchain.CompileAsync("""
            function sum(...values: number[]): number { return values.length; } console.log(sum(...["bad"]));
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("number", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task AnAssignmentNamesBothSourceTypes()
    {
        var result = await Toolchain.CompileAsync("""
            const s: string = 3;
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("string", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task AFallthroughReturnIsDiagnosed()
    {
        var result = await Toolchain.CompileAsync("""
            function read(x: boolean): number { if (x) return 1; }
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("return", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task LambdaReturnAnnotationsAreChecked()
    {
        var result = await Toolchain.CompileAsync("""
            const read = (): number => "bad";
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("number", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ExportedDestructuringEvaluatesOnce()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            let calls = 0; function both(): [number, number] { ++calls; return [2,3]; }
            export const [a,b] = both(); console.log(calls, a, b);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("1 2 3", run.StandardOutput.TrimEnd());
    }

    [Fact]
    public async Task SatisfiesRejectsAnIncompatibleOperand()
    {
        var result = await Toolchain.CompileAsync("""
            const n = "bad" satisfies number;
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("number", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task CyclicInterfaceExtensionsProduceADiagnostic()
    {
        var result = await Toolchain.CompileAsync("""
            interface A extends B { x: number; } interface B extends A { y: number; } const a: A = { x: 1, y: 2 }; console.log(a.y);
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("base", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task AbsentValuesAreTestedAndReadThrough()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Point { readonly x: number; readonly y: number; }
            interface Shape { readonly name: string; readonly origin: Point | null; readonly weight: number | undefined; }
            function describe(s: Shape | null): string { return s?.name ?? "none"; }
            function absent(): Shape | null { return null; }
            const a: Shape = { name: "a", origin: { x: 1, y: 2 }, weight: 3 };
            const b: Shape = { name: "b", origin: null, weight: undefined };
            const none = absent();
            console.log(describe(a) + " " + describe(none));
            const ax = a.origin?.x ?? -1;
            const bx = b.origin?.x ?? -1;
            const w = (a.weight ?? 0) + (b.weight ?? 10);
            const len = none?.name.length;
            console.log(`ax=${ax} bx=${bx} w=${w} len=${len == null} ${len === undefined}`);
            const sure = a.origin!.y;
            let maybe: number | undefined = undefined;
            if (maybe == null) { maybe = 4; }
            console.log("sure " + sure + " maybe " + maybe);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("a none\nax=1 bx=-1 w=13 len=true true\nsure 2 maybe 4\n", run.StandardOutput);
    }
}
