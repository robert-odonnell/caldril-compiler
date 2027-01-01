using System.Text.RegularExpressions;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

// One upstream test case's .types baseline and the options it was produced with. The
// selection rule is UpstreamCorpus.Select (the binder trial's): the .types baseline is the
// one next to the .symbols baseline it chose, so a case with several configurations uses the
// unsuffixed baseline, else the first configuration by name, and its options are the case's
// `// @` options overridden by that configuration (`name(strict=false,target=es5).types`).
internal sealed partial record TypeBaselineCase(UpstreamCorpus.Case Case, string TypesPath, IReadOnlyDictionary<string, string> Options, bool HadErrorBaseline)
{
    [GeneratedRegex(@"^\/{2}\s*@(\w+)\s*:\s*([^\r\n]*)", RegexOptions.Multiline)]
    private static partial Regex OptionLine();

    [GeneratedRegex(@"\((?<config>[^()]*)\)\.types$")]
    private static partial Regex Configuration();

    public static TypeBaselineCase? From(UpstreamCorpus.Case testCase)
    {
        var typesPath = Path.ChangeExtension(testCase.BaselinePath, ".types");
        if (!File.Exists(typesPath))
            return null;
        var source = File.ReadAllText(Path.Combine(UpstreamCorpus.TestData, testCase.RelativePath));
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match match in OptionLine().Matches(source))
            options[match.Groups[1].Value.ToLowerInvariant()] = match.Groups[2].Value.Trim();
        if (Configuration().Match(Path.GetFileName(typesPath)) is { Success: true } configuration)
        {
            foreach (var pair in configuration.Groups["config"].Value.Split(','))
            {
                var equals = pair.IndexOf('=', StringComparison.Ordinal);
                if (equals > 0)
                    options[pair[..equals].Trim().ToLowerInvariant()] = pair[(equals + 1)..].Trim();
            }
        }
        var errorsPath = typesPath[..^".types".Length] + ".errors.txt";
        return new TypeBaselineCase(testCase, typesPath, options, File.Exists(errorsPath));
    }

    public bool? Flag(string name) =>
        Options.TryGetValue(name, out var value) ? value.Split(',')[0].Trim().ToLowerInvariant() switch
        {
            "true" => true,
            "false" => false,
            _ => null,
        } : null;

    public string? Value(string name) => Options.TryGetValue(name, out var value) ? value.Split(',')[0].Trim() : null;

    public IReadOnlyList<string>? Libs => Options.TryGetValue("lib", out var value)
        ? [.. value.Split(',').Select(static lib => lib.Trim()).Where(static lib => lib.Length > 0)]
        : null;

    // The records of the unit's section, each with the code line it follows (the reader of
    // SymbolBaseline, for `>text : type` lines).
    public List<(int Line, string Text)>? ReadRecords()
    {
        var lines = File.ReadAllText(TypesPath).Split("\r\n");
        var start = Array.IndexOf(lines, $"=== {Case.UnitName} ===");
        if (start < 0)
            return null;
        var codeLines = Case.Content.Split('\n');
        var next = 0;
        var records = new List<(int, string)>();
        for (var index = start + 1; index < lines.Length; index++)
        {
            var line = lines[index];
            if (line.StartsWith("=== ", StringComparison.Ordinal) && line.EndsWith(" ===", StringComparison.Ordinal))
                break;
            if (line.StartsWith('>') && line.Contains(" : ", StringComparison.Ordinal) && !(next < codeLines.Length && codeLines[next] == line))
            {
                records.Add((next - 1, line[1..]));
                continue;
            }
            if (next < codeLines.Length && codeLines[next] == line)
                next++;
        }
        return records;
    }
}
