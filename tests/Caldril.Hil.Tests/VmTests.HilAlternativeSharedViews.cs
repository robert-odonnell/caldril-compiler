using Caldril.Diagnostics;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-006(51)
    [Theory]
    [InlineData("while (ls.length) ls.pop()!.dispose();", "1\n0\n")]
    [InlineData("let d = ls.pop(); while (d !== undefined) { d.dispose(); d = ls.pop(); }", "1\n0\n")]
    [InlineData("ls.reverse(); ls.shift()!.dispose(); ls.splice(0, ls.length);", "1\n0\n")]
    public async Task HilAlternativesArrayRemovalsKeepTheSameList(string body, string expected)
    {
        var source = $$"""
            interface D { dispose(): void }
            class L implements D { n = 1; dispose() { console.log(this.n); } }
            function clear(ls: D[]) { {{body}} }
            const ls: L[] = [new L()];
            clear(ls);
            console.log(ls.length);
            """;
        await CheckRewrite(4, source, expected);
    }

    // spec: CMP-HIL-006(51)
    [Fact]
    public async Task HilAlternativesArrayRemovalsFollowCallsAndMethodResults() => await CheckRewrite(4, """
        interface D { dispose(): void }
        class L implements D { n = 1; dispose() { console.log(this.n); } }
        function drop(xs: D[]) { xs.reverse().pop(); xs.sort(() => 0); xs.shift(); }
        function forward(ls: D[]) { const other = ls; drop(other); }
        const ls: L[] = [new L(), new L()];
        forward(ls);
        console.log(ls.length);
        """, "0\n");

    // spec: CMP-HIL-006(51)
    [Fact]
    public async Task HilAlternativesArrayRemovalsIgnoreAnUnrelatedInsertion() => await CheckRewrite(4, """
        interface D { dispose(): void } class L implements D { n = 1; dispose() { console.log(this.n); } }
        function take(items: D[]) { items.pop(); }
        function add(items: D[]) { items.push({dispose(){}}); }
        const left: L[] = [new L()]; const right: D[] = []; take(left); add(right); console.log(left.length, right.length);
        """, "0 1\n");

    // spec: CMP-HIL-006(28,51)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesArrayRemovalTestsBeforeArguments(int level)
    {
        var image = ImageOf(Rewritten(level, """
            interface D { dispose(n: number): void }
            function arg(): number { console.log("argument"); return 1; }
            function clear(ls: D[]) { ls.pop()!.dispose(arg()); }
            try { clear([]); } catch { console.log("empty"); }
            """));
        await CheckLinkedOutput(image, "empty\n");
    }

    // spec: CMP-HIL-006(51)
    [Theory]
    [InlineData("ls.push({ dispose() {} });")]
    [InlineData("ls.unshift({ dispose() {} });")]
    [InlineData("ls[0] = { dispose() {} };")]
    [InlineData("ls.fill({ dispose() {} });")]
    [InlineData("ls.splice(0, 1, { dispose() {} });")]
    [InlineData("ls.reverse().push({ dispose() {} });")]
    [InlineData("const other = ls.sort(() => 0); other.push({ dispose() {} });")]
    [InlineData("ls.length = 3;")]
    [InlineData("kept.push(ls);")]
    [InlineData("const later = () => { ls.push({ dispose() {} }); }; later();")]
    [InlineData("function insert(xs: D[]) { xs.push({ dispose() {} }); } insert(ls);")]
    [InlineData("const copy = ls; kept.push(copy);")]
    [InlineData("ls.forEach((value, index, alias) => alias.push({ dispose() {} }));")]
    public void HilAlternativesArrayRemovalsRefuseInsertionsAndEscapes(string body)
    {
        var source = $$"""
            interface D { dispose(): void }
            class L implements D { n = 1; dispose() { console.log(this.n); } }
            const kept: D[][] = [];
            function clear(ls: D[]) { ls.pop(); {{body}} }
            const ls: L[] = [new L()];
            clear(ls);
            console.log(ls.length);
            """;
        RefusesSharedView(4, source);
    }

    // spec: CMP-HIL-006(51)
    [Fact]
    public void HilAlternativesArrayRemovalsItemsRemainShared() => RefusesSharedView(4, """
        interface Narrow { state: "on" | "off" } interface Wide { state: string }
        function change(ls: Wide[]) { const one = ls.pop(); if (one !== undefined) one.state = "other"; }
        const s: Narrow = {state:"on"}; const items: Narrow[] = [s]; change(items); console.log(s.state);
        """);

    // spec: CMP-HIL-006(51)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void HilAlternativesArrayRemovalsDoNotAdmitLaterPush(int level) => RefusesSharedView(level, """
        interface D { dispose(): void }
        class L implements D { n = 1; dispose() { console.log(this.n); } }
        const kept: D[][] = [];
        function clear(ls: D[]) { ls.pop(); kept.push(ls); }
        const ls: L[] = [new L()];
        clear(ls);
        kept[0].push({ dispose() {} });
        console.log(ls[0].n);
        """);

    private static void RefusesSharedView(int level, string source)
    {
        var app = Rewritten(level, source);
        Assert.Null(app.Image);
        Assert.Contains(app.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            (d.Message.Contains("incompatible writable types", StringComparison.Ordinal) ||
             d.Message.Contains("through an incompatible type", StringComparison.Ordinal)));
    }

    // spec: CMP-HIL-006(51)
    [Fact]
    public async Task HilAlternativesArrayRemovalsAllowItemReads() => await CheckRewrite(4, """
        interface D { dispose(): void }
        class L { n = 1; dispose() { console.log(this.n); } }
        function clear(ls: D[]) {
            const x = ls.at(0);
            if (x !== undefined) {
                console.log(ls.includes(x), ls.indexOf(x));
                x.dispose();
            }
            const saved = ls.slice();
            ls.splice(0, ls.length);
            console.log(saved.length);
        }
        const ls: L[] = [new L()];
        clear(ls);
        console.log(ls.length);
        """, "true 0\n1\n1\n0\n");

    // spec: CMP-HIL-006(51)
    [Fact]
    public void HilAlternativesArrayRemovalsKeepEveryParameterObligation() => RefusesSharedView(4, """
        interface D { dispose(): void }
        class L { n = 1; dispose() { console.log(this.n); } }
        function change(a: D[], b: D[]) { a.pop(); b.push({dispose() {}}); }
        const list: L[] = [new L()];
        change(list, list);
        console.log(list[0].n);
        """);
}
