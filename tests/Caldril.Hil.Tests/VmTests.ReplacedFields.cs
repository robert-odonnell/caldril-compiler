namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // The object is made with one of the values that its field can hold, and gets another one later.
    // spec: TS-ASSIGN-011(16)
    [Theory]
    [InlineData("const o: { v: string | number[] } = { v: \"x\" }; o.v = [1];", "o", "{\"v\":[1]}")]
    [InlineData("const o: { v: string | number[] } = { v: [1] }; const f = () => { o.v = \"q\"; }; f();", "o", "{\"v\":\"q\"}")]
    [InlineData("const o: { v?: string | number[] } = { v: \"x\" }; const f = () => { o.v = [1]; }; f();", "o", "{\"v\":[1]}")]
    [InlineData("function mk(): { v: string | number[] } { return { v: \"t\" }; } const o = mk(); o.v = [1];", "o", "{\"v\":[1]}")]
    [InlineData("function put(h: { v: string | number[] }): void { h.v = [1]; } const o: { v: string | number[] } = { v: \"t\" }; put(o);", "o", "{\"v\":[1]}")]
    [InlineData("const o: { a: { b: string | number[] } } = { a: { b: \"x\" } }; o.a.b = [1];", "o", "{\"a\":{\"b\":[1]}}")]
    [InlineData("const o: { v: string | number[] }[] = [{ v: \"x\" }]; for (const q of o) q.v = [4];", "o", "[{\"v\":[4]}]")]
    [InlineData("const o: { v: string | { a: number } } = { v: \"x\" }; o.v = { a: 1 };", "o", "{\"v\":{\"a\":1}}")]
    [InlineData("const o: { v: boolean | { a: number } } = { v: false }; o.v = { a: 2 };", "o", "{\"v\":{\"a\":2}}")]
    [InlineData("const o: { cur: S } = { cur: { k: \"idle\" } }; const f = () => { o.cur = { k: \"busy\", n: 3 }; }; f();", "o", "{\"cur\":{\"k\":\"busy\",\"n\":3}}")]
    [InlineData("const o: { v: string | (() => number) } = { v: \"x\" }; o.v = () => 4; const g = o.v;", "typeof g === \"string\" ? g : g()", "4")]
    [InlineData("const o: { v: [string, number] | [string, string] } = { v: [\"s\", \"t\"] }; const f = () => { o.v = [\"n\", 4]; }; f();", "o.v[1]", "4")]
    public async Task AFieldTakesEveryValueOfItsDeclaredType(string made, string read, string expected)
    {
        foreach (var level in (int[])[2, 3])
        {
            var app = ImageOf(AtLevel(level, $$"""
                type S = { k: "idle" } | { k: "busy"; n: number };
                {{made}}
                console.log(JSON.stringify({{read}}));
                export {};
                """));
            await CheckLinkedOutput(app, expected + "\n");
        }
    }
}
