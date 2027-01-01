using System.Text;
using System.Text.RegularExpressions;

namespace Caldril.TypeScript.Frontend.Tests.CrossProject;

// One project of a generated case: its module name, its files, and the projects it references
// by name. The importer, "App", is the last project and the only program.
internal sealed record GeneratedProject(string Name, (string Path, string Text)[] Files, string[] References);

internal sealed record Cell(Construct Construct, Position Position, string Boundary)
{
    public string Key => $"{Construct.Id}\t{Position.Id}\t{Boundary}";
    public string Prefix => "c" + Array.IndexOf(MatrixAxes.Positions, Position) + "_";
}

// Emits the case for a batch of cells: one construct, one boundary, any number of positions.
// The cells of a batch share the construct's declarations and keep their own names apart by
// their prefix. The importer prints a marker line before each cell's output.
internal static partial class MatrixGenerator
{
    public const string Marker = "@cell ";

    // A sample is a value: the generator marks where one is written, so an import of a name the
    // sample is (a class value) is a value import, and removes the marks before it emits a file.
    private const char SampleStart = '\u0001';
    private const char SampleEnd = '\u0002';

    public static GeneratedProject[] Generate(Construct construct, IReadOnlyList<Position> positions, string boundary) =>
        [.. Marked(construct, positions, boundary).Select(static project => project with
        {
            Files = [.. project.Files.Select(static file => (file.Path, file.Text.Replace(SampleStart.ToString(), "", StringComparison.Ordinal).Replace(SampleEnd.ToString(), "", StringComparison.Ordinal)))],
        })];

    private static GeneratedProject[] Marked(Construct construct, IReadOnlyList<Position> positions, string boundary)
    {
        var type = construct.Type;
        var element = NeedsParentheses(type) ? "(" + type + ")" : type;

        string Expand(string text, string prefix) => text
            .Replace("{TA}", element, StringComparison.Ordinal)
            .Replace("{T}", type, StringComparison.Ordinal)
            .Replace("{S}", SampleStart + construct.Sample + SampleEnd, StringComparison.Ordinal)
            .Replace("{C}", construct.Thrown ?? "Object", StringComparison.Ordinal)
            .Replace("{P}", prefix, StringComparison.Ordinal)
            .Replace("LIBSHOW(", "libShow(", StringComparison.Ordinal)
            .Replace("APPSHOW(", "appShow(", StringComparison.Ordinal);

        string ExpandTop(string text) => TopCall().Replace(text, match =>
            (construct.TopShow ?? "appShow({x})").Replace("{x}", match.Groups[1].Value, StringComparison.Ordinal));

        var library = new StringBuilder();
        var importer = new StringBuilder();
        var exportedValues = new List<string>();
        var exportedTypes = new List<string>();
        foreach (var position in positions)
        {
            var prefix = new Cell(construct, position, boundary).Prefix;
            var (libraryText, importerText, exports, typeExports) = construct.Templates is { } templates
                ? (templates[position.Id].Library, templates[position.Id].Importer, templates[position.Id].Exports, Array.Empty<string>())
                : (position.Library, position.Importer, position.Exports, position.TypeExports ?? []);
            if (libraryText.Length != 0)
                library.Append(Expand(libraryText, prefix)).Append('\n');
            importer.Append("console.log(\"").Append(Marker).Append(position.Id).Append("\");\n");
            importer.Append(ExpandTop(Expand(importerText, prefix))).Append('\n');
            exportedValues.AddRange(exports.Select(name => Expand(name, prefix)));
            exportedTypes.AddRange(typeExports.Select(name => Expand(name, prefix)));
        }

        var declarations = construct.Declarations;
        var second = construct.SecondDeclarations;
        string[] declaredValues = construct.Values;
        string[] declaredTypes = construct.Types;
        string[] secondValues = construct.SecondValues ?? [];
        var libraryHelpers = $"function libShow(v: {type}): string {{ return {construct.Show}; }}\n";
        var importerHelpers = $"function appShow(v: {type}): string {{ return {construct.Show}; }}\n" +
            (construct.AppHelpers.Length == 0 ? "" : construct.AppHelpers + "\n");

        static string Join(params string[] parts) => string.Concat(parts.Where(static part => part.Length != 0).Select(static part => part.EndsWith('\n') ? part : part + "\n"));

        // An import names only what the importing text uses, and imports a name used only in types
        // with `import type`, as the profile requires (section 8.2).
        static string Import(IEnumerable<string> values, IEnumerable<string> types, string from, string body)
        {
            var text = new StringBuilder();
            var valueList = values.Distinct().Where(name => Uses(body, name) && UsesAsValue(body, name)).ToArray();
            var typeList = values.Concat(types).Distinct().Where(name => Uses(body, name) && !valueList.Contains(name)).ToArray();
            if (valueList.Length != 0)
                text.Append("import { ").AppendJoin(", ", valueList).Append(" } from \"").Append(from).Append("\";\n");
            if (typeList.Length != 0)
                text.Append("import type { ").AppendJoin(", ", typeList).Append(" } from \"").Append(from).Append("\";\n");
            return text.ToString();
        }

        static string ReExport(IEnumerable<string> values, IEnumerable<string> types, string from)
        {
            var text = new StringBuilder();
            var valueList = values.Distinct().ToArray();
            var typeList = types.Distinct().ToArray();
            if (valueList.Length != 0)
                text.Append("export { ").AppendJoin(", ", valueList).Append(" } from \"").Append(from).Append("\";\n");
            if (typeList.Length != 0)
                text.Append("export type { ").AppendJoin(", ", typeList).Append(" } from \"").Append(from).Append("\";\n");
            return text.ToString();
        }

        var libraryPart = Join(second, libraryHelpers, library.ToString());
        var importerPart = Join(importerHelpers, importer.ToString());
        string[] allValues = [.. declaredValues, .. secondValues, .. exportedValues];
        string[] allTypes = [.. declaredTypes, .. exportedTypes];
        switch (boundary)
        {
            case "B0":
                return [new("App", [("app.ts", Join(declarations, libraryPart, importerPart))], [])];
            case "B1":
                return [new("App", [
                    ("lib.ts", Join(declarations, libraryPart)),
                    ("app.ts", Join(Import(allValues, allTypes, "./lib.ts", importerPart), importerPart)),
                ], [])];
            case "B2":
                return [
                    new("MxLib", [("lib.ts", Join(declarations, libraryPart))], []),
                    new("App", [("app.ts", Join(Import(allValues, allTypes, "MxLib/lib.ts", importerPart), importerPart))], ["MxLib"]),
                ];
            case "B3":
                return [
                    new("MxCore", [("core.ts", Join(declarations))], []),
                    new("MxLib", [("lib.ts", Join(Import(declaredValues, declaredTypes, "MxCore/core.ts", libraryPart), libraryPart))], ["MxCore"]),
                    new("App", [("app.ts", Join(
                        Import(declaredValues, declaredTypes, "MxCore/core.ts", importerPart),
                        Import([.. secondValues, .. exportedValues], exportedTypes, "MxLib/lib.ts", importerPart),
                        importerPart))], ["MxLib", "MxCore"]),
                ];
            case "B4":
                return [
                    new("MxCore", [("core.ts", Join(declarations))], []),
                    new("MxLib", [("lib.ts", Join(
                        Import(declaredValues, declaredTypes, "MxCore/core.ts", libraryPart),
                        ReExport(declaredValues, declaredTypes, "MxCore/core.ts"),
                        libraryPart))], ["MxCore"]),
                    new("App", [("app.ts", Join(Import(allValues, allTypes, "MxLib/lib.ts", importerPart), importerPart))], ["MxLib", "MxCore"]),
                ];
            default:
                throw new ArgumentOutOfRangeException(nameof(boundary), boundary, "The generator has no case for this boundary.");
        }
    }

    private static bool Uses(string body, string name) => Regex.IsMatch(body, $@"(?<![\w.]){Regex.Escape(name)}\b");

    // A value use: constructed, called, read through, tested by instanceof, extended, or the
    // value itself in an expression.
    private static bool UsesAsValue(string body, string name)
    {
        var n = Regex.Escape(name);
        return Regex.IsMatch(body, $@"new\s+{n}\b|(?<![\w.]){n}\s*\.|instanceof\s+{n}\b|(?<![\w.]){n}\s*(<[^<>()]*>)?\s*\(|extends\s+{n}\b|[=(,\[]\s*{n}\s*[;),\]]|return\s+{n}\s*;|\u0001\s*{n}\s*\u0002");
    }

    private static bool NeedsParentheses(string type) =>
        type.Contains('|', StringComparison.Ordinal) || type.Contains("=>", StringComparison.Ordinal) ||
        type.StartsWith("keyof ", StringComparison.Ordinal) || type.StartsWith("readonly ", StringComparison.Ordinal) ||
        type.StartsWith("typeof ", StringComparison.Ordinal);

    [GeneratedRegex(@"TOP\(([^()]*)\)")]
    private static partial Regex TopCall();
}
