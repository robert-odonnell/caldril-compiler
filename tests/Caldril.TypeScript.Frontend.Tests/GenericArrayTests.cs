namespace Caldril.TypeScript.Frontend.Tests;

// The elements of a T whose constraint is a readonly array are read at
// the type the caller's array holds them at, wherever the definition names T.
public sealed class GenericArrayTests
{
    private const string T = "<T extends readonly (string | number)[]>";

    [Theory]
    // where T is named
    [InlineData($"function t{T}(x: T) {{ const y: T = x; return y.length + String(y[0]); }}", "t([2]), t(['a'])", "12 1a")]
    [InlineData($"function t{T}(x: T | undefined) {{ return x?.[0]; }}", "t([2]), t(['a']), t(undefined)", "2 a undefined")]
    [InlineData($"function t{T}(x: T | null) {{ return x === null ? -1 : x[0]; }}", "t([2]), t(null)", "2 -1")]
    [InlineData($"function t{T}(x?: T) {{ return x ? x[0] : 'none'; }}", "t([2]), t()", "2 none")]
    [InlineData($"function t{T}(x: T[]) {{ return x.map(r => r.join('+')).join(); }}", "t([[2, 3], [4]]), t([['a']])", "2+3,4 a")]
    [InlineData($"function t{T}(x: {{ v: T }}) {{ const {{ v }} = x; return v[0]; }}", "t({ v: [2] }), t({ v: ['a'] })", "2 a")]
    [InlineData($"function t{T}(x: Map<string, T>) {{ return x.get('a')?.[0]; }}", "t(new Map([['a', [2]]]))", "2")]
    [InlineData($"function t{T}(f: () => T) {{ return f()[0]; }}", "t(() => [2])", "2")]
    [InlineData($"function t{T}(x: T): T {{ return x; }}", "t([2])[0]", "2")]
    [InlineData($"function t{T}(x: T) {{ const f = () => x[0]; return f(); }}", "t([2])", "2")]
    [InlineData($"function t{T}(x: T) {{ const f = {T}(y: T | undefined) => y?.length ?? -1; return f(x) + f(undefined); }}", "t([2, 3])", "1")]
    [InlineData($"class A{T} {{ constructor(readonly v: T) {{}} size() {{ return this.v.length; }} }} class B{T} extends A<T> {{ first() {{ return this.v[0]; }} }}",
        "new B([2]).first(), new B(['a']).size()", "2 1")]
    [InlineData($"class A {{ t{T}(x: T): number {{ return 0; }} }} class B extends A {{ override t{T}(x: T): number {{ return x.length; }} }} const a: A = new B();", "a.t([2])", "1")]
    [InlineData($"const t = {T}(x: T) => x[0];", "t([2]), t(['a'])", "2 a")]
    [InlineData("const t = <T extends readonly unknown[]>(x: T, n: number): number => n > 0 ? t([...x, n], n - 1) : x.length; function g() { return t([1], 0); }", "t(['a'], 2), g()", "3 1")]
    [InlineData("const t = <T extends readonly string[]>(x: T) => x.length; const u = t;", "t(['a']), u(['a', 'b'])", "1 2")]
    [InlineData("export const t = <T extends readonly string[]>(x: T) => x.length;", "t(['a'])", "1")]
    // what is read of it
    [InlineData($"function t{T}(x: T | undefined) {{ return x?.slice(1).concat('z').join() + ':' + x?.filter(e => typeof e === 'number').length + ':' + x?.indexOf(3); }}", "t([2, 3]), t(['a'])", "3,z:2:1 z:0:-1")]
    [InlineData($"function t{T}(x: T) {{ const y: T = x; const [a, ...b] = y; const {{ length }} = y; return String(a) + b.length + length; }}", "t([2, 3]), t(['a'])", "212 a01")]
    [InlineData($"function t{T}(x: T) {{ let a: string | number, r: (string | number)[]; [a, ...r] = x; return String(a) + r.length; }}", "t([2, 3])", "21")]
    [InlineData($"function t{T}(x: T | undefined) {{ let n = 0; for (const e of x ?? []) n++; return n + new Set(x ?? []).size + (x ?? []).length; }}", "t([2, 2]), t(undefined)", "5 0")]
    [InlineData($"function t{T}(x: T, c: boolean) {{ const y = c ? x : []; return y.map(e => e).length; }}", "t([2], true), t([2], false)", "1 0")]
    [InlineData("function t<T extends readonly unknown[]>(x: T | undefined) { return x ?? []; }", "t([2]).length, t(['a'])[0]", "1 a")]
    [InlineData("function t<T extends readonly { a: number }[]>(x: T | undefined) { return x?.[0].a; }", "t([{ a: 1, b: 2 }])", "1")]
    [InlineData($"function t{T}(x: T) {{ const y: T = x; return y[1]; }} const p: [string, number] = ['a', 1];", "t(p)", "1")]
    // what it is passed to
    [InlineData($"function u{T}(y: T | undefined) {{ return y?.[0]; }} function t{T}(x: T) {{ return u(x); }}", "t([2])", "2")]
    [InlineData($"function t{T}(x: T | undefined) {{ return x?.length; }} function g(n: number[] | string[]) {{ return t(n); }}", "g([1, 2])", "2")]
    [InlineData($"function u(y: readonly (string | number)[]) {{ return y[0]; }} function t{T}(x: {{ v?: T }}) {{ return x.v ? u(x.v) : 0; }}", "t({ v: ['a'] })", "a")]
    [InlineData("function t<T extends readonly unknown[]>(x: T, n: number): number { return u(x, n); } function u<T extends readonly unknown[]>(y: T, n: number): number { const z: T = y; return n > 0 ? t(z, n - 1) : z.length; }", "t([2, 3], 2)", "2")]
    public async Task AnArrayIsReadAsTheCallerHoldsIt(string declarations, string printed, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $"{declarations}\nconsole.log({printed});");
        Assert.Equal(expected + "\n", run.StandardOutput);
    }

    [Fact]
    public async Task AStoredEmptyArrayProvidesTheFallback()
    {
        var run = await Toolchain.RunLevel4Async($"function t{T}(x: T | undefined) {{ const e: never[] = []; return (x ?? e).length; }} console.log(t([1, 2]), t(undefined));");
        Assert.Equal((0, "2 0\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task AReadonlyElementConstraintSupportsARead()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value,
            "function t<T extends readonly { a: number; s?: string }[]>(x: T) { return x[0].a; } console.log(t([{ a: 1, s: 'q' }]));");
        Assert.Equal((0, "1\n"), (run.ExitCode, run.StandardOutput));
    }

    // A library's contract states only the type parameters its source declares. An export that reads its
    // T without one more still builds, and reads an array that is stored as its constraint's is.
    [Fact]
    public async Task ALibraryExportsAFunctionThatReadsItsArray()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Arrays", [], ("arrays.ts", """
            type Texts = readonly string[];
            export function optional<T extends Texts>(x: T | undefined) { return x?.[0] ?? "none"; }
            export function omitted<T extends Texts>(x?: T) { return x ? x.length : 0; }
            export function local<T extends Texts>(x: T) { const y: T = x; return y[0]; }
            export function field<T extends Texts>(x: { v: T }) { return x.v[0]; }
            export function rows<T extends Texts>(x: T[]) { return x[0].length; }
            export function result<T extends Texts>(f: () => T) { return f()[0]; }
            export function closure<T extends Texts>(x: T) { const f = () => x[0]; return f(); }
            export function mapped<T extends Texts>(x: T | undefined) { return x ? x.map(e => e + "!").join() : ""; }
            function first<T extends Texts>(x: T | undefined) { return x ? x[0] : ""; }
            export { first as renamed };
            export function forwarded<T extends Texts>(x: T) { return first(x); }
            export class Held<T extends Texts> { constructor(readonly v: T) {} first() { return this.v[0]; } }
            class Hidden { size<T extends Texts>(x: T | undefined) { return x ? x.length : 0; } }
            export const hidden = new Hidden();
            // A function the library keeps to itself reads the array as its caller holds it.
            function own<T extends readonly (string | number)[]>(x: T | undefined) { return x?.[0]; }
            export function numbers() { return own([7]); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { optional, omitted, local, field, rows, result, closure, mapped, renamed, forwarded, Held, hidden, numbers } from "Arrays/arrays.ts";
            const a = ["a", "b"];
            console.log(optional(a), optional(undefined), omitted(a), omitted(), local(a), field({ v: a }), rows([a]), result(() => a));
            console.log(closure(a), mapped(a), renamed(a), forwarded(a), new Held(a).first(), hidden.size(a), numbers());
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("a none 2 0 a a 2 a\na a!,b! a a a 2 7\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // A published definition reads and writes its array as the constraint says, and says so in its declarations.
    [Theory]
    [InlineData("export function t<T extends Texts>(x: T | undefined) { let n = 0; if (x) for (const e of x) n += e.length; return n; }", "t(['a', 'bc']), t(undefined)", "3 0")]
    [InlineData("export function t<T extends Texts>(x: T | null | undefined) { let r = ''; for (const e of x ?? []) r += e; const [a = 'none'] = x ?? []; return r + a; }", "t(['a']), t(null)", "aa none")]
    [InlineData("export function t<T extends Texts>(x: T | undefined) { if (!x) return ''; const [a, ...r] = x; let b = ''; [b] = x; return a + b + r.length; }", "t(['a', 'b']), t(undefined)", "aa1 ")]
    [InlineData("export function t<T extends Texts>([a]: T) { return a; }", "t(['a'])", "a")]
    [InlineData("export function t<T extends Texts>(x: T | undefined) { return x ?? []; }", "t(['a']).length, t(undefined).length", "1 0")]
    [InlineData("export function t<T extends Texts>(x: T | undefined) { return (x || []).length + (x ? x : []).map(e => e + '!').join() + new Set(x ?? []).size; }", "t(['a', 'a'])", "2a!,a!1")]
    [InlineData("export function t<T extends Texts>(x: T | undefined) { const y: Texts = x ?? []; return [...y, ...(x ?? [])].concat(y).length + Array.from(x ?? []).length; }", "t(['a'])", "4")]
    [InlineData("export function t<T extends readonly number[]>(x: T) { return Math.max(...x) + x[0]; }", "t([1, 3])", "4")]
    [InlineData("export function t<T extends Texts>(x: T): T[number] { return x[0]; }", "t(['a', 'b'] as const)", "a")]
    [InlineData("export function t<T extends string[]>(x: T) { x.push('z'); return x; }", "t(['a']).length", "2")]
    [InlineData("export const t = <T extends Texts>(x: T | undefined) => { let n = 0; for (const e of x ?? []) n++; return n; };", "t(['a'])", "1")]
    [InlineData("class A<T extends Texts> { constructor(readonly v: T) {} n() { let n = 0; for (const e of this.v) n++; return n + this.v[0]; } } export const t = (x: string[]) => new A(x).n();", "t(['a'])", "1a")]
    // One that only hands the array on takes any.
    [InlineData("export function t<T extends readonly unknown[]>(x: T): T { const y = x; const o: { v: T } = { v: y }; return o.v; }", "t([1])[0], t(['a'])[0]", "1 a")]
    [InlineData("export function t<T extends readonly unknown[]>(x: T) { return x.length; }", "t<(string | number)[]>([1, 'a']), t<unknown[]>([1])", "2 1")]
    [InlineData("export function t<T extends readonly (string | undefined)[]>(x: T) { return x.length; }", "t(['a'])", "1")]
    public async Task ALibraryReadsAnArrayAsItsConstraintSays(string library, string printed, string expected)
    {
        var project = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Arrays", [], ("arrays.ts", "type Texts = readonly string[];\n" + library));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [project], [("app.ts", $"import {{ t }} from 'Arrays/arrays.ts';\nconsole.log({printed});")]);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected + "\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // A definition that reads its array as its constraint's takes any caller's array, and reads each element as the caller holds it.
    [Theory]
    [InlineData("export function t{W}(x: T) { const y: readonly (string | number)[] = x; return y; }", "t([1]).join(), t(['a', 2]).length", "1 2")]
    [InlineData("export const t = {W}(x: T) => x.length;", "t([1])", "1")]
    [InlineData("export class t{W} { constructor(readonly v: T) {} n() { return this.v[0]; } }", "new t([1]).n()", "1")]
    [InlineData("class A { n{W}(v: T) { return v[0]; } static s{W}(v: T) { return v[0]; } } export const t = new A();", "t.n([1])", "1")]
    [InlineData("class A{W} { constructor(readonly v: T) {} n() { return this.v.length; } } export function t() { return new A([1]).n(); }", "t()", "1")]
    [InlineData("class A { n<T extends readonly unknown[]>(v: T | undefined) { return v ? v.length : 0; } } export function t() { return new A().n([1]); }", "t()", "1")]
    public async Task ALibraryReadsAnArrayOfOtherElements(string library, string printed, string expected)
    {
        const string W = "<T extends readonly (string | number)[]>";
        var project = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Arrays", [], ("arrays.ts", library.Replace("{W}", W, StringComparison.Ordinal)));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [project], [("app.ts", $"import {{ t }} from 'Arrays/arrays.ts';\nconsole.log({printed});")]);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected + "\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }
}
