using System.Text.Json.Serialization;
using Caldril.Compiler.Driver;
using Caldril.Diagnostics;

namespace Caldril.Tools.CompileTool;

internal sealed record CompositionData(string Class,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CompositionDeclaration? Declaration,
    string Contract, string Reason,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? Route);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(List<PartDiagnostic>))]
[JsonSerializable(typeof(CompositionData))]
internal sealed partial class MetadataJsonContext : JsonSerializerContext;
