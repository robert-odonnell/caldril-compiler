namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // Each was found by the generated programs of everyday code (node-programs/everyday.mjs): a value made in one place, often
    // without a declared type, and read or changed in another.
    // spec: CMP-HIL-009(3,6), CMP-HIL-015(4), TS-ASSIGN-011(16), TS-ASSIGN-016(5)
    [Theory]
    [InlineData("const w: { id: number; o: { v: string[] | null } } = { id: 1, o: { v: [\"p\"] } }; w.o.v = null; result.emit(w);", "{\"id\":1,\"o\":{\"v\":null}}")]
    [InlineData("const l: { v: { a: number } | null }[] = [{ v: { a: 1 } }]; l[0].v = null; result.emit(l);", "[{\"v\":null}]")]
    [InlineData("const o: { v: Record<string, number> | null } = { v: { u: 1 } }; o.v = null; result.emit(o);", "{\"v\":null}")]
    [InlineData("const m = new Map<string, { v: [string, number] | null }>([[\"k\", { v: [\"a\", 1] }]]); m.get(\"k\")!.v = null; result.emit(m.get(\"k\"));", "{\"v\":null}")]
    [InlineData("const l = ns.map((q): { q: number; v: Record<string, number> | null } => ({ q, v: { u: 1 } })); l[1].v = null; result.emit(l);", "[{\"q\":1,\"v\":{\"u\":1}},{\"q\":2,\"v\":null}]")]
    [InlineData("const from: { v: { a: number }[] | number[] } = { v: [{ a: 1 }] }; const o = { ...from, z: 1 }; o.v = [2, 3]; result.emit(o);", "{\"v\":[2,3],\"z\":1}")]
    [InlineData("const o: { v?: { c: string; e?: number } | Record<string, number> } = { v: { c: \"k\" } }; const next: { c: string; e?: number } | Record<string, number> = { u: 1, w: 2 }; o.v = next; result.emit(o);", "{\"v\":{\"u\":1,\"w\":2}}")]
    [InlineData("const o: { v: { c: string; e?: number } | Record<string, number> } = { v: { c: \"k\" } }; o.v = { u: 1, w: 2 }; result.emit(o.v); result.emit(o);", "{\"u\":1,\"w\":2}|{\"v\":{\"u\":1,\"w\":2}}")]
    [InlineData("const l: { v: { a: number } | Record<string, number> }[] = [{ v: { a: 1 } }]; l[0].v = { u: 1, w: 2 }; const show = (v: { a: number } | Record<string, number>): string => JSON.stringify(v); result.emit(show(l[0].v));", "\"{\\\"u\\\":1,\\\"w\\\":2}\"")]
    [InlineData("const l = ns.map((q): { q: number; v: { a: number } | Record<string, number> } => ({ q, v: { a: 1 } })); l[1].v = { u: 1, w: 2 }; const v = l[1].v; result.emit(v);", "{\"u\":1,\"w\":2}")]
    [InlineData("const l = []; l[0] = [{ n: 1 }]; l[1] = [{ n: 2 }]; const show = (x: { n: number }[]) => x[0].n; result.emit(l.map(show));", "[1,2]")]
    [InlineData("const l = []; for (const q of ns) l.push([{ n: q }]); for (const x of l) result.emit(x[0].n);", "1|2")]
    [InlineData("const l = []; l.push([{ n: 1 }], [{ n: 2 }]); result.emit(l.filter((x, k) => k > 0).map(x => x[0].n));", "[2]")]
    [InlineData("const l = []; l.push([{ n: 1 }], [{ n: 2 }]); const f = l.find((x, k) => k === 1); if (f !== undefined) result.emit(f[0].n);", "2")]
    [InlineData("const l = []; for (const q of ns) { const made = q > 1 ? [{ n: q }] : [{ n: 0, s: \"t\" }]; l.push(made); } l.forEach(x => { x[0].n += 1; }); result.emit(l);", "[[{\"n\":1,\"s\":\"t\"}],[{\"n\":3}]]")]
    [InlineData("const l = []; for (const q of ns) l.push([{ n: q }]); result.emit(l[1][0].n); result.emit(l[1].map(z => z.n).join());", "2|\"2\"")]
    [InlineData("const l = []; for (const q of ns) { const made = { a: q }; l.push(made); } const show = (x: Record<string, number>) => x.a; result.emit(l.map(show));", "[1,2]")]
    [InlineData("const l = []; for (const q of ns) l.push({ ...base, a: q }); const all = [...l, ...l]; result.emit(all.map(x => x.b + x.a));", "[8,9,8,9]")]
    [InlineData("const m = new Map<number, { d: { n: number }[] }>(ns.map(q => [q, { d: [{ n: q }] }])); const o = m.get(2)!; o.d.push({ n: 9 }); result.emit(o);", "{\"d\":[{\"n\":2},{\"n\":9}]}")]
    [InlineData("const l: { d: { n: number }[] }[] = ns.map(q => ({ d: [{ n: q }] })); l[1].d.push({ n: 9 }); result.emit(l);", "[{\"d\":[{\"n\":1}]},{\"d\":[{\"n\":2},{\"n\":9}]}]")]
    [InlineData("const l: { d: { n: number; s?: string } }[] = ns.map(q => ({ d: { n: q } })); l[1].d.s = \"z\"; result.emit(l);", "[{\"d\":{\"n\":1}},{\"d\":{\"n\":2,\"s\":\"z\"}}]")]
    [InlineData("const l: { d: { n: number; s?: string }[] }[] = ns.map(q => ({ d: q > 1 ? [{ n: q }] : [{ n: 0, s: \"t\" }] })); l[1].d.push({ n: 9, s: \"u\" }); result.emit(l);", "[{\"d\":[{\"n\":0,\"s\":\"t\"}]},{\"d\":[{\"n\":2},{\"n\":9,\"s\":\"u\"}]}]")]
    [InlineData("const l: { n: number; s?: string }[][] = ns.map(q => q > 1 ? [{ n: q }] : [{ n: 0, s: \"t\" }]); l[1].push({ n: 9, s: \"u\" }); result.emit(l);", "[[{\"n\":0,\"s\":\"t\"}],[{\"n\":2},{\"n\":9,\"s\":\"u\"}]]")]
    [InlineData("function* make() { for (const q of ns) yield [{ n: q }]; } const o = [...make()][1]; result.emit(o[0].n); result.emit(o);", "2|[{\"n\":2}]")]
    [InlineData("function* make() { for (const q of ns) yield { n: q }; } const o = [...make()][1]; result.emit(o.n); result.emit(o);", "2|{\"n\":2}")]
    [InlineData("class Held { v = { ...base, a: ns[1] }; } const h = new Held(); result.emit(h.v.b + h.v.a); result.emit(h.v);", "9|{\"b\":7,\"a\":2}")]
    [InlineData("const make = async (q: number) => ({ ...base, b: \"s\" + q }); const o = await make(2); result.emit(o.b); result.emit(o);", "\"s2\"|{\"b\":\"s2\"}")]
    [InlineData("const m = new Map(ns.map(q => [q, { n: q }] as const)); const o = m.get(2)!; result.emit(o.n);", "2")]
    [InlineData("const m = new Map(ns.map(q => [q, { id: q, o: { d: new Map([[\"a\", q]]) } }] as const)); const o = m.get(2)!; result.emit(o.o.d.get(\"a\") ?? -1);", "2")]
    [InlineData("const l = []; for (const q of ns) l.push([{ n: q }]); result.emit(l[1][0].n); result.emit(l[1]);", "2|[{\"n\":2}]")]
    [InlineData("const l = []; for (const q of ns) l.push([{ n: q }]); for (const x of l) { x.push({ n: 9 }); } result.emit(l[1]);", "[{\"n\":2},{\"n\":9}]")]
    [InlineData("const l = []; for (const q of ns) l.push([{ v: q > 1 ? [q] : \"t\" }]); result.emit(l[1][0].v.length); result.emit(l[1]);", "1|[{\"v\":[2]}]")]
    [InlineData("const l: { id: number; o: { d: { n: number }[] } }[] = ns.map(q => ({ id: q, o: { d: [{ n: q }] } })); l[1].o.d.push({ n: 9 }); result.emit(l[1]);", "{\"id\":2,\"o\":{\"d\":[{\"n\":2},{\"n\":9}]}}")]
    [InlineData("const l: { id: number; o: { d: { n: number; s?: string }[] } }[] = ns.map(q => ({ id: q, o: { d: q > 1 ? [{ n: q }] : [{ n: 0, s: \"t\" }] } })); l[1].o.d.push({ n: 9, s: \"u\" }); result.emit(l[1]);", "{\"id\":2,\"o\":{\"d\":[{\"n\":2},{\"n\":9,\"s\":\"u\"}]}}")]
    [InlineData("const o: { v: [string, number] | { a: number }[] } = { v: [\"p\", 1] }; const next: [string, number] | { a: number }[] = [{ a: 2 }, { a: 3 }]; o.v = next; result.emit(o);", "{\"v\":[{\"a\":2},{\"a\":3}]}")]
    [InlineData("const l = []; for (const q of ns) l.push([{ a: q }]); result.emit(Object.keys(l[1][0]).join()); result.emit(l[1]);", "\"a\"|[{\"a\":2}]")]
    [InlineData("const make = async (q: number) => ({ d: { n: q } }); const o = await make(2); result.emit(o.d.n); result.emit(o);", "2|{\"d\":{\"n\":2}}")]
    [InlineData("const make = async (q: number) => ({ id: q, o: { d: [q] } }); const o = await make(2); result.emit(o.o.d); result.emit(o);", "[2]|{\"id\":2,\"o\":{\"d\":[2]}}")]
    [InlineData("async function make(q: number) { return { d: { n: q } }; } const o = await make(2); o.d = { n: 9 }; result.emit(o);", "{\"d\":{\"n\":9}}")]
    [InlineData("const o = ns.map(q => ({ id: q, o: { d: { n: q } } })).find((z, k) => k === 1)!; result.emit(o.o.d.n); result.emit(o);", "2|{\"id\":2,\"o\":{\"d\":{\"n\":2}}}")]
    [InlineData("const o = ns.map(q => ({ d: [q] })).find((z, k) => k === 1)!; result.emit(o.d.length); result.emit(o);", "1|{\"d\":[2]}")]
    [InlineData("const make = async (q: number) => [{ i: { n: q } }, { i: { n: q } }]; const o = await make(2); result.emit(o[0].i.n); result.emit(o);", "2|[{\"i\":{\"n\":2}},{\"i\":{\"n\":2}}]")]
    public async Task AValueIsReadAndChangedFarFromWhereItWasMade(string program, string expected)
    {
        foreach (var level in (int[])[2, 3])
        {
            var app = ImageOf(AtLevel(level, $$"""
                const result = { emit(value: unknown): void { console.log(JSON.stringify(value)); } };
                const ns: number[] = [1, 2];
                const base: { b: number } = { b: 7 };
                {{program}}
                export {};
                """));
            await CheckLinkedOutput(app, expected.Replace('|', '\n') + "\n");
        }
    }
}
