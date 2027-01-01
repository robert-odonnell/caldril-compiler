namespace Caldril.TypeScript.Frontend.Tests;

// NumberText/differential.ts runs a few thousand
// deterministic inputs through toFixed, toExponential, toPrecision, toString(radix), parseFloat,
// Number(text) and parseInt, and NumberText/expected.txt is what it printed with the IR helpers
// those members had before they were written in TypeScript (ts-phase3 at 581e87a7, the release
// VM). The library must print the same bytes for ever, so a later change to number.ts cannot
// drift. The module is kept with RILL_TS_KEEP_DIR, as every run module is, so the WASM VM is held
// to the same output.
//
// expected.txt is never re-recorded from the implementation under test. To add inputs, append
// them to the program, so that the generator's earlier draws are unchanged, and check that every
// line the file already has is printed as it is before the new lines are added to it.
// Its lines have changed only where the rule changed to JavaScript's: Number(text) of
// empty text and of a radix prefix, computed from the rule; and the text of -0 and toFixed from 1e21 on, taken from
// what JavaScript prints for this program.
[Trait("Tier", "Weekly")]
public sealed class NumberTextDifferentialTests
{
    private static readonly Lazy<string> DataDirectory = new(() =>
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "tests", "Caldril.TypeScript.Frontend.Tests", "NumberText");
            if (Directory.Exists(candidate))
                return candidate;
            if (Path.GetFileName(directory.FullName) == "Caldril.TypeScript.Frontend.Tests" && Directory.Exists(Path.Combine(directory.FullName, "NumberText")))
                return Path.Combine(directory.FullName, "NumberText");
        }
        throw new DirectoryNotFoundException("The number text differential (components/caldril-compiler/tests/Caldril.TypeScript.Frontend.Tests/NumberText) was not found.");
    });

    [Fact]
    public async Task EveryNumberTextIsWhatTheIrHelpersPrinted()
    {
        var source = await File.ReadAllTextAsync(Path.Combine(DataDirectory.Value, "differential.ts"));
        var expected = (await File.ReadAllTextAsync(Path.Combine(DataDirectory.Value, "expected.txt"))).Replace("\r\n", "\n").Split('\n');

        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        var actual = run.StandardOutput.Replace("\r\n", "\n").Split('\n');

        // The file is a few thousand cases, and ends with the generator's last state: the program
        // ran to its end with the inputs the file was recorded for.
        Assert.True(expected.Length > 3000, $"expected.txt has only {expected.Length} lines.");
        Assert.StartsWith("seed ", expected[^2], StringComparison.Ordinal);
        var differing = Enumerable.Range(0, Math.Max(expected.Length, actual.Length))
            .Where(line => line >= expected.Length || line >= actual.Length || expected[line] != actual[line])
            .ToArray();
        if (differing.Length == 0)
            return;
        var first = differing[0];
        Assert.Fail($"{differing.Length} of {expected.Length} lines differ from NumberText/expected.txt, the first at line {first + 1}:{Environment.NewLine}" +
            $"expected: {(first < expected.Length ? expected[first] : "(no line)")}{Environment.NewLine}" +
            $"printed:  {(first < actual.Length ? actual[first] : "(no line)")}");
    }
}
