using System.Collections.Immutable;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.Source;

namespace Caldril.Compiler.Driver;

public static class ProjectManifestParser
{
    private const string WhereRillWent = "The Caldril language, its compiler and its standard library are in their own repository, github.com/robert-odonnell/caldril.";

    // The source that the places of a manifest's errors are in: the manifest itself.
    public static SourceId ManifestSource => new(1);

    public static ProjectManifest? Parse(
        string manifestPath,
        string text,
        DiagnosticBag diagnostics,
        ICompilerFileSystem? fileSystem = null) =>
        ParseCore(manifestPath, text, diagnostics, fileSystem, analysis: false);

    public static ProjectManifest? Parse(string manifestPath, string text, DiagnosticBag diagnostics,
        ICompilerFileSystem? fileSystem, bool rewriteHil) =>
        ParseCore(manifestPath, text, diagnostics, fileSystem, analysis: false, rewriteHil);

    // Analysis may include declarations and non-.ts source formats. Return
    // only the ordered paths, never a manifest usable by the driver.
    public static ImmutableArray<string> ParseTypeScriptAnalysisSources(
        string manifestPath, string text, DiagnosticBag diagnostics, ICompilerFileSystem fileSystem) =>
        ParseTypeScriptAnalysisSources(manifestPath, text, diagnostics, fileSystem, out _);

    internal static ImmutableArray<string> ParseTypeScriptAnalysisSources(
        string manifestPath, string text, DiagnosticBag diagnostics, ICompilerFileSystem fileSystem,
        out ImmutableArray<string> references)
    {
        var project = ParseCore(manifestPath, text, diagnostics, fileSystem, analysis: true);
        references = project?.References ?? [];
        return project?.SourceFiles ?? default;
    }

    public static bool IsTypeScriptAnalysisSource(string path) =>
        path.EndsWith(".ts", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".tsx", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".mts", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".cts", StringComparison.OrdinalIgnoreCase);

    private static ProjectManifest? ParseCore(string manifestPath, string text, DiagnosticBag diagnostics,
        ICompilerFileSystem? fileSystem, bool analysis, bool rewriteHil = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(manifestPath);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(diagnostics);

        var moduleName = default(string);
        var mainFile = default(string);
        var mainLine = -1;
        var sawLanguage = false;
        var files = ImmutableArray.CreateBuilder<string>();
        var fileLines = new List<int>();
        var references = ImmutableArray.CreateBuilder<string>();
        var section = ManifestSection.None;
        var sawFiles = false;
        var sawReferences = false;
        var lines = text.Split('\n');

        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index].TrimEnd('\r');
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
                continue;

            var isIndented = char.IsWhiteSpace(line[0]);
            if (!isIndented)
            {
                if (TryReadKeyValue(trimmed, "module", out var value))
                {
                    if (moduleName is not null)
                        Report(diagnostics, manifestPath, lines, index, "The 'module' key is duplicated.");
                    else if (value.Length == 0)
                        Report(diagnostics, manifestPath, lines, index, "The 'module' value cannot be empty.");
                    else
                        moduleName = value;

                    section = ManifestSection.None;
                    continue;
                }

                // `language: typescript` says what every project is. A Caldril project is refused
                // with where that language went.
                if (TryReadKeyValue(trimmed, "language", out var languageValue))
                {
                    if (sawLanguage)
                        Report(diagnostics, manifestPath, lines, index, "The 'language' key is duplicated.");
                    else if (languageValue == "caldril")
                        Report(diagnostics, manifestPath, lines, index, $"This compiler builds only TypeScript projects. {WhereRillWent}");
                    else if (languageValue != "typescript")
                        Report(diagnostics, manifestPath, lines, index, $"The 'language' value must be 'typescript', not '{languageValue}'.");
                    sawLanguage = true;
                    section = ManifestSection.None;
                    continue;
                }


                // The program file of a program, one of `files:`; a library has none.
                if (TryReadKeyValue(trimmed, "main", out var mainValue))
                {
                    if (mainLine >= 0)
                        Report(diagnostics, manifestPath, lines, index, "The 'main' key is duplicated.");
                    else if (mainValue.Length == 0)
                        Report(diagnostics, manifestPath, lines, index, "The 'main' value cannot be empty.");
                    else
                        mainFile = mainValue;
                    mainLine = index;
                    section = ManifestSection.None;
                    continue;
                }

                if (string.Equals(trimmed, "files:", StringComparison.Ordinal))
                {
                    if (sawFiles)
                        Report(diagnostics, manifestPath, lines, index, "The 'files' section is duplicated.");
                    sawFiles = true;
                    section = ManifestSection.Files;
                    continue;
                }

                if (string.Equals(trimmed, "references:", StringComparison.Ordinal))
                {
                    if (sawReferences)
                        Report(diagnostics, manifestPath, lines, index, "The 'references' section is duplicated.");
                    sawReferences = true;
                    section = ManifestSection.References;
                    continue;
                }

                Report(diagnostics, manifestPath, lines, index, $"Unknown project key or malformed line '{trimmed}'.");
                section = ManifestSection.None;
                continue;
            }

            var item = trimmed.StartsWith("- ", StringComparison.Ordinal)
                ? trimmed[2..].Trim()
                : trimmed;
            if (item.Length == 0)
            {
                Report(diagnostics, manifestPath, lines, index, "A project path cannot be empty.");
                continue;
            }

            switch (section)
            {
                case ManifestSection.Files:
                    files.Add(item);
                    fileLines.Add(index);
                    break;
                case ManifestSection.References:
                    references.Add(item);
                    break;
                default:
                    Report(diagnostics, manifestPath, lines, index, "An indented path must follow 'files:' or 'references:'.");
                    break;
            }
        }

        if (moduleName is null)
            Report(diagnostics, manifestPath, lines, null, "The project must declare 'module: <name>'.");
        if (!sawFiles)
            Report(diagnostics, manifestPath, lines, null, "The project must contain a 'files:' section.");
        if (files.Count == 0)
            Report(diagnostics, manifestPath, lines, null, "The project must contain at least one source file.");
        // Every source is TypeScript, and the program file is one of them, spelled as `files:`
        // spells it.
        for (var file = 0; file < files.Count; file++)
        {
            if (files[file].EndsWith(".caldril", StringComparison.OrdinalIgnoreCase))
                Report(diagnostics, manifestPath, lines, fileLines[file], $"'{files[file]}' is a Caldril source, and this compiler builds only TypeScript. {WhereRillWent}");
            else if (analysis)
            {
                if (!IsTypeScriptAnalysisSource(files[file]))
                    Report(diagnostics, manifestPath, lines, fileLines[file], $"Expected a TypeScript source or declaration file, got '{files[file]}'.");
            }
            else if (rewriteHil && files[file].EndsWith(".tsx", StringComparison.OrdinalIgnoreCase)) continue;
            else if (!files[file].EndsWith(".ts", StringComparison.OrdinalIgnoreCase) || files[file].EndsWith(".d.ts", StringComparison.OrdinalIgnoreCase))
                Report(diagnostics, manifestPath, lines, fileLines[file], $"A project lists only '.ts' source files, not '{files[file]}'.");
        }
        if (mainFile is not null && !files.Contains(mainFile))
            Report(diagnostics, manifestPath, lines, mainLine, $"The 'main' file '{mainFile}' is not one of the project's 'files:'.");
        if (diagnostics.HasErrors)
            return null;

        try
        {
            var fullManifestPath = Path.GetFullPath(manifestPath);
            var projectDirectory = Path.GetDirectoryName(fullManifestPath)
                ?? throw new InvalidDataException("The project path has no parent directory.");
            var sourceFiles = ImmutableArray.CreateBuilder<string>(files.Count);
            var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
            var seen = new HashSet<string>(comparer);
            string Canonical(string path) => fileSystem?.CanonicalPath(path) ?? Path.GetFullPath(path);
            var canonicalRoot = Canonical(projectDirectory);
            foreach (var path in files)
            {
                var source = ResolveProjectSourcePath(projectDirectory, path);
                var canonical = Canonical(source);
                var relative = Path.GetRelativePath(canonicalRoot, canonical);
                if (OutsideRoot(relative))
                    Report(diagnostics, manifestPath, lines, null, "Source files must be within the project directory.");
                var key = fileSystem?.SourcePathComparisonKey(canonical) ?? canonical.Normalize();
                if (!seen.Add(key))
                    Report(diagnostics, manifestPath, lines, null, "The 'files' list contains a duplicate source path.");

                // The manifest and an absolute source can use different symlink
                // spellings of the same checkout. Keep the listed name inside the
                // project tree even when only their canonical roots match.
                sourceFiles.Add(OutsideRoot(Path.GetRelativePath(projectDirectory, source))
                    ? Path.Combine(projectDirectory, relative) : source);
            }
            if (diagnostics.HasErrors) return null;
            var referenceFiles = references.Select(path => ResolveProjectPath(projectDirectory, path)).ToImmutableArray();

            return new ProjectManifest(
                new ModuleIdentity(moduleName!),
                projectDirectory,
                sourceFiles.ToImmutable(),
                referenceFiles)
            {
                MainFile = mainFile is null ? null : sourceFiles[files.IndexOf(mainFile)],
            };
        }
        catch (Exception error) when (error is ArgumentException or IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
        {
            Report(diagnostics, manifestPath, lines, null, $"A project path is invalid: {error.Message}");
            return null;
        }
    }

    private static bool OutsideRoot(string relative) =>
        relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
        Path.IsPathRooted(relative);

    private static string ResolveProjectSourcePath(string projectDirectory, string path)
    {
        // The manifest spelling is portable; a backslash is a separator on
        // every host, never a literal Linux filename hiding traversal.
        path = path.Replace('\\', '/');
        if (path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':' && !Path.IsPathFullyQualified(path))
            throw new InvalidDataException("Source files must be within the project directory; drive-qualified paths are not portable.");
        return ResolveProjectPath(projectDirectory, path);
    }

    private static string ResolveProjectPath(string projectDirectory, string path) =>
        Path.GetFullPath(Path.IsPathFullyQualified(path)
            ? path
            : Path.Combine(projectDirectory, path));

    private static bool TryReadKeyValue(string line, string key, out string value)
    {
        var prefix = key + ":";
        if (!line.StartsWith(prefix, StringComparison.Ordinal))
        {
            value = string.Empty;
            return false;
        }

        value = line[prefix.Length..].Trim();
        return true;
    }

    // At its line, without the space around it, or else at the start of the file.
    private static void Report(
        DiagnosticBag diagnostics,
        string manifestPath,
        string[] lines,
        int? zeroBasedLine,
        string message)
    {
        var location = string.Empty;
        var span = new SourceSpan(ManifestSource, 0, 0);
        if (zeroBasedLine is { } line)
        {
            location = $" line {line + 1}";
            var before = lines[line].Length - lines[line].TrimStart().Length;
            span = new SourceSpan(ManifestSource, lines.Take(line).Sum(static text => text.Length + 1) + before, lines[line].Trim().Length);
        }
        diagnostics.Report(Diagnostic.Error(
            DiagnosticCode.InputReadFailed,
            span,
            $"Invalid project manifest '{manifestPath}'{location}: {message}"));
    }

    private enum ManifestSection : byte
    {
        None,
        Files,
        References
    }
}
