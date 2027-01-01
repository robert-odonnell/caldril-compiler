using System.Text.RegularExpressions;

namespace Caldril.TypeScript.Frontend.Tests.Findings;

// Every diagnostic has one origin. A TypeScript error comes from the syntax or the checker, a refusal
// names its rule (RefusalCatalogueTests), and a module that cannot be linked has the link code.
public sealed partial class DiagnosticOriginTests
{
    private static readonly string[] Syntactic = ["Syntax/SyntaxTree.cs", "Syntax/SyntaxChecks.cs", "Syntax/TsxScanner.cs", "ParsedSources.cs"];

    // spec: CMP-SOURCE-006(4)
    [Fact]
    public void ATypeScriptCodeComesFromTheSyntaxOrTheChecker()
    {
        var wrong = new List<string>();
        foreach (var (path, text) in Sources())
        {
            if (path != "Findings/TypeScriptCodes.cs" && ExternalCode().IsMatch(text))
                wrong.Add($"{path} sets an external code");
            if (!Syntactic.Contains(path) && text.Contains("TypeScriptCodes.Syntax(", StringComparison.Ordinal))
                wrong.Add($"{path} reports a syntax error");
        }
        Assert.Empty(wrong);
    }

    private static IEnumerable<(string Path, string Text)> Sources()
    {
        foreach (var path in RefusalCatalogueTests.Sources())
            yield return (path[(path.IndexOf(RefusalCatalogueTests.Frontend, StringComparison.Ordinal) + RefusalCatalogueTests.Frontend.Length + 1)..].Replace('\\', '/'),
                File.ReadAllText(path));
    }

    [GeneratedRegex(@"\bExternalCode\s*=[^=]")]
    private static partial Regex ExternalCode();
}
