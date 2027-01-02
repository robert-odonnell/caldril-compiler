using System.Collections.Immutable;
using System.Globalization;
using Caldril.Compiler.Driver;
using Caldril.TypeScript.Frontend;

namespace Caldril.Tools.CompileTool;

public sealed record CompileToolCommandLineResult(CompileToolCommand? Command, string? Error)
{
    public bool Succeeded => Command is not null && Error is null;

    internal static CompileToolCommandLineResult Success(CompileToolCommand command) => new(command, null);

    internal static CompileToolCommandLineResult Failure(string error) => new(null, error);
}

public static class CompileToolCommandLine
{
    public static CompileToolCommandLineResult Parse(
        IReadOnlyList<string> arguments,
        string currentDirectory)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentException.ThrowIfNullOrWhiteSpace(currentDirectory);

        string baseDirectory;
        try
        {
            baseDirectory = Path.GetFullPath(currentDirectory);
        }
        catch (Exception error) when (IsPathError(error))
        {
            return CompileToolCommandLineResult.Failure(
                $"The current directory '{currentDirectory}' is invalid: {error.Message}");
        }

        if (arguments.Count == 0)
            return CompileToolCommandLineResult.Success(new HelpCommand());

        return arguments[0] switch
        {
            "-h" or "--help" when arguments.Count == 1 =>
                CompileToolCommandLineResult.Success(new HelpCommand()),
            "help" when arguments.Count == 1 =>
                CompileToolCommandLineResult.Success(new HelpCommand()),
            "help" when arguments.Count == 2 && IsCommandName(arguments[1]) =>
                CompileToolCommandLineResult.Success(new HelpCommand(arguments[1])),
            "--status" or "status" when arguments.Count == 1 =>
                CompileToolCommandLineResult.Success(new StatusCommand()),
            "compile" => ParseCompile(arguments, baseDirectory),
            "link" => ParseLink(arguments, baseDirectory),
            "fix" => ParseFix(arguments, baseDirectory),
            // spec: CMP-DRIVER-004(1). An input path can stand in for the compile verb.
            string path when !path.StartsWith('-') && Path.GetExtension(path).ToLowerInvariant() is ".ts" or ".tsx" or ".rproj" =>
                ParseCompile(["compile", .. arguments], baseDirectory),
            _ => CompileToolCommandLineResult.Failure(
                $"Unknown command or option '{arguments[0]}'.")
        };
    }

    private static CompileToolCommandLineResult ParseLink(IReadOnlyList<string> arguments, string currentDirectory)
    {
        if (arguments.Count == 2 && IsHelp(arguments[1]))
            return CompileToolCommandLineResult.Success(new HelpCommand("link"));
        var parsed = ParseInvocationOptions(arguments);
        if (parsed.Error != null) return CompileToolCommandLineResult.Failure(parsed.Error);
        if (parsed.Positionals.Count != 0 || parsed.Host == null || parsed.OutputPath == null || parsed.References.Count == 0)
            return CompileToolCommandLineResult.Failure("'link' requires --host <library>, -o <program.rmod> and -r <library.rhil> for each library.");
        if (parsed.MetadataOnly || parsed.SawLanguage || parsed.SourceRoot != null || parsed.RewriteHil)
            return CompileToolCommandLineResult.Failure("'link' takes checked HIL objects. Source options are only available with 'compile'.");
        if (!TryResolveReferences(parsed.References, currentDirectory, out var references, out var error) ||
            !TryResolvePath(parsed.OutputPath, currentDirectory, "output", out var outputPath, out error))
            return CompileToolCommandLineResult.Failure(error);
        if (!outputPath.EndsWith(".rmod", StringComparison.OrdinalIgnoreCase))
            return CompileToolCommandLineResult.Failure("The linked host output must use the .rmod extension.");
        string? diagnostics = null;
        if (parsed.DiagnosticsPath != null &&
            !TryResolvePath(parsed.DiagnosticsPath, currentDirectory, "diagnostics output", out diagnostics, out error))
            return CompileToolCommandLineResult.Failure(error);
        if (references.Any(file => PathsEqual(file, outputPath)) || diagnostics != null &&
            (references.Any(file => PathsEqual(file, diagnostics) || PathsEqual(Path.ChangeExtension(file, ".rhil"), diagnostics)) ||
             PathsEqual(outputPath, diagnostics) || PathsEqual(Path.ChangeExtension(outputPath, ".rdbg"), diagnostics)))
            return CompileToolCommandLineResult.Failure("A link output cannot overwrite another input or output.");
        return CompileToolCommandLineResult.Success(new LinkCommand(new(parsed.Host, [.. parsed.Entries]), references, outputPath,
            diagnostics, parsed.Level ?? 4, parsed.DiagnosticErrorLimit, parsed.AllocationLimit, parsed.Debug, parsed.ReleaseNames, parsed.CalledOnly));
    }

    private static CompileToolCommandLineResult ParseCompile(
        IReadOnlyList<string> arguments,
        string currentDirectory)
    {
        if (arguments.Count == 2 && IsHelp(arguments[1]))
            return CompileToolCommandLineResult.Success(new HelpCommand("compile"));

        var parsed = ParseInvocationOptions(arguments);
        if (parsed.Error is not null)
            return CompileToolCommandLineResult.Failure(parsed.Error);
        if (parsed.Positionals.Count != 1)
        {
            return CompileToolCommandLineResult.Failure(
                "'compile' requires exactly one .ts or .rproj input.");
        }

        if (!TryCreateInput(parsed.Positionals[0], currentDirectory, parsed.RewriteHil, out var input, out var error))
            return CompileToolCommandLineResult.Failure(error);
        if (!TryResolveReferences(parsed.References, currentDirectory, out var references, out error))
            return CompileToolCommandLineResult.Failure(error);
        if (!TryResolveSourceRoot(parsed.SourceRoot, currentDirectory, out var sourceRoot, out error))
            return CompileToolCommandLineResult.Failure(error);

        var inputPath = GetInputPath(input);
        const string suffix = ".rmod";
        var outputCandidate = parsed.OutputPath ?? Path.ChangeExtension(inputPath, suffix);
        if (!TryResolvePath(outputCandidate, currentDirectory, "output", out var outputPath, out error))
            return CompileToolCommandLineResult.Failure(error);
        if (!string.Equals(Path.GetExtension(outputPath), suffix, StringComparison.OrdinalIgnoreCase) &&
            !(input is CompilerInput.ProjectFile && Path.GetExtension(outputPath).Equals(".rhil", StringComparison.OrdinalIgnoreCase)))
            return CompileToolCommandLineResult.Failure($"The compiler output must use the {suffix} extension.");
        if (PathsEqual(inputPath, outputPath))
            return CompileToolCommandLineResult.Failure("The compiler output cannot overwrite its input.");

        string? diagnosticsPath = null;
        if (parsed.DiagnosticsPath is { } diagnosticOutput)
        {
            if (!TryResolvePath(diagnosticOutput, currentDirectory, "diagnostics output", out diagnosticsPath, out error))
                return CompileToolCommandLineResult.Failure(error);
            if (PathsEqual(diagnosticsPath, inputPath) || PathsEqual(diagnosticsPath, outputPath) ||
                PathsEqual(diagnosticsPath, Path.ChangeExtension(outputPath, ".rhil")) ||
                PathsEqual(diagnosticsPath, Path.ChangeExtension(outputPath, ".rmod")) ||
                PathsEqual(diagnosticsPath, Path.ChangeExtension(outputPath, ".rdbg")) ||
                references.Any(path => PathsEqual(path, diagnosticsPath)))
                return CompileToolCommandLineResult.Failure("The diagnostics output cannot overwrite a compiler input or output.");
        }

        var request = new CompilationRequest(
            input,
            outputPath,
            [.. references],
            new CompilationOptions(parsed.DiagnosticErrorLimit, sourceRoot)
            {
                MetadataOnly = parsed.MetadataOnly,
            });
        return CompileToolCommandLineResult.Success(new CompileCommand(request)
        {
            DiagnosticsPath = diagnosticsPath, AllocationLimit = parsed.AllocationLimit, Debug = parsed.Debug,
            ReleaseNames = parsed.ReleaseNames, CalledOnly = parsed.CalledOnly, Level = parsed.Level, RewriteHil = parsed.RewriteHil,
        });
    }

    // spec: CMP-DRIVER-009. Its own options, and those of compile that say what the program is.
    private static CompileToolCommandLineResult ParseFix(IReadOnlyList<string> arguments, string currentDirectory)
    {
        if (arguments.Count == 2 && IsHelp(arguments[1]))
            return CompileToolCommandLineResult.Success(new HelpCommand("fix"));

        var compile = new List<string> { "compile" };
        var apply = ImmutableArray.CreateBuilder<string>();
        var (all, dryRun, optionsEnded) = (false, false, false);
        for (var index = 1; index < arguments.Count; index++)
        {
            var argument = arguments[index];
            optionsEnded |= argument == "--";
            if (optionsEnded)
            {
                compile.Add(argument);
                continue;
            }
            switch (argument)
            {
                case "--apply":
                    if (!TryTakeValue(arguments, ref index, argument, out var id, out var error))
                        return CompileToolCommandLineResult.Failure(error);
                    if (!apply.Contains(id))
                        apply.Add(id);
                    break;
                case "--all":
                    all = true;
                    break;
                case "--dry-run":
                    dryRun = true;
                    break;
                case "-o" or "--output" or "--metadata" or "--error-limit" or "--debug" or "--names" or "--called-only" or "--rewrite-hil":
                    return CompileToolCommandLineResult.Failure($"'fix' writes no module and reads every error: it does not accept {argument}.");
                case "--level" or "-r" or "--reference" or "--allocation-limit" or "--source-root" or "--lang" or "--diagnostics-out":
                    if (!TryTakeValue(arguments, ref index, argument, out var value, out error))
                        return CompileToolCommandLineResult.Failure(error);
                    compile.Add(argument);
                    compile.Add(value);
                    break;
                default:
                    compile.Add(argument);
                    break;
            }
        }
        if (all && apply.Count != 0)
            return CompileToolCommandLineResult.Failure("Use --all for every fix, or --apply for each repair you choose, not both.");
        if (dryRun && !all && apply.Count == 0)
            return CompileToolCommandLineResult.Failure("--dry-run goes with --all or --apply. Without either, 'fix' only lists.");
        if (compile.Contains("--diagnostics-out") && (all || apply.Count != 0))
            return CompileToolCommandLineResult.Failure("--diagnostics-out goes with the list of repairs, not with --all or --apply.");
        if (compile.Count(static argument => argument != "--") == 1)
            return CompileToolCommandLineResult.Failure("'fix' requires exactly one .ts or .rproj input.");
        var parsed = ParseCompile(compile, currentDirectory);
        return parsed.Command is CompileCommand program
            ? CompileToolCommandLineResult.Success(new FixCommand(program with { Level = program.Level ?? 4 }, apply.ToImmutable(), all, dryRun))
            : parsed;
    }

    private static InvocationOptions ParseInvocationOptions(
        IReadOnlyList<string> arguments)
    {
        var result = new InvocationOptions();
        var optionsEnded = false;
        for (var index = 1; index < arguments.Count; index++)
        {
            var argument = arguments[index];
            if (optionsEnded)
            {
                result.Positionals.Add(argument);
                continue;
            }

            switch (argument)
            {
                case "--":
                    optionsEnded = true;
                    break;

                case "--host" or "--entry" when arguments[0] == "link":
                    if (!TryTakeValue(arguments, ref index, argument, out var name, out var nameError))
                    {
                        result.Error = nameError;
                        return result;
                    }
                    if (argument == "--entry") result.Entries.Add(name);
                    else if (result.Host != null)
                    {
                        result.Error = "The host library may be specified only once.";
                        return result;
                    }
                    else result.Host = name;
                    break;

                case "-o" or "--output":
                    if (result.OutputPath is not null)
                    {
                        result.Error = "The output option may be specified only once.";
                        return result;
                    }
                    if (!TryTakeValue(arguments, ref index, argument, out var output, out var outputError))
                    {
                        result.Error = outputError;
                        return result;
                    }
                    result.OutputPath = output;
                    break;

                case "-r" or "--reference":
                    if (!TryTakeValue(arguments, ref index, argument, out var reference, out var referenceError))
                    {
                        result.Error = referenceError;
                        return result;
                    }
                    result.References.Add(reference);
                    break;

                case "--error-limit":
                    if (result.SawDiagnosticErrorLimit)
                    {
                        result.Error = "The diagnostic error limit may be specified only once.";
                        return result;
                    }
                    if (!TryTakeValue(arguments, ref index, argument, out var limitText, out var limitError))
                    {
                        result.Error = limitError;
                        return result;
                    }
                    if (!int.TryParse(
                            limitText,
                            NumberStyles.None,
                            CultureInfo.InvariantCulture,
                            out var limit) || limit <= 0)
                    {
                        result.Error = "The diagnostic error limit must be a positive decimal integer.";
                        return result;
                    }
                    result.DiagnosticErrorLimit = limit;
                    result.SawDiagnosticErrorLimit = true;
                    break;

                case "--allocation-limit":
                    if (result.AllocationLimit is not null)
                    {
                        result.Error = "--allocation-limit is accepted once by compile.";
                        return result;
                    }
                    if (!TryTakeValue(arguments, ref index, argument, out var bytesText, out var allocationError))
                    {
                        result.Error = allocationError;
                        return result;
                    }
                    // spec: CMP-DRIVER-008(3). The compilation's budget, in bytes allocated in total;
                    // `unlimited` is the caller's explicit choice to lift it.
                    if (bytesText == "unlimited")
                        result.AllocationLimit = TypeScriptCompiler.UnlimitedAllocation;
                    else if (long.TryParse(bytesText, NumberStyles.None, CultureInfo.InvariantCulture, out var bytes) && bytes > 0)
                        result.AllocationLimit = bytes;
                    else
                    {
                        result.Error = "The allocation limit must be a positive decimal integer or unlimited.";
                        return result;
                    }
                    break;

                // spec: CMP-HIL-001(1)
                case "--level":
                    if (result.Level != null)
                    {
                        result.Error = "--level is accepted once by compile.";
                        return result;
                    }
                    if (TryTakeValue(arguments, ref index, argument, out var level, out _) && level is "2" or "3" or "4")
                        result.Level = level[0] - '0';
                    else
                    {
                        result.Error = "--level requires 2, 3 or 4.";
                        return result;
                    }
                    break;

                // spec: CMP-DRIVER-005(1), CMP-DRIVER-005(13)
                case "--debug" or "--names":
                    if (result.Debug || result.ReleaseNames)
                    {
                        result.Error = "compile accepts one of --debug and --names, once.";
                        return result;
                    }
                    if (argument == "--debug") result.Debug = true;
                    else result.ReleaseNames = true;
                    break;

                // spec: CMP-HIL-001(8)
                case "--rewrite-hil":
                    if (result.RewriteHil)
                    {
                        result.Error = "--rewrite-hil is accepted once by compile.";
                        return result;
                    }
                    result.RewriteHil = true;
                    break;
                case "--called-only":
                    if (result.CalledOnly)
                    {
                        result.Error = "--called-only is accepted once by compile.";
                        return result;
                    }
                    result.CalledOnly = true;
                    break;

                case "--diagnostics-out":
                    if (result.DiagnosticsPath is not null)
                    {
                        result.Error = "--diagnostics-out is accepted once by compile.";
                        return result;
                    }
                    if (!TryTakeValue(arguments, ref index, argument, out var diagnostics, out var diagnosticsError))
                    { result.Error = diagnosticsError; return result; }
                    result.DiagnosticsPath = diagnostics;
                    break;
                case "--metadata" or "--metadata-only":
                    result.MetadataOnly = true;
                    break;
                case "--source-root":
                    if (result.SourceRoot is not null)
                    {
                        result.Error = "The --source-root option may be specified only once.";
                        return result;
                    }
                    if (!TryTakeValue(arguments, ref index, argument, out var sourceRoot, out var sourceRootError))
                    {
                        result.Error = sourceRootError;
                        return result;
                    }
                    result.SourceRoot = sourceRoot;
                    break;

                case "--lang":
                    if (result.SawLanguage)
                    {
                        result.Error = "The --lang option may be specified only once.";
                        return result;
                    }
                    if (!TryTakeValue(arguments, ref index, argument, out var languageText, out var languageError))
                    {
                        result.Error = languageError;
                        return result;
                    }
                    if (languageText.ToLowerInvariant() is not ("ts" or "typescript"))
                    {
                        result.Error = $"Unknown language '{languageText}'. Use ts or typescript.";
                        return result;
                    }
                    result.SawLanguage = true;
                    break;

                default:
                    if (argument.StartsWith('-'))
                    {
                        result.Error = $"Unknown option '{argument}'.";
                        return result;
                    }
                    result.Positionals.Add(argument);
                    break;
            }
        }

        return result;
    }

    private static bool TryTakeValue(
        IReadOnlyList<string> arguments,
        ref int index,
        string option,
        out string value,
        out string error)
    {
        if (index + 1 >= arguments.Count)
        {
            value = string.Empty;
            error = $"Option '{option}' requires a value.";
            return false;
        }

        index++;
        value = arguments[index];
        if (string.IsNullOrWhiteSpace(value))
        {
            error = $"Option '{option}' requires a non-empty value.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static bool TryCreateInput(
        string path,
        string currentDirectory,
        bool rewriteHil,
        out CompilerInput input,
        out string error)
    {
        input = null!;
        if (!TryResolvePath(path, currentDirectory, "input", out var fullPath, out error))
            return false;

        var extension = Path.GetExtension(fullPath).ToLowerInvariant();
        input = extension switch
        {
            ".ts" => new CompilerInput.SourceFile(fullPath),
            ".tsx" when rewriteHil => new CompilerInput.SourceFile(fullPath),
            ".rproj" => new CompilerInput.ProjectFile(fullPath),
            _ => null!
        };
        if (input is not null)
            return true;

        error = "The compiler input must use the .ts or .rproj extension.";
        return false;
    }

    private static bool TryResolveReferences(
        List<string> paths,
        string currentDirectory,
        out ImmutableArray<string> references,
        out string error)
    {
        var builder = ImmutableArray.CreateBuilder<string>(paths.Count);
        foreach (var path in paths)
        {
            if (!TryResolvePath(path, currentDirectory, "reference", out var fullPath, out error))
            {
                references = [];
                return false;
            }
            if (!string.Equals(Path.GetExtension(fullPath), ".rhil", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(Path.GetExtension(fullPath), ".rmod", StringComparison.OrdinalIgnoreCase))
            {
                references = [];
                error = $"Library reference '{path}' must use the .rhil extension.";
                return false;
            }
            builder.Add(fullPath);
        }

        references = builder.ToImmutable();
        error = string.Empty;
        return true;
    }

    private static bool TryResolveSourceRoot(string? path, string currentDirectory, out string? resolved, out string error)
    {
        resolved = null;
        error = string.Empty;
        if (path is null) return true;
        if (string.IsNullOrWhiteSpace(path))
        {
            error = "The source root path cannot be empty.";
            return false;
        }
        try { resolved = Path.GetFullPath(path, currentDirectory); }
        catch (Exception exception) when (IsPathError(exception))
        {
            error = $"The source root path '{path}' is invalid: {exception.Message}";
            return false;
        }
        return true;
    }

    private static bool TryResolvePath(
        string path,
        string currentDirectory,
        string role,
        out string fullPath,
        out string error)
    {
        fullPath = string.Empty;
        if (string.IsNullOrWhiteSpace(path))
        {
            error = $"The {role} path cannot be empty.";
            return false;
        }

        try
        {
            fullPath = Path.GetFullPath(path, currentDirectory);
        }
        catch (Exception pathError) when (IsPathError(pathError))
        {
            error = $"The {role} path '{path}' is invalid: {pathError.Message}";
            return false;
        }

        if (Path.GetFileName(fullPath).Length == 0)
        {
            error = $"The {role} path must name a file.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static string GetInputPath(CompilerInput input) => input switch
    {
        CompilerInput.SourceFile source => source.Path,
        CompilerInput.ProjectFile project => project.Path,
        _ => throw new ArgumentOutOfRangeException(nameof(input))
    };

    private static bool PathsEqual(string left, string right) =>
        string.Equals(
            left,
            right,
            OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal);

    private static bool IsHelp(string argument) => argument is "-h" or "--help" or "help";

    private static bool IsCommandName(string argument) => argument is "compile" or "link" or "fix";

    private static bool IsPathError(Exception error) =>
        error is ArgumentException or NotSupportedException or PathTooLongException;

    private sealed class InvocationOptions
    {
        public List<string> Positionals { get; } = [];
        public List<string> References { get; } = [];
        public List<string> Entries { get; } = [];
        public string? Host { get; set; }
        public string? OutputPath { get; set; }
        public string? DiagnosticsPath { get; set; }
        public int? Level { get; set; }
        public bool Debug { get; set; }
        public bool ReleaseNames { get; set; }
        public bool CalledOnly { get; set; }
        public bool RewriteHil { get; set; }
        public int DiagnosticErrorLimit { get; set; } = CompilationOptions.DefaultDiagnosticErrorLimit;
        public long? AllocationLimit { get; set; }
        public bool SawDiagnosticErrorLimit { get; set; }
        public bool SawLanguage { get; set; }
        public string? SourceRoot { get; set; }
        public bool MetadataOnly { get; set; }
        public string? Error { get; set; }
    }
}
