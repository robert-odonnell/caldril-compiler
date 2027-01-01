using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Syntax;

namespace Caldril.TypeScript.Frontend.Tests.Binding;

// Compare the actual input to the binder, before any checker or Caldril projection.
// Run against the tsoracle built from the pinned source. Do not use a .types
// baseline as a proxy for parse success: many clean trees have type errors.
public sealed class UpstreamTreeTests(ITestOutputHelper output)
{
    [Fact]
    public Task EveryUnrecoveredTreeMatchesThePinnedParser() =>
        UpstreamComparison.Corpus(output, bind: false);

    [Fact]
    public Task BundledDeclarationsMatchThePinnedParser() =>
        UpstreamComparison.Libraries(output, bind: false);
}

public sealed class UpstreamBindingTests(ITestOutputHelper output)
{
    [Fact]
    public Task EveryUnrecoveredFileMatchesThePinnedBinder() =>
        UpstreamComparison.Corpus(output, bind: true);

    [Fact]
    public Task BundledDeclarationsMatchThePinnedBinder() =>
        UpstreamComparison.Libraries(output, bind: true);
}

internal static partial class UpstreamComparison
{
    // RILL_TS_AST_LIST names a file with the path of a source on each line, to compare those in place of the corpus.
    public static Task Corpus(ITestOutputHelper output, bool bind) => Environment.GetEnvironmentVariable("RILL_TS_AST_LIST") is { Length: > 0 } list
        ? CompareSources(output, bind, File.ReadLines(list).Select(static path => (path, Path.GetFileName(path), File.ReadAllText(path).TrimStart('\uFEFF'))), null, null)
        : CompareSources(output, bind, Sources(), 15172, 802, Environment.GetEnvironmentVariable("RILL_TS_AST_CASE"));

    public static Task Libraries(ITestOutputHelper output, bool bind) =>
        CompareSources(output, bind, BundledDeclarations(), 116, 0);

    private static IEnumerable<(string Fixture, string Name, string Text)> BundledDeclarations()
    {
        var directory = Path.Combine(UpstreamCorpus.RootPath, "tsc", "internal", "bundled", "libs");
        foreach (var path in Directory.EnumerateFiles(directory, "*.d.ts").Order(StringComparer.Ordinal))
            yield return (Path.GetFileName(path), Path.GetFileName(path), File.ReadAllText(path));
    }

    private static async Task CompareSources(ITestOutputHelper output, bool bind,
        IEnumerable<(string Fixture, string Name, string Text)> sources,
        int? cleanCount, int? recoveryCount, string? filter = null)
    {
        var executable = Environment.GetEnvironmentVariable("RILL_TS_AST_ORACLE");
        if (string.IsNullOrEmpty(executable) || !File.Exists(executable))
            Assert.Skip("Set RILL_TS_AST_ORACLE to the pinned Go tsoracle executable.");
        if (!UpstreamCorpus.IsAvailable)
            Assert.Skip(UpstreamCorpus.MissingMessage);
        using var oracle = Process.Start(new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardInput = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
        })!;
        var compared = 0;
        var recovery = 0;
        var nodes = 0;
        var symbols = 0;
        var identifiers = 0;
        var flow = 0;
        var bindDiagnostics = 0;
        var failures = new List<string>();
        try
        {
            foreach (var unit in sources)
            {
                if (!string.IsNullOrEmpty(filter) && !unit.Fixture.Contains(filter, StringComparison.Ordinal))
                    continue;
                var input = JsonSerializer.Serialize(new { path = unit.Name, source = unit.Text, ast = !bind, bind });
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
                deadline.CancelAfter(TimeSpan.FromMinutes(1));
                await oracle.StandardInput.WriteLineAsync(input.AsMemory(), deadline.Token);
                var line = await oracle.StandardOutput.ReadLineAsync(deadline.Token);
                using var response = JsonDocument.Parse(line ?? throw new EndOfStreamException(unit.Fixture));
                var result = response.RootElement;
                if (result.TryGetProperty("error", out var error))
                    Assert.Fail($"{unit.Fixture} oracle failure {error}");
                if (result.GetProperty("diagnostics").GetArrayLength() != 0)
                {
                    recovery++;
                    continue;
                }
                var expected = result.GetProperty(bind ? "binding" : "nodes");
                if (bind)
                {
                    nodes += expected.GetProperty("nodes").GetArrayLength();
                    symbols += expected.GetProperty("symbols").GetArrayLength();
                    identifiers += expected.GetProperty("lookup").GetArrayLength();
                    flow += expected.GetProperty("flow")[1].GetArrayLength();
                    bindDiagnostics += expected.GetProperty("diagnostics").GetArrayLength();
                }
                else
                    nodes += expected.GetArrayLength();
                compared++;
                try
                {
                    var diagnostics = new DiagnosticBag();
                    // tsoracle calls ParseSourceFile directly with just the file name
                    // and path. Its zero-valued options leave even .mts/.cts files
                    // dependent on an explicit module indicator.
                    var tree = SyntaxParser.Parse(new SourceId(1), unit.Text, diagnostics, path: unit.Name,
                        moduleOptions: new ExternalModuleIndicatorOptions(Force: false, Jsx: false));
                    if (diagnostics.HasErrors || tree is null)
                        failures.Add($"{unit.Fixture} ({unit.Name}) rejected {diagnostics.Freeze().Items.FirstOrDefault()?.Message}");
                    else
                    {
                        // The native host roots the virtual path before creating a
                        // file symbol. Give both binders the same input path.
                        var name = bind ? result.GetProperty("fileName").GetString()! : unit.Name;
                        var file = AstBuilder.Build(name, unit.Text, tree, asWritten: true);
                        var mismatch = bind ? CompareBindings(file, expected) :
                            Compare(file, expected, result.GetProperty("declaration").GetBoolean());
                        if (mismatch is not null)
                            failures.Add($"{unit.Fixture} ({unit.Name}) {mismatch}");
                    }
                }
                catch (Exception failure) when (failure is not OperationCanceledException)
                {
                    failures.Add($"{unit.Fixture} ({unit.Name}) {failure.GetType().Name} {failure.Message}");
                }
            }
            oracle.StandardInput.Close();
            await oracle.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.Equal(0, oracle.ExitCode);
        }
        finally
        {
            if (!oracle.HasExited)
                oracle.Kill();
        }

        output.WriteLine($"{compared} clean parses with {nodes} nodes, {recovery} recovery cases, {failures.Count} differences.");
        if (bind)
            output.WriteLine($"{symbols} symbols, {identifiers} identifier lookups, {flow} flow nodes, {bindDiagnostics} binder diagnostics.");
        Assert.True(compared != 0, "No unrecovered sources selected.");
        if (string.IsNullOrEmpty(filter) && cleanCount is not null)
        {
            Assert.Equal(cleanCount, compared);
            Assert.Equal(recoveryCount, recovery);
        }
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures.Take(50)));
    }

    private static string? CompareBindings(SourceFile file, JsonElement expected)
    {
        var actual = JsonSerializer.SerializeToElement(BoundFile.Capture(file));
        foreach (var property in expected.EnumerateObject())
        {
            var name = property.Name;
            var value = property.Value;
            var result = actual.GetProperty(name);
            if (!JsonElement.DeepEquals(value, result))
                return Difference(name, value, result);
        }
        return null;

        static string Difference(string path, JsonElement expected, JsonElement actual)
        {
            if (expected.ValueKind == JsonValueKind.Array && actual.ValueKind == JsonValueKind.Array)
            {
                var i = 0;
                var results = actual.EnumerateArray();
                foreach (var item in expected.EnumerateArray())
                {
                    if (!results.MoveNext())
                        break;
                    if (!JsonElement.DeepEquals(item, results.Current))
                        return Difference($"{path}[{i}]", item, results.Current);
                    i++;
                }
                return $"{path} expected {expected.GetArrayLength()} entries, got {actual.GetArrayLength()}";
            }
            return $"{path} expected {expected}, got {actual}";
        }
    }

    // Numeric Kind aliases have multiple spellings in .NET. The Go kind
    // name at index 6 is included solely to make a failure readable.
    private static string? Compare(SourceFile file, JsonElement expected, bool declaration)
    {
        if (file.IsDeclarationFile != declaration)
            return $"expected declaration file = {declaration}";
        var pending = new Stack<(Node Node, Node? Parent, int ParentIndex)>();
        pending.Push((file, null, -1));
        var index = 0;
        foreach (var row in expected.EnumerateArray())
        {
            if (!pending.TryPop(out var current))
                return $"missing node {index} {row}";
            var node = current.Node;
            var text = node.Kind is Kind.Identifier or Kind.PrivateIdentifier or Kind.StringLiteral or Kind.NumericLiteral or
                Kind.BigIntLiteral or Kind.NoSubstitutionTemplateLiteral or Kind.TemplateHead or Kind.TemplateMiddle or
                Kind.TemplateTail or Kind.RegularExpressionLiteral or Kind.JsxText ? node.Text : "";
            var op = node.Kind switch
            {
                Kind.PrefixUnaryExpression or Kind.PostfixUnaryExpression or Kind.TypeOperator or Kind.HeritageClause or
                    Kind.MetaProperty or Kind.ModuleDeclaration => node.OperatorKind,
                Kind.ImportClause => node.IsTypeOnly ? Kind.TypeKeyword : node.OperatorKind,
                _ => Kind.Unknown,
            };
            var typeOnly = node.IsTypeOnly && node.Kind is (Kind.ImportEqualsDeclaration or Kind.ImportSpecifier or
                Kind.ImportClause or Kind.ExportDeclaration or Kind.ExportSpecifier);
            if (node.Parent != current.Parent || (int)node.Kind != row[0].GetInt32() ||
                node.Pos != row[1].GetInt32() || node.End != row[2].GetInt32() ||
                current.ParentIndex != row[3].GetInt32() || (uint)node.Flags != row[4].GetUInt32() ||
                !EqualText(text, row[5]) || (int)op != row[7].GetInt32() ||
                typeOnly != row[8].GetBoolean() || node.IsExportEquals != row[9].GetBoolean())
                return $"node {index} expected {row}, got {node.Kind} [{node.Pos},{node.End}) parent {current.ParentIndex} flags {(uint)node.Flags} text '{text}' operator {op} typeOnly {typeOnly} exportEquals {node.IsExportEquals}";
            for (var child = node.Children.Count - 1; child >= 0; child--)
                pending.Push((node.Children[child], node, index));
            index++;
        }
        return pending.Count == 0 ? null : $"extra {pending.Peek().Node.Kind} at node {index}";
    }

    private static bool EqualText(string actual, JsonElement value) =>
        value.ValueKind == JsonValueKind.String ? value.ValueEquals(actual) :
        actual.SequenceEqual(value.EnumerateArray().Select(static unit => (char)unit.GetInt32()));

    [GeneratedRegex(@"^//[ \t\r\f]*@(\w+)[ \t\r\f]*:[ \t\r\f]*([^\r\n]*)")]
    private static partial Regex Directive();

    // ParseTestFilesAndSymlinksWithOptions in tsc/internal/testrunner.
    // Keep repeated names separate, discard directive lines and the comment
    // preamble before the first file. A bare CR in a source is significant.
    private static IEnumerable<(string Fixture, string Name, string Text)> Sources()
    {
        foreach (var suite in new[] { "compiler", "conformance", "transpile" })
        foreach (var path in Directory.EnumerateFiles(Path.Combine(UpstreamCorpus.CasesPath, suite), "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            if (Path.GetExtension(path) is not (".ts" or ".tsx"))
                continue;
            var fixture = Path.GetRelativePath(UpstreamCorpus.CasesPath, path).Replace('\\', '/');
            string? name = null;
            var lines = new List<string>();
            foreach (var line in File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
            {
                var option = Directive().Match(line);
                if (!option.Success)
                {
                    if (lines.Count != 0 || line.Length != 0)
                        lines.Add(line);
                    continue;
                }
                if (!option.Groups[1].Value.Equals("filename", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (name is not null && IsSource(name))
                    yield return (fixture, name, string.Join('\n', lines));
                name = option.Groups[2].Value.Trim();
                lines.Clear();
            }
            name ??= Path.GetFileName(path);
            if (IsSource(name))
                yield return (fixture, name, string.Join('\n', lines));
        }

        static bool IsSource(string path) => Path.GetExtension(path).ToLowerInvariant() is ".ts" or ".tsx" or ".cts" or ".mts";
    }
}
