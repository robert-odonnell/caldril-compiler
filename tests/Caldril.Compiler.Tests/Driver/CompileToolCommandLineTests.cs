using Caldril.Compiler.Driver;
using Caldril.Tools.CompileTool;

namespace Caldril.Compiler.Tests.Driver;

public sealed class CompileToolCommandLineTests
{
    // spec: CMP-HIL-002(1)
    [Theory]
    [InlineData("--hil-runtime")]
    [InlineData("--separate-modules")]
    public void RemovedCompilationRoutesAreRejected(string option)
    {
        var parsed = CompileToolCommandLine.Parse(["compile", "lib.rproj", option], BaseDirectory);
        Assert.False(parsed.Succeeded);
    }

    [Fact]
    public void SourceRootUsesTheCommandBaseDirectoryAndRejectsEmptyValues()
    {
        var parsed = CompileToolCommandLine.Parse(["compile", "main.ts", "--source-root", "sources"], BaseDirectory);
        var command = Assert.IsType<CompileCommand>(parsed.Command);
        Assert.Equal(Path.Combine(BaseDirectory, "sources"), command.Request.Options.SourceRoot);
        Assert.False(CompileToolCommandLine.Parse(["compile", "main.ts", "--source-root", ""], BaseDirectory).Succeeded);
        Assert.False(CompileToolCommandLine.Parse(["compile", "main.ts", "--source-root", "a", "--source-root", "b"], BaseDirectory).Succeeded);
    }

    // spec: CMP-DRIVER-003(1), CMP-SOURCE-005(1)
    [Fact]
    public void TypeScriptInspectionCarriesTheCorpusOptions()
    {
        var parsed = CompileToolCommandLine.Parse(["compile", "main.ts", "--lang", "typescript",
            "--metadata", "-r", "Std.rhil", "--reference", "Geo.rhil", "--source-root", "src"], BaseDirectory);
        var command = Assert.IsType<CompileCommand>(parsed.Command);
        Assert.True(command.Request.Options.MetadataOnly);
        Assert.Equal([Path.Combine(BaseDirectory, "Std.rhil"), Path.Combine(BaseDirectory, "Geo.rhil")], command.Request.ReferencePaths);
        Assert.Equal(Path.Combine(BaseDirectory, "src"), command.Request.Options.SourceRoot);
    }

    [Theory]
    [InlineData("--generator")]
    [InlineData("--part")]
    public void ConsumerSpecificSelectionOptionsAreNotCoreCompilerOptions(string option)
    {
        Assert.False(CompileToolCommandLine.Parse(["compile", "main.ts", option, "part"], BaseDirectory).Succeeded);
    }

    private static readonly string BaseDirectory = Path.Combine(
        Path.GetTempPath(),
        "caldril-command-line-tests");

    [Theory]
    [InlineData("main.ts")]
    [InlineData("app.rproj")]
    [InlineData("main.ts", "--level", "4", "--debug", "--error-limit", "7", "-o", "output.rmod")]
    [InlineData("app.rproj", "--level", "4", "--debug", "--error-limit", "7", "-o", "output.rmod")]
    public void InputFirstShorthandBuildsTheSameCompileRequest(params string[] arguments)
    {
        var explicitForm = CompileToolCommandLine.Parse(["compile", .. arguments], BaseDirectory);
        var shorthand = CompileToolCommandLine.Parse(arguments, BaseDirectory);
        Assert.True(explicitForm.Succeeded, explicitForm.Error);
        Assert.True(shorthand.Succeeded, shorthand.Error);
        var expected = Assert.IsType<CompileCommand>(explicitForm.Command);
        var actual = Assert.IsType<CompileCommand>(shorthand.Command);
        Assert.Equivalent(expected, actual, strict: true);
    }

    // spec: CMP-DRIVER-003(1)
    [Fact]
    public void Stage1CompileContractPlansAbsoluteInputReferencesAndDefaultOutput()
    {
        var parsed = CompileToolCommandLine.Parse(
            [
                "compile",
                Path.Combine("src", "main.ts"),
                "--reference",
                Path.Combine("refs", "geo.rhil"),
                "--error-limit",
                "7"
            ],
            BaseDirectory);

        var command = Assert.IsType<CompileCommand>(parsed.Command);
        var input = Assert.IsType<CompilerInput.SourceFile>(command.Request.Input);
        Assert.True(parsed.Succeeded);
        Assert.Equal(
            Path.GetFullPath(Path.Combine("src", "main.ts"), BaseDirectory),
            input.Path);
        Assert.Equal(Path.ChangeExtension(input.Path, ".rmod"), command.Request.OutputPath);
        Assert.Equal(
            Path.GetFullPath(Path.Combine("refs", "geo.rhil"), BaseDirectory),
            Assert.Single(command.Request.ReferencePaths));
        Assert.Equal(7, command.Request.Options.DiagnosticErrorLimit);
        Assert.False(command.Request.Options.MetadataOnly);
    }

    // spec: CMP-SOURCE-003(1)
    [Fact]
    public void Stage1CompileContractUsesExplicitRmodOutputAndProjectInput()
    {
        var parsed = CompileToolCommandLine.Parse(
            ["compile", "app.rproj", "-o", Path.Combine("artifacts", "app.rmod")],
            BaseDirectory);

        var command = Assert.IsType<CompileCommand>(parsed.Command);
        Assert.IsType<CompilerInput.ProjectFile>(command.Request.Input);
        Assert.Equal(
            Path.GetFullPath(Path.Combine("artifacts", "app.rmod"), BaseDirectory),
            command.Request.OutputPath);
    }

    [Fact]
    public void ExplicitObjectOutputRequiresAProject()
    {
        Assert.True(CompileToolCommandLine.Parse(["compile", "library.rproj", "-o", "library.rhil"], BaseDirectory).Succeeded);
        Assert.False(CompileToolCommandLine.Parse(["compile", "main.ts", "-o", "program.rhil"], BaseDirectory).Succeeded);
    }

    // spec: CMP-DRIVER-004(1)
    [Theory]
    [InlineData("compile", "main.ts", "--lang", "samplescript")]
    [InlineData("compile", "main.txt")]
    [InlineData("compile", "main.ts", "-o", "main.bin")]
    [InlineData("compile", "main.ts", "--error-limit", "0")]
    [InlineData("compile", "main.ts", "--reference", "source.caldril")]
    [InlineData("compile", "main.caldril")]
    [InlineData("compile", "main.ts", "--no-stdlib")]
    [InlineData("dump", "parse", "main.ts")]
    [InlineData("build", "main.ts")]
    [InlineData("--unknown", "main.ts")]
    [InlineData("--bogus.ts")]
    [InlineData("main.ts", "--unknown")]
    [InlineData("main.txt")]
    [InlineData("main.ts", "other.ts")]
    public void Stage1CommandShapeRejectsUnsupportedOrAmbiguousForms(params string[] arguments)
    {
        var parsed = CompileToolCommandLine.Parse(arguments, BaseDirectory);

        Assert.False(parsed.Succeeded);
        Assert.Null(parsed.Command);
        Assert.False(string.IsNullOrEmpty(parsed.Error));
    }
}
