using System.Globalization;
using System.Reflection;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.Tools.CompileTool;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Library;
using Caldril.TypeScript.Frontend.Projects;
using Caldril.TypeScript.Runtime;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class CompilationBoundaryTests
{
    private static TypeScriptProject Example => new("Example", [new("main.ts", "const x = 1;")], "main.ts", []);

    // CMP-SOURCE-006(4). Exercise the real pass at each fault boundary.
    // A private observer keeps these deliberately induced defects separate
    // from the assembly guard on ordinary compilations.
    [Theory]
    [InlineData("Check", "source types")]
    [InlineData("HilBodies", "executable program")]
    [InlineData("Emit", "module image")]
    public async Task UnexpectedFailuresAreObservedOnceAndDiscardEveryOutput(string stage, string construct)
    {
        var completed = new List<CompilationObservation>();
        var observer = new CompilationObserver((currentStage, currentConstruct) =>
        {
            if (currentStage != stage || currentConstruct != construct)
                return;
            var node = new Node(Kind.TypeReference, 0, 1);
            if (construct == "source types")
                throw new global::Caldril.TypeScript.Frontend.Checking.CheckerFailureException(node, new InvalidOperationException("forced checker failure"));
            if (construct == "executable program")
                throw new global::Caldril.TypeScript.Frontend.Checking.UnresolvedCircularTypeException(node, "forced cycle");
            throw new InvalidDataException("forced invalid data");
        }, completed.Add);

        var result = TypeScriptCompiler.CompileProject(Example with { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() }, false, observer);
        var observation = Assert.Single(completed);
        Assert.Same(result, observation.Result);
        Assert.Equal(stage, observation.Stage);
        Assert.False(result.Succeeded);
        Assert.Null(result.Image);
        Assert.Empty(result.Sources);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(DiagnosticCode.InternalCompilerError, error.Code);
        Assert.Equal(SourceSpan.None, error.Span);
        Assert.Contains(stage, error.Message, StringComparison.Ordinal);
        Assert.Contains(construct, error.Message, StringComparison.Ordinal);
        Assert.Contains("forced", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CancellationUnwindsAfterReportingTheInterruptedPass()
    {
        var completed = new List<CompilationObservation>();
        var observer = new CompilationObserver((_, construct) =>
        {
            if (construct == "executable program")
                throw new OperationCanceledException();
        }, completed.Add);
        var project = Example with { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() };
        Assert.Throws<OperationCanceledException>(() => TypeScriptCompiler.CompileProject(project, false, observer));
        var pass = Assert.Single(completed);
        Assert.Equal("HilBodies", pass.Stage);
        Assert.Null(pass.Result.Image);
    }

    [Theory]
    [InlineData("file.tsx")]
    [InlineData("other.d.ts")]
    [InlineData("OTHER.D.TS")]
    [InlineData("styles.d.css.ts")]
    [InlineData("file.mts")]
    [InlineData("file.cts")]
    [InlineData("file.js")]
    [InlineData("file")]
    public void EveryInputMustBeATypeScriptSourceEvenForInspection(string path)
    {
        var project = Example with { Files = [.. Example.Files, new(path, "export {};")] };
        foreach (var inspect in new[] { false, true })
        {
            var result = TypeScriptCompiler.CompileProject(project, inspect);
            Assert.False(result.Succeeded);
            Assert.Null(result.Image);
            Assert.Empty(result.Sources);
            var error = Assert.Single(result.Diagnostics.Items, d => d.Code == DiagnosticCode.InputReadFailed);
            Assert.Equal(path, result.SourcePaths[error.Span.Source.Value - 1]);
            Assert.Contains(path, error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task BudgetFailureDoesNotPoisonTheNextCompilation()
    {
        var project = Example with { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() };
        var first = TypeScriptCompiler.CompileProject(project with { AllocationLimit = 1 });
        Assert.Null(first.Image);
        Assert.True(first.LimitExceeded);
        var next = TypeScriptCompiler.CompileProject(project);
        Assert.True(next.Succeeded, TypeScriptProjects.Describe(next));
        Assert.NotNull(next.Image);
    }

    [Fact]
    public void OnlySuccessfulLibraryLoadsAreCached()
    {
        var attempts = 0;
        var table = ProfileLibrary.SharedTable(() =>
            ++attempts == 1 ? throw new OperationCanceledException() : new object());
        Assert.Throws<OperationCanceledException>(() => table.Value);
        Assert.False(table.IsValueCreated);
        Assert.Same(table.Value, table.Value);
        Assert.Equal(2, attempts);
    }

    [Fact]
    public void NoSettableLoweringInputs()
    {
        Assert.Null(typeof(TypeScriptProject).GetProperty("BuildRuntimeLibrary"));
        Assert.Null(typeof(TypeScriptProject).GetProperty("SeparateModules"));
        Assert.Null(typeof(TypeScriptProject).Assembly.GetType("Caldril.TypeScript.Frontend.Lowering.Lowerer"));
    }

    [Fact]
    public void AProjectNameCannotGrantRuntimeBindings()
    {
        var project = Example with { ModuleName = RuntimeModule.Identity, MainFile = null };
        var result = TypeScriptCompiler.CompileProject(project);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(DiagnosticCode.InputReadFailed, error.Code);
        Assert.Contains("reserved", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AModifiedRuntimeProjectCannotBootstrapThroughCompileTool()
    {
        using var root = TestDirectories.Create("runtime-impostor");
        var std = Directory.CreateDirectory(Path.Combine(root.FullName, "std")).FullName;
        var data = Path.Combine(AppContext.BaseDirectory, "TestData", "runtime");
        foreach (var file in Directory.GetFiles(data))
            File.Copy(file, Path.Combine(root.FullName, Path.GetFileName(file)));
        await File.AppendAllTextAsync(Path.Combine(root.FullName, "math.ts"), "\nexport const forged = 1;");
        using var errors = new StringWriter(CultureInfo.InvariantCulture);
        var exit = await CompileToolApplication.CreateDefault(TextWriter.Null, errors, root.FullName)
            .RunAsync(["compile", "Caldril.TypeScript.Runtime.rproj", "-o", RuntimeModule.FileName]);
        Assert.NotEqual(0, exit);
        Assert.Contains("reserved", errors.ToString(), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(root.FullName, RuntimeModule.FileName)));
    }
}
