namespace Caldril.TypeScript.Frontend.Tests;

// spec: CMP-HIL-005(1,3,6,7). A read whose own expression tests for absence gives undefined for a
// missing key or a position outside an array, a typed array or a string. Any other read traps.
public sealed class TestedReadTests
{
    private static async Task PrintsAsync(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected.ReplaceLineEndings("\n") + "\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public Task CountingCounts() => PrintsAsync("""
        const r: Record<string, number> = {};
        for (const k of ["a", "b", "a"]) r[k] = (r[k] ?? 0) + 1;
        r.name = (r.name ?? 10) + 1;
        r["c"] ??= 5;
        r.c ??= 6;
        const got = (r.d ??= 7) + 1;
        console.log(JSON.stringify(r), got);
        const groups: Record<string, string[]> = {};
        for (const word of ["ann", "bob", "al"]) (groups[word.slice(0, 1)] ??= []).push(word);
        console.log(groups.a.join(), groups.b.join());
        """, """
        {"a":2,"b":1,"name":11,"c":5,"d":7} 8
        ann,al bob
        """);

    [Fact]
    public Task ATestedDictionaryReadIsUndefinedForAMissingKey() => PrintsAsync("""
        class P { constructor(readonly n: number) {} twice(): number { return this.n * 2; } }
        class Q extends P { }
        const r: Record<string, number> = { a: 1 };
        const [a, z] = ["a", "z"];
        console.log(r[z] ?? r["y"] ?? 9, r[z] ?? r[a] ?? 9, (r[z]) ?? 3, r.z ?? 4, r[a] ?? 5);
        console.log(r[z] === undefined, r[z] !== undefined, undefined === (r.z), r[a] === undefined, r.a !== undefined);
        console.log(r[z] == null, r[z] != null, null == r.z, r[a] == null, r[z] == undefined);
        const ps: Record<string, P> = { a: new P(2) };
        console.log(ps[z]?.n ?? -1, ps[a]?.n ?? -1, ps.z?.twice() ?? -1, ps.a?.twice(), ps[z]?.n === undefined, ps[z]?.n == null);
        console.log((ps[z] ?? new Q(8)).n, (ps[z] ?? ps[a]).n);
        const fs: Record<string, () => number> = { a: () => 6 };
        console.log(fs[z]?.() ?? 0, fs.a?.());
        fs[z]?.();
        const texts: Record<string, string> = { a: "x" };
        console.log(texts[z] ?? "none", texts[z]?.length ?? 0, texts[z] === undefined ? "gone" : texts[z]);
        const flags: Record<string, boolean> = { a: false };
        console.log(flags[a] ?? true, flags[z] ?? true, flags.a === undefined);
        const lists: Record<string, number[]> = { a: [1, 2] };
        console.log(lists[z]?.length ?? 0, lists[a]?.[1], lists[z]?.[1] ?? 3, (lists[z] ?? []).length);
        const maybe: Record<string, number> | undefined = r[a] === 1 ? r : undefined;
        console.log(maybe?.[z] ?? 8, maybe?.a);
        if (r[z] === undefined) r[z] = 12;
        console.log(r[z]);
        const counters: { [key: string]: { count: number } } = {};
        (counters.q ??= { count: 0 }).count++;
        console.log(counters.q.count, (counters.z ?? { count: 9 }).count, counters.z === undefined);
        class Tally { counts: Record<string, number> = {}; add(k: string): void { this.counts[k] = (this.counts[k] ?? 0) + 1; } }
        const tally = new Tally();
        tally.add("p");
        tally.add("p");
        console.log(tally.counts.p);
        const nested: Record<string, Record<string, number>> = { a: { b: 1 } };
        console.log(nested[z]?.b ?? 5, nested[a]?.z ?? 2, nested[a]?.b);
        """, """
        9 1 3 4 1
        true false true false true
        true false true false true
        -1 2 -1 4 true true
        8 2
        0 6
        none 0 gone
        false true false
        0 2 3 0
        8 1
        12
        1 9 true
        2
        5 2 1
        """);

    // null is an entry's value, and not undefined.
    [Fact]
    public Task AnEntryThatIsNullIsThere() => PrintsAsync("""
        const r: Record<string, string | null> = { a: null, b: "x" };
        console.log(r.a === undefined, r.z === undefined, r.b !== undefined, r.z !== undefined, r.a == null, r.z == null, r.a === null);
        console.log(r.a ?? "d", r.z ?? "d", r.b ?? "d");
        const xs: (number | null)[] = [null, 1];
        let i = 2;
        console.log(xs[0] === undefined, xs[i] === undefined, xs[i] == null, xs[0] == null, xs[i] ?? 7, xs[0] ?? 8);
        const j: Record<string, JsonValue> = { a: null };
        console.log(j.a === undefined, j.z === undefined, JSON.stringify(j.z ?? null));
        """, """
        false true true false true true true
        d d x
        false true true true 7 8
        false true null
        """);

    [Fact]
    public Task ATestedPositionIsUndefinedOutsideTheArray() => PrintsAsync("""
        const xs = [1, 2, 3], none: { y: number; f(): string }[] = [];
        let i = 3;
        console.log(xs[i] ?? 0, xs[-1] ?? 0, xs[0.5] ?? 0, xs[NaN] ?? 0, xs[2] ?? 0, (xs[i]) ?? xs[i + 1] ?? 9);
        console.log(xs[i] === undefined, xs[0] === undefined, xs[i] != null, undefined !== xs[1]);
        console.log(none[0]?.y ?? 6, none[0]?.f() ?? "f", none[0]?.y === undefined);
        const s = "a😀";
        console.log(s[1]?.charCodeAt(0) ?? "-", s[2]?.charCodeAt(0) ?? "-", s[-1] ?? "-", s[2] === undefined, s[0]?.length, s[5]?.length ?? 0);
        const bytes = new Uint8Array([7]);
        console.log(bytes[0] ?? 1, bytes[1] ?? 1, bytes[1] === undefined);
        const grid = [[1, 2], [3]];
        console.log(grid[1]?.[1] ?? 7, grid[5]?.[1] ?? 8, grid[0]?.[1]);
        const either: number[] | string[] = i > 2 ? ["p"] : [1];
        console.log(either[0] ?? "e", either[1] === undefined);
        let n = 0;
        const next = () => { n++; return xs; };
        console.log(next()[n + 5] ?? 4, n);
        while (xs[n] !== undefined) n++;
        console.log(n);
        function first<T>(items: T[], other: T): T { return items[0] ?? other; }
        function has<T>(from: Record<string, T>, key: string): boolean { return from[key] !== undefined; }
        function get<T>(from: Record<string, T>, key: string, other: T): T { return from[key] ?? other; }
        console.log(first([], 4), first(["q"], "r"), has({ a: 1 }, "a"), has({ a: 1 }, "b"), get({ a: 1 }, "b", 2), get({ a: "s" }, "a", "t"));
        """, """
        0 0 0 0 3 9
        true false false true
        6 f true
        55357 56832 - false 1 0
        7 1 true
        7 8 2
        p true
        4 1
        3
        4 q true false 2 s
        """);

    [Fact]
    public Task TypeofTestsTheRead() => PrintsAsync("""
        const r: Record<string, number> = { a: 1 };
        const words: Record<string, string> = {};
        const calls: Record<string, () => number> = {};
        const nulls: Record<string, number | null> = { n: null };
        const xs: string[] = [];
        const rows: number[][] = [[1]];
        const bytes = new Uint8Array(2);
        const m = /a(b)?/.exec("a")!;
        console.log(typeof r["x"], typeof r.x, typeof (r["x"]), typeof r.a, typeof nulls.n, typeof nulls.x);
        console.log(typeof r["x"] === "number", typeof r["x"] === "undefined", typeof r["x"] !== "undefined", typeof r["a"] === "number");
        console.log(typeof calls["f"] === "function", typeof words.x?.length, typeof (r["x"] ?? null), typeof (r["x"] ?? 3));
        console.log(typeof xs[2], typeof xs[-1], typeof "ab"[5], typeof "ab"[1], typeof bytes[5], typeof bytes[1], typeof rows[0][4], typeof rows[3]?.[0], typeof m[1], typeof m[0]);
        if (typeof r["a"] === "number")
            console.log(r["a"] + 1);
        switch (typeof r["x"]) {
            case "number": console.log("number"); break;
            default: console.log("missing");
        }
        const last = <T>(items: T[]): string => typeof items[items.length];
        console.log(last([1]));
        const narrow: number | null = r["x"] ?? null;
        const wide: number | string = r["x"] ?? "none";
        console.log(typeof narrow, typeof narrow === "number", typeof wide, typeof wide === "number");
        """, """
        undefined undefined undefined number object undefined
        false true false true
        false undefined object number
        undefined undefined undefined string undefined number undefined undefined undefined string
        2
        missing
        undefined
        object false string false
        """);

    // A place whose declared type holds the default is given it, though TypeScript gives the whole
    // expression the entry's type.
    [Fact]
    public Task ADeclaredPlaceTakesTheDefault() => PrintsAsync("""
        const r: Record<string, number> = { a: 1 };
        const words: Record<string, string> = {};
        const xs: number[] = [];
        const m = /a(b)?/.exec("a")!;
        const entry: number | null = r["x"] ?? null;
        const group: string | null = m[1] ?? null;
        const position: number | null = xs[3] ?? null;
        const chain: number | undefined = words["x"]?.length;
        const other: { v: number | string } = { v: r["x"] ?? "none" };
        const cast = (r["x"] ?? null) as number | null;
        console.log(entry, group, position, chain, other.v, cast);
        let later: string | null = "z";
        later = words["x"] ?? null;
        const chosen: string | null = m.length > 0 ? m[1] ?? null : null;
        console.log(later, chosen);
        class C { f: number | null = r["x"] ?? null; }
        function p(a: number | null = r["x"] ?? null): number | null { return a; }
        function back(k: string): number | string { return r[k] ?? "none"; }
        const c = new C();
        console.log(c.f, p(), back("a"), back("x"));
        c.f = 5;
        c.f = r["x"] ?? null;
        console.log(c.f);
        async function wait(k: string): Promise<number | null> { return r[k] ?? null; }
        console.log(await wait("a"), await wait("x"));
        function* each(): Generator<number | null> { yield r["x"] ?? null; }
        for (const v of each()) console.log(v);
        """, """
        null null null undefined none null
        null null
        null null 1 none
        null
        1 null
        null
        """);

    // TypeScript narrows such a variable to the entry's type. A test of it, or a place that admits
    // what it holds, sees that value.
    [Fact]
    public Task AVariableThatTookTheDefaultIsTested() => PrintsAsync("""
        const r: Record<string, string> = { a: "one" };
        function show(v: string | null): string { return v === null ? "null" : v; }
        for (const k of ["a", "b"]) {
            const v: string | null = r[k] ?? null;
            const copy: string | null = v;
            const held: { v: string | null } = { v };
            console.log(v === null, v == null, v === "one", v ?? "dflt", v?.length, show(v), show(copy), show(held.v));
            if (v === null)
                continue;
            console.log(v.length);
        }
        const wide: string | number = r["b"] ?? 7;
        const kind = (x: string | number) => typeof x;
        console.log(kind(wide));
        """, """
        false false true one 3 one one one
        3
        true true false dflt undefined null null null
        number
        """);

    // `(r[k] ?? other) ?? last`: a read that finds nothing, and an absent `other`, leave the value to `last`.
    [Theory]
    [InlineData("const v: number = (r['x'] ?? find(9)) ?? 2; console.log(v, (r['x'] ?? find(1)) ?? 2);", "2 1")]
    [InlineData("const v: number = r['x'] ?? find(9) ?? r['y'] ?? find(8) ?? 3; console.log(v);", "3")]
    [InlineData("const d: Record<string, number[]> = {}; const m = [[1]].find(x => x.length > 1); if (d['x'] ?? m) console.log('there'); else console.log('gone');", "gone")]
    public Task ALaterDefaultStandsForAnAbsentOne(string source, string expected) => PrintsAsync("""
        const r: Record<string, number> = {};
        const find = (n: number): number | undefined => [1, 2].find(x => x === n);

        """ + source, expected);

    [Theory]
    [InlineData("const rows: number[][] = [[1]]; console.log(typeof rows[3][0]);", "InvalidArray", "InRange")]
    [InlineData("const v: number | null = r['x'] ?? null; console.log(v + 1);", "TypeMismatch", "expected Number")]
    [InlineData("const v: number | null = r['x'] ?? null; const n: number = v; console.log(n);", "TypeMismatch", "expected Number")]
    [InlineData("const v: number | string = r['x'] ?? 'none'; console.log(v + 1);", "TypeMismatch", "expected Number")]
    [InlineData("const v: number = r['x'] ?? null; console.log(v);", "TypeMismatch", "KeyPresent")]
    [InlineData("const v = r['x'] ?? null; const n: number = v; console.log(n);", "TypeMismatch", ".*")]
    [InlineData("const v: number | undefined = r['x'] ?? null; console.log(v);", "TypeMismatch", "KeyPresent")]
    [InlineData("const s: Record<string, string> = {}; const v: number | null = s.x?.length; console.log(v);", "TypeMismatch", "KeyPresent")]
    public async Task ThePlaceMustHoldTheDefault(string source, string trap, string message)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, "const r: Record<string, number> = {};\n" + source, expectedTrap: trap);
        Assert.NotEqual(0, run.ExitCode);
        Assert.Matches($@"^trap {trap}: main\.ts:\d+:\d+: {message}\r?\n", run.StandardError);
    }

    // spec: CMP-HIL-005(9). An inferred constant keeps the value it was given. Showing it asks for no number.
    [Fact]
    public async Task AnInferredConstantKeepsTheDefault()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, "const r: Record<string, number> = {}; const v = r['x'] ?? null; console.log(v, v === null);");
        Assert.Equal((0, "null true\n"), (run.ExitCode, run.StandardOutput));
    }

    // Written as text, the default stands whatever its type is.
    [Theory]
    [InlineData("console.log(xs[5] ?? '-', xs[0] ?? '-', r.z ?? '-', r.a ?? '-');", "- 1 - 2")]
    [InlineData("console.log(`${xs[5] ?? '-'} ${r.a ?? '-'}`, String(xs[5] ?? '-'), 'a' + (r.z ?? '-'), (xs[4] ?? 'q') + 'b');", "- 2 - a- qb")]
    [InlineData("console.log(xs[5] ?? null, xs[5] ?? undefined, xs[5] ?? false, xs[0] ?? null, `${xs[5] ?? null}`);", "null undefined false 1 null")]
    [InlineData("console.log(xs[5] ?? r.z ?? '-', xs[5] ?? (r.a ?? '-'), yes ? xs[5] ?? '-' : 3, yes ? 3 : xs[5] ?? '-');", "- 2 - 3")]
    [InlineData("console.log(names[5]?.length ?? 'none', `${names[0]?.length ?? 'none'}`);", "none 2")]
    [InlineData("console.log(`${ps[0] ?? '-'} ${ps[4] ?? '-'} ${xs[5] ?? new P()}`);", "p - p")]
    [InlineData("const u: unknown = xs[5] ?? '-'; console.log(typeof u, u === '-');", "string true")]
    public async Task TheDefaultOfAnotherTypeIsWritten(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class P { toString() { return "p"; } }
            const xs = [1], r: Record<string, number> = { a: 2 }, names = ["ab"], ps = [new P()], yes: boolean = xs.length === 1;

            """ + source);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected.ReplaceLineEndings("\n"), run.StandardOutput.Trim());
    }

    // The type of an optional position holds undefined, and that is what a position left out gives.
    [Theory]
    [InlineData("const t: [number, string?] = [1], u: [number, string?] = [1, 'a']; const s = t[1]; console.log(t[1], u[1], s === undefined, t.length);", "undefined a true 1")]
    [InlineData("const t: [string, number?, boolean?] = ['a', 2]; console.log(t[1], t[2], t[2] ?? '-', `${t[2]}`);", "2 undefined - undefined")]
    [InlineData("const f = (t: readonly [number, string?]) => t[1]; console.log(f([1]), f([1, 'x']));", "undefined x")]
    [InlineData("function f<T>(t: [T, T?]) { return t[1]; } console.log(f<number>([1]), f<string>(['a', 'b']));", "undefined b")]
    [InlineData("const t: [number, (string | null)?] = [1], u: typeof t = [1, null]; console.log(t[1] === undefined, t[1] === null, u[1]);", "true false null")]
    [InlineData("const t: [number, number?] = [1]; for (let i = 0; i < 2; i++) console.log(t[i]);", "1\nundefined")]
    [InlineData("const t: [number, string?, ...boolean[]] = [1]; console.log(t[1]);", "undefined")]
    [InlineData("const t: [number, [number, { n: number }?]?] = [1, [2]]; const v = t[1]?.[1]; console.log(v === undefined, t[1]?.[1]?.n);", "true undefined")]
    [InlineData("type P = Parameters<(a: number, b?: string) => void>; const g = (...p: P) => p[1]; console.log(g(1), g(1, 'k'));", "undefined k")]
    public async Task AMissingOptionalPositionIsUndefined(string source, string expected)
    {
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected.ReplaceLineEndings("\n"), run.StandardOutput.Trim().ReplaceLineEndings("\n"));
    }

    // Only the optional positions: a rest is an array, and '!' says that the position is there.
    [Theory]
    [InlineData("const t: [number, ...string[]] = [1]; console.log(t[1]);", "InvalidArray")]
    [InlineData("const t: [string, number?] = ['a']; console.log(t[1]! + 1);", "TypeMismatch")]
    public async Task APositionThatMustBeThereTraps(string source, string trap) =>
        Assert.Contains(trap, (await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, expectedTrap: trap)).StandardError);

    // The left is always there, so the right never runs and TypeScript leaves its type out.
    [Theory]
    [InlineData("console.log(n ?? '-', s ?? 1, b ?? 'x', o.f ?? '-', big ?? '-', e ?? '-');", "1 a true 2 5n 1")]
    [InlineData("console.log(`${n ?? '-'}`, String(n ?? '-'), 'a' + (n ?? '-')); console.error(...[] as string[]);", "1 1 a1")]
    [InlineData("console.log(n ?? null, n ?? undefined, n ?? m.get('z') ?? '-', m.get('z') ?? n ?? '-');", "1 1 1 1")]
    [InlineData("let k = 0; const f = () => { k++; return 'x'; }; console.log(n ?? f(), k);", "1 0")]
    [InlineData("const f = <T extends number>(v: T) => { console.log(v ?? '-'); }; f(4);", "4")]
    [InlineData("const t = n ?? '-', u: number = n ?? 3; console.log(t + 1, u); console.log((o ?? 's') === o);", "2 1\ntrue")]
    [InlineData("class P { toString() { return 'p'; } } const p = new P(); console.log(`${p ?? 1}`, String(p ?? 'z'));", "p p")]
    public async Task ADefaultThatNeverRunsChangesNothing(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            enum E { A, B }
            const n: number = [1].length, s: string = "a", b: boolean = n === 1, m = new Map<string, number>(), o: { f: number } = { f: 2 };
            const big: bigint = 5n, e: E = n === 1 ? E.B : E.A;

            """ + source);
        Assert.Equal(expected.ReplaceLineEndings("\n"), run.StandardOutput.Trim().ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData("const r: Record<string, number> = {}; console.log(r.a === 1);", "false")]
    [InlineData("const xs: number[] = []; xs[0] ??= 1; console.log(xs.length, xs[0]);", "1 1")]
    public Task AnAbsentValueCanBeComparedOrDefaulted(string source, string expected) => PrintsAsync(source, expected);

    [Theory]
    [InlineData("const r: Record<string, number> = {}; console.log(r.a);", "TypeMismatch", "KeyPresent")]
    [InlineData("const r: Record<string, string> = {}; const n: number = r.a?.length; console.log(n);", "TypeMismatch", "KeyPresent")]
    [InlineData("const xs: string[] = []; const n = xs[0]?.length; console.log(n);", "InvalidArray", "InRange")]
    [InlineData("const xs: number[] = []; const i = 0; console.log(xs[i]);", "InvalidArray", "InRange")]
    [InlineData("const r: Record<string, number> = {}; const o = r.a ?? 'x'; console.log(o);", "TypeMismatch", "KeyPresent")]
    [InlineData("const r: Record<string, number> = {}; r.a += 1;", "TypeMismatch", "KeyPresent")]
    public async Task ARequiredReadIsCheckedAtLevelThree(string source, string trap, string message)
    {
        var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.True(compilation.Succeeded, string.Join("\n", compilation.Diagnostics.Items.Select(static d => d.Message)));
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, expectedTrap: trap);
        Assert.NotEqual(0, run.ExitCode);
        Assert.Matches($@"^trap {trap}: main\.ts:\d+:\d+: {message}\r?\n", run.StandardError);
    }
}
