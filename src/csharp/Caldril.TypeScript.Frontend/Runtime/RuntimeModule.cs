using System.Collections.Immutable;

namespace Caldril.TypeScript.Runtime;

// spec: CMP-SOURCE-005(7). Only these public scopes in the runtime object
// participate in source import resolution. Compiler helpers link by identity.
public static class RuntimeModule
{
    public const string Identity = "Caldril.TypeScript.Runtime";

    public const string FileName = Identity + ".rhil";

    // The files a program imports, `fs.ts` as "caldril:fs". The others are the compiler's to call,
    // and change with it.
    public static ImmutableArray<string> ProgramFiles { get; } = ["args.ts", "clock.ts", "console.ts", "fs.ts", "utf8.ts"];

    // What begins the specifier of a built-in module. No module identity can take its place: a
    // specifier with a colon names nothing else.
    public const string Scheme = "caldril:";

    // The built-in modules, as a program names them.
    public static string Modules { get; } = string.Join(", ", ProgramFiles.Select(static file => $"'{Scheme}{file[..^3]}'"));

    // spec: CMP-SOURCE-005(7)
    // A built-in module's specifier as the library's file, "Caldril.TypeScript.Runtime/fs.ts" for "caldril:fs";
    // null for one that names none, and every other specifier as it is.
    internal static string? FileSpecifier(string specifier) =>
        !specifier.StartsWith(Scheme, StringComparison.Ordinal) ? specifier :
        ProgramFiles.Contains(specifier[Scheme.Length..] + ".ts") ? $"{Identity}/{specifier[Scheme.Length..]}.ts" : null;
}

// A direct IR client must supply an export resolver for TypeScript helpers.
public sealed class RuntimeExportUnavailableException(string member, string file, string name)
    : InvalidOperationException($"'{member}' is implemented by {RuntimeModule.Identity}'s {file}:{name}, which is not linked.")
{
    public string File { get; } = file;

    public string Name { get; } = name;
}
