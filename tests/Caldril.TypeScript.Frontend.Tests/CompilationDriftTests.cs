using Caldril.Core;
using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class CompilationDriftTests
{
    // Also runs on its own without executing a VM or requiring any other test.
    [Fact]
    [Trait("Tier", "Weekly")]
    public Task EveryCheckedInSourcePassesThroughTheGuard() => TypeScriptCorpus.CheckAllSourcesAsync(TestLevel.Level4);

    // An existing error and a missing image must not mask a second diagnostic.
    [Theory]
    [InlineData("HilBodies", DiagnosticRefusal.OutOfProfile, "A level ban escaped checking")]
    [InlineData("Emit", DiagnosticRefusal.NotBuiltYet, "A missing feature after body acceptance")]
    [InlineData("ProfileCheck", DiagnosticRefusal.None, "Invalid checker state")]
    [InlineData("Lower", DiagnosticRefusal.None, "Internal error lowering a fixture declaration")]
    [InlineData("Lower", DiagnosticRefusal.NotBuiltYet, "A feature is missing")]
    [InlineData("Emit", DiagnosticRefusal.OutOfProfile, "A forbidden declaration")]
    public void DetectsDriftEvenInANegativeTest(string stage, DiagnosticRefusal refusal, string message)
    {
        var ordinary = Diagnostic.Error(DiagnosticCode.TypeCheckError, SourceSpan.None, "Fixture error");
        var code = refusal == DiagnosticRefusal.None ? DiagnosticCode.InternalCompilerError : DiagnosticCode.HirLoweringError;
        var drift = Diagnostic.Error(code, new SourceSpan(new SourceId(1), 4, 3), message) with { Refusal = refusal };
        var result = new TypeScriptCompilation(null, new([ordinary, drift], 2, false));
        var pass = new CompilationObservation("fixture", 1, true, false, stage, result);
        Assert.Null(result.Image);
        var violation = CompilationDriftGuard.Violation(pass);
        Assert.Contains(message, violation, StringComparison.Ordinal);
        Assert.Contains(drift.Span.ToString(), violation, StringComparison.Ordinal);
    }

    // Lowering starts without errors. A TypeScript error found there escaped
    // the checker and the profile; a limit or a link error does not.
    [Theory]
    [InlineData("TS2322", DiagnosticRefusal.None, true)]
    [InlineData(null, DiagnosticRefusal.Limit, false)]
    [InlineData(null, DiagnosticRefusal.None, false)]
    public void ALateTypeScriptErrorIsDrift(string? external, DiagnosticRefusal refusal, bool drift)
    {
        var late = Diagnostic.Error(DiagnosticCode.HirLoweringError, new SourceSpan(new SourceId(1), 4, 3), "Late fixture error") with
        {
            ExternalCode = external,
            Refusal = refusal,
        };
        var result = new TypeScriptCompilation(null, new([late], 1, false));
        var violation = CompilationDriftGuard.Violation(new("fixture", 1, true, false, "Lower", result));
        if (drift)
            Assert.Contains($"Late {external}", violation, StringComparison.Ordinal);
        else
            Assert.Null(violation);
    }

    [Fact]
    public void SourceSpellingCannotSpoofACompilerError()
    {
        var result = new TypeScriptCompilation(null,
            DiagnosticSnapshot.FromError(DiagnosticCode.TypeCheckError, SourceSpan.None, "Cannot assign 'Internal compiler error'."));
        Assert.Null(CompilationDriftGuard.Violation(new("fixture", 1, true, false, "ProfileCheck", result)));
    }

    // spec: CMP-HIL-007(3,4), CMP-HIL-001(6)
    [Fact]
    public async Task HilInspectionRefusalAndEmissionEachCompleteOnce()
    {
        var project = new TypeScriptProject("guard", [new("guard.ts", "const value = 42;")], "guard.ts", [])
        {
            RuntimeLibrary = await Toolchain.RuntimeLibraryAsync(),
        };
        var level = Toolchain.Level4.Value;
        var before = CompilationDriftGuard.CompletedHere;
        var inspection = level.Compile(project, metadataOnly: true);
        Assert.False(inspection.Diagnostics.HasErrors);
        Assert.Null(inspection.Image);
        Assert.Equal(before + 1, CompilationDriftGuard.CompletedHere);
        var refusal = level.Compile(project with { Files = [new("guard.ts", "var value = 42;")] });
        Assert.Contains(refusal.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile);
        Assert.Null(refusal.Image);
        Assert.Equal(before + 2, CompilationDriftGuard.CompletedHere);
        Assert.NotNull(level.Compile(project).Image);
        Assert.Equal(before + 3, CompilationDriftGuard.CompletedHere);
    }

    [Fact]
    public async Task InspectionAndCompilationAreIndependentlyObserved()
    {
        var source = new TypeScriptSourceFile("guard.ts", "const value = 42;");
        var project = new TypeScriptProject("guard", [source], source.Path, []) { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() };
        var before = CompilationDriftGuard.CompletedHere;
        var inspection = TypeScriptCompiler.CompileProject(project, metadataOnly: true);
        Assert.Null(inspection.Image);
        Assert.False(inspection.Diagnostics.HasErrors);
        Assert.Equal(before + 1, CompilationDriftGuard.CompletedHere);

        var result = TypeScriptCompiler.CompileProject(project);
        Assert.NotNull(result.Image);
        Assert.Equal(before + 2, CompilationDriftGuard.CompletedHere);
    }
}
