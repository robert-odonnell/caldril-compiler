using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Caldril.TypeScript.Frontend.Tests.Binding;

// The pinned upstream checkout (microsoft/TypeScript at 502a981), read in place. Nothing
// from it is copied into this repository: the test sources and the .symbols baselines are
// opened where they are, and every test that needs them skips with a message when the
// checkout is absent.
internal static partial class UpstreamCorpus
{
    public const string Revision = "502a981024b79219b447ed5f376a529df50118e3";

    private const string DefaultRoot = "/work/repos/TypeScript";

    // RILL_TS_UPSTREAM overrides the default location.
    public static string RootPath => Environment.GetEnvironmentVariable("RILL_TS_UPSTREAM") is { Length: > 0 } configured ? configured : DefaultRoot;

    public static string TestData => Path.Combine(RootPath, "tsc", "testdata");

    public static bool IsAvailable =>
        Directory.Exists(Path.Combine(TestData, "tests", "cases")) && Directory.Exists(Path.Combine(TestData, "baselines", "reference"));

    public static string MissingMessage =>
        $"The upstream TypeScript checkout ({Revision[..7]}) is not at '{RootPath}'; set RILL_TS_UPSTREAM to run the upstream corpus tests.";

    internal static string CasesPath => Path.Combine(TestData, "tests", "cases");

    // Compiler options that change nothing the binder, the lexical name resolver or the
    // .symbols positions depend on (they change checking, emit or the lib, and the lib's
    // declarations are never attempted). Any other `// @` option takes the case out.
    private static readonly HashSet<string> NeutralOptions = new(StringComparer.Ordinal)
    {
        "target", "strict", "strictnullchecks", "noimplicitany", "noimplicitthis", "noimplicitreturns", "noimplicitoverride",
        "nounusedlocals", "nounusedparameters", "noemit", "declaration", "sourcemap", "removecomments", "lib", "nolib",
        "exactoptionalpropertytypes", "nouncheckedindexedaccess", "strictpropertyinitialization", "strictfunctiontypes",
        "strictbindcallapply", "alwaysstrict", "useunknownincatchvariables", "nofallthroughcasesinswitch",
        "allowunreachablecode", "allowunusedlabels", "skiplibcheck", "skipdefaultlibcheck", "nopropertyaccessfromindexsignature",
        "noerrortruncation", "preserveconstenums", "importhelpers", "noemithelpers", "downleveliteration", "pretty",
        "newline", "module", "emitdeclarationonly", "declarationmap", "inlinesourcemap", "inlinesources", "outdir",
        "noimplicitusestrict", "stricttypechecks", "erasablesyntaxonly", "ignoredeprecations", "noresolve",
    };

    // The harness's option line (testrunner/test_case_parser.go optionRegex).
    [GeneratedRegex(@"^\/{2}\s*@(\w+)\s*:\s*([^\r\n]*)")]
    private static partial Regex OptionLine();

    [GeneratedRegex(@"^//// \[(?<path>[^\]]+)\] ////")]
    private static partial Regex BaselineHeader();

    public sealed record Case(string RelativePath, string UnitName, string Content, string BaselinePath, string SampleKey)
    {
        public string[] Alternatives { get; init; } = [];
        public string Directives { get; init; } = "";
        public string Configuration => KeyFor(BaselinePath);
        public string KeyFor(string path) => Path.GetFileName(path) + "|" + Directives;
    }

    public sealed record Selection(IReadOnlyList<Case> Eligible, IReadOnlyDictionary<string, int> Excluded, int Candidates);

    // The selection rule, applied in this order to tests/cases/{compiler,conformance}/**/*.ts:
    //   1. not a declaration file (.d.ts); .tsx, .js and the rest are never globbed;
    //   2. every `// @` option is one of NeutralOptions (so no @filename, @allowJs, @jsx,
    //      @experimentalDecorators, @useDefineForClassFields, @moduleDetection, ...);
    //   3. no triple-slash reference (it brings in another file);
    //   4. the unit text the harness builds has no line terminator other than \n
    //      (the harness joins lines with \n; a lone \r, U+2028 or U+2029 would make the
    //      baseline's code lines and the checker's line numbers disagree);
    //   5. it has a .symbols baseline (the unsuffixed one, else the first variant by name).
    // The sample is the first `size` eligible cases ordered by SHA-256 of the relative
    // path: deterministic, and spread over the directories instead of alphabetical.
    public static Selection Select()
    {
        var baselines = IndexBaselines();
        var excluded = new Dictionary<string, int>(StringComparer.Ordinal);
        var eligible = new List<Case>();
        var candidates = 0;
        foreach (var directory in new[] { "compiler", "conformance" })
        {
            var root = Path.Combine(TestData, "tests", "cases", directory);
            foreach (var path in Directory.EnumerateFiles(root, "*.ts", SearchOption.AllDirectories))
            {
                candidates++;
                var relative = "tests/cases/" + Path.GetRelativePath(Path.Combine(TestData, "tests", "cases"), path).Replace('\\', '/');
                if (path.EndsWith(".d.ts", StringComparison.Ordinal))
                {
                    Count(excluded, "declaration file (.d.ts)");
                    continue;
                }
                var source = File.ReadAllText(path);
                var (content, options) = BuildUnit(source);
                if (options.FirstOrDefault(option => !NeutralOptions.Contains(option)) is { } option)
                {
                    Count(excluded, option == "filename" ? "multi-file (@filename)" : "option changes semantics (@" + option + ")");
                    continue;
                }
                if (content.Contains("/// <reference", StringComparison.Ordinal))
                {
                    Count(excluded, "multi-file (/// <reference>)");
                    continue;
                }
                if (content.Contains('\r') || content.Contains((char)0x2028) || content.Contains((char)0x2029))
                {
                    Count(excluded, "line terminator other than \\n");
                    continue;
                }
                if (!baselines.TryGetValue(relative, out var baselinePaths))
                {
                    Count(excluded, "no .symbols baseline");
                    continue;
                }
                var baseline = baselinePaths.FirstOrDefault(static b => !Path.GetFileName(b).Contains('(')) ??
                    baselinePaths.OrderBy(static b => b, StringComparer.Ordinal).First();
                eligible.Add(new Case(relative, Path.GetFileName(path), content, baseline, Sha256(relative))
                {
                    Alternatives = [.. baselinePaths.Where(p => p != baseline).Order(StringComparer.Ordinal)],
                    Directives = string.Join("\n", source.Split('\n').Where(line => OptionLine().IsMatch(line)).Select(line => line.TrimEnd())),
                });
            }
        }
        eligible.Sort(static (a, b) => string.CompareOrdinal(a.SampleKey, b.SampleKey));
        return new Selection(eligible, excluded, candidates);
    }

    // testrunner/test_case_parser.go ParseTestFilesAndSymlinks for a single-file test: split
    // on \r?\n, drop option lines, join with \n, and drop leading blank lines.
    public static (string Content, List<string> Options) BuildUnit(string code)
    {
        var options = new List<string>();
        var content = new StringBuilder();
        foreach (var line in Regex.Split(code, "\r?\n"))
        {
            var match = OptionLine().Match(line);
            if (match.Success)
            {
                options.Add(match.Groups[1].Value.ToLowerInvariant());
                continue;
            }
            if (content.Length != 0)
                content.Append('\n');
            content.Append(line);
        }
        return (content.ToString(), options);
    }

    private static Dictionary<string, List<string>> IndexBaselines()
    {
        var index = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var directory in new[] { "compiler", "conformance" })
        {
            foreach (var path in Directory.EnumerateFiles(Path.Combine(TestData, "baselines", "reference", directory), "*.symbols"))
            {
                using var reader = new StreamReader(path);
                var header = reader.ReadLine();
                if (header is null || BaselineHeader().Match(header) is not { Success: true } match)
                    continue;
                var key = match.Groups["path"].Value;
                if (!index.TryGetValue(key, out var list))
                    index[key] = list = [];
                list.Add(path);
            }
        }
        return index;
    }

    private static void Count(Dictionary<string, int> counts, string key) => counts[key] = counts.GetValueOrDefault(key) + 1;

    internal static string Sha256(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
