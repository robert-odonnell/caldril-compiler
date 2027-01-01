using System.Globalization;
using System.Text;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

// Runs one upstream test case through the parser, the adapter, the binder and the ported
// checker, with the lib files upstream's baseline was produced with, and compares the
// program's diagnostics for the test file (bind and check diagnostics, after the comment
// directives, and the checker's global diagnostics) with the .errors.txt baseline. A baseline
// diagnostic is:
//   - matched: a diagnostic of ours with its code, position (line and column) and message,
//     chain included;
//   - mismatched: one of ours with its code and position whose message differs (in its first
//     line, or only in its chain: the relater's elaboration), or with its code and message at
//     another position;
//   - missing: none of ours has its code at its position;
//   - not attempted: pinned parser evidence, a library file, or no validated match for its code.
// A diagnostic of ours that pairs with no baseline diagnostic is extra. Every count is kept
// by code; a case that cannot be run is skipped with the reason. Nothing is hidden.
internal sealed class ErrorBaselineComparison
{
    private static readonly int ExamplesPerCategory = int.TryParse(Environment.GetEnvironmentVariable("RILL_TS_ERRORS_EXAMPLES"), out var examples) ? examples : 4;

    private const int CaseStackSize = 256 * 1024 * 1024;
    // A timeout fails the suite. The limit decides what is
    // measured: by default it is the hang backstop, which no case reaches on a loaded machine.
    // A shorter one (RILL_TS_ERRORS_TIMEOUT, in seconds) is for exploring a slow checker by hand.
    private static readonly TimeSpan CaseTimeout = int.TryParse(Environment.GetEnvironmentVariable("RILL_TS_ERRORS_TIMEOUT"), out var seconds) ? TimeSpan.FromSeconds(seconds) : HangBackstop.Limit;

    internal ComparisonHooks? Hooks { get; init; }
    private Counts Totals => new(Matched, MismatchedTotal, Missing, Extra, NotAttemptedTotal);

    private static readonly int[] FlowSeamCodes = [2454, 7027, 7029, 17009];

    public readonly ComparisonLedger Ledger = new();
    private Terminal state = Terminal.Completed;
    private readonly List<Observation> observations = [];

    public int Cases;
    public int Compared;
    public int CasesWithBaselineErrors;
    public int CasesFullyMatched => Ledger.Units.Count(u => u.ExpectedEqual);
    public int BaselineDiagnostics;
    public int Matched;
    public int RelatedMatched;
    public int RelatedCompared;
    public readonly SortedDictionary<string, int> Skipped = new(StringComparer.Ordinal);
    public readonly SortedDictionary<string, int> Mismatched = new(StringComparer.Ordinal);
    public readonly SortedDictionary<string, int> NotAttempted = new(StringComparer.Ordinal);
    public readonly SortedDictionary<int, int[]> ByCode = [];
    public readonly Dictionary<string, List<string>> Examples = new(StringComparer.Ordinal);
    public readonly Dictionary<string, int> DisagreementsByCase = new(StringComparer.Ordinal);
    private readonly List<(double Seconds, string Path)> slowest = [];
    public volatile Checker? ActiveChecker;

    // ByCode columns.
    private const int CodeMatched = 0, CodeMismatched = 1, CodeMissing = 2, CodeExtra = 3, CodeNotAttempted = 4;

    public int MismatchedTotal => Mismatched.Values.Sum();

    public int Missing => ByCode.Values.Sum(static counts => counts[CodeMissing]);

    public int Extra => ByCode.Values.Sum(static counts => counts[CodeExtra]);

    public int NotAttemptedTotal => NotAttempted.Values.Sum();

    // Every diagnostic either side has that the comparison attempts.
    public int Attempted => Matched + MismatchedTotal + Missing + Extra;

    public bool HasFailures => Ledger.HasFailures;

    public void Run(UpstreamCorpus.Case upstreamCase)
    {
        Cases++;
        var result = new ErrorBaselineComparison { Hooks = Hooks };
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                result.RunCase(ErrorBaselineCase.From(upstreamCase));
            }
            catch (Exception error)
            {
                failure = error;
            }
        }, CaseStackSize) { IsBackground = true };
        var watch = System.Diagnostics.Stopwatch.StartNew();
        thread.Start();
        var finished = thread.Join(Hooks?.Timeout ?? CaseTimeout);
        slowest.Add((watch.Elapsed.TotalSeconds, upstreamCase.RelativePath));
        slowest.Sort(static (a, b) => b.Seconds.CompareTo(a.Seconds));
        if (slowest.Count > 10)
            slowest.RemoveAt(slowest.Count - 1);
        if (!finished)
        {
            Hooks?.OnTimeout?.Invoke();
            result.ActiveChecker?.RequestCancellation();
            thread.Join(TimeSpan.FromSeconds(5));
            // The cancelled check's stack shows where it was.
            var where = failure?.StackTrace?.Split('\n').Select(static line => line.Trim()).Where(static line => line.Contains("Checking.Checker", StringComparison.Ordinal)).Take(12);
            Ledger.Record(upstreamCase, Terminal.Timeout);
            Skip("timeout (checker did not finish in " + CaseTimeout.TotalSeconds + " s)", upstreamCase.RelativePath, where is null ? null : string.Join(" <- ", where));
            return;
        }
        if (failure is not null)
        {
            Ledger.Record(upstreamCase, Terminal.Exception);
            Skip("harness failure: " + failure.GetType().Name, upstreamCase.RelativePath, failure.Message + " " + failure.StackTrace?.Split('\n').FirstOrDefault()?.Trim());
            return;
        }
        Ledger.Record(upstreamCase, result.state, result.Totals, result.observations);
        Merge(result);
    }

    private void RunCase(ErrorBaselineCase testCase)
    {
        var upstreamCase = testCase.Case;
        var parseDiagnostics = new DiagnosticBag(errorLimit: 1000);
        var tree = SyntaxParser.Parse(new SourceId(1), upstreamCase.Content, parseDiagnostics);
        if (tree is null || parseDiagnostics.HasErrors)
        {
            state = Terminal.Refused;
            Skip("parse error in our grammar", upstreamCase.RelativePath, parseDiagnostics.Freeze().Items.FirstOrDefault()?.Message);
            return;
        }
        SourceFile file;
        try
        {
            file = AstBuilder.Build(upstreamCase.UnitName, upstreamCase.Content, tree);
        }
        catch (UnsupportedSyntaxException unsupported)
        {
            state = Terminal.Refused;
            var detail = unsupported.Detail ?? "";
            Skip(detail.StartsWith("out of profile", StringComparison.Ordinal) || detail.StartsWith("deferred", StringComparison.Ordinal)
                ? detail
                : "adapter does not build " + unsupported.Rule, upstreamCase.RelativePath, unsupported.Message);
            return;
        }
        Caldril.TypeScript.Frontend.Binding.Binder.BindSourceFile(file);
        var baseline = testCase.Read();
        var libs = testCase.Flag("nolib") == true ? [] : UpstreamLibs.Load(testCase.Value("target"), testCase.Libs);
        var options = new CompilerOptions
        {
            Strict = testCase.Flag("strict"),
            StrictNullChecks = testCase.Flag("strictnullchecks"),
            StrictFunctionTypes = testCase.Flag("strictfunctiontypes"),
            StrictBindCallApply = testCase.Flag("strictbindcallapply"),
            StrictPropertyInitialization = testCase.Flag("strictpropertyinitialization"),
            NoImplicitAny = testCase.Flag("noimplicitany"),
            NoImplicitThis = testCase.Flag("noimplicitthis"),
            UseUnknownInCatchVariables = testCase.Flag("useunknownincatchvariables"),
            ExactOptionalPropertyTypes = testCase.Flag("exactoptionalpropertytypes") == true,
            NoUncheckedIndexedAccess = testCase.Flag("nouncheckedindexedaccess") == true,
            NoPropertyAccessFromIndexSignature = testCase.Flag("nopropertyaccessfromindexsignature") == true,
            NoImplicitReturns = testCase.Flag("noimplicitreturns"),
            NoImplicitOverride = testCase.Flag("noimplicitoverride"),
            NoFallthroughCasesInSwitch = testCase.Flag("nofallthroughcasesinswitch"),
            AllowUnreachableCode = testCase.Flag("allowunreachablecode"),
            AllowUnusedLabels = testCase.Flag("allowunusedlabels"),
            NoUnusedLocals = testCase.Flag("nounusedlocals"),
            NoUnusedParameters = testCase.Flag("nounusedparameters"),
            AlwaysStrict = testCase.Flag("alwaysstrict"),
            Target = testCase.Value("target"),
            NoLib = testCase.Flag("nolib") == true,
        };
        var files = libs.Where(static lib => lib.File is not null).Select(static lib => lib.File!).Append(file).ToList();
        var checker = new Checker(files, options);
        ActiveChecker = checker;
        Hooks?.Check?.Invoke();
        var ours = ProgramDiagnostics.SortAndDeduplicateDiagnostics([.. ProgramDiagnostics.GetSemanticDiagnostics(checker, file), .. checker.GetGlobalDiagnostics()]);
        Compared++;
        if (baseline.Count > 0)
            CasesWithBaselineErrors++;
        BaselineDiagnostics += baseline.Count;
        Compare(upstreamCase, baseline, ours);
    }

    private sealed record Ours(CheckerDiagnostic Diagnostic, int Line, int Column, string Text)
    {
        public bool Used;
    }

    internal void Compare(UpstreamCorpus.Case testCase, List<ErrorBaselineCase.Entry> baseline, List<CheckerDiagnostic> diagnostics)
    {
        var ours = diagnostics.Select(d =>
        {
            if (d.File is null)
                return new Ours(d, 0, 0, d.Flatten());
            var (line, character) = ErrorRanges.GetLineAndCharacterOfPosition(d.File, d.Pos);
            return new Ours(d, line + 1, character + 1, d.Flatten());
        }).ToList();
        // Passes reserve exact matches first. Save observations in baseline
        // order, even when a later duplicate matched in an earlier pass.
        var pairs = new Dictionary<ErrorBaselineCase.Entry, Observation>(ReferenceEqualityComparer.Instance);
        void Observe(ErrorBaselineCase.Entry entry, Ours actual, bool match) =>
            pairs[entry] = new(actual.Diagnostic.Pos, actual.Diagnostic.End,
                $"{entry.File}({entry.Line},{entry.Column}): {entry.Category} TS{entry.Code}: {entry.Text}", match, actual.Text);

        var evidence = ParserEvidence.For(testCase);
        var pending = new List<ErrorBaselineCase.Entry>();
        foreach (var entry in baseline)
        {
            if (entry.File is not null && entry.File != testCase.UnitName)
            {
                NotAttemptedOne(entry, "in a lib file (the port checks the test file only)", testCase);
                continue;
            }
            var exact = ours.FirstOrDefault(o => !o.Used && IsAt(o, entry) && o.Diagnostic.Code == entry.Code && o.Text == entry.Text);
            if (exact is not null)
            {
                Observe(entry, exact, true);
                exact.Used = true;
                Matched++;
                Count(entry.Code, CodeMatched);
                CompareRelated(entry, exact.Diagnostic);
                continue;
            }
            pending.Add(entry);
        }
        foreach (var entry in pending)
        {
            var samePlace = ours.FirstOrDefault(o => !o.Used && IsAt(o, entry) && o.Diagnostic.Code == entry.Code);
            if (samePlace is not null)
            {
                Observe(entry, samePlace, false);
                samePlace.Used = true;
                var head = samePlace.Diagnostic.Message == entry.Head;
                Mismatch(entry, head ? "message chain differs (elaboration)" : "message differs", testCase,
                    $"baseline `{entry.Text.Replace("\n", " / ", StringComparison.Ordinal)}` ours `{samePlace.Text.Replace("\n", " / ", StringComparison.Ordinal)}`");
                continue;
            }
            var sameMessage = ours.FirstOrDefault(o => !o.Used && o.Diagnostic.Code == entry.Code && o.Diagnostic.Message == entry.Head && (o.Diagnostic.File is null) == (entry.File is null));
            if (sameMessage is not null)
            {
                Observe(entry, sameMessage, false);
                sameMessage.Used = true;
                Mismatch(entry, "position differs", testCase, $"baseline ({entry.Line},{entry.Column}) ours ({sameMessage.Line},{sameMessage.Column}) `{entry.Head}`");
                continue;
            }
            if (entry.File == testCase.UnitName && ParserEvidence.Matches(evidence, entry.Code, entry.Line, entry.Column))
            {
                NotAttemptedOne(entry, "pinned parser at this location", testCase);
                continue;
            }
            // Resolve against exact primary matches across the completed sample,
            // independent of file order. Never infer coverage from a message constant.
            pendingMissing.Add((testCase, entry));
            Count(entry.Code, CodeMissing);
        }
        foreach (var entry in baseline)
        {
            if (pairs.TryGetValue(entry, out var observation))
                observations.Add(observation);
        }
        foreach (var extra in ours.Where(static o => !o.Used))
        {
            Count(extra.Diagnostic.Code, CodeExtra);
            Disagreement(testCase);
            AddExample($"extra TS{extra.Diagnostic.Code}", $"{testCase.RelativePath}({extra.Line},{extra.Column}): {extra.Text.Replace("\n", " / ", StringComparison.Ordinal)}");
        }
    }

    private readonly List<(UpstreamCorpus.Case Unit, ErrorBaselineCase.Entry Entry)> pendingMissing = [];

    public void Finish()
    {
        var unobserved = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (unit, entry) in pendingMissing)
        {
            if (ByCode[entry.Code][CodeMatched] == 0)
            {
                ByCode[entry.Code][CodeMissing]--;
                NotAttemptedOne(entry, entry.Code is >= 1000 and < 2000
                    ? "TS1xxx with no exact code match (phase unassigned)"
                    : "no exact match for code in completed sample (phase unassigned)", unit);
                unobserved[unit.RelativePath] = unobserved.GetValueOrDefault(unit.RelativePath) + 1;
                continue;
            }
            Disagreement(unit);
            AddExample($"missing TS{entry.Code}", $"{unit.RelativePath}({entry.Line},{entry.Column}): {entry.Text.Replace("\n", " / ", StringComparison.Ordinal)}");
        }
        pendingMissing.Clear();
        for (var i = 0; i < Ledger.Units.Count; i++)
        {
            var unit = Ledger.Units[i];
            if (unobserved.TryGetValue(unit.Path, out var count))
                Ledger.Units[i] = unit with { Counts = unit.Counts with
                {
                    Missing = unit.Counts.Missing - count, Unattempted = unit.Counts.Unattempted + count,
                }};
        }
    }

    private static bool IsAt(Ours ours, ErrorBaselineCase.Entry entry) =>
        entry.File is null ? ours.Diagnostic.File is null : ours.Diagnostic.File is not null && ours.Line == entry.Line && ours.Column == entry.Column;

    // Related information of a matched diagnostic: code, location and message, in order.
    private void CompareRelated(ErrorBaselineCase.Entry entry, CheckerDiagnostic ours)
    {
        var mine = ours.RelatedInformation ?? [];
        if (entry.RelatedInformation.Count == 0 && mine.Count == 0)
            return;
        RelatedCompared++;
        if (entry.RelatedInformation.Count != mine.Count)
            return;
        for (var i = 0; i < mine.Count; i++)
        {
            var theirs = entry.RelatedInformation[i];
            var related = mine[i];
            if (related.Code != theirs.Code || related.Flatten() != theirs.Message)
                return;
            if (related.File?.FileName != theirs.File)
                return;
            if (related.File is not null && theirs.Line > 0)
            {
                var (line, character) = ErrorRanges.GetLineAndCharacterOfPosition(related.File, related.Pos);
                if (line + 1 != theirs.Line || character + 1 != theirs.Column)
                    return;
            }
        }
        RelatedMatched++;
    }

    private void Count(int code, int column)
    {
        if (!ByCode.TryGetValue(code, out var counts))
            ByCode[code] = counts = new int[5];
        counts[column]++;
    }

    private void Disagreement(UpstreamCorpus.Case testCase) => DisagreementsByCase[testCase.RelativePath] = DisagreementsByCase.GetValueOrDefault(testCase.RelativePath) + 1;

    private void Mismatch(ErrorBaselineCase.Entry entry, string category, UpstreamCorpus.Case testCase, string detail)
    {
        Mismatched[category] = Mismatched.GetValueOrDefault(category) + 1;
        Count(entry.Code, CodeMismatched);
        Disagreement(testCase);
        AddExample($"mismatch {category} TS{entry.Code}", $"{testCase.RelativePath}({entry.Line},{entry.Column}): {detail}");
    }

    private void NotAttemptedOne(ErrorBaselineCase.Entry entry, string reason, UpstreamCorpus.Case testCase)
    {
        NotAttempted[reason] = NotAttempted.GetValueOrDefault(reason) + 1;
        Count(entry.Code, CodeNotAttempted);
        AddExample($"not attempted {reason}", $"{testCase.RelativePath}({entry.Line},{entry.Column}): TS{entry.Code} {entry.Head}");
    }

    private void Merge(ErrorBaselineComparison other)
    {
        pendingMissing.AddRange(other.pendingMissing);
        Compared += other.Compared;
        CasesWithBaselineErrors += other.CasesWithBaselineErrors;
        BaselineDiagnostics += other.BaselineDiagnostics;
        Matched += other.Matched;
        RelatedMatched += other.RelatedMatched;
        RelatedCompared += other.RelatedCompared;
        foreach (var (target, source) in new[] { (Mismatched, other.Mismatched), (NotAttempted, other.NotAttempted), (Skipped, other.Skipped) })
        {
            foreach (var (key, count) in source)
                target[key] = target.GetValueOrDefault(key) + count;
        }
        foreach (var (code, counts) in other.ByCode)
        {
            if (!ByCode.TryGetValue(code, out var mine))
                ByCode[code] = mine = new int[5];
            for (var i = 0; i < counts.Length; i++)
                mine[i] += counts[i];
        }
        foreach (var (key, count) in other.DisagreementsByCase)
            DisagreementsByCase[key] = DisagreementsByCase.GetValueOrDefault(key) + count;
        foreach (var (key, list) in other.Examples)
        {
            foreach (var example in list)
                AddExample(key, example);
        }
    }

    private void Skip(string category, string path, string? detail)
    {
        Skipped[category] = Skipped.GetValueOrDefault(category) + 1;
        AddExample("skip " + category, $"{path}: {detail}");
    }

    private void AddExample(string category, string example)
    {
        if (!Examples.TryGetValue(category, out var list))
            Examples[category] = list = [];
        if (list.Count < ExamplesPerCategory)
            list.Add(example);
    }

    public string Report(UpstreamCorpus.Selection selection, int sampleSize, TimeSpan elapsed)
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Checker port: upstream {UpstreamCorpus.Revision[..7]} .errors.txt baselines");
        text.AppendLine(CultureInfo.InvariantCulture, $"Candidates: {selection.Candidates} test files; eligible by the selection rule: {selection.Eligible.Count}; sample: {sampleSize}; time: {elapsed.TotalSeconds:F0} s");
        text.AppendLine(CultureInfo.InvariantCulture, $"Cases run: {Cases}; compared: {Compared} ({CasesWithBaselineErrors} with baseline diagnostics); skipped: {Skipped.Values.Sum()}");
        Ledger.Summarize(text);
        foreach (var (reason, count) in Skipped.OrderByDescending(static pair => pair.Value))
            text.AppendLine(CultureInfo.InvariantCulture, $"  skipped: {count,6}  {reason}");
        if (pendingMissing.Count > 0)
            text.AppendLine("Interim counts. Unpaired diagnostics await sample-wide code validation.");
        text.AppendLine(CultureInfo.InvariantCulture, $"Baseline diagnostics in compared cases: {BaselineDiagnostics}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Attempted (matched + mismatched + missing + extra): {Attempted}");
        text.AppendLine(CultureInfo.InvariantCulture, $"  matched:       {Matched,7}{Percent(Matched, Attempted)} of attempted");
        text.AppendLine(CultureInfo.InvariantCulture, $"  mismatched:    {MismatchedTotal,7}");
        foreach (var (reason, count) in Mismatched.OrderByDescending(static pair => pair.Value))
            text.AppendLine(CultureInfo.InvariantCulture, $"      {count,7}  {reason}");
        text.AppendLine(CultureInfo.InvariantCulture, $"  missing:       {Missing,7}  (code observed by exact primary match elsewhere in the completed sample)");
        var waitingOnFlow = ByCode.Where(static pair => FlowSeamCodes.Contains(pair.Key)).Sum(static pair => pair.Value[CodeMissing]);
        text.AppendLine(CultureInfo.InvariantCulture, $"        {waitingOnFlow,7}  of them of codes reported only through the flow seams (TS{string.Join(", TS", FlowSeamCodes.Order())})");
        text.AppendLine(CultureInfo.InvariantCulture, $"  extra:         {Extra,7}  (ours, with no baseline diagnostic)");
        text.AppendLine(CultureInfo.InvariantCulture, $"  not attempted: {NotAttemptedTotal,7}");
        foreach (var (reason, count) in NotAttempted.OrderByDescending(static pair => pair.Value))
            text.AppendLine(CultureInfo.InvariantCulture, $"      {count,7}  {reason}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Secondary score, related information of matched diagnostics: {RelatedMatched} of {RelatedCompared} agree");
        text.AppendLine(CultureInfo.InvariantCulture, $"Observed codes (at least one exact primary match): {ByCode.Values.Count(c => c[CodeMatched] > 0)}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Symmetric primary equality including empty: {Ledger.Units.Count(u => u.ExpectedEqual && u.Counts.Extra == 0)}");
        text.AppendLine("By code (matched / mismatched / missing / extra / not attempted), most disagreements first:");
        foreach (var (code, counts) in ByCode.OrderByDescending(static pair => pair.Value[CodeMismatched] + pair.Value[CodeMissing] + pair.Value[CodeExtra]).ThenByDescending(static pair => pair.Value[CodeNotAttempted]).Take(60))
            text.AppendLine(CultureInfo.InvariantCulture, $"  TS{code,-6} {counts[CodeMatched],6} {counts[CodeMismatched],6} {counts[CodeMissing],6} {counts[CodeExtra],6} {counts[CodeNotAttempted],6}");
        text.AppendLine("Codes not attempted, most frequent first:");
        foreach (var (code, counts) in ByCode.Where(static pair => pair.Value[CodeNotAttempted] > 0).OrderByDescending(static pair => pair.Value[CodeNotAttempted]).Take(40))
            text.AppendLine(CultureInfo.InvariantCulture, $"  TS{code,-6} {counts[CodeNotAttempted],6}");
        text.AppendLine("Cases with the most disagreements:");
        foreach (var (path, count) in DisagreementsByCase.OrderByDescending(static pair => pair.Value).ThenBy(static pair => pair.Key, StringComparer.Ordinal).Take(15))
            text.AppendLine(CultureInfo.InvariantCulture, $"  {count,6}  {path}");
        text.AppendLine("Slowest cases:");
        foreach (var (time, path) in slowest)
            text.AppendLine(CultureInfo.InvariantCulture, $"  {time,6:F1} s  {path}");
        text.AppendLine("Examples:");
        foreach (var (category, list) in Examples.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            text.AppendLine("  " + category);
            foreach (var example in list)
                text.AppendLine("    " + example);
        }
        return text.ToString();
    }

    private static string Percent(int part, int whole) => whole == 0 ? "" : string.Create(CultureInfo.InvariantCulture, $" ({100.0 * part / whole:F1}%)");
}
