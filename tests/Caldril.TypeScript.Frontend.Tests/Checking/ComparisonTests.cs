using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

// Regression cases from the measurement audit. Nothing here sets a product
// expectation from an upstream score.
public sealed class ComparisonTests
{
    private static UpstreamCorpus.Case Unit(string name = "genericArray1")
    {
        if (!UpstreamCorpus.IsAvailable)
            Assert.Skip(UpstreamCorpus.MissingMessage);
        var path = "tests/cases/compiler/" + name + ".ts";
        var source = File.ReadAllText(Path.Combine(UpstreamCorpus.TestData, path));
        return new(path, name + ".ts", UpstreamCorpus.BuildUnit(source).Content,
            Path.Combine(UpstreamCorpus.TestData, "baselines", "reference", "compiler", name + ".symbols"), "");
    }

    [Fact]
    public void EmptyErrorBaselineStillRequiresACompletedCheck()
    {
        var unit = Unit();
        var good = new ErrorBaselineComparison();
        good.Run(unit);
        Assert.Equal(1, good.CasesFullyMatched);
        Assert.False(Assert.Single(good.Ledger.Units).Strict);

        var failed = new ErrorBaselineComparison { Hooks = new() { Check = () => throw new InvalidOperationException() } };
        failed.Run(unit);
        Assert.Equal(Terminal.Exception, Assert.Single(failed.Ledger.Units).State);
        Assert.True(failed.HasFailures);
        Assert.Equal(0, failed.CasesFullyMatched);
    }

    [Fact]
    public void TimeoutFailsEvenIfTheRestOfTheSampleClearsItsFloor()
    {
        using var release = new ManualResetEventSlim();
        var runner = new ErrorBaselineComparison
        {
            Hooks = new() { Timeout = TimeSpan.Zero, Check = release.Wait, OnTimeout = release.Set },
        };
        runner.Run(Unit());
        Assert.True(runner.HasFailures);
        Assert.Equal(Terminal.Timeout, Assert.Single(runner.Ledger.Units).State);
        Assert.Equal(0, runner.CasesFullyMatched);
    }

    [Fact]
    public void TypeTimeoutAlsoFailsCompletion()
    {
        using var release = new ManualResetEventSlim();
        var runner = new TypeBaselineComparison
        {
            Hooks = new() { Timeout = TimeSpan.Zero, Precheck = _ => release.Wait(), OnTimeout = release.Set },
        };
        runner.Run(Unit());
        Assert.True(runner.HasFailures);
        Assert.Equal(Terminal.Timeout, Assert.Single(runner.Ledger.Units).State);
    }

    [Theory]
    [InlineData("exception", "Exception")]
    [InlineData("cancel", "UncheckedRetry")]
    [InlineData("interrupt", "PartialWalk")]
    [InlineData("after last", "PartialWalk")]
    public void IncompleteWalkCannotScore(string fault, string expected)
    {
        var runner = new TypeBaselineComparison
        {
            Hooks = new()
            {
                Precheck = cancel =>
                {
                    if (fault == "exception")
                        throw new InvalidOperationException();
                    if (fault == "cancel")
                        cancel();
                },
                Walk = records =>
                {
                    if (fault == "interrupt" && records.Count == 1 || fault == "after last" && records.Count == 13)
                        throw new InvalidOperationException();
                },
            },
        };
        runner.Run(Unit());
        var result = Assert.Single(runner.Ledger.Units);
        Assert.Equal(expected, result.State.ToString());
        if (fault is "cancel" or "after last")
            Assert.Equal(13, result.Counts.Matched);
        Assert.True(runner.HasFailures);
        Assert.Equal(0, runner.CasesFullyMatched);
        Assert.False(result.Strict);
    }

    [Fact]
    public void ExtraRecordPreservesExpectedLineScoreOnly()
    {
        var runner = new TypeBaselineComparison
        {
            Hooks = new() { Walk = records => { if (records.Count == 13) records.Add(records[^1]); } },
        };
        runner.Run(Unit());
        var unit = Assert.Single(runner.Ledger.Units);
        Assert.Equal(new Counts(13, 0, 0, 1, 0), unit.Counts);
        Assert.True(unit.ExpectedEqual);
        Assert.False(unit.Strict);
        Assert.True((unit with { Counts = unit.Counts with { Extra = 0 } }).Strict);
    }

    [Fact]
    public void ARepeatedOccurrenceCannotSkipAheadToAnExactType()
    {
        var node = AstBuilder.Build("a.ts", "x;", SyntaxParser.Parse(new SourceId(1), "x;", new DiagnosticBag())!);
        var comparison = new TypeBaselineComparison();
        comparison.CompareLines(Unit(), [(0, "x : b")], [new(0, "x", "a", node, null), new(0, "x", "b", node, null)], null);
        Assert.Equal((0, 1, 1), (comparison.Matched, comparison.MismatchedTotal, comparison.Extra.Values.Sum()));
    }

    [Fact]
    public void ReadHeadersAndChainsOutsideTheAnnotatedBody()
    {
        const string text = "a.ts(1,2): error TS1: head\r\n  chain\r\n\r\n" +
            "\u001b[96ma.ts\u001b[0m:3:4 - error TS2: pretty\n\n3 source\n  ~\n\na.ts:5:6 - error TS3: last\n\n" +
            "==== a.ts (3 errors) ====\n!!! error TS1: head\n!!! error TS1:   chain\n" +
            "a.ts(6,7): error TS4: inside body\n!!! related TS5 a.ts:1:1: here";
        var entries = ErrorBaselineCase.Parse(text, "fixture");
        Assert.Equal([1, 2, 3], entries.Select(e => e.Code));
        Assert.Equal("head\n  chain", entries[0].Text);
        Assert.Equal((3, 4, "pretty"), (entries[1].Line, entries[1].Column, entries[1].Text));
        Assert.Single(entries[0].RelatedInformation);
        Assert.Throws<InvalidDataException>(() => ErrorBaselineCase.Parse("unreadable", "bad"));
    }

    [Fact]
    public void MissingRelatedSpanAffectsOnlyTheSecondaryScore()
    {
        var entry = new ErrorBaselineCase.Entry(null, 0, 0, "error", 42, "head", "head");
        entry.RelatedInformation.Add(new(7, "a.ts", 2, 4, "here"));
        var comparison = new ErrorBaselineComparison();
        comparison.Compare(Unit(), [entry], [new CheckerDiagnostic(null, 42, "head").AddRelatedInfo(new(null, 7, "here"))]);
        Assert.Equal((1, 0, 1), (comparison.Matched, comparison.RelatedMatched, comparison.RelatedCompared));
    }

    [Fact]
    public void DuplicateHeadsKeepTheirLocationsAndChains()
    {
        var unit = Unit() with { Content = "let x = 1;", RelativePath = "sample" };
        var file = AstBuilder.Build(unit.UnitName, unit.Content, SyntaxParser.Parse(new SourceId(1), unit.Content, new DiagnosticBag())!);
        CheckerDiagnostic At(int start, string detail) => new CheckerDiagnostic(file, start, start + 1, 42,
            DiagnosticCategory.Error, null, [], "head").AddMessageChain(new(null, 43, detail));
        var comparison = new ErrorBaselineComparison();
        comparison.Compare(unit, [new(unit.UnitName, 1, 1, "error", 42, "head", "head\n  a"),
            new(unit.UnitName, 1, 5, "error", 42, "head", "head\n  b")], [At(4, "b"), At(0, "changed")]);
        Assert.Equal(1, comparison.Matched);
        Assert.Equal(1, comparison.Mismatched["message chain differs (elaboration)"]);
    }

    [Fact]
    public void ParserAttributionRequiresExactEvidence()
    {
        var octal = Unit("isLiteral1");
        var evidence = ParserEvidence.For(octal);
        Assert.True(ParserEvidence.Matches(evidence, 1121, 1, 17));
        Assert.False(ParserEvidence.Matches(evidence, 1121, 1, 18));
        Assert.False(ParserEvidence.Matches(evidence, 1212, 1, 17));
        Assert.Empty(ParserEvidence.For(Unit("strictModeReservedWord")));
        var comparison = new ErrorBaselineComparison();
        comparison.Compare(octal, ErrorBaselineCase.From(octal).Read(), []);
        comparison.Compare(Unit("strictModeReservedWord"), [new("strictModeReservedWord.ts", 1, 5, "error", 1212, "", "")], []);
        comparison.Finish();
        Assert.Equal(1, comparison.NotAttempted["pinned parser at this location"]);
        Assert.Equal(2, comparison.NotAttemptedTotal);
    }

    [Fact]
    public void AMessageConstantDoesNotEstablishCoverage()
    {
        var comparison = new ErrorBaselineComparison();
        var unit = Unit();
        var entry = new ErrorBaselineCase.Entry(null, 0, 0, "error", 7023, "message", "message");
        comparison.Compare(unit, [entry], []);
        comparison.Finish();
        Assert.Equal(1, comparison.NotAttemptedTotal);
        Assert.Equal(0, comparison.Missing);

        var observed = new ErrorBaselineComparison();
        observed.Compare(unit, [entry], []);
        observed.Compare(unit, [entry], [new(null, 7023, "message")]);
        observed.Finish();
        Assert.Equal(1, observed.Missing);
    }

    [Theory]
    [InlineData("Instant", "display: library namespace qualification only")]
    [InlineData("any", "library namespace present, further differences")]
    public void NamespaceIsNotRefusalEvidence(string actual, string category) =>
        Assert.Equal(category, TypeBaselineComparison.Categorize(new(0, "x", actual, null, null), "Temporal.Instant"));

    [Fact]
    public void OnlyIdenticalCoordinatesSupportDisplayAttribution()
    {
        const string expected = "Symbol(A.x, Decl(a.ts, 1, 3))";
        Assert.StartsWith("same declarations", BinderBaselineComparison.Categorize("Symbol(x, Decl(a.ts, 1, 3))", expected));
        Assert.Equal("different symbol", BinderBaselineComparison.Categorize("Symbol(x, Decl(a.ts, 1, 4))", expected));
        var binder = new BinderBaselineComparison();
        binder.Run(Unit("intersectionsOfLargeUnions2"));
        Assert.True(binder.MergeMatches > 0, binder.Report(new([], new Dictionary<string, int>(), 0), 1));
    }

    [Fact]
    public void NewFilesAndChangedSettingsCannotLoseSharedMatches()
    {
        var current = new UnitScore("x", "strict=true", "source", Terminal.Completed, new(1, 1, 0, 0, 0),
            [new(1, 2, "x : number", false), new(3, 4, "x : number", true)]);
        var before = current with { Records = [new(1, 2, "x : number", true), new(3, 4, "x : number", false)] };
        var changes = new CoverageChanges();
        changes.Compare(before with { State = Terminal.Timeout }, current);
        changes.Compare(before with { Configuration = "strict=false" }, current);
        changes.Compare(before with { Records = [new(1, 2, "x : string", true), new(5, 6, "x : number", true)] }, current);
        Assert.Equal((1, 1, 0), (changes.NewlyCompared, changes.Reconfigured, changes.Shared));
        changes.Compare(before, current);
        Assert.Equal((2, 1, 1), (changes.Shared, changes.Losses, changes.Gains));
    }

    [Fact]
    public void AlternateOptionsStayOutsideTheSelectedScore()
    {
        var unit = Unit("arrayIterationLibES5TargetDifferent");
        var path = unit.BaselinePath[..^".symbols".Length];
        unit = unit with { BaselinePath = path + "(nolib=false,target=es2015).symbols" };
        var alternative = path + "(nolib=true,target=es2015).symbols";
        Assert.NotEqual(unit.Configuration, unit.KeyFor(alternative));
        Assert.True(ComparisonLedger.ExpectationsDiffer("ERRORS", unit, alternative));
        Assert.Contains("nolib=false", unit.Configuration);
    }

    [Fact]
    public void FlowReportStatesItsLimit()
    {
        var report = new FlowBaselineComparison().Report(new([], new Dictionary<string, int>(), 0), 0);
        Assert.Contains("Recomputed decisions from binder facts", report);
        Assert.Contains("No graph baseline or enforcement check", report);
    }
}
