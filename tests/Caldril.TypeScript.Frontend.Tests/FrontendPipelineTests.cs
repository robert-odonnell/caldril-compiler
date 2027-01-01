using System.Reflection;
using Caldril.TypeScript.Frontend.Projects;
using Caldril.Core;
using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class FrontendPipelineTests
{
    [Fact]
    public async Task BrokenSourceStopsBeforeOtherFilesLevelChecks()
    {
        var result = await Toolchain.CompileWithRuntimeAsync(new("example", [
            new("first.ts", "const x = ;"),
            new("second.ts", "var x = 1;"),
        ], "first.ts", []));
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Span.Source.Value == 1 && d.IsError);
        Assert.All(result.Diagnostics.Items, d => Assert.Equal(DiagnosticRefusal.None, d.Refusal));
    }

    [Fact]
    public void ComputedImportStillExposesItsCheckedChildrenAndLaterDeclarations()
    {
        const string source = """
            /// <reference path="missing.ts" />
            const key: string = "main";
            const request = import(key + unknownName);
            const next: number = 42;
            """;
        var snapshot = TypeScriptCompiler.Analyze([new("example.ts", source)]);
        var reference = source.LastIndexOf("key", StringComparison.Ordinal);
        var key = Assert.Single(snapshot.Symbols, s => s.Name == "key");
        Assert.Same(key, snapshot.SymbolAt("example.ts", reference));
        Assert.Equal(new SourceSpan(new SourceId(1), reference, 3), Assert.Single(key.References));
        Assert.Equal(new TypeScriptTypeInfo("string", false), snapshot.TypeAt("example.ts", reference));
        Assert.Equal(new TypeScriptTypeInfo("Promise<any>", false), snapshot.TypeAt("example.ts", source.IndexOf("import", StringComparison.Ordinal)));
        Assert.Equal("number", snapshot.TypeAt("example.ts", source.IndexOf("next", StringComparison.Ordinal))?.Display);
        Assert.Contains(snapshot.Diagnostics.Items, d => d.ExternalCode == "TS2304");
        Assert.All(snapshot.Diagnostics.Items, d => Assert.Equal(DiagnosticRefusal.None, d.Refusal));
    }

    // CMP-DRIVER-008, CMP-SOURCE-006. Analysis has no authority to grant
    // acceptance. A directive cannot hide the profile's own refusal either.
    [Theory]
    [InlineData("// @ts-ignore\nvar x = 1;", DiagnosticRefusal.OutOfProfile)]
    [InlineData("const t = 'a'.normalize();", DiagnosticRefusal.NotBuiltYet)]
    public async Task EveryCompileEntryChecksTheProfile(string source, DiagnosticRefusal expected)
    {
        var input = new TypeScriptSourceFile("example.ts", source);
        var snapshot = TypeScriptCompiler.Analyze([input]);
        Assert.All(snapshot.Diagnostics.Items, d => Assert.Equal(DiagnosticRefusal.None, d.Refusal));
        var project = new TypeScriptProject("example", [input], input.Path, []) { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() };
        foreach (var result in new[]
        {
            TypeScriptCompiler.Compile("example", source, project.RuntimeLibrary),
            TypeScriptCompiler.CompileProject(project),
            TypeScriptCompiler.CompileProject(project, metadataOnly: true),
        })
        {
            Assert.Null(result.Image);
            Assert.Contains(result.Diagnostics.Items, d => d.Refusal == expected);
            Assert.DoesNotContain(result.Diagnostics.Items, d => d.Message.Contains("Internal error", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task InspectionReturnsAllSourcesAndStopsAtTypeScriptErrors()
    {
        var result = await Toolchain.CompileWithRuntimeAsync(new("project", [
            new("one.ts", "/// <reference path='two.ts' />\nconst first: any = 1;"),
            new("two.ts", "class T { 'get:second' = 2; }"),
            new("three.ts", "const invalid: string = 1;"),
        ], "one.ts", []), metadataOnly: true);
        Assert.Null(result.Image);
        Assert.Equal(3, result.Sources.Length);
        Assert.All(result.Diagnostics.Items, d => Assert.Equal(DiagnosticRefusal.None, d.Refusal));
        Assert.Contains(result.Diagnostics.Items, d => d.Span.Source.Value == 3 && d.ExternalCode == "TS2322");
    }
}
