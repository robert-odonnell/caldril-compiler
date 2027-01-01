using System.Runtime.CompilerServices;

namespace Caldril.TypeScript.Frontend.Tests;

// String operations over the VM’s code-point intrinsics.
public sealed class CodePointStringTests(ITestOutputHelper outputHelper)
{
    private static async Task<string> RunAsync(string source, [CallerMemberName] string test = "")
    {
        var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
        var run = await Toolchain.RunImageAsync(compilation.Image!, test, [], runCancellation: TestContext.Current.CancellationToken);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    // An index loop over ASCII is linear: s.length is the VM's cached count
    // and each position an O(1) advance.
    [Fact]
    public async Task AnIndexLoopOverAsciiIsLinear()
    {
        // Subtract startup and teardown. Doubling the added ASCII positions
        // must double the extra instructions, including the library helpers.
        async Task<int> Steps(int pairs)
        {
            var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, $$"""
                const s = "{{string.Concat(Enumerable.Repeat("ab", pairs))}}";
                let count = 0;
                let same = 0;
                let codes = 0;
                for (let i = 0; i < s.length; i++) {
                    if (s.charAt(i) === "a") count++;
                    if (s[i] === s.at(i - s.length)) same++;
                    codes += s.codePointAt(i)!;
                }
                console.log(count === {{pairs}}, same === {{2 * pairs}}, codes === {{195 * pairs}});
                """);
            Assert.True(compilation.Succeeded, string.Join("\n", compilation.Diagnostics.Items.Select(d => d.Message)));
            var run = await Toolchain.RunImageAsync(compilation.Image!, nameof(AnIndexLoopOverAsciiIsLinear), [], instructionLimit: 100_000);
            Assert.True(run.ExitCode == 0, run.StandardError);
            Assert.Equal("true true true", run.StandardOutput.TrimEnd());
            return run.Instructions;
        }

        var small = await Steps(8);
        var medium = await Steps(16);
        var large = await Steps(32);
        outputHelper.WriteLine($"VM instructions for 16, 32 and 64 ASCII positions: {small}, {medium}, {large}");
        Assert.True(medium > small);
        Assert.Equal(2 * (medium - small), large - medium);
    }

    // Searches are native byte searches, converted back to positions.
    [Fact]
    public async Task SearchesOverALongStringFindPositions()
    {
        var output = await RunAsync("""
            const s = "x".repeat(50000) + "needle" + "y".repeat(50000);
            console.log(`${s.indexOf("needle")} ${s.lastIndexOf("y")} ${s.includes("needlex")} ${s.includes("needle", 50000)} ${s.includes("needle", 50001)}`);
            console.log(`${s.split("e").length} ${s.indexOf("y", 60000)} ${s.lastIndexOf("x", 10)} ${s.lastIndexOf("needle", 49999)} ${s.lastIndexOf("needle", 50000)}`);
            const parts = s.split("ee");
            console.log(`${parts.length} ${parts[0].length} ${parts[1].slice(0, 5)} ${parts[1].length + parts[0].length}`);
            console.log(`${"aaa".lastIndexOf("aa")} ${"abc".lastIndexOf("")} ${"abc".lastIndexOf("", 1)} ${"abcabc".lastIndexOf("abc", 2)} ${"abcabc".lastIndexOf("abc", 3)}`);
            console.log(`${"".split(",").length} ${"a,b,".split(",").length} ${"abc".indexOf("", 10)} ${"abc".indexOf("c", -3)} ${"a,b,c".split(",", 2).length}`);
            """);
        Assert.Equal(
            "50000 100005 false true false\n" +
            "4 60000 10 -1 50000\n" +
            "2 50001 dleyy 100004\n" +
            "1 3 1 0 3\n" +
            "1 3 3 2 2\n", output);
    }

    // CMP-HIL-022. Indexing uses UTF-16 code units. Iteration uses code points.
    [Fact]
    public async Task PositionsUseUtf16AndIterationCountsCodePoints()
    {
        var output = await RunAsync("""
            const t = "é😀".repeat(5000);
            let wide = 0;
            for (let i = 0; i < t.length; i++) { if (t.charAt(i) === "😀") wide++; }
            console.log(`${t.length} ${wide}`);
            console.log(`${t.indexOf("😀é", 9000)} ${t.lastIndexOf("é")} ${t.slice(-3)} ${t.substring(14997)} ${t.split("😀").length}`);
            let points = 0;
            for (const c of t) { points += c.codePointAt(0) === 0x1F600 ? 1 : 0; }
            console.log(points);
            """);
        Assert.Equal("15000 0\n9001 14997 é😀 é😀 5001\n5000\n", output);
    }
}
