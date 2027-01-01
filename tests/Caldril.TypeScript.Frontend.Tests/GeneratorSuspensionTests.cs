namespace Caldril.TypeScript.Frontend.Tests;

// A yield wherever an expression stands: what is left of it is evaluated once and before it, and only the branch taken
// yields. Each expected trace is the one Node prints.
public sealed class GeneratorSuspensionTests
{
    private const string Prelude = """
        const r: string[] = []; type V = number | string | boolean | bigint | undefined; const s = (x: V): string => x === undefined ? "u" : `${x}`;
        function out(...xs: V[]): void { r.push(xs.map(s).join(" ")); }
        function n(x: number): number { r.push("n" + x); return x; }
        function flag(x: number): boolean { r.push("flag" + x); return x !== 0; }
        function maybe(x: number): number | undefined { r.push("maybe" + x); return x === 0 ? undefined : x; }
        function add(a: number, b: number): number { return a + b; }
        function opt(a: number, b: number = 7): number { return a * 100 + b; }
        function rest(...xs: number[]): string { return xs.length + ":" + xs.join(); }
        function same<T>(x: T): T { return x; }
        function some(): { a?: number }[] { return [{ a: 1 }, {}]; }
        function two(): number[] { r.push("two"); return [20, 21, 22, 23, 24, 25, 26]; }
        function arr(x: number): number[] { r.push("arr"); return [x, x + 1]; }
        function mk(x: number): { w: number; q?: number } { r.push("mk" + x); return { w: x }; }
        function mke(x: number): Error { return new Error("e" + x); }
        function mkk(x: number): K | undefined { return x > 2 ? new K(x) : undefined; }
        function fail(): void { throw new Error("failed"); }
        function at<T>(o: T, x: number): T { r.push("at" + x); return o; }
        function tag(t: TemplateStringsArray, ...xs: number[]): string { r.push("tag"); return t.join("|") + xs.join(); }
        function pick(x: number): { w: number; xs: number[]; f(a: number): number } | undefined { r.push("pick" + x); return x === 0 ? undefined : { w: x, xs: [5, 6, 7, 8, 9, 10], f(a: number) { r.push("f"); return a + x; } }; }
        function res(x: number): Disposable { r.push("res" + x); return { [Symbol.dispose]() { r.push("dispose" + x); } }; }
        class K { static s = 0; #a = 0; constructor(public v: number) { r.push("K" + v); } m(a: number, b: number): number { return this.v * 100 + a * 10 + b; } add(x: number): K { this.v += x; return this; } get acc(): number { r.push("get"); return this.#a; } set acc(x: number) { r.push("set" + x); this.#a = x; } }
        class Q { v = 1; m() { return this.v; } }
        function* own(): Generator<number | undefined> { try { while (true) yield undefined; } finally { r.push("closed"); } }

        """;

    // `y1` marks what the generator yielded; `it` is sent 3, 1, 2, 4, 5, ... in turn.
    private static string Program(string body, bool async = false, string end = "", int at = -1)
    {
        var (word, kind, wait) = async ? ("async ", "Async", "await ") : ("", "", "");
        var stop = end switch { "throw" => "throw(new Error(String(k)))", "return" => "return()", _ => "next(sends[k])" };
        return Prelude + $$"""
            {{word}}function* sub(x: number): {{kind}}Generator<number, number, number> { const a = yield x + 1000; const b = yield a; return a + b; }
            {{word}}function* g(): {{kind}}Generator<number, void, number> { {{body}} }
            const sends = [3, 1, 2, 4, 5, 1, 3, 6, 2, 5, 1, 2];
            async function main(): Promise<void> {
                const it = g();
                let k = 0;
                let x = {{wait}}it.next();
                while (!x.done && k < 12) {
                    r.push("y" + x.value);
                    x = {{wait}}(k === {{at}} ? it.{{stop}} : it.next(sends[k]));
                    k++;
                }
            }
            try { await main(); } catch (e) { r.push("T" + (e as Error).message); }
            console.log(r.join("; "));
            """;
    }

    // The driver indexes the supplied resume values. Labels require level 2.
    private static async Task Prints(string source, string expected, bool labelled)
    {
        var run = await Toolchain.RunAtLevelAsync(labelled ? Toolchain.Level2.Value : Toolchain.Level3.Value, source);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("const v = maybe(1) ?? (yield 1); out(v);", "maybe1; 1")]
    [InlineData("const v = maybe(0) ?? (yield 1); out(v);", "maybe0; y1; 3")]
    [InlineData("const v = flag(1) && (yield 1) > 2; out(v);", "flag1; y1; true")]
    [InlineData("const v = flag(0) || (yield 1) > 2; out(v);", "flag0; y1; true")]
    [InlineData("const v = flag(1) ? yield 1 : 2; out(v);", "flag1; y1; 3")]
    [InlineData("const v = flag(1) ? 2 : yield 1; out(v);", "flag1; 2")]
    [InlineData("""const v = (yield 1) > 2 ? "a" : "b"; out(v);""", "y1; a")]
    [InlineData("for (const x of new Set([1, 2])) out(x + (yield x));", "y1; 4; y2; 3")]
    [InlineData("""if ((yield 1) > 2) out("t"); else out("f");""", "y1; t")]
    [InlineData("""if ((yield 1) > 2) { out("t"); yield 5; } else { yield 6; out("f"); }""", "y1; t; y5")]
    [InlineData("let i = 0; while ((yield i) < 5) { i++; if (i > 3) break; } out(i);", "y0; y1; y2; y3; 4")]
    [InlineData("let i = 0; while ((yield i) < 5) { i++; yield 100; if (i > 2) break; } out(i);", "y0; y100; y1; y100; y2; 2")]
    [InlineData("let i = 0; do { i++; if (i === 2) continue; } while ((yield i) < 5 && i < 4); out(i);", "y1; y2; y3; y4; 4")]
    [InlineData("let i = 0; do { i++; yield 100; } while ((yield i) < 5 && i < 4); out(i);", "y100; y1; y100; y2; y100; y3; y100; y4; 4")]
    [InlineData("for (let i = yield 1; i < 5; i++) out(i);", "y1; 3; 4")]
    [InlineData("for (let i = 0; i < (yield i); i++) { if (i > 3) break; out(i); }", "y0; 0; y1")]
    [InlineData("for (let i = 0; i < 9; i += 1 + (yield i)) out(i);", "0; y0; 4; y4; 6; y6")]
    [InlineData("for (let i = yield 1; i < (yield 2); i += (yield 3)) { out(i); yield 4; if (i > 9) break; }", "y1; y2")]
    [InlineData("for (const x of [1, yield 1, 3]) out(x);", "y1; 1; 3; 3")]
    [InlineData("for (const x of [1, yield 1, 3]) out(x, yield x);", "y1; y1; 1 1; y3; 3 2; y3; 3 4")]
    [InlineData("const o = { a: 0 }; for (at(o, yield 9).a of [1, 2]) out(o.a);", "y9; at3; 1; y9; at1; 2")]
    [InlineData("for (const { a = yield 7 } of some()) out(a);", "1; y7; 3")]
    [InlineData("""switch (yield 1) { case 2: out("two"); break; case 3: out("three"); break; default: out("d"); }""", "y1; three")]
    [InlineData("""switch (n(3)) { case yield 1: out("a"); break; case yield 2: out("b"); }""", "n3; y1; a")]
    [InlineData("""switch (n(3)) { case 2: case 3: yield 2; out("b"); break; case 4: yield 3; out("c"); break; default: yield 4; }""", "n3; y2; b")]
    [InlineData("out(`${n(1)}-${yield 1}-${n(2)}-${yield 2}`);", "n1; y1; n2; y2; 1-3-2-1")]
    [InlineData("out(tag`a${n(1)}b${yield 1}c`);", "n1; y1; tag; a|b|c1,3")]
    [InlineData("out(n(1), yield 1, n(2), yield 2);", "n1; y1; n2; y2; 1 3 2 1")]
    [InlineData("const f = (a: number, b: number) => a * 10 + b; out(f(n(1), yield 1));", "n1; y1; 13")]
    [InlineData("out(new K(3).m(n(1), yield 1));", "K3; n1; y1; 313")]
    [InlineData("out((yield 1, add)(n(1), 2));", "y1; n1; 3")]
    [InlineData("out(((a: number) => a + 1)(yield 1));", "y1; 4")]
    [InlineData("const xs = [1, 2, 3]; out(xs.map((x) => x * 2).indexOf(yield 1)); xs.push(yield 2, n(4)); out(xs.join());", "y1; -1; y2; n4; 1,2,3,1,4")]
    [InlineData("""out("abcdef".slice(n(1), yield 1));""", "n1; y1; bc")]
    [InlineData("out(Math.max(n(1), yield 1, yield 2));", "n1; y1; y2; 3")]
    [InlineData("out(opt(n(1), yield 1), opt(yield 2));", "n1; y1; y2; 103 107")]
    [InlineData("out(rest(n(1), yield 1, yield 2));", "n1; y1; y2; 3:1,3,1")]
    [InlineData("out(rest(n(1), ...[yield 1, 4], yield 2));", "n1; y1; y2; 4:1,3,4,1")]
    [InlineData("out(same(yield 1));", "y1; 3")]
    [InlineData("out(new K(2).add(yield 1).add(yield 2).v);", "K2; y1; y2; 6")]
    [InlineData("""console.log("c", n(1), yield 1);""", "c 1 3\nn1; y1")]
    [InlineData("out([n(1), yield 1, n(2), yield 2].join());", "n1; y1; n2; y2; 1,3,2,1")]
    [InlineData("out([n(1), ...[n(2), yield 1], ...two(), yield 2].join());", "n1; n2; y1; two; y2; 1,2,3,20,21,22,23,24,25,26,1")]
    [InlineData("out([...arr(yield 1), n(9)].join());", "y1; arr; n9; 3,4,9")]
    [InlineData("out(new Set([yield 1, yield 2, 3]).size);", "y1; y2; 2")]
    [InlineData("""const m = new Map([["a", yield 1], ["b", yield 2]]); out(m.get("a"), m.get("b"));""", "y1; y2; 3 1")]
    [InlineData("""const t: [number, string] = [yield 1, "k"]; out(t[0], t[1]);""", "y1; 3 k")]
    [InlineData("const o = { a: n(1), b: yield 1, c: n(2), d: yield 2 }; out(o.a, o.b, o.c, o.d);", "n1; y1; n2; y2; 1 3 2 1")]
    [InlineData("const o = { z: n(0), ...{ a: yield 1, c: n(1) }, b: yield 2 }; out(o.z, o.a, o.b);", "n0; y1; n1; y2; 0 3 1")]
    [InlineData("const o = { ...mk(yield 1), v: n(2) }; out(o.w, o.v);", "y1; mk3; n2; 3 2")]
    [InlineData("""const o: Record<string, number> = { a: yield 1, ["b" + n(1)]: yield 2 }; out(Object.keys(o).join(), o.a, o.b1);""", "y1; n1; y2; a,b1 3 1")]
    [InlineData("const o: { a?: number; b: number } = { b: yield 1 }; out(o.a, o.b);", "y1; u 3")]
    [InlineData("const o = { p: { q: [n(1), yield 1] }, r: yield 2 }; out(o.p.q.join(), o.r);", "n1; y1; y2; 1,3 1")]
    [InlineData("const o = [{ a: n(4) }]; out(o[(yield 1) * 0].a);", "n4; y1; 4")]
    [InlineData("out(mk(yield 1).w);", "y1; mk3; 3")]
    [InlineData("out(two()[yield 1]);", "two; y1; 23")]
    [InlineData("const o = pick(1); out(o?.f(yield 1));", "pick1; y1; f; 4")]
    [InlineData("const o = pick(0); out(o?.f(yield 1));", "pick0; u")]
    [InlineData("const o = pick(1); out(o?.xs[yield 1]);", "pick1; y1; 8")]
    [InlineData("out(pick(yield 1)?.w);", "y1; pick3; 3")]
    [InlineData("out(!((yield 1) > 2));", "y1; false")]
    [InlineData("out(-(yield 1));", "y1; -3")]
    [InlineData("out(typeof (yield 1));", "y1; number")]
    [InlineData("out(void (yield 1));", "y1; u")]
    [InlineData("out((yield 1) as number + 1);", "y1; 4")]
    [InlineData("out((yield 1) satisfies number);", "y1; 3")]
    [InlineData("out(maybe(yield 1)!);", "y1; maybe3; 3")]
    [InlineData("const v = (n(1), yield 1, n(2) + (yield 2)); out(v);", "n1; y1; n2; y2; 3")]
    [InlineData("out(new K(yield 1).v);", "y1; K3; 3")]
    [InlineData("out(mkk(yield 1) instanceof K);", "y1; K3; true")]
    [InlineData("let v = 0; v = yield 1; out(v);", "y1; 3")]
    [InlineData("let v = 4; v += yield 1; v *= n(2) + (yield 2); out(v);", "y1; n2; y2; 21")]
    [InlineData("const o = { a: 1 }; at(o, 1).a = yield 1; at(o, 2).a += yield 2; out(o.a);", "at1; y1; at2; y2; 4")]
    [InlineData("const xs = [1, 2, 3]; xs[n(1)] = yield 1; xs[yield 2] = n(7); xs[n(0)] += yield 3; out(xs.join());", "n1; y1; y2; n7; n0; y3; 3,7,3")]
    [InlineData("let v = 0; let w = (v = yield 1) + 1; out(v, w);", "y1; 3 4")]
    [InlineData("""const o: Record<string, number> = {}; o["k" + (yield 1)] = yield 2; out(Object.keys(o).join());""", "y1; y2; k3")]
    [InlineData("let a = 0, b = 0; a = b = yield 1; out(a, b);", "y1; 3 3")]
    [InlineData("const xs = [1, 2, 3]; xs[(yield 1) % 2]++; out(xs.join());", "y1; 1,3,3")]
    [InlineData("let v: number | undefined = maybe(0); v ??= yield 1; out(v);", "maybe0; y1; 3")]
    [InlineData("const [a, b = yield 1] = [n(1), maybe(0)]; out(a, b);", "n1; maybe0; y1; 1 3")]
    [InlineData("const { w, q = yield 1 }: { w: number; q?: number } = mk(yield 2); out(w, q);", "y2; mk3; y1; 3 1")]
    [InlineData("let a = 0, b = 0; [a, b] = [yield 1, yield 2]; out(a, b);", "y1; y2; 3 1")]
    [InlineData("let a = 1, b = 2; [a, b] = [b + (yield 1), a]; out(a, b);", "y1; 5 1")]
    [InlineData("const a = yield 1, b = n(2), c = yield 3; out(a, b, c);", "y1; n2; y3; 3 2 1")]
    [InlineData("""try { throw new Error("m" + (yield 1)); } catch (e) { out((e as Error).message); }""", "y1; m3")]
    [InlineData("try { throw mke(yield 1); } catch (e) { out((e as Error).message); }", "y1; e3")]
    [InlineData("return out([yield 1, yield 2].join());", "y1; y2; 3,1")]
    [InlineData("""if (flag(1)) return void out(flag(0) ? yield 1 : yield 2); out("no");""", "flag1; flag0; y2; 3")]
    [InlineData("const f = ((a: number) => () => a)(yield 1); yield 2; out(f());", "y1; y2; 3")]
    [InlineData("a: for (let i = 0; i < 3; i++) { for (let j = 0; j < 3; j++) { if ((yield i * 10 + j) > 2) continue a; if (i > 1) break a; out(i, j); } }", "y0; y10; 1 0; y11; 1 1; y12; y20", true)]
    [InlineData("""a: { if ((yield 1) > 1) break a; out("x"); }""", "y1", true)]
    [InlineData("const v = yield yield 1; out(v);", "y1; y3; 1")]
    [InlineData("yield flag(1) ? yield 1 : 2;", "flag1; y1; y3")]
    [InlineData("out(yield* sub(yield 1));", "y1; y1003; y1; 3")]
    [InlineData("out(flag(1) ? yield* sub(1) : yield* sub(2));", "flag1; y1001; y3; 4")]
    [InlineData("out(n(1), yield* sub(5), yield 2);", "n1; y1005; y3; y2; 1 4 2")]
    [InlineData("yield* [1, yield 2, 3];", "y2; y1; y3; y3")]
    [InlineData("yield* new Set([yield 1, 2]).values();", "y1; y3; y2")]
    [InlineData("""try { out(n(1), flag(1) ? yield 1 : 3); } finally { out("f"); }""", "n1; flag1; y1; 1 3; f")]
    [InlineData("try { fail(); } catch (e) { out((e as Error).message, yield 1, (e as Error).message); }", "y1; failed 3 failed")]
    [InlineData("""const o = { a: 1 } as { a?: number }; out("a" in at(o, yield 1));""", "y1; at3; true")]
    [InlineData("""out(/b/.test("ab" + (yield 1)));""", "y1; true")]
    [InlineData("out(2n + BigInt(yield 1));", "y1; 5")]
    [InlineData("out(n(1) === (yield 1));", "n1; y1; false")]
    [InlineData("""out("a" + n(1) + (yield 1) + "z" + (yield 2));""", "n1; y1; y2; a13z1")]
    [InlineData("let k = 1; const bump = () => ++k; out(k, bump(), k + (yield 1), k, bump(), yield 2, k);", "y1; y2; 1 2 5 2 3 1 3")]
    [InlineData("out(JSON.stringify({ a: yield 1, b: [yield 2] }));", "y1; y2; {\"a\":3,\"b\":[1]}")]
    [InlineData("out([3, yield 1, 2].sort((a, b) => a - b).join());", "y1; 2,3,3")]
    [InlineData("out(new Date(yield 1).getTime());", "y1; 3")]
    [InlineData("out([1, 2].reduce((a, b) => a + b, yield 1));", "y1; 6")]
    [InlineData("out(new Q().m() + (yield 1));", "y1; 4")]
    [InlineData("const k = new K(1); k.v = yield 1; k.v += yield 2; out(k.v);", "K1; y1; y2; 4")]
    [InlineData("const k = new K(1); k.acc = yield 1; k.acc += yield 2; out(k.acc);", "K1; y1; set3; get; y2; set4; get; 4")]
    [InlineData("K.s = yield 1; K.s += yield 2; out(K.s);", "y1; y2; 4")]
    [InlineData("""{ using d = res(yield 1); out("in", yield 2); }""", "y1; res3; y2; in 1; dispose3")]
    [InlineData("out([yield 1].length);", "y1; 1")]
    public Task AYieldStandsInAnyExpression(string body, string expected, bool labelled = false) => Prints(Program(body), expected, labelled);

    [Fact]
    public async Task DeleteWithAYieldedKeyIsRefusedFromLevelTwo()
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value,
            Program("const o: Record<string, number> = { a: 1, b1: 2 }; delete o['b' + (yield 1)]; out(Object.keys(o).join());"));
        Assert.Null(result.Image);
        Assert.Equal("Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.",
            Assert.Single(result.Diagnostics.Items).Message);
    }

    [Theory]
    [InlineData("const v = maybe(0) ?? (yield 1); out(v);", "maybe0; y1; 3")]
    [InlineData("const v = flag(1) ? yield 1 : 2; out(v);", "flag1; y1; 3")]
    [InlineData("""if ((yield 1) > 2) { out("t"); yield 5; } else { yield 6; out("f"); }""", "y1; t; y5")]
    [InlineData("let i = 0; while ((yield i) < 5) { i++; yield 100; if (i > 2) break; } out(i);", "y0; y100; y1; y100; y2; 2")]
    [InlineData("for (let i = yield 1; i < (yield 2); i += (yield 3)) { out(i); yield 4; if (i > 9) break; }", "y1; y2")]
    [InlineData("out(n(1), yield 1, n(2), yield 2);", "n1; y1; n2; y2; 1 3 2 1")]
    [InlineData("out([n(1), ...[n(2), yield 1], ...two(), yield 2].join());", "n1; n2; y1; two; y2; 1,2,3,20,21,22,23,24,25,26,1")]
    [InlineData("const o = { z: n(0), ...{ a: yield 1, c: n(1) }, b: yield 2 }; out(o.z, o.a, o.b);", "n0; y1; n1; y2; 0 3 1")]
    [InlineData("const o = pick(1); out(o?.f(yield 1));", "pick1; y1; f; 4")]
    [InlineData("out(`${n(1)}-${yield 1}-${n(2)}-${yield 2}`);", "n1; y1; n2; y2; 1-3-2-1")]
    [InlineData("out(flag(1) ? yield* sub(1) : yield* sub(2));", "flag1; y1001; y3; 4")]
    [InlineData("const { w, q = yield 1 }: { w: number; q?: number } = mk(yield 2); out(w, q);", "y2; mk3; y1; 3 1")]
    [InlineData("""switch (n(3)) { case 2: case 3: yield 2; out("b"); break; case 4: yield 3; out("c"); break; default: yield 4; }""", "n3; y2; b")]
    [InlineData("""try { out(n(1), flag(1) ? yield 1 : 3); } finally { out("f"); }""", "n1; flag1; y1; 1 3; f")]
    [InlineData("out(rest(n(1), ...[yield 1, 4], yield 2));", "n1; y1; y2; 4:1,3,4,1")]
    [InlineData("a: for (let i = 0; i < 3; i++) { for (let j = 0; j < 3; j++) { if ((yield i * 10 + j) > 2) continue a; if (i > 1) break a; out(i, j); } }", "y0; y10; 1 0; y11; 1 1; y12; y20", true)]
    [InlineData("out(await Promise.resolve(n(1)), yield 1, await Promise.resolve(yield 2));", "n1; y1; y2; 1 3 1")]
    [InlineData("for await (const x of [Promise.resolve(yield 1), yield 2]) out(x, yield x);", "y1; y2; y3; 3 2; y1; 1 4")]
    [InlineData("const v = maybe(0) ?? await Promise.resolve(yield 1); out(`${v}${await Promise.resolve(yield 2)}`);", "maybe0; y1; y2; 31")]
    [InlineData("""if (await Promise.resolve((yield 1) > 2)) out("t"); while (await Promise.resolve((yield 2) > 2)) out("w");""", "y1; t; y2")]
    public Task AnAsyncGeneratorYieldsAndAwaitsInAnyExpression(string body, string expected, bool labelled = false) => Prints(Program(body, async: true), expected, labelled);

    [Theory]
    [InlineData("throw", 1, "out(n(1), yield 1, yield 2);", "n1; y1; y2; T1")]
    [InlineData("throw", 0, """try { out(n(1), flag(1) ? yield 1 : 3); } catch (e) { out((e as Error).message); } finally { out("f"); }""", "n1; flag1; y1; 0; f")]
    [InlineData("return", 0, """try { out(n(1), flag(1) ? yield 1 : 3); } finally { out("f"); }""", "n1; flag1; y1; f")]
    [InlineData("return", 1, "for (const x of arr(yield 1)) { if ((yield x) > 0) out(x); }", "y1; arr; y3")]
    [InlineData("return", 0, "{ using d = res(1); out(flag(1) && (yield 1) > 0); }", "res1; flag1; y1; dispose1")]
    [InlineData("throw", 0, """a: for (;;) { try { if ((yield 1) > 0) break a; } finally { out("f"); } }""", "y1; f; T0", true)]
    [InlineData("return", 0, "const [a = yield 1] = own(); out(a);", "y1; closed")]
    public Task AThrowOrReturnLeavesFromInsideTheExpression(string end, int at, string body, string expected, bool labelled = false) => Prints(Program(body, end: end, at: at), expected, labelled);

    // spec: CMP-HIL-006(1). A class with a suspending key must be local to the generator.
    [Fact]
    public async Task AClassWithASuspendingKeyIsRefused()
    {
        const string source = "function* g(): Generator<number, void, number> { class C { [`a${yield 1}`]() { return 1; } } new C(); }";
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, source);
        Assert.Null(result.Image);
        Assert.Equal("Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.",
            Assert.Single(result.Diagnostics.Items).Message);
    }
}
