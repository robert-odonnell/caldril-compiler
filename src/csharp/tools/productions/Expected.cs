using System.Globalization;
using System.Text.RegularExpressions;

namespace Caldril.Tools.Productions;

// Where TypeScript finds the grammar of its own test cases wrong, as it records it for each. Its parser takes much that
// its checker then refuses, so that a form can be in the grammar and be no form of the language.
internal sealed partial class Expected(string directory)
{
    private readonly Dictionary<string, List<string>> files = Directory.EnumerateFiles(directory, "*.errors.txt", SearchOption.AllDirectories)
        .GroupBy(static path => Stem(Path.GetFileName(path))).ToDictionary(static group => group.Key, static group => group.ToList(), StringComparer.Ordinal);

    // `a(target=es5).errors.txt` is the case `a` with other options.
    private static string Stem(string name) => name[..^".errors.txt".Length] is var stem && stem.IndexOf('(', StringComparison.Ordinal) is > 0 and var options ? stem[..options] : stem;

    [GeneratedRegex(@"^(?<file>[^\s(][^(]*)\((?<line>\d+),\d+\): error TS(?<code>\d+):", RegexOptions.Multiline)]
    private static partial Regex Error();

    [GeneratedRegex(@"^\s*//\s*@\w+\s*:")]
    private static partial Regex Directive();

    // The codes of what is wrong whatever the types are.
    private static bool IsGrammar(int code) => code is >= 1000 and < 2000 or >= 17000 and < 19000 or 2364 or 2406 or 2487 or 2777 or 2779 or 2780 or 2781;

    // The lines of one file of a case that have such an error, counted as they are written in it.
    internal IReadOnlySet<int> Lines(string casePath, string unitPath, string text)
    {
        var found = new HashSet<int>();
        if (!files.TryGetValue(Path.GetFileNameWithoutExtension(casePath), out var recorded)) return found;
        var numbers = recorded.SelectMany(static path => Error().Matches(File.ReadAllText(path))).Where(at => IsGrammar(int.Parse(at.Groups["code"].ValueSpan, CultureInfo.InvariantCulture)) && Path.GetFileName(at.Groups["file"].Value) == Path.GetFileName(unitPath))
            .Select(static at => int.Parse(at.Groups["line"].ValueSpan, CultureInfo.InvariantCulture)).ToHashSet();
        if (numbers.Count == 0) return found;
        // The record leaves out the options of the case, and the empty lines at its start.
        var (written, kept) = (0, 0);
        foreach (var line in text.Split('\n'))
        {
            written++;
            if (Directive().IsMatch(line) || kept == 0 && line.Trim().Length == 0) continue;
            if (numbers.Contains(++kept)) found.Add(written);
        }
        return found;
    }
}
