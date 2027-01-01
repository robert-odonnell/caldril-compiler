using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// Ordinary TypeScript that the profile accepted and lowering had no case for (an internal error),
// and the forms of the same kind that the profile refuses with a repair instead.
public sealed class AcceptedFormsTests
{
    // spec: CMP-HIL-005(4,9)
    [Fact]
    public async Task AnInferredLetCanKeepTheFallbackOfAMissingElement()
    {
        var run = await Toolchain.RunLevel4Async("""
            function show(a: number[]) {
                let q = a[1] ?? null;
                console.log(q, q === null, q ?? 7);
            }
            show([]);
            show([1, 0]);
            """);
        Assert.Equal((0, "null true 7\n0 false 0\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("function f(x: string | undefined) { return Number(x); } console.log(f('2'), f(''), f(undefined));", "2 0 NaN")]
    [InlineData("function f(x: string | null) { return Number(x); } console.log(f('3'), f(null));", "3 0")]
    [InlineData("class C { static f?: (x: number) => number; } console.log(C.f?.(2)); C.f = x => x + 1; console.log(C.f?.(2));", "undefined\n3")]
    [InlineData("const f: (...xs: number[]) => number = (x?: number, y?: number) => (x ?? 0) + (y ?? 0); console.log(f(), f(1), f(2, 3, 4));", "0 1 5")]
    public async Task OptionalValuesInCalls(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    // spec: CMP-HIL-005(3,8)
    [Theory]
    [InlineData("type T = [string, number] | [number, string]; function isFirst(x: T): x is [string, number] { return true; } function f(x: T) { if (isFirst(x)) console.log(x[0].toUpperCase()); } f([1, 'x']);")]
    [InlineData("function pair(x: unknown): x is [number, string] | [string, number] { return true; } function f(x: unknown) { if (pair(x)) console.log(x[0]); } f([1, 2]);")]
    public async Task AnUncheckableTuplePredicateIsRefused(string source)
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Contains(result.Diagnostics.Items, d => d.IsError && d.Message.Contains("tuple positions"));
    }

    private static async Task<string> RunAsync(string source)
    {
        var result = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal("", result.StandardError);
        return result.StandardOutput;
    }

    private static async Task RefusedAsync(string source, DiagnosticRefusal kind, string message, string at)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.False(result.Succeeded);
        var described = string.Join("\n", result.Diagnostics.Items);
        var error = Assert.Single(result.Diagnostics.Items, static d => d.Severity == DiagnosticSeverity.Error);
        Assert.True(error.Message.Contains(message, StringComparison.Ordinal), described);
        Assert.Equal(kind, error.Refusal);
        Assert.Equal(at, source.Substring(error.Span.Start, error.Span.Length));
    }

    [Fact]
    public async Task AUnionOfStringsAndArraysReadsAndTruncates()
    {
        Assert.Equal("2 1 b 7\n2 3 undefined\n1 0 1\n4 g m s\n", await RunAsync("""
            const length = (x: string | number[]) => x.length;
            const second = (x: string | number[]) => x[1];
            console.log(length("ab"), length([1]), second("ab"), second([1, 7]));
            const optional = (x?: string | number[]) => x?.length;
            console.log(optional([1, 2]), optional("abc"), optional());
            function cut(u: number[] | string[], to: number) { u.length = to; u.length--; return u.length; }
            const texts = ["a", "b", "c"];
            console.log(cut(texts, 2), cut([1, 2], 1), texts.length);
            class Box<T> { constructor(public label: T) {} }
            const sized = (x: { length: number } | Uint8Array) => x.length;
            const label = (x: Box<string> | { label: string }) => x.label;
            const message = (x: Error | { message: string }) => x.message;
            console.log(sized(new Uint8Array(4)), label(new Box("g")), message(new Error("m")), message({ message: "s" }));
            """));
    }

    [Fact]
    public async Task AUnionOfPrimitivesHasText()
    {
        Assert.Equal("1 a undefined\n", await RunAsync("""
            const text = (x: number | string) => x.toString();
            const maybe = (x?: number | string) => x?.toString();
            console.log(text(1), text("a"), maybe());
            """));
    }

    [Fact]
    public async Task APatternStoresAsAnAssignmentDoes()
    {
        Assert.Equal("1 2 5 4 9\n6 1\n", await RunAsync("""
            const table: Record<string, number> = {};
            [table["a"], table.b] = [1, 2];
            ({ q: table["c"] } = { q: 5 });
            const fixed: Record<"x" | "y", number> = { x: 0, y: 0 };
            const key: "x" | "y" = "y";
            [fixed[key]] = [4];
            const row = { m: 0, n: 0 };
            function set<K extends "m" | "n">(k: K) { [row[k]] = [9]; }
            set("m");
            console.log(table["a"], table["b"], table["c"], fixed.y, row.m);
            class Cell { held = 0; get v(): number { return this.held; } set v(x: number) { this.held = x * 2; } }
            const cell = new Cell(), xs = [1, 2, 3];
            [cell.v, xs.length] = [3, 1];
            console.log(cell.v, xs.length);
            """));
    }

    [Fact]
    public async Task APatternReadsTheDataMembersOfLibraryObjects()
    {
        Assert.Equal("1 2 0\nm RangeError r\n4 5 2 1\n", await RunAsync("""
            const { size } = new Map<string, number>([["a", 1]]);
            let count = 0;
            ({ size: count } = new Set<number>([1, 2]));
            function entries({ size }: ReadonlyMap<string, number>): number { return size; }
            console.log(size, count, entries(new Map<string, number>()));
            const { message, name } = new RangeError("m");
            let text = "";
            ({ message: text } = new Error("r"));
            console.log(message, name, text);
            class Box<T> { constructor(public v: T) {} }
            const { v } = new Box(4);
            let w = 0, index = 0;
            ({ v: w } = new Box(5));
            const measure = (x: string | number[]) => { const { length } = x; return length; };
            const found = /a/.exec("ba");
            if (found) ({ index } = found);
            console.log(v, w, measure("ab"), index);
            """));
    }

    [Fact]
    public async Task AnElementMayHoldTheResultOfACallThatReturnsNothing()
    {
        Assert.Equal("undefined undefined\n", await RunAsync("""
            function nothing(): void {}
            const [a] = [nothing()];
            const { b } = { b: nothing() };
            console.log(typeof a, typeof b);
            """));
    }

    // An operand that may be absent copies nothing when it is, and leaves an earlier member.
    [Fact]
    public async Task ASpreadOperandMayBeAbsentOrGeneric()
    {
        Assert.Equal("undefined d,1 d,2 e\n0 1 s\n3 4\n", await RunAsync("""
            function merge(o: { a: number; b?: string } | null): string { const r = { b: "d", ...o }; return `${r.a} ${r.b}`; }
            console.log([merge(null), merge({ a: 1 }), merge({ a: 2, b: "e" })].join());
            class Point { x = 1; y?: string = "s"; }
            const placed = (p?: Point) => ({ x: 0, ...p });
            console.log(placed().x, placed(new Point()).x, placed(new Point()).y);
            class Box<T> { constructor(public v: T) {} }
            const copy = { ...new Box(3) };
            const { ...rest } = new Box(4);
            console.log(copy.v, rest.v);
            """));
    }

    [Fact]
    public async Task InTestsAUnionWithAnArray()
    {
        Assert.Equal("false true\ntrue false true\n", await RunAsync("""
            const a = (x: { a: number } | number[]) => "a" in x;
            console.log(a([1]), a({ a: 1 }));
            const sized = (x: { a: number; length?: number } | number[]) => "length" in x;
            console.log(sized([1]), sized({ a: 1 }), sized({ a: 1, length: 2 }));
            """));
    }

    [Fact]
    public async Task ALibraryFunctionTakesATypeParameterAtItsPrimitiveConstraint()
    {
        Assert.Equal("1 1 3 3\n1 1 b 2 1.5\n", await RunAsync("""
            const parse = <T extends string | number>(x: T): number => Number(x);
            const count = <T extends boolean | bigint>(x: T): number => Number(x);
            const hex = <T extends "1" | "0x3">(x: T): number => Number(x);
            console.log(parse("1"), count(true), count(3n), hex("0x3"));
            function use<T extends number>(xs: number[], s: string, n: T): string {
              return `${xs.slice(n).length} ${xs.splice(n, 1).length} ${s.slice(n)} ${Math.max(n, 2)} ${Math.abs(n) / 2 + 1}`;
            }
            console.log(use([1, 2], "ab", 1));
            """));
    }

    [Fact]
    public async Task AReadonlyGenericArrayTakesSpreadArguments()
    {
        Assert.Equal("1,2,3 1,8,9\n", await RunAsync("""
            const join = <T extends readonly number[]>(xs: T, ys: number[][]): string => xs.concat(...ys).join();
            const insert = <T extends readonly number[]>(xs: T, ys: Set<number>): string => xs.toSpliced(1, 1, ...ys).join();
            console.log(join([1], [[2], [3]]), insert([1, 2], new Set<number>([8, 9])));
            """));
    }

    [Fact]
    public async Task AnAggregateErrorCopiesAUnionOfArrays()
    {
        Assert.Equal("1 2\n", await RunAsync("""
            const make = (errors: Error[] | string[]) => new AggregateError(errors).errors.length;
            console.log(make([new Error("a")]), make(["x", "y"]));
            """));
    }

    [Fact]
    public async Task AnOverloadedConstructorValueFillsARestParameter()
    {
        Assert.Equal("1 12\n", await RunAsync("""
            class Sum {
              total: number;
              constructor(a: number);
              constructor(a: number, b: number);
              constructor(a: number, ...rest: number[]) { this.total = a + rest.length * 10 + (rest.length > 0 ? rest[0] - 1 : 0); }
            }
            const one: new (a: number) => Sum = Sum, two: new (a: number, b: number) => Sum = Sum;
            console.log(new one(1).total, new two(1, 2).total);
            """));
    }

    [Fact]
    public async Task AGenericClassIsConstructedWithoutArgumentsAndItsAccessorsAreReachedThroughSuper()
    {
        Assert.Equal("0\n10\nq\n", await RunAsync("""
            class List<T> { items: T[] = []; }
            const empty: List<number> = new List;
            console.log(empty.items.length);
            class Held<T> { constructor(private held: T) {} get v(): T { return this.held; } set v(x: T) { this.held = x; } }
            class Counted extends Held<number> {
              override get v(): number { return super.v + 1; }
              override set v(x: number) { super.v = x * 2; super.v += 1; }
            }
            class Same<T> extends Held<T> { override get v(): T { return super.v; } override set v(x: T) { super.v = x; } }
            const c = new Counted(1); c.v = 4;
            const s = new Same<string>("a"); s.v = "q";
            console.log(c.v);
            console.log(s.v);
            """));
    }

    // The base's slot holds a bridge that converts between the two methods' types.
    [Fact]
    public async Task AClosedClassOverridesAGenericBaseAtOtherTypes()
    {
        Assert.Equal("7 4\na ax2 Dax3\nD 1\n", await RunAsync("""
            class Base<T> { m(x: T): T { return x; } v(x: T): void { console.log("Base"); } }
            class Zero extends Base<number | undefined> {
              override m(x: number | undefined): number { return x ?? 7; }
              override v(x: number | undefined): number { return 1; }
            }
            const b: Base<number | undefined> = new Zero();
            console.log(b.m(undefined), new Zero().m(3) + 1);
            class Finder<T> { find(x: T, n?: number): T | undefined { return x; } }
            class Text extends Finder<string> { override find(x: string, n?: number): string | undefined { return `${x}x${n}`; } }
            class Deep extends Text { override find(x: string): string { return "D" + super.find(x, 3); } }
            const finders: Finder<string>[] = [new Finder<string>(), new Text(), new Deep()];
            console.log(finders.map(f => f.find("a", 2)).join(" "));
            b.v(1);
            console.log("D", new Zero().v(1));
            """.Replace("            b.v(1);\n", "", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task AMethodThatOnlyThrowsSuppliesAnyResult()
    {
        Assert.Equal("not implemented\n", await RunAsync("""
            interface I { m(): number; }
            const o: I = { m() { throw new Error("not implemented"); } };
            try { o.m(); } catch (e) { if (e instanceof Error) console.log(e.message); }
            """));
    }

    // TypeScript gives each literal of an array the other literals' members as undefined.
    [Fact]
    public async Task ObjectLiteralsWithDifferentMembersShareAnArray()
    {
        Assert.Equal("2\n", await RunAsync("""
            const rows = [{ foo: 0, m() { return 7; } }, { bar: 1 }];
            console.log(rows.length);
            """));
    }

    [Fact]
    public async Task ATupleSpreadsIntoAnImportedFunction()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Points", [], ("point.ts", """
            export class Point {
                constructor(public x: number, public y: number) {}
                move(dx: number, dy: number): void { this.x += dx; this.y += dy; }
                sum(): number { return this.x + this.y; }
            }
            export function scale(value: number, times: number): number { return value * times; }
            """));
        var result = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { Point, scale } from "Points/point.ts";
            const pair: [number, number] = [3, 4];
            const p = new Point(...pair);
            p.move(...pair);
            console.log(scale(...pair), scale(2, ...[5]), p.sum());
            """)]);
        Assert.Equal("", result.StandardError);
        Assert.Equal("12 10 14\n", result.StandardOutput);
    }

    [Theory]
    [InlineData("const a = [1]; const k: \"0\" = \"0\"; console.log(a[k]);", "An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.", "a[k]")]
    [InlineData("const a = new Uint8Array(1); const k: \"0\" = \"0\"; console.log(a[k]);", "A lookup that assumes the key exists is not in Caldril at level 4. Check key in object before reading object[key], or handle undefined at the read.", "a[k]")]
    [InlineData("const o: { a: number; m(): number } = { a: 1, m() { return 2; } }; const { a, ...r } = o; console.log(a);", "Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.", "...r")]
    [InlineData("interface I { x: number; readonly y?: number } class C { x = 1; } class D extends C { y = \"s\"; } const c: C = new D(); const i: I = c; console.log(i.x);", "Assuming an undeclared optional member has the requested type is not in Caldril at level 4. The source type is 'C' and the destination is 'I'. Declare the optional member in the source type.", "c")]
    [InlineData("class A { v = 1; } const o = { A }; class B extends o.A {} console.log(new B().v);", "Choosing a base class at run time is not in Caldril at level 4. Extend a named class or a const alias of it.", "class B extends o.A {}")]
    public async Task AFormOutsideTheProfileSaysWhatToWrite(string source, string message, string at) =>
        await RefusedAsync(source, DiagnosticRefusal.OutOfProfile, message, at);

    [Theory]
    [InlineData("const a: number[] | undefined = [1]; console.log(a?.[\"length\"]);", "1")]
    [InlineData("class A { m() { return 1; } } class B extends A { override m = () => 2; } console.log(new B().m());", "2")]
    [InlineData("class A { m() { return 1; } } class B extends A { constructor(override m: () => number) { super(); } } console.log(new B(() => 2).m());", "2")]
    [InlineData("abstract class A { abstract get v(): number; } class B extends A { v = 2; } console.log(new B().v);", "2")]
    [InlineData("interface P { x: number } interface Q { y: number } function f<T extends P | Q>(t: T): number { return \"x\" in t ? t.x : t.y; } class R { x = 1; y = 2; } console.log(f<R>(new R()));", "1")]
    [InlineData("function f<T extends { length: number }>(t: T): number { const { length } = t; return length; } function g<U extends { length: number }>(u: U): number { return f(u); } console.log(g(\"ab\"));", "2")]
    public async Task AFormerRefusalHasAnObservableResult(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    // A variadic tuple's generic method, as in TypeScript's own partiallyNamedTuples2 case.
    [Fact]
    public async Task AStructuralGenericMethodOfAVariadicTupleIsCalled() =>
        Assert.Equal("2\n", await RunAsync("""
            interface MultiKeyMap<Keys extends readonly unknown[], Value> {
              get<Key extends GetKeys<Keys>>(...key: Key): GetResult<Keys, Key, Value>;
            }
            type GetKeys<Keys extends readonly unknown[]> = Keys extends [...infer Remain, infer _] ? Keys | GetKeys<Remain> : Keys;
            type GetResult<Id extends readonly unknown[], Args extends GetKeys<Id>, Value> =
              Args extends Id ? Value | undefined : Id extends [...Args, ...infer Rest] ? Iterable<[...Rest, Value]> : never;
            function take(x: MultiKeyMap<[id1: string, id2: string], object>): unknown { return x.get("a", "b"); }
            class M { get(...k: unknown[]): any { return k.length; } }
            console.log(take(new M()));
            """));

    // A constraint nothing reads through needs no view of the argument.
    [Fact]
    public async Task AnUnreadConstraintTakesAnyArgument()
    {
        Assert.Equal("ab 2\n", await RunAsync("""
            function same<T extends { length: number }>(x: T): T { return x; }
            console.log(same("ab"), same([1, 2]).length);
            """));
    }
}
