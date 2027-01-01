namespace Caldril.TypeScript.Frontend.Tests;

// spec: CMP-HIL-006(9). An erased type argument cannot establish an assertion of T.
public sealed class GenericAbsentValueTests
{
    private static readonly string[] Forms =
    [
        "function f<T>(xs: T[]): T { return xs.at(9) as T; }",
        "function f<T>(xs: T[]): T { return undefined as T; }",
        "function f<T>(xs: T[]): T { return new Map<string, T>().get(\"a\") as T; }",
        "function f<T>(xs: T[]): T { return xs.find((x) => false) as T; }",
        "function f<T>(xs: T[]): T { const o: { v?: T } = {}; const p: { v: T | undefined } = { v: undefined }; p.v = o.v as T; return p.v as T; }",
        "class C<T> { at(xs: T[]): T { return xs.at(9) as T; } } function f<T>(xs: T[]): T { return new C<T>().at(xs); }",
        "function g<O, K extends keyof O>(m: Map<K, O[K]>, k: K): O[K] { return m.get(k) as O[K]; } function f<T>(xs: T[]): T { return g<{ a: T }, \"a\">(new Map<\"a\", T>(), \"a\"); }",
        "function f<T>(xs: T[]): T { const t: [number, T?] = [1]; const [, x] = t; return x as T; }",
        "function f<T>(xs: T[]): T | bigint { return xs.at(9) as T | bigint; }",
    ];

    [Theory]
    [InlineData("number")]
    [InlineData("boolean")]
    [InlineData("string")]
    [InlineData("bigint")]
    [InlineData("number | string")]
    [InlineData("{ a: number }")]
    [InlineData("A")]
    [InlineData("number[]")]
    [InlineData("() => number")]
    [InlineData("number | undefined")]
    [InlineData("string | undefined")]
    [InlineData("A | undefined")]
    [InlineData("unknown")]
    public async Task AnAssertionOfAnErasedParameterCannotCheckAMissingValue(string given)
    {
        foreach (var form in Forms)
        {
            var source = $"class A {{ a = 1; }} {form} console.log(f<{given}>([]) === undefined);";
            var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, source);
            Assert.Null(compilation.Image);
            var error = Assert.Single(compilation.Diagnostics.Items);
            Assert.Equal(Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile, error.Refusal);
            Assert.Equal("Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.", error.Message);
            Assert.Contains(" as ", source[error.Span.Start..error.Span.End]);
        }
    }

    // A position that the tuple leaves out, wherever its pattern stands.
    [Theory]
    [InlineData("function f<T>(t: [number, T?]): void { const [n, x] = t; console.log(n, x === undefined); } f<string>([1]); f<number>([1, 2]);", "1 true\n1 false\n")]
    [InlineData("function f([n, x]: [number, string?]): void { console.log(n, x); } f([1]); f([1, \"a\"]);", "1 undefined\n1 a\n")]
    [InlineData("const ts: [number, string?][] = [[1], [2, \"b\"]]; for (const [n, x] of ts) console.log(n, x);", "1 undefined\n2 b\n")]
    [InlineData("const o: { t: [number, string?] } = { t: [1] }; const { t: [n, x] } = o; console.log(n, x);", "1 undefined\n")]
    [InlineData("const o: { t: [number, string?] } = { t: [1] }; let n = 0, x: string | undefined = \"q\"; ({ t: [n, x] } = o); console.log(n, x);", "1 undefined\n")]
    public async Task APatternTakesUndefinedForAPositionLeftOut(string source, string expected) =>
        Assert.Equal(expected, (await Toolchain.CompileAndRunAsync(source)).StandardOutput);

    // `(x = d) => …` where `(x?: T) => string` is wanted: what T is given settles the slot of both.
    [Theory]
    [InlineData("function g<T>(f: (x?: T) => string): string { return f(); } function h<T>(d: T, s: (x: T) => string): string { return g<T>((x = d) => s(x)); }")]
    [InlineData("function g<T>(f: (x?: T) => string): string { return f(); } function h<T>(d: T, s: (x: T) => string): string { return g<T>((x: T = d) => s(x)); }")]
    [InlineData("function g<T>(f: (x?: T) => string): string { return f(); } function h<T>(d: T, s: (x: T) => string): string { const k: (x?: T) => string = (x = d) => s(x); return g<T>(k); }")]
    [InlineData("function g<T>(f: (a: T, x?: T) => string, a: T): string { return f(a); } function h<T>(d: T, s: (x: T) => string): string { return g<T>((a, x = a) => s(x), d); }")]
    [InlineData("function g<T>(f: (x?: T | string) => string): string { return f(); } function h<T>(d: T, s: (x: T | string) => string): string { return g<T>((x = d) => s(x)); }")]
    [InlineData("class Q<T> { constructor(readonly f: (x?: T) => string) { } } function h<T>(d: T, s: (x: T) => string): string { return new Q<T>((x = d) => s(x)).f(); }")]
    public async Task ACallbackWithADefaultTakesAnOptionalArgument(string source) =>
        Assert.Equal("4 a false undefined\n", (await Toolchain.CompileAndRunAsync(source +
            " console.log(h(4, (x) => `${x}`), h(\"a\", (x) => `${x}`), h(false, (x) => `${x}`), h<number | undefined>(undefined, (x) => `${x}`));")).StandardOutput);

    [Theory]
    [InlineData("function f<T extends number | string>(x: T): string { return \"\" + x; } console.log(f(1), f(\"a\"));", "1 a\n")]
    [InlineData("function f<T extends number | string | boolean>(x: T): string { let s = \"a\"; s += x; return s + x; } console.log(f(1), f(\"b\"), f(true));", "a11 abb atruetrue\n")]
    [InlineData("function f<T extends string | null>(x: T): string { return \"a\" + x; } console.log(f(\"b\"), f(null));", "ab anull\n")]
    [InlineData("function f<T extends bigint | undefined>(x: T): string { return x + \"!\"; } console.log(f(2n), f(undefined));", "2! undefined!\n")]
    [InlineData("function f<T extends string | null>(x: T): string { if (x !== null) return x + \"!\"; return \"n\"; } console.log(f(\"a\"), f(null));", "a! n\n")]
    [InlineData("class C<K extends string | number> { constructor(readonly k: K) { } s(): string { return \"k\" + this.k; } } console.log(new C(1).s(), new C(\"z\").s());", "k1 kz\n")]
    public async Task AValueOfAUnionConstraintJoinsAString(string source, string expected) =>
        Assert.Equal(expected, (await Toolchain.CompileAndRunAsync(source)).StandardOutput);
}
