using System.Collections.Immutable;
using System.Reflection;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Library;
using Caldril.TypeScript.Frontend.Projects;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class CircularTypeGuardTests
{
    // TypeScript profile §1, rule 4. Prove the backstop independently of
    // diagnostic collection, without constructing a profile token ourselves.
    [Theory]
    [InlineData("type Loop = Loop;", "type alias 'Loop'")]
    [InlineData("interface Box<T> { value: T } type Loop = Box<Loop['value']>;", "type arguments for 'Box'")]
    [InlineData("type T = [['list', T[0][0]]];", "tuple type arguments")]
    [InlineData("type N<T, K extends string> = T | { [P in K]: N<T, K> }[K]; type M = N<number, 'M'>;", "mapped property 'M'")]
    public void SuppressedCircularDiagnosticStillStopsTheProfile(string source, string construct)
    {
        var diagnostics = new DiagnosticBag();
        var parsed = ParsedSources.Parse([new("test.ts", source)], diagnostics);
        parsed.Bind();
        var file = Assert.Single(parsed.Files);
        // Simulate the checker's own suppression of diagnostics during deep
        // recursive type printing. Only the test changes the printer depth.
        var depth = typeof(Checker).GetField("serializationLevel", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var types = ProfileFixture.Project([file], checker => depth.SetValue(checker, int.MaxValue));
        depth.SetValue(types.Checker, int.MaxValue);
        Assert.Empty(types.Checker.GetDiagnostics(file));
        depth.SetValue(types.Checker, 0);
        Assert.False(types.IsAccepted);
        Assert.Empty(types.Errors);
        Assert.NotNull(types.Circular);
        Assert.Equal(construct, types.Circular.Value.Construct);
        Assert.NotNull(types.Circular.Value.Site);
        Assert.Equal(new SourceId(1), parsed.Spans.Of(types.Circular.Value.Site).Source);
    }

    [Fact]
    public void ANewCheckerErrorAfterCheckingInvalidatesAcceptance()
    {
        var diagnostics = new DiagnosticBag();
        var parsed = ParsedSources.Parse([new("test.ts", "const x = 1;")], diagnostics);
        parsed.Bind();
        var types = ProfileFixture.Project(parsed.Files[0]);
        Assert.Empty(types.Errors);
        types.RequireStable();
        types.Checker.Error(parsed.Files[0].Statements()[0], global::Caldril.TypeScript.Frontend.Checking.Diagnostic.Unused_ts_expect_error_directive);
        Assert.Throws<CheckerFailureException>(types.RequireStable);
    }

    // CMP-SOURCE-006(4). An error found too late is a defect of the compiler. It is shown where TypeScript would show it,
    // in whichever file and beside whatever the check already had.
    [Theory]
    [InlineData("first.ts")]
    [InlineData("second.ts")]
    public void ALateErrorKeepsItsPosition(string path)
    {
        var diagnostics = new DiagnosticBag();
        ImmutableArray<TypeScriptSourceFile> sources = [new("first.ts", "const one = 1;\nconst late = 2;"), new("second.ts", "const two = 1;\nconst late = 2;")];
        var parsed = ParsedSources.Parse(sources, diagnostics);
        parsed.Bind();
        var types = ProfileFixture.Project(parsed.Files);
        Assert.Empty(types.Errors);
        types.Checker.Error(parsed.Files.Single(file => file.FileName == path).Statements()[1], global::Caldril.TypeScript.Frontend.Checking.Diagnostic.Unused_ts_expect_error_directive);
        var failure = Assert.Throws<CheckerFailureException>(types.RequireStable);
        var result = TypeScriptCompiler.InternalFailure(sources, "Lower", "executable program", failure, parsed.Spans);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(DiagnosticCode.InternalCompilerError, error.Code);
        Assert.Equal(new SourceSpan(new SourceId(path == "first.ts" ? 1 : 2), 15, 15), error.Span);
        Assert.Contains("TS2578", error.Message, StringComparison.Ordinal);
        Assert.Contains(path, error.Message, StringComparison.Ordinal);
    }

    // The new error is the one named, though others stand after it in the source.
    [Fact]
    public void ALateErrorIsNotTakenForAnAcceptedOne()
    {
        var parsed = ParsedSources.Parse([new("test.ts", "const early = 1;\nconst known = 2;")], new DiagnosticBag());
        parsed.Bind();
        var file = Assert.Single(parsed.Files);
        var checker = new Checker([ProfileLibrary.Instance.File, file], CompilerOptions.Profile);
        checker.Error(file.Statements()[1], global::Caldril.TypeScript.Frontend.Checking.Diagnostic.Unused_ts_expect_error_directive);
        checker.Freeze();
        Assert.Null(checker.ErrorSinceFreeze);
        checker.Error(file.Statements()[0], global::Caldril.TypeScript.Frontend.Checking.Diagnostic.Unused_ts_expect_error_directive);
        Assert.Same(file.Statements()[0], checker.ErrorSinceFreeze?.Node);
    }

    [Fact]
    public void LaterTypeQueriesCannotIntroduceAnUnresolvedCycle()
    {
        var parsed = ParsedSources.Parse([new("test.ts", "type Loop = Loop;")], new DiagnosticBag());
        parsed.Bind();
        var file = Assert.Single(parsed.Files);
        var checker = new Checker([ProfileLibrary.Instance.File, file], CompilerOptions.Profile);
        checker.RequireResolvedTypes();
        Assert.Throws<UnresolvedCircularTypeException>(() => checker.GetDiagnostics(file));
    }

    // TypeScript profile §1 rule 4 applies even in an unreferenced source.
    [Fact]
    public async Task UnusedCircularAliasInAnotherFileRefusesTheWholeProgram()
    {
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "test", "main.ts", [],
            ("unused.ts", "type Loop = Loop;"), ("main.ts", "const answer = 42;"));
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS2456" && d.Span.Source.Value == 1);
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.Message.Contains("Internal error", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CircularBaseExpressionsAreReportedNormallyBeforeLowering()
    {
        var source = new TypeScriptSourceFile("main.ts", "class C extends C {}");
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "test", source.Path, [], (source.Path, source.Text));
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS2506");
    }

    [Theory]
    [InlineData("interface Box<T> { value: T } type Link = Box<Link>; type Tree = [string, Tree[]];")]
    // JsonTests.RecursiveJsonAliasesUseJsonStorage also stores a value.
    [InlineData("type J = { [key: string]: J } | Array<J> | string | number | boolean | null;")]
    public async Task LegalRecursionDoesNotTriggerTheGuard(string text)
    {
        var source = new TypeScriptSourceFile("main.ts", text);
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "test", source.Path, [], (source.Path, source.Text));
        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics.Items.Select(d => d.Message)));
        Assert.NotNull(result.Image);
    }
}
