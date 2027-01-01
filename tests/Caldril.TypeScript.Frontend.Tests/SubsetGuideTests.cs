using System.Text.RegularExpressions;

namespace Caldril.TypeScript.Frontend.Tests;

// docs/typescript-subset.md ships with the compiler and tells authors which programs it takes.
public sealed partial class SubsetGuideTests
{
    private const string Guide = "src/csharp/Caldril.TypeScript.Frontend/docs/typescript-subset.md";

    public static TheoryData<string, string> Patterns()
    {
        var patterns = new TheoryData<string, string>();
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, Guide)))
            directory = directory.Parent ?? throw new FileNotFoundException(Guide);
        var text = File.ReadAllText(Path.Combine(directory.FullName, Guide)).ReplaceLineEndings("\n");
        foreach (Match pattern in Pattern().Matches(text))
            patterns.Add(pattern.Groups[1].Value, pattern.Groups[2].Value);
        Assert.True(patterns.Count > 12);
        return patterns;
    }

    [Theory]
    [MemberData(nameof(Patterns))]
    public async Task EveryPatternCompilesAndRuns(string heading, string program)
    {
        // The modules pattern names its files in comments.
        var names = FileName().Matches(program);
        var level = heading is "Bytes" or "Destructuring" or "Spread and rest parameters"
            ? Toolchain.Level3.Value : Toolchain.Level4.Value;
        var compilation = names.Count == 0 ? await Toolchain.CompileAtLevelAsync(level, program) :
            await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "main.ts", [], [.. names.Select((name, i) => (name.Groups[1].Value,
                program[name.Index..(i + 1 < names.Count ? names[i + 1].Index : program.Length)]))]);
        Assert.True(compilation.Succeeded, heading + ": " + TypeScriptProjects.Describe(compilation));
        var run = await Toolchain.RunImageAsync(compilation.Image!, nameof(EveryPatternCompilesAndRuns), []);
        Assert.True(run.ExitCode == 0 && run.StandardOutput.Length != 0, heading + ": " + run.StandardError);
    }

    [GeneratedRegex(@"^### ([^\n]+)\n(?:(?!\n#)[^`]|`(?!``))*?```ts\n(.*?)^```", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex Pattern();

    [GeneratedRegex(@"^// ([\w-]+\.ts)$", RegexOptions.Multiline)]
    private static partial Regex FileName();
}
