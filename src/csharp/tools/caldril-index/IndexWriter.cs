using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.Source;
using Caldril.TypeScript.Frontend;

namespace Caldril.Tools.IndexTool;

// The index-format.md 1.3 wire format. Write fields explicitly to fix their
// spelling and order independently of the public C# model.
internal static class IndexWriter
{
    // spec: index-format.md (1.3). The minor version names the fields and row kinds a
    // reader of the same major version may find; such a reader ignores those it does not know.
    internal const string Version = "1.3";

    private readonly record struct Row(string Kind, SourceSpan Span, TypeScriptOccurrence? Name, Diagnostic? Diagnostic,
        TypeScriptEdge? Edge = null)
    {
        internal TypeScriptSymbolKey? Key => Name?.Symbol.Key ?? Edge?.To.Key;
    }

    internal static void Write(Stream stream, ImmutableArray<TypeScriptSourceFile> files, int sourceCount, bool profile,
        TypeScriptAnalysis analysis, ProjectConfiguration? configuration, CancellationToken cancellationToken)
    {
        var rows = new List<Row>();
        var seen = new HashSet<TypeScriptSymbol>(ReferenceEqualityComparer.Instance);
        foreach (var name in analysis.GetProjectOccurrences(cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (seen.Add(name.Symbol))
                rows.Add(new("symbol", name.Span, name, null));
            if (!name.IsDeclaration)
                rows.Add(new("reference", name.Span, name, null));
            if (name.Type is not null)
                rows.Add(new("type", name.Span, name, null));
        }
        foreach (var edge in analysis.GetProjectEdges(cancellationToken))
            rows.Add(new("edge", edge.Span, null, null, edge));
        foreach (var diagnostic in analysis.Diagnostics.Items)
            if (diagnostic.Code != DiagnosticCode.TooManyErrors)
                rows.Add(new("diagnostic", diagnostic.Span, null, diagnostic));
        // The error cap never omits the diagnostic that names a refused source.
        var published = analysis.Diagnostics.Items.ToHashSet();
        foreach (var refusal in analysis.Refusals)
            if (!published.Contains(refusal))
                rows.Add(new("diagnostic", refusal.Span, null, refusal));
        // spec: CMP-DRIVER-008(7). Nor does it omit one that names a configuration file. These
        // have no span: the file is not a source.
        foreach (var problem in configuration?.Diagnostics ?? [])
            rows.Add(new("diagnostic", problem.Span, null, problem));

        using var json = new Utf8JsonWriter(stream);
        Begin("header");
        json.WriteString("format", "caldril-typescript-index");
        json.WriteString("version", Version);
        json.WriteBoolean("truncated", analysis.Diagnostics.IsTruncated);
        json.WriteString("toolVersion", typeof(IndexWriter).Assembly.GetName().Version!.ToString(3));
        json.WriteStartArray("libraries");
        if (profile)
            json.WriteStringValue("caldril");
        for (var i = sourceCount; i < files.Length; i++)
            json.WriteStringValue(files[i].Path);
        json.WriteEndArray();
        json.WriteStartArray("sources");
        for (var i = 0; i < sourceCount; i++)
            json.WriteStringValue(files[i].Path);
        json.WriteEndArray();
        // spec: index-format.md (1.3), the configuration files read under --project-root.
        if (configuration is null)
            json.WriteNull("configuration");
        else
        {
            json.WriteStartArray("configuration");
            foreach (var file in configuration.Files)
                json.WriteStringValue(file);
            json.WriteEndArray();
        }
        End();

        foreach (var file in files.Take(sourceCount))
        {
            Begin("file");
            json.WriteString("path", file.Path);
            json.WriteNumber("length", file.Text.Length);
            json.WriteStartArray("lineStarts");
            foreach (var offset in SourceText.ComputeLineStarts(file.Text))
                json.WriteNumberValue(offset);
            json.WriteEndArray();
            End();
        }

        // Use a stable sort. Equal diagnostics retain the checker's order,
        // and the ordinal tuple comparison is independent of process culture.
        foreach (var row in rows.OrderBy(static row => row.Span.IsValid ? row.Span.Source.Value : int.MaxValue)
            .ThenBy(static row => row.Span.Start)
            .ThenBy(static row => row.Key?.Path, StringComparer.Ordinal)
            .ThenBy(static row => row.Key?.QualifiedName, StringComparer.Ordinal)
            .ThenBy(static row => row.Key?.Kind.ToString(), StringComparer.Ordinal)
            .ThenBy(static row => row.Key?.Disambiguator, StringComparer.Ordinal)
            .ThenBy(static row => row.Kind, StringComparer.Ordinal)
            .ThenBy(static row => row.Edge is { } edge ? EdgeKind(edge.Kind) : null, StringComparer.Ordinal)
            .ThenBy(static row => row.Edge?.From?.Key.Path, StringComparer.Ordinal)
            .ThenBy(static row => row.Edge?.From?.Key.QualifiedName, StringComparer.Ordinal)
            .ThenBy(static row => row.Edge?.From?.Key.Kind.ToString(), StringComparer.Ordinal)
            .ThenBy(static row => row.Edge?.From?.Key.Disambiguator, StringComparer.Ordinal))
        {
            Begin(row.Kind);
            switch (row.Kind)
            {
                case "symbol":
                    var symbol = row.Name!.Symbol;
                    Key(symbol.Key);
                    json.WriteString("name", symbol.Name);
                    json.WriteString("symbolKind", symbol.Kind.ToString());
                    json.WriteString("qualifiedName", symbol.QualifiedName);
                    json.WriteBoolean("exported", symbol.IsExported);
                    json.WriteStartArray("declarations");
                    for (var i = 0; i < symbol.Declarations.Length; i++)
                    {
                        json.WriteStartObject();
                        Range(symbol.Declarations[i]);
                        Key(symbol.DeclarationKeys[i]);
                        json.WriteEndObject();
                    }
                    json.WriteEndArray();
                    break;
                case "reference":
                    Key(row.Name!.Symbol.Key);
                    Range(row.Span);
                    json.WriteBoolean("write", row.Name.IsWrite);
                    // spec: index-format.md (1.2), a reference's container and use.
                    OptionalKey("container", row.Name.Container?.Key);
                    json.WriteString("use", row.Name.Use switch
                    {
                        TypeScriptUse.Read => "read",
                        TypeScriptUse.Write => "write",
                        TypeScriptUse.Call => "call",
                        TypeScriptUse.Construct => "construct",
                        TypeScriptUse.Type => "type",
                        TypeScriptUse.Import => "import",
                        TypeScriptUse.Export => "export",
                        var use => throw new InvalidOperationException($"A reference cannot have the use {use}."),
                    });
                    break;
                case "edge":
                    // spec: index-format.md (1.2), edge rows. An edge has no `key`, so no
                    // reader of 1.1 can take it for a reference.
                    var edge = row.Edge!;
                    json.WriteString("edgeKind", EdgeKind(edge.Kind));
                    OptionalKey("from", edge.From?.Key);
                    Key(edge.To.Key, "to");
                    Range(row.Span);
                    break;
                case "type":
                    Range(row.Span);
                    json.WriteString("display", row.Name!.Type!.Display);
                    json.WriteBoolean("isError", row.Name.Type.IsError);
                    break;
                case "diagnostic":
                    Range(row.Span);
                    var diagnostic = row.Diagnostic!;
                    json.WriteString("code", diagnostic.ExternalCode ??
                        string.Create(CultureInfo.InvariantCulture, $"RILL{(int)diagnostic.Code:D4}"));
                    json.WriteString("category", diagnostic.Severity.ToString().ToLowerInvariant());
                    json.WriteString("message", diagnostic.Message);
                    json.WriteStartArray("notes");
                    foreach (var note in diagnostic.Notes)
                    {
                        json.WriteStartObject();
                        Range(note.Span);
                        json.WriteString("message", note.Message);
                        json.WriteEndObject();
                    }
                    json.WriteEndArray();
                    break;
            }
            End();
        }

        void Begin(string kind)
        {
            cancellationToken.ThrowIfCancellationRequested();
            json.WriteStartObject();
            json.WriteString("kind", kind);
        }

        void End()
        {
            json.WriteEndObject();
            json.Flush();
            stream.WriteByte((byte)'\n');
            json.Reset(stream);
        }

        void OptionalKey(string name, TypeScriptSymbolKey? key)
        {
            if (key is null)
                json.WriteNull(name);
            else
                Key(key, name);
        }

        void Key(TypeScriptSymbolKey key, string name = "key")
        {
            json.WriteStartObject(name);
            json.WriteString("path", key.Path);
            json.WriteString("qualifiedName", key.QualifiedName);
            json.WriteString("kind", key.Kind.ToString());
            json.WriteString("disambiguator", key.Disambiguator);
            json.WriteEndObject();
        }

        void Range(SourceSpan span)
        {
            json.WriteString("path", span.IsValid ? files[span.Source.Value - 1].Path : null);
            json.WriteNumber("start", span.IsValid ? span.Start : 0);
            json.WriteNumber("end", span.IsValid ? span.End : 0);
        }
    }

    private static string EdgeKind(TypeScriptEdgeKind kind) => kind switch
    {
        TypeScriptEdgeKind.Declares => "declares",
        TypeScriptEdgeKind.Extends => "extends",
        TypeScriptEdgeKind.Implements => "implements",
        TypeScriptEdgeKind.Calls => "calls",
        TypeScriptEdgeKind.ReExports => "reexports",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
