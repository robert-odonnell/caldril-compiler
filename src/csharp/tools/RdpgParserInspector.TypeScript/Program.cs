using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Syntax;

if (args.Length != 2) { Console.Error.WriteLine("Usage: RdpgParserInspector.TypeScript input.jsonl output.jsonl"); return 2; }
if (Path.GetFullPath(args[0]) == Path.GetFullPath(args[1])) { Console.Error.WriteLine("Input and output must be different files."); return 2; }
try
{
    using var reader = File.OpenText(args[0]);
    var header = JsonNode.Parse(reader.ReadLine()!)!;
    if (header["schema"]?.GetValue<string>() != "rdpg-inspector/v1") throw new InvalidOperationException("Expected rdpg-inspector/v1 JSONL.");
    using var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("Inspector.TypeScript.ebnf")!;
    using var grammarReader = new StreamReader(resource);
    var grammar = grammarReader.ReadToEnd();
    var capturedGrammar = header["grammar"]?["source"]?.GetValue<string>();
    if (capturedGrammar is null ||
        !string.Equals(capturedGrammar.ReplaceLineEndings("\n"), grammar.ReplaceLineEndings("\n"), StringComparison.Ordinal))
        throw new InvalidOperationException("This adapter was compiled against a different grammar. Rebuild against the inspected grammar before comparing.");
    var records = new List<JsonNode>();
    string? line;
    while ((line = reader.ReadLine()) is not null) if (!string.IsNullOrWhiteSpace(line)) records.Add(JsonNode.Parse(line)!);
    var bySource = new Dictionary<SourceId, JsonNode>();
    foreach (var record in records)
    {
        if (record["parseStatus"]?.GetValue<string>() != "parsed" || record["source"] is null)
        { record["elaboration"] = JsonSerializer.SerializeToNode(new { status = "skipped-parser-failure-or-source-not-retained" }); continue; }
        var id = new SourceId(bySource.Count + 1);
        bySource.Add(id, record);
    }
    var snapshots = new List<DiagnosticSnapshot>();
    var json = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    var exportFailures = 0;
    foreach (var (source, record) in bySource)
    {
        var text = record["source"]!.GetValue<string>();
        var path = record["path"]!.GetValue<string>();
        Caldril.TypeScript.Frontend.Ast.SourceFile? parsed = null;
        var nodes = new List<object>();
        Exception? fileCrash = null;
        var sourceDiagnostics = new DiagnosticBag(errorLimit: 100000);
        try
        {
            var tree = SyntaxParser.Parse(source, text, sourceDiagnostics, path: path);
            if (tree is not null)
            {
                parsed = AstBuilder.Build(path, text, tree);
                var ids = new Dictionary<Node, string>();
                string Id(Node node)
                {
                    if (!ids.TryGetValue(node, out var id))
                        ids.Add(node, id = (ids.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
                    return id;
                }
                var pending = new Stack<Node>();
                pending.Push(parsed);
                var visited = new HashSet<Node>();
                while (pending.TryPop(out var node))
                {
                    if (!visited.Add(node)) continue;
                    nodes.Add(new
                    {
                        id = Id(node),
                        kind = node.Kind.ToString(),
                        start = node.Pos,
                        end = node.End,
                        generated = false,
                        children = node.Children.Select(Id).ToArray(),
                        description = node.Text
                    });
                    foreach (var child in node.Children.AsEnumerable().Reverse()) pending.Push(child);
                }
            }
        }
        catch (Exception ex) { fileCrash = ex; exportFailures++; }
        var fileDiagnostics = sourceDiagnostics.Freeze();
        snapshots.Add(fileDiagnostics);
        var findings = fileDiagnostics.Items;
        record["elaboration"] = JsonSerializer.SerializeToNode(new
        {
            status = fileCrash is not null ? "crashed" : findings.Any(d => d.IsError) ? "reported-errors" : parsed is null ? "no-tree" : "elaborated",
            nodes,
            root = parsed is null ? null : "1",
            crash = fileCrash is null ? null : fileCrash.GetType().Name + ": " + fileCrash.Message,
            diagnostics = findings.Select(d => new { code = d.Code.ToString(), severity = d.Severity.ToString().ToLowerInvariant(), start = d.Span.Start, end = d.Span.End, message = d.Message }),
            mapping = "Source spans only; direct/desugared/erased provenance is not instrumented.",
            context = "TypeScript AST built for this source before binding and checking."
        }, json);
    }
    var snapshot = DiagnosticSnapshot.Combine(snapshots);
    header["capabilities"]!["elaboration"] = "Caldril.TypeScript.Frontend.Ast.AstBuilder.Build";
    header["elaborationAdapter"] = JsonSerializer.SerializeToNode(new
    {
        diagnosticsTruncated = snapshot.IsTruncated,
        totalErrors = snapshot.ErrorCount,
        globalDiagnostics = snapshot.Items.Where(d => !bySource.ContainsKey(d.Span.Source)).Select(d => new { code = d.Code.ToString(), d.Message })
    });
    using var writer = new StreamWriter(args[1], false, new UTF8Encoding(false));
    writer.WriteLine(header.ToJsonString());
    foreach (var record in records) writer.WriteLine(record.ToJsonString());
    Console.Error.WriteLine($"{bySource.Count} TypeScript files inspected; {snapshot.ErrorCount} errors; {exportFailures} tree export failures.");
    return snapshot.HasErrors || exportFailures > 0 ? 1 : 0;
}
catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 2; }
