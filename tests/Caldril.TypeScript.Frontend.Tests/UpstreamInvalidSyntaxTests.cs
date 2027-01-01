using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests;

// Every upstream unit the grammar accepts though the reference parser reports a syntax error
// for it (rdpg.differential's invalidAccepted, recorded in reference-go/expected-upstream.json)
// is refused by the new compiler somewhere: the checker's grammar checks, the profile check,
// the AST adapter or lowering (14 item 34; 25-grammar-gaps.md section 4). Each unit is
// compiled alone, as the differential parses it. The units are read in place from the pinned
// checkout, and the test skips without it.
public sealed partial class UpstreamInvalidSyntaxTests(ITestOutputHelper output)
{
    [GeneratedRegex(@"^\/\/\s*@(\w+)\s*:\s*([^\r\n]*)")]
    private static partial Regex OptionLine();

    // spec: TypeScript profile section 3
    [Fact]
    public async Task EveryInvalidUnitTheGrammarAcceptsIsRefused()
    {
        if (!UpstreamCorpus.IsAvailable)
        {
            output.WriteLine(UpstreamCorpus.MissingMessage);
            return;
        }

        var listed = InvalidAccepted();
        Assert.NotEmpty(listed);
        var compiled = new List<string>();
        var internalErrors = new List<string>();
        foreach (var path in listed)
        {
            var source = Unit(path);
            var compilation = await Toolchain.CompileAsync(source);
            var first = compilation.Diagnostics.Items.FirstOrDefault(static d => d.Severity == DiagnosticSeverity.Error);
            output.WriteLine($"{path}\t{(first is null ? "COMPILED" : Describe(first))}");
            if (compilation.Succeeded)
                compiled.Add(path);
            else if (compilation.Diagnostics.Items.Any(d => d.Message.StartsWith("Internal error", StringComparison.Ordinal)))
                internalErrors.Add(path);
        }
        Assert.True(compiled.Count == 0, "compiled: " + string.Join(", ", compiled));
        Assert.True(internalErrors.Count == 0, "refused by an internal error: " + string.Join(", ", internalErrors));
    }

    private static string Describe(Diagnostic diagnostic) =>
        $"{diagnostic.Code}{(diagnostic.ExternalCode is { } code ? " " + code : "")}: {diagnostic.Message.ReplaceLineEndings(" ")}";

    // The recorded result's invalidAccepted paths: <suite>/<test path>/<unit>.
    private static List<string> InvalidAccepted()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(CompilerRoot(),
            "src", "csharp", "tools", "TypeScriptGrammarCheck", "reference-go", "expected-upstream.json")));
        return [.. document.RootElement.GetProperty("invalidAccepted").EnumerateArray().Select(static unit => unit.GetString()!)];
    }

    // The unit's text as reference-go/build-corpus.mjs splits it: a `// @filename:` line starts
    // a unit and is not its text, text before the first belongs to the first unit, and other
    // option lines are dropped. A unit name's directories are flattened with `~`.
    private static string Unit(string path)
    {
        var testEnd = path.LastIndexOf('/');
        var test = path[..testEnd];
        var unit = path[(testEnd + 1)..];
        var file = Path.Combine(UpstreamCorpus.TestData, "tests", "cases", test);
        var lines = Regex.Split(File.ReadAllText(file, Encoding.UTF8).TrimStart('\uFEFF'), "\r\n?|\n");
        var units = new List<(string Name, StringBuilder? Text)>();
        string? name = null;
        StringBuilder? text = null;
        foreach (var line in lines)
        {
            var match = OptionLine().Match(line);
            if (match.Success)
            {
                if (!match.Groups[1].Value.Equals("filename", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (name is not null)
                    units.Add((name, text));
                name = match.Groups[2].Value.Trim();
                text = null;
                continue;
            }
            if (text is null)
                text = new StringBuilder(line);
            else
                text.Append('\n').Append(line);
        }
        units.Add((name ?? Path.GetFileName(file), text));
        foreach (var (unitName, unitText) in units)
        {
            var safe = string.Join("~", unitName.Replace('\\', '/').Split('/').Where(static part => part is { Length: > 0 } and not "." and not ".."));
            if (safe == unit || unitName == unit)
                return unitText?.ToString() ?? "";
        }
        throw new InvalidOperationException($"No unit {unit} in {test}.");
    }

    private static string CompilerRoot()
    {
        for (var current = new DirectoryInfo(AppContext.BaseDirectory); current is not null; current = current.Parent)
        {
            if (File.Exists(Path.Combine(current.FullName, "Caldril.Compiler.slnx")))
                return current.FullName;
        }
        throw new DirectoryNotFoundException("Could not find the compiler above the test output.");
    }
}
