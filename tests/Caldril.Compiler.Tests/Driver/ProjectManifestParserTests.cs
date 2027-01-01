using Caldril.Diagnostics;
using Caldril.Compiler.Driver;
using Caldril.Core;
using Caldril.Source;

namespace Caldril.Compiler.Tests.Driver;

public sealed class ProjectManifestParserTests
{
    private const string WhereRillWent = "The Caldril language, its compiler and its standard library are in their own repository, github.com/robert-odonnell/caldril.";

    // spec: CMP-SOURCE-004(1), CMP-SOURCE-005(2)
    [Fact]
    public void Stage1ManifestContractParsesOnceAndResolvesPathsFromTheProjectDirectory()
    {
        var projectDirectory = Path.Combine(Path.GetTempPath(), "caldril-manifest-tests");
        var manifestPath = Path.Combine(projectDirectory, "app.rproj");
        var diagnostics = new DiagnosticBag();

        var manifest = ProjectManifestParser.Parse(
            manifestPath,
            """
            module: Demo.App
            files:
              - src/main.ts
              - src/worker.ts
            references:
              - refs/Geo.rhil
            """,
            diagnostics);

        Assert.NotNull(manifest);
        Assert.Equal("Demo.App", manifest.Module.Value);
        Assert.Equal(Path.GetFullPath(projectDirectory), manifest.ProjectDirectory);
        Assert.Collection(
            manifest.SourceFiles,
            path => Assert.Equal(
                Path.GetFullPath(Path.Combine(projectDirectory, "src", "main.ts")),
                path),
            path => Assert.Equal(
                Path.GetFullPath(Path.Combine(projectDirectory, "src", "worker.ts")),
                path));
        Assert.Equal(
            Path.GetFullPath(Path.Combine(projectDirectory, "refs", "Geo.rhil")),
            Assert.Single(manifest.References));
        Assert.False(diagnostics.HasErrors);
    }

    // spec: CMP-SOURCE-004(2), CMP-SOURCE-004(3)
    [Fact]
    public void Stage1ManifestContractRejectsMalformedStructureBeforePathExpansion()
    {
        var diagnostics = new DiagnosticBag();

        var manifest = ProjectManifestParser.Parse(
            Path.Combine(Path.GetTempPath(), "invalid.rproj"),
            """
            files:
              - main.ts
            files:
              - second.ts
            """,
            diagnostics);

        Assert.Null(manifest);
        var snapshot = diagnostics.Freeze();
        Assert.True(snapshot.HasErrors);
        Assert.Contains(
            snapshot.Items,
            diagnostic => diagnostic.Message.Contains("must declare", StringComparison.Ordinal));
        Assert.Contains(
            snapshot.Items,
            diagnostic => diagnostic.Message.Contains("duplicated", StringComparison.Ordinal));
    }

    // `main:` names the program file, one of `files:`. Every project is TypeScript, whether or not
    // the manifest says so.
    // spec: CMP-SOURCE-004(1)
    [Fact]
    public void AManifestNamesItsProgramFile()
    {
        var projectDirectory = Path.Combine(Path.GetTempPath(), "caldril-manifest-tests");
        var diagnostics = new DiagnosticBag();

        var manifest = ProjectManifestParser.Parse(
            Path.Combine(projectDirectory, "shapes.rproj"),
            """
            module: Shapes
            language: typescript
            main: app.ts
            files:
              app.ts
              geometry/circle.ts
            """,
            diagnostics);

        Assert.NotNull(manifest);
        Assert.False(diagnostics.HasErrors);
        Assert.Equal(Path.GetFullPath(Path.Combine(projectDirectory, "app.ts")), manifest.MainFile);

        var library = ProjectManifestParser.Parse(
            Path.Combine(projectDirectory, "lib.rproj"),
            "module: Lib\nfiles:\n  lib.ts\n",
            diagnostics);
        Assert.NotNull(library);
        Assert.Null(library.MainFile);
    }

    // spec: CMP-SOURCE-004(2), CMP-SOURCE-004(3)
    [Theory]
    [InlineData("module: A\nlanguage: caldril\nfiles:\n  app.ts\n", "line 2: This compiler builds only TypeScript projects. " + WhereRillWent)]
    [InlineData("module: A\nfiles:\n  app.caldril\n", "line 3: 'app.caldril' is a Caldril source, and this compiler builds only TypeScript. " + WhereRillWent)]
    [InlineData("module: A\nfiles:\n  app.js\n", "line 3: A project lists only '.ts' source files, not 'app.js'.")]
    [InlineData("module: A\nlanguage: typescript\nmain: other.ts\nfiles:\n  app.ts\n", "line 3: The 'main' file 'other.ts' is not one of the project's 'files:'.")]
    [InlineData("module: A\nlanguage: typescript\nfiles:\n  types.d.ts\n", "line 4: A project lists only '.ts' source files, not 'types.d.ts'.")]
    [InlineData("module: A\nlanguage: javascript\nfiles:\n  app.ts\n", "line 2: The 'language' value must be 'typescript', not 'javascript'.")]
    [InlineData("module: A\nlanguage: typescript\nlanguage: typescript\nfiles:\n  app.ts\n", "line 3: The 'language' key is duplicated.")]
    [InlineData("module: A\nlanguage: typescript\nmain: app.ts\nmain: app.ts\nfiles:\n  app.ts\n", "line 4: The 'main' key is duplicated.")]
    public void AWrongManifestIsRefusedAtItsLine(string text, string message)
    {
        var diagnostics = new DiagnosticBag();
        var manifest = ProjectManifestParser.Parse(Path.Combine(Path.GetTempPath(), "caldril-manifest-tests", "bad.rproj"), text, diagnostics);
        Assert.Null(manifest);
        Assert.Contains(diagnostics.Freeze().Items, diagnostic => diagnostic.Message.EndsWith(message, StringComparison.Ordinal));
    }
}

