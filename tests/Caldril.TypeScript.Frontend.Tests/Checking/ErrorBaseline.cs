using System.Text.RegularExpressions;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

// One upstream test case's .errors.txt baseline and the options it was produced with. The
// selection rule is UpstreamCorpus.Select (the binder trial's, as for the .types comparison):
// the baseline variant is the one next to the .symbols baseline it chose, and its options are
// the case's `// @` options overridden by that variant's configuration
// (`name(strict=false,target=es5).errors.txt`). No .errors.txt means no diagnostics.
//
// The reader takes the baseline's header: one diagnostic per line, `file(line,col): error
// TSnnnn: message`, a global diagnostic without the location, and the message chain on the
// lines after it, indented two spaces per level (diagnosticwriter.WriteFormatDiagnostic with
// the harness's \r\n). Related information is read from the body (`!!! related TSnnnn
// file:line:col: message`), in the order the body writes the diagnostics.
internal sealed partial record ErrorBaselineCase(UpstreamCorpus.Case Case, string? ErrorsPath, IReadOnlyDictionary<string, string> Options)
{
    [GeneratedRegex(@"^\/{2}\s*@(\w+)\s*:\s*([^\r\n]*)", RegexOptions.Multiline)]
    private static partial Regex OptionLine();

    [GeneratedRegex(@"\((?<config>[^()]*)\)\.symbols$")]
    private static partial Regex Configuration();

    [GeneratedRegex(@"^(?:(?<file>\S.*?)\((?<line>\d+|--),(?<col>\d+|--)\): |(?<file>\S.*?):(?<line>\d+):(?<col>\d+) - )?(?<category>error|warning|message|suggestion) TS(?<code>\d+): (?<message>.*)$")]
    private static partial Regex HeaderLine();

    [GeneratedRegex(@"^!!! related TS(?<code>\d+)(?: (?<file>[^:]+):(?<line>\d+|--):(?<col>\d+|--))?: (?<message>.*)$")]
    private static partial Regex RelatedLine();

    [GeneratedRegex(@"^!!! (?<category>error|warning|message|suggestion) TS(?<code>\d+): (?<rest>.*)$")]
    private static partial Regex BodyErrorLine();

    public static ErrorBaselineCase From(UpstreamCorpus.Case testCase)
    {
        var baseline = testCase.BaselinePath;
        var errorsPath = baseline[..^".symbols".Length] + ".errors.txt";
        var source = File.ReadAllText(Path.Combine(UpstreamCorpus.TestData, testCase.RelativePath));
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match match in OptionLine().Matches(source))
            options[match.Groups[1].Value.ToLowerInvariant()] = match.Groups[2].Value.Trim();
        if (Configuration().Match(Path.GetFileName(baseline)) is { Success: true } configuration)
        {
            foreach (var pair in configuration.Groups["config"].Value.Split(','))
            {
                var equals = pair.IndexOf('=', StringComparison.Ordinal);
                if (equals > 0)
                    options[pair[..equals].Trim().ToLowerInvariant()] = pair[(equals + 1)..].Trim();
            }
        }
        return new ErrorBaselineCase(testCase, File.Exists(errorsPath) ? errorsPath : null, options);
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

    public sealed record Related(int Code, string? File, int Line, int Column, string Message);

    // A baseline diagnostic: File is null for a global diagnostic; Line and Column are one-based,
    // or zero for a lib file's (--,--) location. Text is the flattened message, chain included,
    // with \n between its lines.
    public sealed record Entry(string? File, int Line, int Column, string Category, int Code, string Head, string Text)
    {
        public List<Related> RelatedInformation { get; } = [];
    }

    [GeneratedRegex(@"\x1B\[[0-9;]*m")]
    private static partial Regex Ansi();

    public List<Entry> Read() => ErrorsPath is null ? [] : Parse(File.ReadAllText(ErrorsPath), ErrorsPath);

    internal static List<Entry> Parse(string text, string path)
    {
        if (text.Length == 0)
            return [];
        var lines = Ansi().Replace(text, "").Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var continuation = false;
        var entries = new List<Entry>();
        var index = 0;
        for (; index < lines.Length; index++)
        {
            var line = lines[index];
            if (line.StartsWith("====", StringComparison.Ordinal) || line.StartsWith("!!! ", StringComparison.Ordinal))
                break;
            // Pretty headers are separated by blank lines and annotated excerpts.
            if (line.Length == 0)
            {
                continuation = false;
                continue;
            }
            var match = HeaderLine().Match(line);
            if (!match.Success)
            {
                // A chain line, or a continuation of a message with a line break in it.
                if (continuation)
                {
                    var last = entries[^1];
                    entries[^1] = last with { Text = last.Text + "\n" + line };
                }
                continue;
            }
            continuation = true;
            var file = match.Groups["file"].Success ? match.Groups["file"].Value : null;
            var lineNumber = match.Groups["line"].Success && match.Groups["line"].Value != "--" ? int.Parse(match.Groups["line"].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
            var column = match.Groups["col"].Success && match.Groups["col"].Value != "--" ? int.Parse(match.Groups["col"].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
            var message = match.Groups["message"].Value;
            entries.Add(new Entry(file, lineNumber, column, match.Groups["category"].Value, int.Parse(match.Groups["code"].Value, System.Globalization.CultureInfo.InvariantCulture), message, message));
        }
        if (entries.Count == 0)
            throw new InvalidDataException($"No diagnostic headers in nonempty baseline {path}");
        ReadRelatedInformation(lines, index, entries);
        return entries;
    }

    // The body writes each diagnostic's `!!! error` lines and then its `!!! related` lines: global
    // diagnostics first, then each file's in order. The header has the same order.
    private static void ReadRelatedInformation(string[] lines, int start, List<Entry> entries)
    {
        var ordinal = -1;
        for (var index = start; index < lines.Length; index++)
        {
            var line = lines[index];
            if (BodyErrorLine().Match(line) is { Success: true } error)
            {
                // A chain line has two or more spaces after the colon.
                if (!error.Groups["rest"].Value.StartsWith("  ", StringComparison.Ordinal))
                    ordinal++;
                continue;
            }
            if (ordinal >= 0 && ordinal < entries.Count && RelatedLine().Match(line) is { Success: true } related)
            {
                var relatedLine = related.Groups["line"].Success && related.Groups["line"].Value != "--" ? int.Parse(related.Groups["line"].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
                var relatedColumn = related.Groups["col"].Success && related.Groups["col"].Value != "--" ? int.Parse(related.Groups["col"].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
                entries[ordinal].RelatedInformation.Add(new Related(int.Parse(related.Groups["code"].Value, System.Globalization.CultureInfo.InvariantCulture),
                    related.Groups["file"].Success ? related.Groups["file"].Value : null, relatedLine, relatedColumn, related.Groups["message"].Value));
            }
        }
    }
}
