using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Caldril.Compiler.Driver;
using Caldril.TypeScript.Frontend;
using Caldril.TypeScript.Frontend.Projects;

namespace Caldril.Tools.CompileTool;

internal sealed record TypeScriptInspectionRow : TypeScriptSourceMetadata
{
    public TypeScriptInspectionRow(TypeScriptSourceMetadata source, ImmutableArray<PartDiagnostic> diagnostics)
        : base(source) => Diagnostics = diagnostics;

    public ImmutableArray<PartDiagnostic> Diagnostics { get; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, GenerationMode = JsonSourceGenerationMode.Serialization)]
[JsonSerializable(typeof(ImmutableArray<TypeScriptInspectionRow>))]
internal sealed partial class TypeScriptMetadataJsonContext : JsonSerializerContext;

internal static class TypeScriptMetadataWriter
{
    // Physical paths belong in the inspection protocol, never in the emitted module.
    public static void Write(TextWriter output, TypeScriptCompilation result, ImmutableArray<string> paths, PartDiagnostic[] published)
    {
        var physical = result.SourcePaths.Zip(paths).ToDictionary(p => p.First, p => p.Second, StringComparer.Ordinal);
        var rows = ImmutableArray.CreateBuilder<TypeScriptInspectionRow>();
        var metadata = result.Sources.ToDictionary(s => s.Path, StringComparer.Ordinal);
        foreach (var name in result.SourcePaths)
        {
            var source = metadata.GetValueOrDefault(name) ?? new(name, [name], false, null, [], []);
            var closure = source.Closure.ToHashSet(StringComparer.Ordinal);
            var diagnostics = result.Diagnostics.Items.Select((diagnostic, index) => (diagnostic.Span.Source.Value, Row: published[index]))
                .Where(d => d.Value >= 1 && d.Value <= paths.Length && closure.Contains(result.SourcePaths[d.Value - 1]));
            rows.Add(new(source with { Path = physical[name], Closure = [.. source.Closure.Select(path => physical[path])] },
                [.. diagnostics.Select(d => d.Row)]));
        }
        output.WriteLine(JsonSerializer.Serialize(rows.ToImmutable(), TypeScriptMetadataJsonContext.Default.ImmutableArrayTypeScriptInspectionRow));
    }
}
