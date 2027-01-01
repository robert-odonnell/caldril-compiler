namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // The table is made for numbers and read for numbers or null, and the place between the two holds any value.
    // spec: CMP-HIL-009(8)
    [Theory]
    [InlineData("const w: { d: Dict } = { d: DICT };", "entries(w.d)")]
    [InlineData("const w: { d?: Dict } = { d: DICT };", "entries(w.d ?? {})")]
    [InlineData("const w: { d: Dict } = { d: {} }; w.d = DICT;", "entries(w.d)")]
    [InlineData("const w: { d: Dict } = { d: DICT }; w.d.bb = null; w.d.bb = 2;", "entries(w.d)")]
    [InlineData("const t: [number, Dict] = [1, DICT];", "entries(t[1])")]
    [InlineData("function make(): { d: Dict } { return { d: DICT }; }", "entries(make().d)")]
    [InlineData("const o = run<Dict>(() => DICT);", "entries(o)")]
    [InlineData("const o = run<MapOf>(() => MAP);", "[...o]")]
    [InlineData("const o = run<MapOf>(() => { const made = MAP; return made; });", "[...o]")]
    [InlineData("const o = same<Dict>(DICT);", "entries(o)")]
    [InlineData("const o = held<MapOf>(() => MAP);", "[...o.v]")]
    [InlineData("const o = [1].map(q => ({ q, d: MAP as MapOf }));", "[...o[0].d]")]
    [InlineData("const l: { q: number; d: MapOf }[] = [1].map(q => ({ q, d: MAP }));", "[...l[0].d]")]
    [InlineData("const o = await later<MapOf>(() => MAP);", "[...o]")]
    public async Task ATableKeepsTheSlotsThatItsReaderExpects(string made, string read)
    {
        foreach (var level in (int[])[2, 3])
        {
            var app = ImageOf(AtLevel(level, $$"""
                type Dict = Record<string, number | null>;
                type MapOf = Map<string, number | null>;
                const ks: string[] = ["a", "bb"];
                const entries = (d: Dict): [string, number | null][] => Object.entries(d);
                function run<X>(f: () => X): X { return f(); }
                function same<X>(x: X): X { return x; }
                function held<X>(f: () => X): { v: X } { return { v: f() }; }
                async function later<X>(f: () => X): Promise<X> { return f(); }
                {{made}}
                console.log({{read}}.map(([k, v]) => k + String(v)).join());
                """.Replace("DICT", "Object.fromEntries(ks.map(k => [k, k.length]))", StringComparison.Ordinal)
                   .Replace("MAP", "new Map(ks.map(k => [k, k.length]))", StringComparison.Ordinal)));
            await CheckLinkedOutput(app, "a1,bb2\n");
        }
    }
}
