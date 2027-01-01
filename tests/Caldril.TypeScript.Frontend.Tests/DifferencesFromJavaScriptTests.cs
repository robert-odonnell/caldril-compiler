using Caldril.TypeScript.Frontend.Findings;
using System.Reflection;
using System.Text.RegularExpressions;
using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// The list has a row for each source of a difference, each row has a source, and each
// row's example does what the row says.
public sealed partial class DifferencesFromJavaScriptTests
{
    [GeneratedRegex(@"@caldril-difference (?<id>[\w-]+)")]
    private static partial Regex Tag();

    public static TheoryData<string> Ids() => [.. DifferencesFromJavaScript.Rows.Select(static row => row.Id)];

    // spec: CMP-HIL-006(3,4,6). Missing lowerings, language exclusions and
    // strict TypeScript errors remain distinguishable to callers.
    [Theory]
    [MemberData(nameof(Ids))]
    public async Task TheExampleShowsTheDifference(string id)
    {
        var row = DifferencesFromJavaScript.Rows.Single(row => row.Id == id);
        var level = row.Level == TestLevel.Level3 ? Toolchain.Level3.Value : Toolchain.Level4.Value;
        if (row.Form is DifferenceForm.Type or DifferenceForm.Refusal or DifferenceForm.NotBuiltYet)
        {
            var result = await Toolchain.CompileAtLevelAsync(level, row.Example);
            Assert.Null(result.Image);
            var expected = row.Form switch
            {
                DifferenceForm.Refusal => DiagnosticRefusal.OutOfProfile,
                DifferenceForm.NotBuiltYet => DiagnosticRefusal.NotBuiltYet,
                _ => DiagnosticRefusal.None,
            };
            Assert.Contains(result.Diagnostics.Items, d => d.IsError && d.Refusal == expected &&
                (row.Form != DifferenceForm.Type || d.ExternalCode != null) &&
                d.Message.Contains(row.Expected, StringComparison.Ordinal));
            Assert.DoesNotContain(result.Diagnostics.Items, static d => d.Code == DiagnosticCode.InternalCompilerError);
            return;
        }
        var run = await Toolchain.RunAtLevelAsync(level, row.Example, expectedTrap: row.Form == DifferenceForm.Trap ? row.Expected.Split(':')[0] : null);
        if (row.Form == DifferenceForm.Trap)
        {
            Assert.NotEqual(0, run.ExitCode);
            var parts = row.Expected.Split(": ", 2, StringSplitOptions.None);
            if (row.HasSourcePosition)
                Assert.Matches($@"^trap {parts[0]}: main\.ts:\d+:\d+: {Regex.Escape(parts[1])}\r?\n", run.StandardError);
            else
                Assert.Contains(row.Expected, run.StandardError, StringComparison.Ordinal);
            return;
        }
        Assert.Equal("", run.StandardError);
        Assert.Equal(row.Expected + "\n", run.StandardOutput);
    }

    [Fact]
    public async Task UnaryPlusAcceptsTextAndBooleanOperands()
    {
        var run = await Toolchain.CompileAndRunAsync("""const s = "3"; console.log(+s); console.log(+true, +false);""");
        Assert.Equal("3\n1 0\n", run.StandardOutput);
    }

    [Fact]
    public void EveryRowHasASourceAndEveryTagARow()
    {
        var tags = Tags();
        var ids = DifferencesFromJavaScript.Rows.Select(static row => row.Id).ToArray();
        Assert.Equal(ids.Distinct().Order(StringComparer.Ordinal), ids);
        Assert.Empty(tags.Keys.Except(ids));
        Assert.Empty(DifferencesFromJavaScript.Rows.Where(row => row.Rules.Length == 0 && !tags.ContainsKey(row.Id)).Select(static row => row.Id));
    }

    // Sections 5 and 6 of the profile are its values and its library: what a rule refuses there, JavaScript does. A rule
    // of the syntax a program may use is its own statement, in its own section, and a row may name it.
    [Fact]
    public void EveryRuleOfTheValuesAndTheLibraryHasARow()
    {
        var rules = typeof(Refusals).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(static field => field.FieldType == typeof(ProfileRule))
            .Select(static field => (ProfileRule)field.GetValue(null)!)
            .Where(static rule => rule.Kind == DiagnosticRefusal.OutOfProfile && rule.Section is "5" or "6");
        var listed = DifferencesFromJavaScript.Rows.SelectMany(static row => row.Rules).Concat(DifferencesFromJavaScript.OfRillAlone).ToArray();
        Assert.Equal("", string.Join(", ", rules.Except(listed).Select(static rule => $"{rule.Id} ({rule.Section}): {rule.Text}")));
        Assert.Empty(listed.GroupBy(static rule => rule.Id).Where(static group => group.Count() > 1).Select(static group => group.Key));
    }

    private static Dictionary<string, List<string>> Tags()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(directory.FullName, "src", "csharp")))
            directory = directory.Parent ?? throw new DirectoryNotFoundException("src/csharp");
        var tags = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var project in (string[])["Caldril.TypeScript.Frontend", "Caldril.TypeScript.Runtime"])
        {
            var root = Path.Combine(directory.FullName, "src", "csharp", project);
            foreach (var path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Where(static path =>
                Path.GetExtension(path) is ".cs" or ".ts" && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
            {
                foreach (Match match in Tag().Matches(File.ReadAllText(path)))
                {
                    if (!tags.TryGetValue(match.Groups["id"].Value, out var places))
                        tags.Add(match.Groups["id"].Value, places = []);
                    places.Add(Path.GetRelativePath(root, path));
                }
            }
        }
        return tags;
    }
}
