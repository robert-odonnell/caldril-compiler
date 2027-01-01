using System.Globalization;
using Caldril.Tools.Hil;
using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.Hil.Run.Tests;

// What Caldril leaves out, it leaves out by choice. For each exclusion there is a small program in Excluded/ that uses it: the rule finds it
// there, and the program runs here by JavaScript's rules. So a thing that is not in Caldril is known, and could be.
public sealed class Excluded
{
    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "Excluded");

    private static string Rule(string file) => File.ReadLines(file).First()["// excludes: ".Length..];

    private static IEnumerable<string> Programs => Directory.EnumerateFiles(Root).Concat(Directory.EnumerateFiles(Root, "main.ts", SearchOption.AllDirectories)).Order(StringComparer.Ordinal);

    public static TheoryData<string> Files => [.. Programs.Select(file => Path.GetRelativePath(Root, file))];

    [Fact]
    public void EveryExclusionHasItsProgram() =>
        Assert.Equal(Bans.All.Where(static ban => ban.Level is not null).Select(static ban => ban.Name).Order(StringComparer.Ordinal), Programs.Select(Rule).Distinct().Order(StringComparer.Ordinal));

    [Theory, MemberData(nameof(Files))]
    public void IsFoundAndCouldRun(string name)
    {
        ProjectSources.WithJavaScript = true;
        var file = Path.Combine(Root, name);
        var root = Path.GetDirectoryName(file)!;
        var sources = new ProjectSources(root, [], [file]);
        var program = HilCompiler.Compile(name, sources.Files, Caldril.Hil.Run.Tests.Programs.Library.Value, sources.Resolve);
        Assert.Empty(Verifier.Check(program));
        var rule = Bans.All.First(ban => ban.Name == Rule(file));
        Assert.True(program.Ops.Any(at => rule.Finds(at.Op)), $"{rule.Name} is not found in\n{string.Concat(program.Modules.Select(module => Printer.Print(module)))}");
        using var written = new StringWriter(CultureInfo.InvariantCulture);
        Host? host = null;
        if (name == "code-made-from-text-enabled.cjs")
        {
            Assert.Equal("EvalError", Runner.Run(program, TextWriter.Null, entry: name).Thrown);
            host = new(Compile: Standard.Compiler(Caldril.Hil.Run.Tests.Programs.Library.Value));
        }
        var result = Runner.Run(program, written, entry: Path.GetFileName(file), host: host);
        Assert.Null(result.Error);
        Assert.Equal(File.ReadLines(file).Where(static line => line.StartsWith("// > ", StringComparison.Ordinal)).Select(static line => line[5..]), written.ToString().ReplaceLineEndings("\n").TrimEnd('\n').Split('\n'));
    }
}
