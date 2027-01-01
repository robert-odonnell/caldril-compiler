namespace Caldril.TypeScript.Frontend.Tests;

// Compile all heads in one module. The target overwrites the current array
// slot, so evaluating the target before reading the element changes the log.
public sealed class ForOfContextTests
{
    [Fact]
    public async Task DeclarationsAndAssignmentsTraverseTheSameItems()
    {
        static string Program(bool declaring) => $$"""
            {
                const values = [3, 5];
                let calls = 0;
                let targets = 0;
                const slot = { n: 0 };
                function source(): number[] { calls++; return values; }
                function target() { values[targets++] = 0; return slot; }
                let seen = "";
                for ({{(declaring ? "const item" : "target().n")}} of source()) {
                    const n = {{(declaring ? "item" : "slot.n")}};
                    seen += String(n);
                    if (n === 3) { values.push(7); continue; }
                    seen += ".";
                }
                console.log(seen, calls, targets);
                let text = "";
                let ch = "";
                for ({{(declaring ? "const ch" : "ch")}} of "a😀z") {
                    text += ch + ".";
                    continue;
                }
                console.log(text);
                let pairs = "";
                let i = 0, v = 0;
                for ({{(declaring ? "const [i, v]" : "[i, v]")}} of new Uint8Array([4, 6]).entries()) {
                    pairs += String(i) + String(v);
                }
                console.log(pairs);
            }
            """;
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Program(true) + "\n" + Program(false));
        Assert.Equal("35.7. 1 0\na.😀.z.\n0416\n35.7. 1 3\na.😀.z.\n0416\n", run.StandardOutput);
    }
}
