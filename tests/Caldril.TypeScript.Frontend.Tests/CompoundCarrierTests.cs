namespace Caldril.TypeScript.Frontend.Tests;

public sealed class CompoundCarrierTests
{
    // Each source module constructs its payload inside a template. The other
    // module checks the contents and identity after each way of passing it.
    [Theory]
    [InlineData("(T | undefined)[]", "[v, undefined]", "p[0] === value && p[1] === undefined")]
    [InlineData("readonly (T | undefined)[]", "[v, undefined]", "p[0] === value && p[1] === undefined")]
    [InlineData("[number, T]", "[17, v]", "p[0] === 17 && p[1] === value")]
    [InlineData("[number, T | undefined]", "[17, v]", "p[0] === 17 && p[1] === value")]
    [InlineData("[T[], number[]]", "[[v], [17]]", "p[0][0] === value && p[1][0] === 17")]
    [InlineData("[Cell<T>, Cell<number>]", "[new Cell<T>(v), new Cell<number>(17)]", "p[0].item === value && p[1].item === 17")]
    [InlineData("{ item: T | undefined }", "{ item: v }", "p.item === value")]
    [InlineData("Cell<T | undefined>", "new Cell<T | undefined>(v)", "p.item === value")]
    [InlineData("(x: T | undefined) => T | undefined", "(x: T | undefined) => x", "p(value) === value && p(undefined) === undefined")]
    [InlineData("Map<string, T | undefined>", "new Map<string, T | undefined>().set('x', v)", "p.get('x') === value && p.get('missing') === undefined")]
    [InlineData("Set<T | undefined>", "new Set<T | undefined>().add(v).add(undefined)", "p.has(value) && p.has(undefined)")]
    [InlineData("Map<string, (T | undefined)[]>", "new Map<string, (T | undefined)[]>().set('x', [v])", "p.get('x')?.[0] === value")]
    [InlineData("(x: T | undefined) => T", "(x: T | undefined) => x === undefined ? v : x", "p(value) === value && p(undefined) === value")]
    [InlineData("Set<Cell<T | undefined>>", "new Set<Cell<T | undefined>>().add(new Cell<T | undefined>(v))", "Array.from(p)[0].item === value", true)]
    [InlineData("Map<string, [number, T | undefined]>", "new Map<string, [number, T | undefined]>().set('x', [17, v])", "p.get('x')?.[0] === 17 && p.get('x')?.[1] === value")]
    public async Task CallerSuppliesCompoundStorageAcrossModules(string type, string build, string check, bool checkedIndex = false)
    {
        var library = $$"""
            export class Cell<T> {
              item: T;
              constructor(item: T) { this.item = item; }
            }
            export type Payload<T> = {{type}};
            export function make<T>(v: T): Payload<T> { return {{build}}; }
            export class Field<T> {
              item: Payload<T>;
              constructor(v: T) { this.item = make<T>(v); }
            }
            export function pass<T>(p: Payload<T>): Payload<T> { return p; }
            export function nested<T>(p: Payload<T>): Cell<Payload<T>> {
              return new Cell<Payload<T>>(p);
            }
            export function visit<T>(create: () => Payload<T>, inspect: (p: Payload<T>) => boolean): boolean {
              return inspect(create());
            }
            """;
        var main = """
            import { Field, make, pass, nested, visit } from "./library.ts";
            import type { Payload } from "./library.ts";
            class Item { id = 42; }

            """;
        foreach (var (name, argument, value) in new[] {
            ("primitive", "number", "0"), ("union", "number | string", "'word'"), ("instance", "Item", "new Item()"),
        })
            main += $$"""

                function {{name}}(value: {{argument}}): void {
                  const inspect = (p: Payload<{{argument}}>): boolean => {{check}};
                  const original = make<{{argument}}>(value);
                  const parameter = pass<{{argument}}>(original);
                  const box = nested<{{argument}}>(original);
                  const field = new Field<{{argument}}>(value).item;
                  console.log(inspect(original), inspect(field), inspect(parameter), original === parameter, box.item === original,
                    visit<{{argument}}>(() => box.item, p => p === original && inspect(p)));
                }
                {{name}}({{value}});

                """;
        var run = checkedIndex
            ? await TypeScriptProjects.RunAsync(TestLevel.Level3, [], [("library.ts", library), ("app.ts", main)])
            : await Toolchain.CompileProjectAndRunAsync("main.ts", [("library.ts", library), ("main.ts", main)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(string.Concat(Enumerable.Repeat("true true true true true true\n", 3)), run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task AbsenceInWitnessedParametersAndResults()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Slot<T> {
              items: (T | undefined)[] = [];
              pick(value?: T): T | undefined { if (value !== undefined) return value; return undefined; }
              read(value?: { item: T }): T | undefined { return value?.item; }
              empty(): T | undefined { let x: T | undefined; return x; }
            }
            function check<T>(s: Slot<T>, value: T): void {
              console.log(s.pick() === undefined, s.pick(value) === value,
                s.read() === undefined, s.read({item: value}) === value, s.empty() === undefined);
            }
            check(new Slot<number>(), 0);
            check(new Slot<string>(), "");
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true true true true true\ntrue true true true true\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task LocalGenericArrowForwardsCarriersThroughItsCapture()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Slot<T> {
              items: (T | undefined)[];
              constructor(value: T) { this.items = [value]; }
            }
            function check<T>(value: T): boolean {
              let calls = 0;
              const get = <U>(slot: Slot<U>): (U | undefined)[] => { calls++; return slot.items; };
              const slot = new Slot<T>(value);
              const result = get(slot);
              return result === slot.items && result[0] === value && calls === 1;
            }
            console.log(check("text"), check(0));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true true\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task GenericOverrideBuildsTheBaseSlotsCarrier()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Base {
              build<T>(value: T): [number, T] { return [1, value]; }
            }
            class Derived extends Base {
              override build<U>(value: U): [number, U] { return [2, value]; }
            }
            function check(base: Base): void {
              const pair = base.build(0);
              console.log(pair[0], pair[1], base.build("s")[1]);
            }
            check(new Base());
            check(new Derived());
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("1 0 s\n2 0 s\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task EscapingGenericValueTakesWhatItsSignatureShows()
    {
        var result = await Toolchain.CompileAndRunAsync("""
            function build<T>(value: T): (T | undefined)[] { return [value]; }
            const stored: <U>(value: U) => (U | undefined)[] = build;
            console.log(stored("s")[0]);
            """);
        Assert.Equal("s\n", result.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task OperatorsInspectTheValueInsideAWitnessedUnion()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type Step<T> = { kind: "ok"; value: T } | { kind: "end"; stop: boolean };
            class Checks<T> {
              step: Step<T>;
              data: T[] | string;
              constructor(step: Step<T>, data: T[] | string) { this.step = step; this.data = data; }
              show(): void { console.log("value" in this.step, Array.isArray(this.data)); }
            }
            new Checks<number>({kind: "ok", value: 0}, [0]).show();
            new Checks<string>({kind: "end", stop: true}, "").show();
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true true\nfalse false\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task FiniteRecursiveCallCanPermuteNestedCarrierArguments()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function check<A, B>(a: A, b: B, swap: boolean): boolean {
              const pair: [A[], number[]] = [[a], [1]];
              return swap ? check<B, A>(b, a, false) : pair[0][0] === a;
            }
            console.log(check<number, string>(0, "s", true), check<string, number>("s", 0, true));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true true\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task RecursionWithANestedArrayArgumentTerminates()
    {
        var result = await Toolchain.RunLevel4Async("""
            function grow<T>(a: T, repeat: boolean): boolean {
              const pair: [T[], number[]] = [[a], [1]];
              return repeat ? grow<T[]>([a], false) : pair[0][0] === a;
            }
            console.log(grow(0, true));
            """);
        Assert.Equal((0, "true\n"), (result.ExitCode, result.StandardOutput));
    }
}
