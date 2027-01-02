using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Library;

namespace Caldril.TypeScript.Frontend.Tests;

// A read of storage that something may have written since TypeScript narrowed it. A small table of
// the programs that the closure sweep generates: a declaration, a way to run the assignment and the
// reads that follow. Each prints what JavaScript prints.
// spec: CMP-HIL-005(3,4), CMP-HIL-006(1)
// Level 3 checks stale reads at run time. The overload refusal below stays at level 4.
public sealed class StaleReadTests
{
    private const string Absent = """
        console.log(x ?? "none");
        console.log(x === NONE ? "none" : x);
        if (x !== NONE) console.log(x); else console.log("none");
        if (x === NONE) console.log("none"); else console.log("set");
        console.log(`${x}`, typeof x, x!);
        const back = (): T => x; console.log(back() ?? "none");
        const y: T = x; const z = x; console.log(y ?? "none", z ?? "none");
        const o = { x }; const ys: T[] = [x]; console.log(o.x ?? "none", ys[0] ?? "none");
        for (const again of [0, 1]) console.log(again, x ?? "none");
        function show(v: T): string { return `${v ?? "none"}`; } console.log(show(x));
        """;

    private const string Flag = """
        if (x) console.log("yes"); else console.log("no");
        if (!x) console.log("no"); else console.log("yes");
        console.log(x && vs.length > 0, x || vs.length > 9, x ? 1 : 2, `${x}`, x);
        const y = x; const o = { x }; const back = (): T => x; console.log(y, o.x, back());
        """;

    private const string Count = """
        console.log(x, `${x}`, x + 1, x > 0, x * 2, -x, Math.max(x, 0));
        const y = x; const o = { x }; const back = (): T => x; console.log(y, o.x, back());
        """;

    private const string Letter = """
        console.log(x, `${x}!`, x.length, x === "a");
        switch (x) { case "a": console.log(1); break; default: console.log(2); }
        const y = x; const back = (): T => x; console.log(y, back());
        """;

    public static TheoryData<string, string, string, string> Reads => new()
    {
        { "let x: number | undefined = undefined;", "v", Absent, "2\n2\n2\nset\n2 number 2\n2\n2 2\n2 2\n0 2\n1 2\n2\n" },
        { "let x: boolean = false;", "true", Flag, "yes\nyes\ntrue true 1 true true\ntrue true true\n" },
        { "let x: string | null = null;", "`s${v}`", Absent, "s2\ns2\ns2\nset\ns2 string s2\ns2\ns2 s2\ns2 s2\n0 s2\n1 s2\ns2\n" },
    };

    [Theory]
    [MemberData(nameof(Reads))]
    public async Task EveryOperatorWorksOnTheValueHeld(string declaration, string value, string reads, string expected)
    {
        foreach (var source in Programs(declaration, value, reads))
            Assert.Equal(expected, await RunAsync(source));
    }

    // A copy of the narrowed value would carry the earlier test on.
    [Theory]
    [InlineData("let x: boolean = true;", "false", Flag)]
    [InlineData("let x: 0 | 2 = 0;", "2", Count)]
    [InlineData("let x: \"a\" | \"b\" = \"a\";", "\"b\"", Letter)]
    public async Task AChangedLiteralIsRefusedFromLevelTwo(string declaration, string value, string reads)
    {
        foreach (var source in Programs(declaration, value, reads))
            await AssertStaleCheckRefused(source);
    }

    [Theory]
    [InlineData("type T = { k: \"a\"; n: number } | { k: \"b\"; s: string }; let t: T = { k: \"a\", n: 1 }; const go = () => { t = { k: \"b\", s: \"z\" }; }; go(); if (t.k === \"a\") console.log(t.n); else console.log(\"b\");")]
    [InlineData("let m: \"a\" | \"b\" = \"a\"; const flip = () => { m = \"b\"; }; const take = (x: \"a\") => x; flip(); console.log(m); console.log(take(m));")]
    [InlineData("type T = { k: \"a\"; n: number } | { k: \"b\"; s: string }; let t: T = { k: \"a\", n: 1 }; const go = (): void => { t = { k: \"b\", s: \"z\" }; }; go(); const y = t; if (y.k === \"a\") console.log(y.n); else console.log(\"b\"); console.log(y.k);")]
    [InlineData("let m: \"a\" | \"b\" = \"a\"; const flip = (): void => { m = \"b\"; }; flip(); const y = m; for (const c of y) console.log(c); console.log([...y].length, y === \"a\", { y }.y);")]
    [InlineData("let m: \"a\" | \"b\" = \"a\"; const flip = (): void => { m = \"b\"; }; flip(); const y = m; console.log(\"on\"); const take = (x: \"a\"): string => x; console.log(take(y));")]
    [InlineData("let m: \"a\" | \"b\" = \"a\"; const flip = (): void => { m = \"b\"; }; flip(); const take = (x: \"a\"): string => x; const y: \"a\" | \"b\" = m || \"b\"; console.log(take(y));")]
    public async Task AChangedFactCannotBeUsedOrCopied(string source) => await AssertStaleCheckRefused(source);

    // The use takes all that the variable or field is declared to hold, so nothing relies on the earlier test.
    // spec: CMP-HIL-005(4)
    [Theory]
    [InlineData("let found = false; [1, 2].forEach(v => { if (v === 2) found = true; }); console.log(`${found}`);", "true")]
    [InlineData("const out: number[] = []; if (out.length === 0) { out.push(1); console.log(`${out.length}`); }", "1")]
    [InlineData("class C { done = false; step() { this.done = true; } run() { this.done = false; while (!this.done) this.step(); } } new C().run(); console.log(1);", "1")]
    [InlineData("let x: boolean = false; [1].forEach(() => { x = true; }); if (x) console.log(\"yes\"); else console.log(\"no\"); if (!x) console.log(\"no\"); else console.log(\"yes\");", "yes\nyes")]
    public async Task AUseOfEveryDeclaredValueNeedsNoEarlierTest(string source, string expected)
    {
        foreach (var level in new[] { Toolchain.Level2, Toolchain.Level3, Toolchain.Level4 })
            Assert.Equal(expected + "\n", (await Toolchain.RunAtLevelAsync(level.Value, source)).StandardOutput.Replace("\r\n", "\n"));
    }

    // The default takes all that the variable may hold, so nothing relies on the earlier test.
    // spec: CMP-HIL-005(3,4)
    [Fact]
    public async Task ADefaultCarriesTheValueHeld() =>
        Assert.Equal("false f\n", await RunAsync("let ok = true; [1].forEach(() => { ok = false; }); const y = ok ?? null; const b = (v: boolean): string => v ? \"t\" : \"f\"; console.log(y, b(y));"));

    private static async Task AssertStaleCheckRefused(string source)
    {
        var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, source);
        Assert.Null(compilation.Image);
        Assert.NotEmpty(compilation.Diagnostics.Items);
        Assert.All(compilation.Diagnostics.Items, error =>
        {
            Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
            Assert.Equal("Relying on a previous type check across a possible change is not in Caldril at level 2. Check the value again after the call.", error.Message);
        });
    }

    private static IEnumerable<string> Programs(string declaration, string value, string reads)
    {
        var type = declaration["let x: ".Length..declaration.IndexOf(" =", StringComparison.Ordinal)];
        foreach (var run in new[]
        {
            "vs.forEach(v => { SET });", "const m = vs.map(v => { SET return v; });", "const set = (v: number): void => { SET }; for (const v of vs) set(v);",
            "function set(v: number): void { SET } set(2);", "const s = { set(v: number): void { SET } }; s.set(2);", "for (const w of [1]) { [w].forEach(k => { const v = k + 1; SET }); }",
        })
            foreach (var isFunction in new[] { false, true })
            {
                var body = $"{declaration}\n{run.Replace("SET", $"x = {value};")}\n{reads.Replace("NONE", type.Split(" | ")[^1])}";
                yield return $"type T = {type};\nconst vs: number[] = [1, 2];\n" + (isFunction ? $"function main(): void {{\n{body}\n}}\nmain();" : body);
            }
    }

    [Theory]
    [InlineData("const m = new Map<string, number>(); if (m.size === 0) { m.set(\"a\", 1); console.log(m.size); }", "1")]
    [InlineData("let best: number | null = null; [[1, 5], [3]].forEach(r => { r.forEach(v => { if (best === null || v > best) best = v; }); }); console.log(best ?? -1);", "5")]
    [InlineData("let hit: string | null = null; [1].forEach(n => { hit = \"two\"; }); if (hit !== null) console.log(hit);", "two")]
    [InlineData("function f(): string { let r: string | null = null; [1].forEach(() => { r = \"ok\"; }); if (r === null) return \"none\"; return r; } console.log(f());", "ok")]
    [InlineData("class C { last: number | undefined; add(v: number) { this.last = v; } go(): number { this.last = undefined; this.add(4); return this.last ?? -1; } } console.log(new C().go());", "4")]
    [InlineData("class C { n = 0; add() { this.n++; } go(): number { this.n = 0; this.add(); return this.n * 2 + 1; } } console.log(new C().go());", "3")]
    [InlineData("class C { #n = 0; get v(): number | null { this.#n++; return this.#n > 1 ? this.#n : null; } } const c = new C(); if (c.v === null) console.log(c.v ?? -1);", "2")]
    [InlineData("class C { s: string | null = null; get w(): number { return 0; } set w(v: number) { this.s = `${v}`; } go(): string { this.s = null; this.w = 3; return this.s ?? \"none\"; } } console.log(new C().go());", "3")]
    [InlineData("class C { s: string | null = null; tick(i: number) { if (i === 1) this.s = \"late\"; } go() { this.s = null; for (let i = 0; i < 3; i++) { console.log(this.s ?? \"none\"); this.tick(i); } } } new C().go();", "none\nnone\nlate")]
    [InlineData("const a: (string | null)[] = [null]; const w = () => { a[0] = \"w\"; }; a[0] = null; w(); console.log(a[0] ?? \"none\");", "w")]
    [InlineData("let e: string[] | null = null; const f = () => { e = [\"x\", \"y\"]; }; f(); console.log((e ?? []).length, [...(e ?? [])].length, (e ?? []).map(q => q + \"!\").join()); for (const z of e ?? []) console.log(z);", "2 2 x!,y!\nx\ny")]
    [InlineData("let c: number | undefined = undefined; const f = () => { c = 3; }; f(); c ??= 8; console.log(c);", "3")]
    [InlineData("async function main() { let x: number | null = null; const f = async () => { await Promise.resolve(); x = 9; }; const p = f(); await p; console.log(x ?? -1); } await main();", "9")]
    [InlineData("const h: { v: { f(n: number): number } | undefined } = { v: { f: (n) => n + 1 } }; const kill = (): void => { h.v = undefined; }; if (h.v) { console.log(h.v?.f(2)); kill(); console.log(h.v?.f(2), h.v?.f(2) ?? 7); }", "3\nundefined 7")]
    [InlineData("let v: { l: { n: number }[]; d: Record<string, number>; f(): void } | null = { l: [{ n: 1 }], d: { a: 2 }, f: () => { console.log(\"ran\"); } }; const kill = (): void => { v = null; }; if (v) { console.log(v?.l[0].n); v?.f(); kill(); v?.f(); console.log(v?.l[0].n, v?.d[\"a\"], v?.l.length); }", "1\nran\nundefined undefined undefined")]
    [InlineData("let f: ((n: number) => number) | undefined = (n) => n; const kill = (): void => { f = undefined; }; if (f) { kill(); const r: number | undefined = f?.(2); console.log(r); }", "undefined")]
    [InlineData("const h: (string | null)[] = [\"a\"]; const set = (): void => { h[0] = \"b\"; }; h[0] = null; set(); console.log(h[0] != null ? h[0] : \"no\"); if (h[0] !== null) console.log(h[0]);", "b\nb")]
    [InlineData("const h: Record<string, string | null> = { a: \"a\" }; const set = (): void => { h[\"a\"] = \"b\"; }; h[\"a\"] = null; set(); console.log(h[\"a\"] != null ? h[\"a\"] : \"no\");", "b")]
    [InlineData("const h: { v: number[] | undefined } = { v: [1] }; const set = (): void => { h.v = [2]; }; h.v = undefined; set(); console.log(h.v?.[0], [0, ...(h.v ?? [])].join());", "2 0,2")]
    [InlineData("let x: { a?: number } | undefined = undefined; const set = (): void => { x = { a: 3 }; }; const o: { a?: number; b: number } = { b: 1, ...(x ?? {}) }; set(); const p: { a?: number; b: number } = { b: 1, ...(x ?? {}) }; console.log(o.a, o.b, p.a, p.b);", "undefined 1 3 1")]
    [InlineData("type T = { k: number; s?: string }; const mk = (): T => ({ k: 2 }); let v: T | undefined = undefined; const set = (): void => { v = { k: 5, s: \"z\" }; }; let k = 0; let s: string | undefined = \"q\"; ({ k, s } = v ?? mk()); console.log(k, s); set(); ({ k, s } = v ?? mk()); console.log(k, s); const { k: a, s: b } = v ?? mk(); console.log(a, b);", "2 undefined\n5 z\n5 z")]
    public async Task AReadAfterAWriteElsewhereGivesTheValueHeld(string source, string expected) =>
        Assert.Equal(expected + "\n", await RunAsync(source));

    // The program stops where the value goes into a place that cannot hold it, and not before.
    [Theory]
    [InlineData("class C { s: string | null = null; clear() { this.s = null; } go(): string { this.s = \"x\"; this.clear(); console.log(this.s ?? \"none\"); return this.s; } } console.log(new C().go());", "none", "expected String")]
    [InlineData("let v: { f(): number } | undefined = { f: () => 1 }; const kill = (): void => { v = undefined; }; if (v) { console.log(\"on\"); kill(); const n: number = v?.f(); console.log(n); }", "on", "Unchanged for { f(): number; }")]
    [InlineData("let v: { l: number[] } | undefined = { l: [1] }; const kill = (): void => { v = undefined; }; if (v) { console.log(\"on\"); kill(); console.log((v?.l)[0]); }", "on", "Unchanged for { l: number[]; }")]
    [InlineData("let x: { b: string } | undefined = undefined; const set = (): void => { x = { b: \"s\" }; }; set(); console.log(\"on\"); const o: { b: number } = { b: 1, ...(x ?? {}) }; console.log(o.b + 1);", "on", "expected Number")]
    public async Task APlaceThatCannotHoldTheValueStopsTheProgram(string source, string before, string message)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, expectedTrap: "TypeMismatch");
        Assert.Equal(before + "\n", run.StandardOutput.Replace("\r\n", "\n"));
        Assert.Matches($@"^trap TypeMismatch: main\.ts:1:\d+: {System.Text.RegularExpressions.Regex.Escape(message)}\r?\n", run.StandardError);
    }

    // `const y = cur` takes what cur holds, and stops the program only where the type that TypeScript infers is needed.
    [Theory]
    [InlineData("let cur: string | null = \"a\"; const reset = (): void => { cur = null; }; reset(); const y = cur; console.log(y, y === null, y ?? \"none\"); const w: string | null = y; console.log(w); if (y !== null) console.log(y.length);", "null true none\nnull")]
    [InlineData("let cur: number | undefined = 1; const reset = (): void => { cur = undefined; }; reset(); const y = cur; console.log(y, (y ?? 4) + 1);", "undefined 5")]
    [InlineData("let cur: { k: number } | null = { k: 1 }; const reset = (): void => { cur = null; }; reset(); const y = cur; console.log(y === null, y?.k, (y ?? { k: 9 }).k);", "true undefined 9")]
    [InlineData("let cur: { k: number } | null = { k: 1 }; const set = (): void => { cur = { k: 2 }; }; set(); const y = cur; const { k } = y; console.log(y.k, k);", "2 2")]
    [InlineData("let cur: string | null = \"a\"; const reset = (): void => { cur = null; }; reset(); let y = cur; console.log(y); y = \"b\"; console.log(y.length); const again = (): void => { console.log(y); }; again();", "null\n1\nb")]
    [InlineData("let cur: string | null = \"a\"; const reset = (): void => { cur = null; }; reset(); const y = cur; const z = y; const show = (): void => { console.log(z ?? \"none\"); }; show(); const t: typeof y = \"q\"; console.log(z, t);", "none\nnull q")]
    [InlineData("let cur: string | null = \"a\"; const reset = (): void => { cur = null; }; reset(); let b: string | null = \"b\"; const drop = (): void => { b = null; }; drop(); const y = cur ?? b; const z = [1].length > 0 ? (cur) : \"z\"; const l = (cur ?? \"d\"); console.log(y, z, l.length);", "null null 1")]
    [InlineData("const h: { v?: string; w: string | null; a: { b: string | null } } = { v: \"a\", w: \"b\", a: { b: \"c\" } }; h.v = \"x\"; h.w = \"y\"; h.a.b = \"z\"; const reset = (): void => { h.v = undefined; h.w = null; h.a.b = null; }; reset(); const { v = \"d\", w: q, a: { b } } = h; console.log(v, v.length, q, b);", "d 1 null null")]
    [InlineData("let cur: string | null = \"a\"; const reset = (): void => { cur = null; }; reset(); const [p, q] = [cur, \"b\"]; const { c } = { c: cur }; console.log(p, q.length, c);", "null 1 null")]
    [InlineData("let cur: string | null = \"a\"; const flip = (): void => { cur = cur === null ? \"c\" : null; }; for (let i = 0; i < 2; i++) { cur = \"a\"; flip(); const y = cur; console.log(y, y ?? \"z\"); }", "null z\nnull z")]
    [InlineData("function f<T>(a: T): boolean { let x: T | undefined = a; const clear = (): void => { x = undefined; }; clear(); const y = x; return y === undefined; } console.log(f(\"a\"), f(1), f({ k: 1 }), f([1]), f(true));", "true true true true true")]
    [InlineData("function f<T>(a: T, d: T): T { let x: T | undefined = a; const clear = (): void => { x = undefined; }; clear(); const y = x; return y ?? d; } console.log(f(\"a\", \"d\"), f(1, 2));", "d 2")]
    [InlineData("class B<T> { v: T | undefined; constructor(v: T) { this.v = v; } clear(): void { this.v = undefined; } go(d: T): T { this.v = d; this.clear(); const y = this.v; return y ?? d; } } console.log(new B(\"a\").go(\"b\"), new B(1).go(2), new B(true).go(false));", "b 2 false")]
    public async Task ACopyOfAChangedVariableHoldsItsValue(string source, string expected) =>
        Assert.Equal(expected + "\n", await RunAsync(source));

    [Theory]
    [InlineData("let cur: string | null = \"a\"; const reset = (): void => { cur = null; }; reset(); const y = cur; console.log(\"on\"); console.log(y.length);", "Unchanged for string")]
    [InlineData("let cur: string | null = \"a\"; const reset = (): void => { cur = null; }; reset(); const [p] = [cur]; console.log(\"on\"); const n: string = p; console.log(n);", "Unchanged for string")]
    [InlineData("let xs: number[] | undefined = [1]; const drop = (): void => { xs = undefined; }; drop(); const y = xs; console.log(\"on\"); for (const x of y) console.log(x);", "Unchanged for number[]")]
    [InlineData("let m: \"a\" | null = \"a\"; const drop = (): void => { m = null; }; drop(); const y = m; console.log(\"on\"); const take = (x: \"a\"): string => x; console.log(take(y));", "Unchanged for \"a\"")]
    [InlineData("function id<T>(v: T): T { return v; } function f<T>(a: T): T { let x: T | undefined = a; const clear = (): void => { x = undefined; }; clear(); const y = x; console.log(\"on\"); return id(y); } console.log(f(\"a\"));", "expected String")]
    [InlineData("function f(x: undefined): string; function f(x: number | undefined): number; function f(x: number | undefined): string | number { return x === undefined ? \"none\" : x; } let x: number | undefined = undefined; const set = () => { x = 2; }; set(); const z = x; console.log(\"on\"); console.log(f(z));", "expected String")]
    public async Task ACopyStopsTheProgramWhereItsTypeIsNeeded(string source, string message)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, expectedTrap: "TypeMismatch");
        Assert.Equal("on\n", run.StandardOutput.Replace("\r\n", "\n"));
        Assert.Matches($@"^trap TypeMismatch: main\.ts:1:\d+: {System.Text.RegularExpressions.Regex.Escape(message)}\r?\n", run.StandardError);
    }

    // The left of a fallback in a spread: what is absent copies nothing, and the other is copied.
    [Theory]
    [InlineData("interface O { k: number } function mk(k: number): O { return { k }; } const h: (O | null)[] = [{ k: 5 }]; h[0] = { k: 5 }; [1].forEach(() => { h[0] = null; }); const r = { ...(h[0] ?? mk(1)) }; console.log(r.k);")]
    [InlineData("interface O { k: number } function mk(k: number): O { return { k }; } const h: (O | undefined)[] = [{ k: 5 }]; h[0] = { k: 5 }; [1].forEach(() => { h[0] = undefined; }); const r = { ...(h[0] || { k: 1 }) }; console.log(r.k);")]
    [InlineData("interface O { k: number } function mk(k: number): O { return { k }; } const d: Record<string, O | null> = {}; d[\"a\"] = { k: 5 }; [1].forEach(() => { d[\"a\"] = null; }); const r = { ...((d[\"a\"]) ?? mk(1)) }; console.log(r.k);")]
    [InlineData("interface O { k: number } function mk(k: number): O { return { k }; } const h: { o: O | null } = { o: null }; h.o = { k: 5 }; [1].forEach(() => { h.o = null; }); const r = { ...(h.o ?? mk(1)) }; console.log(r.k);")]
    [InlineData("interface O { k: number } function mk(k: number): O { return { k }; } let h: O | null = { k: 5 }; [1].forEach(() => { h = null; }); const r = { ...(h ?? mk(1)) }; console.log(r.k);")]
    public async Task ASpreadFallbackTakesAValueThatWentAbsent(string source) => Assert.Equal("1\n", await RunAsync(source));

    // Without a fallback the object would lack the member that TypeScript promises.
    [Fact]
    public async Task ASpreadOfAValueThatWentAbsentStopsTheProgram()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, "interface O { k: number } const h: (O | null)[] = [null]; h[0] = { k: 5 }; [1].forEach(() => { h[0] = null; }); const r = { ...h[0] }; console.log(r.k);", expectedTrap: "TypeMismatch");
        Assert.Contains("Unchanged for O", run.StandardError);
    }

    // Only a program with such a read is checked a second time.
    [Theory]
    [InlineData("let x: number | undefined = undefined; const f = () => { x = 2; }; f(); console.log(x ?? 1);", true)]
    [InlineData("let x: number | undefined = undefined; const f = () => { x = 2; }; console.log(x ?? 1); f();", false)]
    [InlineData("function f(x: number | undefined): number { return x === undefined ? 0 : x; } console.log(f(1));", false)]
    [InlineData("const x: number = \"a\"; let y: number | undefined = undefined; const f = () => { y = 2; }; f(); console.log(y ?? 1);", false)]
    public void OnlyAReadThatMayHaveChangedNeedsASecondChecker(string source, bool isSecond)
    {
        var diagnostics = new DiagnosticBag();
        var parsed = ParsedSources.Parse([new("test.ts", source)], diagnostics);
        parsed.Bind();
        var program = new CheckedProgram(new Checker([ProfileLibrary.Instance.File, .. parsed.Files], CompilerOptions.Profile), parsed.Files).Complete();
        Assert.Equal(isSecond, program.ProfileChecker() != program.Checker);
    }

    // The value held would select another overload than TypeScript did: refused, not called.
    [Fact]
    public async Task AReadThatWouldSelectAnotherOverloadIsRefused()
    {
        var compilation = await Toolchain.CompileAsync("""
            function f(x: undefined): string; function f(x: number | undefined): number;
            function f(x: number | undefined): string | number { return x === undefined ? "none" : x; }
            let x: number | undefined = undefined; const set = () => { x = 2; }; set();
            const o = { z: x }; console.log(f(o.z));
            """);
        Assert.Null(compilation.Image);
        Assert.All(compilation.Diagnostics.Items, error => Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal));
        // The stale field initializer is refused before the call is lowered.
        var error = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal("Relying on an earlier null check across a possible change is not in Caldril at level 4. Save the checked value in a const before the call.", error.Message);
    }

    private static async Task<string> RunAsync(string source) => (await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source)).StandardOutput.Replace("\r\n", "\n");

    // The test that `x ??= y` makes of x comes before y, and writes nothing.
    [Theory]
    [InlineData("??=", "null")]
    [InlineData("||=", "null")]
    [InlineData("&&=", "new A(1)")]
    [InlineData("=", "null")]
    public async Task TheRightSideOfAnAssignmentKeepsItsNarrowing(string op, string start)
    {
        foreach (var read in new[] { "p.a", "v", "ys[0]", "(p.a)", "(c++, p.a)", "(n > 0 ? p.a : null)", "(o.b ?? p.a)" })
        {
            var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $$"""
                class A { constructor(readonly n: number) { } }
                const o: { a: A | null; b: A | null } = { a: {{start}}, b: null }; let w: A | null = {{start}} as A | null; const xs: (A | null)[] = [{{start}}];
                const p: { a?: A } = { a: new A(2) }; let v: A | undefined = p.a; const ys: (A | undefined)[] = [p.a]; const n = ys.length; let c = 0;
                const f = () => { v = undefined; };
                if (p.a !== undefined && v !== undefined && ys[0] !== undefined) { o.a {{op}} {{read}}; w {{op}} {{read}}; xs[0] {{op}} {{read}}; }
                console.log(o.a?.n, w?.n, xs[0]?.n);
                """);
            Assert.Equal("", run.StandardError);
            Assert.Equal("2 2 2\n", run.StandardOutput);
        }
    }

    // One that something may have changed is tested where it is read.
    [Theory]
    [InlineData("??=", "null", "h(); o.a {0} p.a;")]
    [InlineData("??=", "null", "o.a {0} (h(), p.a);")]
    [InlineData("||=", "null", "h(); o.a {0} p.a;")]
    [InlineData("&&=", "new A(1)", "h(); o.a {0} p.a;")]
    public async Task TheRightSideOfAnAssignmentIsTestedWhereItMayHaveChanged(string op, string start, string statement)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $$"""
            class A { constructor(readonly n: number) { } }
            const o: { a: A | null } = { a: {{start}} }; const p: { a?: A } = { a: new A(2) };
            function h() { p.a = undefined; }
            if (p.a !== undefined) { {{string.Format(System.Globalization.CultureInfo.InvariantCulture, statement, op)}} console.log("no"); }
            """, expectedTrap: "TypeMismatch");
        Assert.Equal("", run.StandardOutput);
    }
}
