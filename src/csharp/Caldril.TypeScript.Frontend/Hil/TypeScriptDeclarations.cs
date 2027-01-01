using System.Collections.Immutable;
using System.Text.RegularExpressions;

namespace Caldril.TypeScript.Frontend.Hil;

public static partial class TypeScriptDeclarations
{
    public static string Directory => Environment.GetEnvironmentVariable("RILL_TS_UPSTREAM") is { Length: > 0 } upstream
        ? Path.Combine(upstream, "tsc/internal/bundled/libs")
        : Path.Combine(AppContext.BaseDirectory, "typescript");

    [GeneratedRegex(@"^///\s*<reference\s+lib=""(?<name>[a-zA-Z0-9.-]+)""\s*/>", RegexOptions.Multiline)]
    private static partial Regex LibraryReference();

    // The library files of a target, those they refer to first.
    public static ImmutableArray<TypeScriptSourceFile> Read(string directory, string first, bool required = false)
    {
        List<TypeScriptSourceFile> all = [];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Visit(string name)
        {
            if (!seen.Add(name)) return;
            var path = Path.Combine(directory, name);
            if (!required && !File.Exists(path)) return;
            var text = File.ReadAllText(path);
            foreach (Match reference in LibraryReference().Matches(text)) Visit($"lib.{reference.Groups["name"].Value}.d.ts");
            all.Add(new(name, text));
        }
        Visit(first);
        return [.. all];
    }
}
