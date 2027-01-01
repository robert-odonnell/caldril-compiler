namespace Caldril.Tools.IndexTool;

// caldril-index's command line. Both source analysis and editor declarations use
// the frontend's checked object reader.
public static partial class IndexToolApplication
{
    private const int Success = 0;
    private const int FrontendFailure = 1;
    private const int UsageError = 2;
    // index: the index was written, without the sources that reached a limit.
    private const int IndexIncomplete = 4;

    public static int Run(
        string[] args,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        return args switch
        {
            [] or ["-h"] or ["--help"] or ["help"] => ShowHelp(output),
            ["--status"] or ["status"] => ShowStatus(output),
            ["index", .. var inputs] => Index(inputs, error, cancellationToken),
            ["declarations", var path] => Declarations(path, output, error),
            ["declarations", ..] => ReportUsageError(error),
            _ => ReportUnknown(args[0], error)
        };
    }

    private static int ReportUsageError(TextWriter error)
    {
        error.WriteLine("caldril-index: invalid command shape. Run 'caldril-index --help' for usage.");
        return UsageError;
    }

    private static int ReportUnknown(string argument, TextWriter error)
    {
        error.WriteLine($"caldril-index: unknown command or option '{argument}'.");
        error.WriteLine("Run 'caldril-index --help' for usage.");
        return UsageError;
    }

    private static int ShowHelp(TextWriter output)
    {
        output.WriteLine(
            """
            caldril-index - index TypeScript

            Usage:
              caldril-index index <project.rproj|input.ts ...> [--lib lib.d.ts ...] [-r library.rhil] [--error-limit n]
                          [--allocation-limit bytes|unlimited] [--project-root directory]
                          [--module kind] [--target version] [--jsx mode] --out index.jsonl
                Analysis accepts .ts, .tsx, .mts, .cts and declaration files.
              caldril-index declarations library.rhil
                Reads the library's published declarations as JSON.
              caldril-index --status
              caldril-index --help

            Index checks only the listed files and writes UTF-8 JSON Lines.
            Repeat --lib to replace the bundled declarations for this analysis.
            Repeat -r or --reference to add objects to the project's references.
            --project-root resolves package names and tsconfig paths to the listed files
            through the package.json and tsconfig files inside that directory. Without it,
            relative imports and declared libraries resolve without reading configuration.
            --error-limit caps the diagnostic rows. The index header records truncation.
            --allocation-limit is each source's budget, counted as the bytes its analysis
            allocates in total (default 1073741824, 1 GiB). A source that reaches it or
            another limit is not indexed: a diagnostic names it, the other sources are
            indexed, and the exit status is 4. unlimited lifts the budget.
            """);
        return Success;
    }

    private static int ShowStatus(TextWriter output)
    {
        output.WriteLine(
            """
            caldril-index status
              TypeScript index     JSON Lines 1.3
            """);
        return Success;
    }
}
