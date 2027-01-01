namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // The list began empty, so its items have the layouts they were made with. The callback knows only their final type.
    // spec: TS-ASSIGN-016(5)
    [Theory]
    [InlineData("l.push({ i: { n: 4 } });", "l.map(x => x.i.n)", "[4]")]
    [InlineData("l.push({ i: { n: 4 } }); l.push({ i: { n: 1 } });", "l.map(x => x.i?.n ?? -1)", "[4,1]")]
    [InlineData("l[0] = { i: { n: 4 } };", "l.map(x => x.i.n)", "[4]")]
    [InlineData("l.push({ i: { n: 4 } }); l.push({ i: { n: 1 } }); l.sort((a, b) => a.i.n - b.i.n);", "l.filter(x => x.i.n > 0).map(x => x.i.n)", "[1,4]")]
    [InlineData("l.push({ i: { n: 4 } }); l.forEach(x => { x.i.n += 1; });", "l", "[{\"i\":{\"n\":5}}]")]
    [InlineData("l.push({ i: { n: 4 } }); l.push({ i: { n: 1 } });", "l.reduce((a, x) => a + x.i.n, 0)", "5")]
    [InlineData("l.push([{ n: 4 }]);", "l.map(x => x[0].n)", "[4]")]
    [InlineData("l.push([{ n: 4 }]); l.forEach(x => { x.push({ n: 9 }); });", "l", "[[{\"n\":4},{\"n\":9}]]")]
    [InlineData("l.push([1]); l.push([2, 3]); l.forEach(x => { x.push(7); });", "l", "[[1,7],[2,3,7]]")]
    [InlineData("for (const q of [1, 2]) l.push({ q, r: { a: [q], b: { c: \"z\" } } });", "l.map(({ q, r }) => q + r.a[0] + r.b.c)", "[\"2z\",\"4z\"]")]
    public async Task ACallbackReadsTheItemsOfAListThatBeganEmpty(string made, string read, string expected)
    {
        foreach (var level in (int[])[2, 3])
        {
            var app = ImageOf(AtLevel(level, $$"""
                const l = [];
                {{made}}
                console.log(JSON.stringify({{read}}));
                export {};
                """));
            await CheckLinkedOutput(app, expected + "\n");
        }
    }
}
