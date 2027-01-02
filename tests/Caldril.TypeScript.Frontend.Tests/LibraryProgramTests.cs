namespace Caldril.TypeScript.Frontend.Tests;

// The libraries of Programs/library-*/ as projects of their own, each used by its program in another project. The program
// prints what it prints as one project (ProgramCorpusTests), which is what Node prints.
// spec: TS-LINK-001(1)
public sealed class LibraryProgramTests
{
    // Not built as a library yet: `many(): Parser<T[]>` of an exported `Parser<T>`, whose class lists its methods for other projects.
    // spec: TS-GENERIC-008(1)
    private static readonly string[] Refused = ["library-parser"];

    private static readonly TypeScriptCorpus Corpus = new("Programs", "RILL_TS_LIBRARY_PROGRAMS", "Library-Program", "");

    public static TheoryData<string> Libraries() => [.. Corpus.ProgramNames().Where(static name => name.StartsWith("library-", StringComparison.Ordinal))];

    [Theory]
    [MemberData(nameof(Libraries))]
    public async Task ItsProgramUsesTheLibraryFromAnotherProject(string name)
    {
        var directory = Corpus.ProgramDirectory(name);
        (string Path, string Text)[] files = [.. Directory.GetFiles(directory, "*.ts").Order(StringComparer.Ordinal).Select(static path => (Path.GetFileName(path), File.ReadAllText(path)))];
        (string Path, string Text)[] library = [.. files.Where(static file => file.Path != "main.ts")];
        if (Refused.Contains(name))
        {
            var refused = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "Lib", null, [], library);
            Assert.StartsWith("Caldril cannot yet compile a type that keeps growing.", Assert.Single(TypeScriptProjects.Messages(refused)), StringComparison.Ordinal);
            Assert.False(refused.Succeeded);
            return;
        }
        var program = library.Aggregate(files.Single(static file => file.Path == "main.ts").Text,
            static (text, file) => text.Replace($"\"./{Path.GetFileNameWithoutExtension(file.Path)}\"", $"\"Lib/{file.Path}\""));
        var level = LibraryLevel(name);
        var run = await TypeScriptProjects.RunAsync(level, [await TypeScriptProjects.LibraryAsync(level, "Lib", [], library)], [("app.ts", program)], $"{nameof(LibraryProgramTests)}.{name}");
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(File.ReadAllText(Path.Combine(directory, "expected.txt")).ReplaceLineEndings("\n"), run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // spec: CMP-HIL-007(4). Choose before compiling any part of the project.
    private static TestLevel LibraryLevel(string program) => program switch
    {
        "library-cache" => TestLevel.Level3,
        "library-emitter" => TestLevel.Level3,
        "library-graph" => TestLevel.Level3,
        "library-http" => TestLevel.Level3,
        "library-machine" => TestLevel.Level3,
        "library-money" => TestLevel.Level3,
        "library-options" => TestLevel.Level3,
        "library-pipeline" => TestLevel.Level3,
        "library-query" => TestLevel.Level3,
        "library-result" => TestLevel.Level3,
        "library-retry" => TestLevel.Level3,
        "library-store" => TestLevel.Level3,
        "library-table" => TestLevel.Level3,
        _ => TestLevel.Level4,
    };
}
