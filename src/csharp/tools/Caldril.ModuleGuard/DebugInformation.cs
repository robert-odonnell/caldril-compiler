using System.Text.Json.Nodes;
using Caldril.Modules;

namespace Caldril.ModuleGuard;

// A function's symbol, whether it carries debug spans, and the stored source names.
internal static class DebugInformation
{
    internal static JsonObject Project(ModuleImage image)
    {
        var functions = new JsonObject();
        var occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var function in image.Functions)
        {
            var name = ContractProjection.Symbol(function.Identity);
            occurrences[name] = occurrences.GetValueOrDefault(name) + 1;
            if (occurrences[name] > 1)
                name += "#" + occurrences[name].ToString(System.Globalization.CultureInfo.InvariantCulture);
            functions[name] = !function.Body.DebugSpans.IsDefaultOrEmpty;
        }
        var sources = image.Functions.SelectMany(static function => function.Body.DebugSpans)
            .Select(span => image.Strings[span.Source.Document]).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        return new JsonObject
        {
            ["functions"] = functions,
            ["sources"] = new JsonArray([.. sources.Select(static source => (JsonNode)source)]),
        };
    }
}
