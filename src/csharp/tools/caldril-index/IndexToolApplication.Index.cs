using System.Collections.Immutable;
using System.Globalization;
using Caldril.Compiler.Driver;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.Tools.IndexTool;

public static partial class IndexToolApplication
{
    private static int Index(string[] args, TextWriter error, CancellationToken cancellationToken)
    {
        var inputs = new List<string>();
        var libraries = new List<string>();
        var references = new List<string>();
        string? destination = null;
        string? projectRoot = null;
        int? errorLimit = null;
        long? allocationLimit = null;
        var compilerOptions = CompilerOptions.Profile;
        var overrides = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg is "--module" or "--target" or "--jsx")
            {
                if (++i == args.Length || !overrides.Add(arg))
                    return ReportUsageError(error);
                var value = args[i].ToLowerInvariant();
                if (arg == "--module" && value is "preserve" or "esnext" or "es2022" or "es2020" or
                    "es2015" or "es6" or "commonjs" or "amd" or "umd" or "system" or "node16" or "node18" or "node20" or "nodenext")
                    compilerOptions = compilerOptions with { Module = value };
                else if (arg == "--target" && value is "es5" or "es6" or "es2015" or "es2016" or
                    "es2017" or "es2018" or "es2019" or "es2020" or "es2021" or "es2022" or "es2023" or
                    "es2024" or "es2025" or "es2026" or "esnext")
                    compilerOptions = compilerOptions with { Target = value };
                else if (arg == "--jsx" && value is "preserve" or "react" or "react-native" or "react-jsx" or "react-jsxdev")
                    compilerOptions = compilerOptions with { Jsx = value };
                else
                    return ReportUsageError(error);
            }
            else if (arg == "--allocation-limit")
            {
                // spec: CMP-DRIVER-008(3). Each source's budget, in bytes allocated in total;
                // `unlimited` is the caller's explicit choice to lift it.
                if (++i == args.Length || allocationLimit is not null)
                    return ReportUsageError(error);
                if (args[i] == "unlimited")
                    allocationLimit = TypeScriptCompiler.UnlimitedAllocation;
                else if (long.TryParse(args[i], NumberStyles.None, CultureInfo.InvariantCulture, out var bytes) && bytes > 0)
                    allocationLimit = bytes;
                else
                    return ReportUsageError(error);
            }
            else if (arg is "-r" or "--reference" or "--out" or "--lib" or "--error-limit" or "--project-root")
            {
                if (++i == args.Length || args[i].StartsWith('-') || string.IsNullOrWhiteSpace(args[i]))
                    return ReportUsageError(error);
                if (arg is "-r" or "--reference" && IsObjectPath(args[i]))
                    references.Add(args[i]);
                else if (arg == "--lib" && (args[i].EndsWith(".d.ts", StringComparison.OrdinalIgnoreCase) ||
                    args[i].EndsWith(".d.mts", StringComparison.OrdinalIgnoreCase) ||
                    args[i].EndsWith(".d.cts", StringComparison.OrdinalIgnoreCase)))
                    libraries.Add(args[i]);
                else if (arg == "--out" && destination is null)
                    destination = args[i];
                else if (arg == "--project-root" && projectRoot is null)
                    projectRoot = args[i];
                else if (arg == "--error-limit" && errorLimit is null &&
                    int.TryParse(args[i], NumberStyles.None, CultureInfo.InvariantCulture, out var limit) && limit > 0)
                    errorLimit = limit;
                else
                    return ReportUsageError(error);
            }
            else if (arg.StartsWith('-'))
                return ReportUsageError(error);
            else
                inputs.Add(arg);
        }
        var project = inputs.Count == 1 && inputs[0].EndsWith(".rproj", StringComparison.OrdinalIgnoreCase);
        if (inputs.Count == 0 || destination is null || !project && inputs.Any(path => !ProjectManifestParser.IsTypeScriptAnalysisSource(path)))
            return ReportUsageError(error);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var output = Path.GetFullPath(destination);
            var fs = new PhysicalCompilerFileSystem();
            var canonicalOutput = fs.CanonicalPath(output);
            var budget = allocationLimit ?? TypeScriptCompiler.DefaultAllocationLimit;
            // The inputs are read whole: a manifest within one budget, and the sources and
            // libraries together within one budget each.
            var remaining = budget;
            string root;
            ImmutableArray<string> paths;
            if (project)
            {
                var path = Path.GetFullPath(inputs[0]);
                var diagnostics = new DiagnosticBag();
                var text = TypeScriptSourceFile.FromBytes(Path.GetFileName(path), Read(path)).Text;
                paths = ProjectManifestParser.ParseTypeScriptAnalysisSources(path, text, diagnostics, fs, out var listed);
                if (paths.IsDefault)
                {
                    foreach (var diagnostic in diagnostics.Freeze().Items)
                        error.WriteLine(diagnostic.Message);
                    return FrontendFailure;
                }
                references.InsertRange(0, listed);
                root = Path.GetDirectoryName(path)!;
            }
            else
            {
                paths = [.. inputs.Select(Path.GetFullPath)];
                root = Path.GetDirectoryName(paths[0])!;
                foreach (var path in paths)
                    while (Outside(Path.GetRelativePath(root, path)))
                        root = Path.GetDirectoryName(root) ?? throw new InvalidDataException("The sources need a common directory.");
            }

            // spec: CMP-DRIVER-008(7). Only --project-root has the project's configuration read.
            var configuration = projectRoot is null ? null : new ProjectConfiguration(projectRoot);
            if (configuration is not null &&
                paths.FirstOrDefault(path => !ProjectConfiguration.IsWithin(ProjectConfiguration.Slashes(path), configuration.Root)) is { } outside)
                throw new InvalidDataException($"The source '{outside}' is outside the project root.");

            var inputCount = Math.Max(1, paths.Length + libraries.Count + references.Count);
            remaining = budget > long.MaxValue / inputCount ? long.MaxValue : budget * inputCount;
            var sources = paths.Select(path => Source(path, false)).ToImmutableArray();
            var libraryPaths = libraries.Select(Path.GetFullPath).ToImmutableArray();
            var libraryFiles = libraryPaths.Select(path => Source(path, true)).ToImmutableArray();
            var objects = ReadObjects(references, Read);
            var modules = configuration is null ? null : new ProjectModules(configuration,
                [.. paths.Zip(sources, static (path, file) => (path, file.Path)),
                    .. libraryPaths.Zip(libraryFiles, static (path, file) => (path, file.Path))]);
            var options = new TypeScriptAnalysisOptions(
                libraries.Count == 0 ? default : libraryFiles,
                compilerOptions, errorLimit ?? TypeScriptCompiler.DefaultDiagnosticErrorLimit,
                SourceAllocationLimit: budget, CollectOccurrences: true, ModuleResolver: Resolve)
                { ModuleDeclarations = objects.Files };
            TypeScriptModuleTarget Resolve(string from, string specifier, TypeScriptImportMode mode) =>
                objects.Resolve(specifier) is { IsDeclared: true } target ? target :
                    modules?.Resolve(from, specifier, mode) ?? TypeScriptModuleTarget.Undeclared;
            var analysis = TypeScriptCompiler.Analyze(sources, options, cancellationToken);
            var files = sources.AddRange(libraryFiles).AddRange(objects.Files);
            PublishIndex(output, files, sources.Length, libraries.Count == 0, analysis, configuration, cancellationToken);
            if (analysis.Refusals.IsEmpty)
                return Success;
            // index-format.md: the index holds every other source; each refused one has its
            // file row and the diagnostic that refuses it.
            foreach (var refusal in analysis.Refusals)
                error.WriteLine($"caldril-index: {sources[refusal.Span.Source.Value - 1].Path}: {refusal.Message}");
            error.WriteLine($"caldril-index: indexed {sources.Length - analysis.Refusals.Length} of {sources.Length} sources; " +
                $"{analysis.Refusals.Length} reached a limit and {(analysis.Refusals.Length == 1 ? "is" : "are")} not indexed." +
                (allocationLimit == TypeScriptCompiler.UnlimitedAllocation ? "" :
                    " --allocation-limit raises or lifts the allocation budget; parser and checker limits are fixed."));
            return IndexIncomplete;

            TypeScriptSourceFile Source(string path, bool library)
            {
                var name = Path.GetRelativePath(root, path);
                if (library && Outside(name))
                    name = "@lib/" + Path.GetFileName(path);
                return TypeScriptSourceFile.FromBytes(name.Replace('\\', '/'), Read(path));
            }

            byte[] Read(string path)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (string.Equals(fs.CanonicalPath(path), canonicalOutput, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                    throw new InvalidDataException("The index output must be different from every input file.");
                using var stream = File.OpenRead(path);
                var length = stream.Length;
                if (length > remaining)
                    throw new ResourceLimitException("The index inputs exceed the allocation budget.");
                remaining -= length;
                var bytes = new byte[(int)length];
                for (var start = 0; start < bytes.Length; start += 65536)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    stream.ReadExactly(bytes.AsSpan(start, Math.Min(65536, bytes.Length - start)));
                }
                if (stream.ReadByte() != -1)
                    throw new IOException($"File '{path}' changed while reading.");
                return bytes;
            }
        }
        // Sorting and other library code can wrap a cancellation exception.
        catch (Exception exception) when (exception is OperationCanceledException || cancellationToken.IsCancellationRequested)
        {
            error.WriteLine("caldril-index: indexing cancelled.");
            return FrontendFailure;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            error.WriteLine($"caldril-index: {exception.Message}");
            return FrontendFailure;
        }
        catch (Exception exception)
        {
            error.WriteLine($"caldril-index: unexpected error while indexing: {exception.Message}");
            return FrontendFailure;
        }

        static bool Outside(string path) => Path.IsPathRooted(path) || path == ".." ||
            path.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    private static void PublishIndex(string output, ImmutableArray<TypeScriptSourceFile> files, int sourceCount, bool profile,
        TypeScriptAnalysis analysis, ProjectConfiguration? configuration, CancellationToken cancellationToken)
    {
        // Leave the previous complete index intact on cancellation, budget
        // exhaustion or a failed write. Use the same volume for the rename.
        var temporary = Path.Combine(Path.GetDirectoryName(output)!, Path.GetRandomFileName());
        var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (stream)
            {
                IndexWriter.Write(stream, files, sourceCount, profile, analysis, configuration, cancellationToken);
                stream.Flush(flushToDisk: true);
            }
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, output, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
