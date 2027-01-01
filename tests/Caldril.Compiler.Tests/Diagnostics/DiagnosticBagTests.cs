using Caldril.Core;
using Caldril.Diagnostics;

namespace Caldril.Compiler.Tests.Diagnostics;

public sealed class DiagnosticBagTests
{

    // spec: CMP-SOURCE-006(4)
    [Fact]
    public void RefusalKindsAreOnlyValidOnErrors()
    {
        var error = Diagnostic.Error(DiagnosticCode.HirLoweringError, SourceSpan.None, "Refused.");
        Assert.Equal(DiagnosticRefusal.None, error.Refusal);
        var refusal = error with { Refusal = DiagnosticRefusal.NotBuiltYet };
        Assert.Throws<ArgumentException>(() => refusal with { Severity = DiagnosticSeverity.Warning });
        Assert.Throws<ArgumentException>(() =>
            error with { Severity = DiagnosticSeverity.Note, Refusal = DiagnosticRefusal.OutOfProfile });
    }

    // spec: CMP-SOURCE-006(3)
    [Fact]
    public void AFixedDiagnosticRejectsEmptyAndOverlappingEdits()
    {
        var span = new SourceSpan(new SourceId(1), 5, 5);
        var first = new DiagnosticEdit(span, "a");
        var overlap = new DiagnosticEdit(span with { Start = 8 }, "b");
        Assert.Throws<ArgumentException>(() => new DiagnosticFix("Empty", []));
        Assert.Throws<ArgumentException>(() => new DiagnosticFix("Default", default));
        Assert.Throws<ArgumentException>(() => new DiagnosticFix("Overlapping", [overlap, first]));
        Assert.Throws<ArgumentException>(() => new DiagnosticFix("Overlapping insertion",
            [first, new(span with { Start = 8, Length = 0 }, "b")]));

        var adjacent = new DiagnosticEdit(span with { Start = 10 }, "c");
        var otherSource = new DiagnosticEdit(span with { Source = new SourceId(2) }, "d");
        var fix = new DiagnosticFix("Apply together", [otherSource, adjacent, first]);
        Assert.Equal([otherSource, adjacent, first], fix.Edits);
        Assert.Throws<ArgumentException>(() => fix with { Edits = [overlap, first] });
        Assert.Throws<ArgumentException>(() => fix with { Edits = [] });
    }

    // spec: CMP-SOURCE-006(1)
    [Fact]
    public void ANewDiagnosticHasAnEmptyFixList()
    {
        var diagnostic = new Diagnostic(DiagnosticCode.TypeCheckError, DiagnosticSeverity.Error, SourceSpan.None, "Error", []);
        Assert.False(diagnostic.Fixes.IsDefault);
        Assert.Empty(diagnostic.Fixes);
    }

    // spec: CMP-SOURCE-007(1)
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void ErrorBudgetsMustBePositive(int limit)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new DiagnosticBag(errorLimit: limit));
        var valid = new DiagnosticBag(errorLimit: 1);
        Assert.False(valid.HasErrors);
    }

    // spec: CMP-SOURCE-007(2), CMP-SOURCE-007(3)
    [Fact]
    public void FoundationRuleWarningsDoNotConsumeTheErrorBudget()
    {
        var bag = new DiagnosticBag(errorLimit: 1);
        var warning = new Diagnostic(
            DiagnosticCode.IndexFallbackWarning,
            DiagnosticSeverity.Warning,
            SourceSpan.None,
            "warning",
            []);

        Assert.True(bag.Report(warning));
        Assert.True(bag.Report(Diagnostic.Error(DiagnosticCode.TypeCheckError, SourceSpan.None, "first error")));
        Assert.False(bag.Report(Diagnostic.Error(DiagnosticCode.TypeCheckError, SourceSpan.None, "suppressed")));
        Assert.False(bag.Report(Diagnostic.Error(DiagnosticCode.HirLoweringError, SourceSpan.None, "also suppressed")));

        var snapshot = bag.Freeze();

        Assert.Equal(1, snapshot.ErrorCount);
        Assert.True(snapshot.HasErrors);
        Assert.True(snapshot.IsTruncated);
        Assert.Equal(3, snapshot.Items.Length);
        Assert.Equal(DiagnosticSeverity.Warning, snapshot.Items[0].Severity);
        Assert.Equal(DiagnosticCode.TooManyErrors, snapshot.Items[^1].Code);
    }

    // spec: CMP-SOURCE-007(3)
    [Fact]
    public void FoundationRuleTruncationStillRecordsWarningsAndNotes()
    {
        var bag = new DiagnosticBag(errorLimit: 1);

        Assert.True(bag.Report(Diagnostic.Error(DiagnosticCode.TypeCheckError, SourceSpan.None, "first error")));
        Assert.False(bag.Report(Diagnostic.Error(DiagnosticCode.TypeCheckError, SourceSpan.None, "suppressed")));
        Assert.True(bag.IsTruncated);

        Assert.True(bag.Report(new Diagnostic(
            DiagnosticCode.IndexFallbackWarning,
            DiagnosticSeverity.Warning,
            SourceSpan.None,
            "late warning",
            [])));
        Assert.True(bag.Report(new Diagnostic(
            DiagnosticCode.IndexFallbackWarning,
            DiagnosticSeverity.Note,
            SourceSpan.None,
            "late note",
            [])));

        var snapshot = bag.Freeze();

        Assert.Equal(1, snapshot.ErrorCount);
        Assert.True(snapshot.IsTruncated);
        Assert.Equal(
            [
                DiagnosticSeverity.Error,
                DiagnosticSeverity.Error,
                DiagnosticSeverity.Warning,
                DiagnosticSeverity.Note
            ],
            snapshot.Items.Select(static item => item.Severity));
        Assert.Equal(
            ["first error", "late warning", "late note"],
            snapshot.Items
                .Where(static item => item.Code != DiagnosticCode.TooManyErrors)
                .Select(static item => item.Message));
    }

    // spec: CMP-SOURCE-007(4)
    [Fact]
    public void FoundationRuleTheErrorBudgetIsPerBagAndNotGlobal()
    {
        var first = new DiagnosticBag(errorLimit: 1);
        var second = new DiagnosticBag(errorLimit: 1);

        Assert.True(first.Report(Diagnostic.Error(DiagnosticCode.TypeCheckError, SourceSpan.None, "first")));
        Assert.False(first.Report(Diagnostic.Error(DiagnosticCode.TypeCheckError, SourceSpan.None, "over")));

        Assert.True(second.Report(Diagnostic.Error(DiagnosticCode.HirLoweringError, SourceSpan.None, "second")));
        Assert.False(second.IsTruncated);

        var firstSnapshot = first.Freeze();
        var secondSnapshot = second.Freeze();
        var combined = DiagnosticSnapshot.Combine([firstSnapshot, secondSnapshot]);

        Assert.True(firstSnapshot.IsTruncated);
        Assert.False(secondSnapshot.IsTruncated);
        Assert.Equal(2, combined.ErrorCount);
        Assert.DoesNotContain(
            secondSnapshot.Items,
            static item => item.Code == DiagnosticCode.TooManyErrors);
    }

    // spec: CMP-SOURCE-006(1), CMP-SOURCE-006(2)
    [Fact]
    public void FoundationRuleSeveritiesAreOrderedAndOnlyErrorsAreCounted()
    {
        Assert.True(DiagnosticSeverity.Note < DiagnosticSeverity.Warning);
        Assert.True(DiagnosticSeverity.Warning < DiagnosticSeverity.Error);

        var bag = new DiagnosticBag(errorLimit: 4);
        bag.Report(new Diagnostic(
            DiagnosticCode.IndexFallbackWarning,
            DiagnosticSeverity.Note,
            SourceSpan.None,
            "note",
            []));
        bag.Report(new Diagnostic(
            DiagnosticCode.IndexFallbackWarning,
            DiagnosticSeverity.Warning,
            SourceSpan.None,
            "warning",
            []));

        var advisory = bag.Freeze();

        Assert.Equal(2, advisory.Items.Length);
        Assert.Equal(0, advisory.ErrorCount);
        Assert.False(advisory.HasErrors);

        bag.Report(Diagnostic.Error(DiagnosticCode.TypeCheckError, SourceSpan.None, "error"));

        var failing = bag.Freeze();

        Assert.Equal(3, failing.Items.Length);
        Assert.Equal(1, failing.ErrorCount);
        Assert.True(failing.HasErrors);
    }

    // spec: CMP-SOURCE-008(1)
    [Fact]
    public void FoundationRuleCombinedDiagnosticsPreserveOrderAndCounts()
    {
        var first = new DiagnosticSnapshot(
            [Diagnostic.Error(DiagnosticCode.InputReadFailed, SourceSpan.None, "missing")],
            ErrorCount: 1,
            IsTruncated: false);
        var second = new DiagnosticSnapshot(
            [new Diagnostic(DiagnosticCode.IndexFallbackWarning, DiagnosticSeverity.Note, SourceSpan.None, "note", [])],
            ErrorCount: 0,
            IsTruncated: true);

        var combined = DiagnosticSnapshot.Combine([first, second]);

        Assert.Equal(2, combined.Items.Length);
        Assert.Equal(DiagnosticCode.InputReadFailed, combined.Items[0].Code);
        Assert.Equal(DiagnosticSeverity.Note, combined.Items[1].Severity);
        Assert.Equal(1, combined.ErrorCount);
        Assert.True(combined.IsTruncated);
    }

    // An optional external code, null unless a frontend sets it with `with`.
    [Fact]
    public void AnExternalCodeDefaultsToNullAndIsSetWithWith()
    {
        var plain = Diagnostic.Error(DiagnosticCode.TypeCheckError, SourceSpan.None, "Type 'number' is not assignable to type 'string'.");
        var warning = new Diagnostic(DiagnosticCode.IndexFallbackWarning, DiagnosticSeverity.Warning, SourceSpan.None, "warning", []);

        var coded = plain with { ExternalCode = "TS2322" };

        Assert.Null(plain.ExternalCode);
        Assert.Null(warning.ExternalCode);
        Assert.Equal("TS2322", coded.ExternalCode);
        Assert.Equal(
            (plain.Code, plain.Severity, plain.Span, plain.Message),
            (coded.Code, coded.Severity, coded.Span, coded.Message));
        Assert.Equal(plain.Notes, coded.Notes);
        Assert.Null((coded with { ExternalCode = null }).ExternalCode);
    }

    // Null, or 1 to 32 ASCII characters: a letter, then letters,
    // digits, '.', '_' or '-'.
    [Theory]
    [InlineData("TS2322")]
    [InlineData("a")]
    [InlineData("CS0103")]
    [InlineData("E.x_1-2")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ012345")]
    public void WellFormedExternalCodesAreAccepted(string code)
    {
        var diagnostic = Diagnostic.Error(DiagnosticCode.TypeCheckError, SourceSpan.None, "message") with { ExternalCode = code };

        Assert.Equal(code, diagnostic.ExternalCode);
    }

    // A malformed code is a compiler defect, refused when the diagnostic is made.
    [Theory]
    [InlineData("")]
    [InlineData("2322")]
    [InlineData("-TS")]
    [InlineData("_TS")]
    [InlineData(".TS")]
    [InlineData("TS 2322")]
    [InlineData("TS2322:")]
    [InlineData("TS2322: ")]
    [InlineData("TS2322\n")]
    [InlineData("TSé")]
    [InlineData("ＴＳ")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456")]
    public void MalformedExternalCodesAreRefused(string code)
    {
        var diagnostic = Diagnostic.Error(DiagnosticCode.TypeCheckError, SourceSpan.None, "message");

        Assert.Throws<ArgumentException>(() => diagnostic with { ExternalCode = code });
    }

    // Equality and hashing include the field; null equals null.
    [Fact]
    public void EqualityAndHashingIncludeTheExternalCode()
    {
        var first = Diagnostic.Error(DiagnosticCode.TypeCheckError, SourceSpan.None, "message");
        var second = Diagnostic.Error(DiagnosticCode.TypeCheckError, SourceSpan.None, "message");
        var firstCoded = first with { ExternalCode = "TS2322" };
        var secondCoded = second with { ExternalCode = "TS2322" };

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.Equal(firstCoded, secondCoded);
        Assert.Equal(firstCoded.GetHashCode(), secondCoded.GetHashCode());
        Assert.NotEqual(first, firstCoded);
        Assert.NotEqual(firstCoded, first with { ExternalCode = "TS2345" });
    }

    // The field is metadata; severity and Code still decide the budget
    // and success.
    [Fact]
    public void AnExternalCodeChangesNeitherTheBudgetNorSuccess()
    {
        var bag = new DiagnosticBag(errorLimit: 1);
        var warning = new Diagnostic(DiagnosticCode.IndexFallbackWarning, DiagnosticSeverity.Warning, SourceSpan.None, "warning", []) with { ExternalCode = "TS6133" };

        Assert.True(bag.Report(warning));
        Assert.False(bag.HasErrors);
        Assert.True(bag.Report(Diagnostic.Error(DiagnosticCode.TypeCheckError, SourceSpan.None, "first") with { ExternalCode = "TS2322" }));
        Assert.False(bag.Report(Diagnostic.Error(DiagnosticCode.TypeCheckError, SourceSpan.None, "over") with { ExternalCode = "TS2322" }));

        var snapshot = bag.Freeze();

        Assert.Equal(1, snapshot.ErrorCount);
        Assert.True(snapshot.IsTruncated);
        Assert.Equal(DiagnosticCode.TooManyErrors, snapshot.Items[^1].Code);
        Assert.Null(snapshot.Items[^1].ExternalCode);
    }

    // The field is outside the positional list, so the constructor
    // and Deconstruct keep their five parameters, for source and binary compatibility.
    [Fact]
    public void TheDiagnosticsPositionalShapeIsUnchanged()
    {
        var constructor = Assert.Single(typeof(Diagnostic).GetConstructors());
        var deconstruct = Assert.Single(typeof(Diagnostic).GetMethods(), static method => method.Name == "Deconstruct");
        var externalCode = typeof(Diagnostic).GetProperty(nameof(Diagnostic.ExternalCode))!;

        Assert.Equal(
            [
                (typeof(DiagnosticCode), "Code"),
                (typeof(DiagnosticSeverity), "Severity"),
                (typeof(SourceSpan), "Span"),
                (typeof(string), "Message"),
                (typeof(System.Collections.Immutable.ImmutableArray<DiagnosticNote>), "Notes")
            ],
            constructor.GetParameters().Select(static parameter => (parameter.ParameterType, parameter.Name!)));
        Assert.Equal(
            ["Code", "Severity", "Span", "Message", "Notes"],
            deconstruct.GetParameters().Select(static parameter => parameter.Name!));
        Assert.Contains(
            typeof(System.Runtime.CompilerServices.IsExternalInit),
            externalCode.SetMethod!.ReturnParameter.GetRequiredCustomModifiers());
    }

    // No old project sets the field. Only the new TypeScript frontend
    // gives a diagnostic an external code; elsewhere one is only carried from a diagnostic into
    // its published form (`ExternalCode = d.ExternalCode`).
    [Fact]
    public void OnlyTheTypeScriptFrontendSetsAnExternalCode()
    {
        var root = RepositoryRoot();
        var origins = new List<string>();
        var frontendSetsOne = false;
        foreach (var path in Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
            if (relative.Contains("/obj/", StringComparison.Ordinal) || relative.Contains("/bin/", StringComparison.Ordinal))
                continue;
            var code = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(path), @"//[^\n]*|/\*[\s\S]*?\*/", string.Empty);
            foreach (System.Text.RegularExpressions.Match assignment in
                     System.Text.RegularExpressions.Regex.Matches(code, @"\bExternalCode\s*=(?![=>])\s*([^;,}\r\n]*)"))
            {
                if (relative.StartsWith("src/csharp/Caldril.TypeScript.Frontend/", StringComparison.Ordinal))
                    frontendSetsOne = true;
                else if (!System.Text.RegularExpressions.Regex.IsMatch(assignment.Groups[1].Value.Trim(), @"^\w+\.ExternalCode$"))
                    origins.Add($"{relative}: {assignment.Value.Trim()}");
            }
        }

        Assert.True(frontendSetsOne, "no external code is set under Caldril.TypeScript.Frontend; the guard is searching the wrong tree");
        Assert.Empty(origins);
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "src", "csharp", "Caldril.TypeScript.Frontend")))
                return directory.FullName;
        }

        throw new DirectoryNotFoundException("compiler root with src/csharp/Caldril.TypeScript.Frontend not found");
    }
}
