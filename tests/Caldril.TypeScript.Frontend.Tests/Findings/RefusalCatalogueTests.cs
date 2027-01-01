using Caldril.TypeScript.Frontend.Findings;
using System.Reflection;
using System.Text.RegularExpressions;
using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests.Findings;

// spec: CMP-SOURCE-006(4). The catalogue classifies named refusals
// as well as the diagnostics produced by language levels and HIL.
public sealed partial class RefusalCatalogueTests
{
    internal const string Frontend = "src/csharp/Caldril.TypeScript.Frontend";

    private static IReadOnlyList<(string Field, ProfileRule Rule)> Entries() =>
        [.. typeof(Refusals).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(static field => field.FieldType == typeof(ProfileRule))
            .Select(static field => (field.Name, (ProfileRule)field.GetValue(null)!))];

    // spec: CMP-SOURCE-006(4)
    [Fact]
    public void EveryEntryHasAUniqueIdAKindASectionAndAText()
    {
        var entries = Entries();
        Assert.NotEmpty(entries);
        Assert.Empty(entries.GroupBy(static entry => entry.Rule.Id).Where(static group => group.Count() > 1).Select(static group => group.Key));
        foreach (var (field, rule) in entries)
        {
            Assert.Equal(Kebab().Replace(field, "-").ToLowerInvariant(), rule.Id);
            Assert.Contains(rule.Kind, (DiagnosticRefusal[])[DiagnosticRefusal.OutOfProfile, DiagnosticRefusal.NotBuiltYet, DiagnosticRefusal.Limit]);
            // A profile rule is stated in a section of the profile or, like every limit, in the clause that sets it.
            Assert.Matches(rule.Kind == DiagnosticRefusal.Limit ? @"^[A-Z]+(-[A-Z]+)?-\d{3}\(\d+\)$" : @"^(\d+(\.\d+)?|[A-Z]+-[A-Z]+-\d{3}\(\d+\))$", rule.Section);
            Assert.False(string.IsNullOrWhiteSpace(rule.Text), rule.Id);
        }
    }

    // spec: CMP-SOURCE-006(4)
    // One rule stated under two ids could be given two kinds.
    [Fact]
    public void NoRuleIsStatedTwice() =>
        Assert.Empty(Entries().GroupBy(static entry => entry.Rule.Text).Where(static group => group.Count() > 1)
            .Select(static group => string.Join(", ", group.Select(static entry => entry.Rule.Id))));

    // spec: CMP-SOURCE-006(4)
    // Out of the profile is for good. What the compiler could build is not built yet, and its
    // message does not call it a rule of the profile.
    [Fact]
    public void AMessageAgreesWithItsRulesKind()
    {
        var rules = Entries().ToDictionary(static entry => entry.Field, static entry => entry.Rule, StringComparer.Ordinal);
        var wrong = new List<string>();
        var unused = rules.Keys.ToHashSet(StringComparer.Ordinal);
        foreach (var path in Sources(includeDriver: true))
        {
            var text = File.ReadAllText(path);
            foreach (Match use in RuleUse().Matches(text))
            {
                if (!rules.TryGetValue(use.Groups[1].Value, out var rule))
                    continue; // Another object's Refusals.
                unused.Remove(use.Groups[1].Value);
                var start = Math.Max(text.LastIndexOf(';', use.Index), text.LastIndexOf("{\n", use.Index, StringComparison.Ordinal)) + 1;
                if (rule.Kind != DiagnosticRefusal.OutOfProfile && ProfileClaim().IsMatch(text[start..use.Index]))
                    wrong.Add($"{Path.GetFileName(path)}:{text.AsSpan(0, use.Index).Count('\n') + 1} {use.Groups[1].Value}");
            }
        }
        // Some identifiers describe the documented JavaScript differences
        // only. A removed compiler path must leave no other dead entries.
        var differences = DifferencesFromJavaScript.Rows.SelectMany(static row => row.Rules)
            .Concat(DifferencesFromJavaScript.OfRillAlone).ToHashSet();
        Assert.DoesNotContain(unused, field => !differences.Contains(rules[field]));
        Assert.Empty(wrong);
    }

    // spec: CMP-SOURCE-006(4)
    // The kind belongs to the rule: outside the catalogue, the front end reads refusal kinds
    // but never writes one.
    [Fact]
    public void NoSourceOutsideTheCatalogueWritesARefusalKind()
    {
        var writers = Sources().SelectMany(static path => File.ReadLines(path).Select((line, index) => (path, line, index)))
            .Where(static entry => KindWrite().IsMatch(entry.line) && !KindRead().IsMatch(entry.line))
            .Select(entry => $"{Path.GetFileName(entry.path)}:{entry.index + 1}");
        Assert.Empty(writers);
    }

    // The driver also reports catalogue entries at the import boundary.
    internal static IEnumerable<string> Sources(bool includeDriver = false)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(directory.FullName, Frontend)))
            directory = directory.Parent ?? throw new DirectoryNotFoundException(Frontend);
        string[] folders = includeDriver ? [Frontend, "src/csharp/tools/caldril-compile"] : [Frontend];
        return folders.SelectMany(folder => Directory.EnumerateFiles(Path.Combine(directory.FullName, folder), "*.cs", SearchOption.AllDirectories))
            .Where(static path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
                !Path.GetFileName(path).StartsWith("Refusals.", StringComparison.Ordinal));
    }

    [GeneratedRegex(@"\bRefusals\.(\w+)")]
    private static partial Regex RuleUse();

    [GeneratedRegex(@"(outside|not in|in) (the|this) profile|(the|this) profile (refuses|does not|supports|represents|cannot)|profile rule", RegexOptions.IgnoreCase)]
    private static partial Regex ProfileClaim();

    [GeneratedRegex(@"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])")]
    private static partial Regex Kebab();

    [GeneratedRegex(@"DiagnosticRefusal\.(OutOfProfile|NotBuiltYet|Limit)")]
    private static partial Regex KindWrite();

    [GeneratedRegex(@"[=!]=\s*DiagnosticRefusal\.")]
    private static partial Regex KindRead();
}
