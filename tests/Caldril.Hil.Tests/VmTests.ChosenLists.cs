namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // The function gives one of two lists with different items, and the place takes both as one list.
    // spec: CMP-HIL-009(3)
    [Theory]
    [InlineData("const y: { id: number }[] = make(0);", "y[0].id", "1")]
    [InlineData("const x = ns.length > 5 ? make(4) : make(0);", "x[0].id", "1")]
    [InlineData("const g = () => ns.length > 5 ? make(4) : make(0); const x = g();", "JSON.stringify(x) + x[0].id", "[{\"id\":1}]1")]
    [InlineData("function f(y: { id: number }[]) { return y[0].id; }", "f(make(4))", "2")]
    [InlineData("function f(): { id: number }[] { return make(4); }", "f()[0].id", "2")]
    [InlineData("const l = (await later())[0].id;", "l", "2")]
    [InlineData("let y: { id: number }[] = []; y = make(4); y.push({ id: 7 });", "y.map(r => r.id).join()", "2,7")]
    [InlineData("const q = [make(0), make(4)];", "q[1][0].id", "2")]
    [InlineData("const y: { id: number; n?: number }[] = make(4);", "y[0].n", "4")]
    [InlineData("const m = new Map<string, { id: number }[]>(); m.set(\"a\", make(4));", "[...m.values()][0][0].id", "2")]
    [InlineData("const l: { id: number }[][] = []; l.push(make(4)); l.unshift(make(0));", "l.map(r => r[0].id).join()", "1,2")]
    public async Task AListChosenFromTwoKeepsTheSlotsThatItsReaderExpects(string made, string read, string expected)
    {
        foreach (var level in (int[])[2, 3])
        {
            var app = ImageOf(AtLevel(level, $$"""
                const ns: number[] = [1, 2];
                function make(n: number) { if (n === 0) return [{ id: 1 }]; return [{ id: 2, n }]; }
                async function later(): Promise<{ id: number }[]> { return make(4); }
                {{made}}
                console.log({{read}});
                export {};
                """));
            await CheckLinkedOutput(app, expected + "\n");
        }
    }
}
