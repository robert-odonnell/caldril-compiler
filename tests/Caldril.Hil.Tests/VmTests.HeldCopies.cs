namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // A record made in one function holds a copy, or a literal that stands for a dictionary, and is read in another.
    // spec: CMP-HIL-015(4), CMP-HIL-009(6)
    [Theory]
    [InlineData("const f = () => ({ d: { ...v, a: 3 } });", "f().d.b + f().d.a", "10")]
    [InlineData("const f = () => ({ x: { d: { ...v, a: 3 } } });", "f()", "{\"x\":{\"d\":{\"b\":7,\"a\":3}}}")]
    [InlineData("const f = () => { const d = { ...v, a: 3 }; return { d, e: 1 }; }; const r = f(); r.d.a += 1;", "r", "{\"d\":{\"b\":7,\"a\":4},\"e\":1}")]
    [InlineData("const l = ns.map(q => ({ id: q, d: { ...v, a: 3 } }));", "l[1].d.b + l[1].id", "9")]
    [InlineData("const l: { d: { a?: number; b: number } }[] = ns.map(q => ({ d: { ...(q > 1 ? v : { b: 5 }), a: 3 } }));", "l.map(x => x.d.b)", "[5,7]")]
    [InlineData("const l: { d: { a?: number; b: number | string } }[] = ns.map(q => ({ d: { ...v, a: q, b: \"s\" } }));", "l[1]", "{\"d\":{\"b\":\"s\",\"a\":2}}")]
    [InlineData("const m = new Map(ns.map(q => [q, { at: 1, v: { ...v, a: q } }] as const));", "m.get(2)?.v.a", "2")]
    [InlineData("const l: { id: number; d: Record<string, number> }[] = ns.map(q => ({ id: q, d: { a: 1 } }));", "l[1].d", "{\"a\":1}")]
    [InlineData("const l: { id: number; d: Record<string, number | string> }[] = ns.map(q => ({ id: q, d: q > 1 ? { a: 1 } : { a: \"x\" } }));", "l.map(x => x.d.a)", "[\"x\",1]")]
    [InlineData("const f = (q: number) => ({ id: q, d: { a: 1 } }); const o: { id: number; d: Record<string, number> } = f(2);", "Object.entries(o.d)", "[[\"a\",1]]")]
    public async Task ARecordFromAnotherFunctionKeepsWhatItHolds(string made, string read, string expected)
    {
        foreach (var level in (int[])[2, 3])
        {
            var app = ImageOf(AtLevel(level, $$"""
                const ns: number[] = [1, 2];
                const v: { b: number } = { b: 7 };
                {{made}}
                console.log(JSON.stringify({{read}}));
                export {};
                """));
            await CheckLinkedOutput(app, expected + "\n");
        }
    }
}
