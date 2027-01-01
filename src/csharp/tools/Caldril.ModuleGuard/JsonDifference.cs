using System.Text.Json;
using System.Text.Json.Nodes;

namespace Caldril.ModuleGuard;

// A difference between two projections: its JSON path and the two
// values there. An absent member or element reads as "(absent)".
internal sealed record JsonDifference(string Path, string Before, string After)
{
    internal const string Absent = "(absent)";

    public override string ToString() => $"{Path}: {Before} -> {After}";

    internal static JsonDifference? First(JsonNode? before, JsonNode? after) => All(before, after).FirstOrDefault();

    internal static IEnumerable<JsonDifference> All(JsonNode? before, JsonNode? after) => All("$", before, after);

    private static IEnumerable<JsonDifference> All(string path, JsonNode? before, JsonNode? after)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (before, after)
        {
            case (JsonObject left, JsonObject right):
                foreach (var (key, value) in left)
                {
                    var member = path + Member(key);
                    if (!right.TryGetPropertyValue(key, out var other)) yield return new(member, ContractProjection.Text(value), Absent);
                    else
                        foreach (var difference in All(member, value, other)) yield return difference;
                }
                foreach (var (key, value) in right)
                    if (!left.ContainsKey(key)) yield return new(path + Member(key), Absent, ContractProjection.Text(value));
                break;
            case (JsonArray left, JsonArray right):
                for (var index = 0; index < Math.Max(left.Count, right.Count); index++)
                {
                    var element = path + "[" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]";
                    if (index >= right.Count) yield return new(element, ContractProjection.Text(left[index]), Absent);
                    else if (index >= left.Count) yield return new(element, Absent, ContractProjection.Text(right[index]));
                    else
                        foreach (var difference in All(element, left[index], right[index])) yield return difference;
                }
                break;
            default:
                var a = ContractProjection.Text(before);
                var b = ContractProjection.Text(after);
                if (a != b) yield return new(path, a, b);
                break;
        }
    }

    private static string Member(string key) =>
        key.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') && key.Length > 0 && !char.IsAsciiDigit(key[0])
            ? "." + key
            : "[" + JsonSerializer.Serialize(key, Quoting) + "]";

    private static readonly JsonSerializerOptions Quoting = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
}
