using System.Globalization;
using System.Text;
using Caldril.TypeScript.Frontend.Tests.Checking;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using Caldril.TypeScript.Frontend.Syntax;

namespace Caldril.TypeScript.Frontend.Tests.Binding;

// Runs one upstream test case through the RDPG parser, the AST adapter, the ported binder
// and the lexical name resolver, and compares every identifier line it can determine with
// the upstream .symbols baseline line at the same position. Lines that need the checker
// are counted, not compared. Every mismatch is counted under a category, with examples.
internal sealed class BinderBaselineComparison
{
    private static readonly int ExamplesPerCategory = int.TryParse(Environment.GetEnvironmentVariable("RILL_TS_BINDER_EXAMPLES"), out var examples) ? examples : 4;

    public int Cases;
    public int Compared;
    public int BaselineLines;
    public int MatchedDeclarations;
    public int MatchedReferences;
    public readonly SortedDictionary<string, int> Skipped = new(StringComparer.Ordinal);
    public readonly SortedDictionary<string, int> Mismatched = new(StringComparer.Ordinal);
    public readonly SortedDictionary<string, int> NotAttempted = new(StringComparer.Ordinal);
    public readonly SortedDictionary<string, int> Extra = new(StringComparer.Ordinal);
    public readonly Dictionary<string, List<string>> Examples = new(StringComparer.Ordinal);

    public int MismatchedTotal => Mismatched.Values.Sum();

    public int NotAttemptedTotal => NotAttempted.Values.Sum();

    public int MatchedTotal => MatchedDeclarations + MatchedReferences;

    public readonly ComparisonLedger Ledger = new();
    private List<Observation> observations = [];
    private Terminal state;
    private Counts Totals => new(MatchedTotal, MismatchedTotal, 0, Extra.Values.Sum(), NotAttemptedTotal);

    public void Run(UpstreamCorpus.Case testCase)
    {
        Cases++;
        state = Terminal.Completed;
        observations = [];
        var before = Totals;
        try
        {
            RunCase(testCase);
        }
        catch (Exception error)
        {
            Skip("harness exception", testCase, error.ToString(), Terminal.Exception);
        }
        Ledger.Record(testCase, state, Totals - before, observations);
    }

    private void RunCase(UpstreamCorpus.Case testCase)
    {
        var diagnostics = new DiagnosticBag(errorLimit: 1000);
        var tree = SyntaxParser.Parse(new SourceId(1), testCase.Content, diagnostics);
        if (tree is null || diagnostics.HasErrors)
        {
            Skip(ParserEvidence.For(testCase).Length > 0
                ? "parse error in our grammar (pinned parser has diagnostics)"
                : "parse error in our grammar (no pinned parser diagnostics)", testCase, diagnostics.Freeze().Items.FirstOrDefault()?.Message);
            return;
        }
        SourceFile file;
        try
        {
            file = AstBuilder.Build(testCase.UnitName, testCase.Content, tree);
        }
        catch (UnsupportedSyntaxException unsupported)
        {
            var detail = unsupported.Detail ?? "";
            Skip(detail.StartsWith("out of profile", StringComparison.Ordinal) || detail.StartsWith("deferred", StringComparison.Ordinal)
                ? detail
                : "adapter does not build " + unsupported.Rule, testCase, unsupported.Message);
            return;
        }
        catch (Exception error)
        {
            Skip("adapter failure: " + error.GetType().Name, testCase, error.Message + " " + error.StackTrace?.Split('\n').FirstOrDefault()?.Trim(), Terminal.Exception);
            return;
        }
        try
        {
            Binder.BindSourceFile(file);
        }
        catch (Exception error)
        {
            Skip("binder failure: " + error.GetType().Name, testCase, error.Message + " " + error.StackTrace?.Split('\n').FirstOrDefault()?.Trim(), Terminal.Exception);
            return;
        }
        var records = SymbolBaseline.Read(testCase.BaselinePath, testCase.UnitName, testCase.Content);
        if (records is null)
        {
            Skip("baseline has no section for the unit", testCase, null, Terminal.Exception);
            return;
        }
        try
        {
            Compare(testCase, file, records);
        }
        catch (Exception error)
        {
            Skip("locator failure: " + error.GetType().Name, testCase, error.Message + " " + error.StackTrace?.Split('\n').FirstOrDefault()?.Trim(), Terminal.Exception);
            return;
        }
    }

    private void Compare(UpstreamCorpus.Case testCase, SourceFile file, List<BaselineRecord> records)
    {
        var tally = new BinderBaselineComparison();
        tally.CompareInto(testCase, file, records);
        observations = tally.observations;
        Merge(tally);
    }

    private void Merge(BinderBaselineComparison other)
    {
        Compared++;
        BaselineLines += other.BaselineLines;
        MatchedDeclarations += other.MatchedDeclarations;
        MatchedReferences += other.MatchedReferences;
        MergeTrials += other.MergeTrials;
        MergeMatches += other.MergeMatches;
        foreach (var (target, source) in new[] { (Mismatched, other.Mismatched), (NotAttempted, other.NotAttempted), (Extra, other.Extra) })
        {
            foreach (var (key, count) in source)
                target[key] = target.GetValueOrDefault(key) + count;
        }
        foreach (var (key, examples) in other.Examples)
        {
            foreach (var example in examples)
                AddExample(key, example);
        }
    }

    private void CompareInto(UpstreamCorpus.Case testCase, SourceFile file, List<BaselineRecord> records)
    {
        BaselineLines += records.Count;
        var locator = new SymbolLocator(file);
        // Construct the checker only for a file with a potential merge.
        var mergedContext = new Lazy<(Caldril.TypeScript.Frontend.Checking.Checker Checker, SymbolLocator Locator)>(() =>
        {
            var options = ErrorBaselineCase.From(testCase);
            var libs = options.Flag("nolib") == true ? [] : UpstreamLibs.Load(options.Value("target"), options.Libs);
            var checker = new Caldril.TypeScript.Frontend.Checking.Checker([.. libs.Select(lib => lib.File).OfType<SourceFile>(), file], new());
            return (checker, new SymbolLocator(file, checker));
        });
        var ours = new Dictionary<(int, string), List<Located>>();
        foreach (var node in SymbolLocator.Preorder(file))
        {
            if (node.Kind is not (Kind.Identifier or Kind.PrivateIdentifier) && !SymbolLocator.IsLiteralDeclarationName(node))
                continue;
            var located = locator.Locate(node);
            if (located.Outcome == LocatorOutcome.NoSymbol)
                continue;
            var start = SkipTrivia(file.SourceText, node.Pos);
            var key = (locator.LineOf(start), file.SourceText[start..node.End]);
            if (!ours.TryGetValue(key, out var list))
                ours[key] = list = [];
            list.Add(located);
        }
        var theirs = records.GroupBy(static record => (record.Line, record.Text)).ToDictionary(static group => group.Key, static group => group.ToList());
        foreach (var (key, baseline) in theirs)
        {
            var candidates = ours.GetValueOrDefault(key) ?? [];
            ours.Remove(key);
            var rendered = candidates.Select(candidate => candidate.Symbol is { } symbol ? locator.Render(symbol, candidate.Node) : null).ToList();
            var pairs = Align(candidates, rendered, baseline, out var unpairedOurs, out var unpairedBaseline);
            foreach (var (index, record) in pairs)
            {
                var candidate = candidates[index];
                var attempted = MatchedTotal + MismatchedTotal;
                Judge(testCase, candidate, rendered[index], record, mergedContext);
                if (MatchedTotal + MismatchedTotal > attempted)
                    observations.Add(new(candidate.Node.Pos, candidate.Node.End, record.Text + " : " + record.Symbol, rendered[index] == record.Symbol, rendered[index]));
            }
            foreach (var record in unpairedBaseline)
            {
                var reason = IsIdentifierText(record.Text) ? "identifier line with no aligned identifier of ours" : "non-identifier expression (needs checker)";
                if (IsIdentifierText(record.Text) && candidates.Count > 0)
                    Mismatch("alignment: more baseline lines than identifiers at the position", testCase, record, null);
                else
                {
                    NotAttemptedLine(reason);
                    AddExample("not attempted " + reason, $"{testCase.RelativePath}:{record.Line} `{record.Text}` {record.Symbol}");
                }
            }
            foreach (var index in unpairedOurs)
                ExtraLine(testCase, candidates[index], rendered[index]);
        }
        foreach (var candidates in ours.Values)
        {
            foreach (var candidate in candidates)
                ExtraLine(testCase, candidate, candidate.Symbol is { } symbol ? locator.Render(symbol, candidate.Node) : null);
        }
    }

    // Pairs our identifiers with the baseline's lines at one (line, text) position. Equal
    // counts pair in order (both are preorder walks). Otherwise equal symbol strings pair
    // first, then the rest in order.
    private static List<(int Index, BaselineRecord Record)> Align(List<Located> candidates, List<string?> rendered, List<BaselineRecord> baseline,
        out List<int> unpairedOurs, out List<BaselineRecord> unpairedBaseline)
    {
        var pairs = new List<(int, BaselineRecord)>();
        unpairedOurs = [];
        unpairedBaseline = [];
        if (candidates.Count == baseline.Count)
        {
            for (var index = 0; index < candidates.Count; index++)
                pairs.Add((index, baseline[index]));
            return pairs;
        }
        var used = new bool[baseline.Count];
        var paired = new bool[candidates.Count];
        for (var index = 0; index < candidates.Count; index++)
        {
            if (rendered[index] is not { } text)
                continue;
            var match = Enumerable.Range(0, baseline.Count).FirstOrDefault(j => !used[j] && baseline[j].Symbol == text, -1);
            if (match >= 0)
            {
                used[match] = paired[index] = true;
                pairs.Add((index, baseline[match]));
            }
        }
        var restOurs = Enumerable.Range(0, candidates.Count).Where(index => !paired[index] && candidates[index].Outcome != LocatorOutcome.Unresolved).ToList();
        var restBaseline = Enumerable.Range(0, baseline.Count).Where(j => !used[j]).ToList();
        var count = Math.Min(restOurs.Count, restBaseline.Count);
        for (var k = 0; k < count; k++)
            pairs.Add((restOurs[k], baseline[restBaseline[k]]));
        unpairedOurs.AddRange(restOurs.Skip(count).Where(index => candidates[index].Symbol is not null));
        unpairedBaseline.AddRange(restBaseline.Skip(count).Select(j => baseline[j]));
        return pairs;
    }

    public int MergeTrials, MergeMatches;

    private void Judge(UpstreamCorpus.Case testCase, Located candidate, string? ours, BaselineRecord record,
        Lazy<(Caldril.TypeScript.Frontend.Checking.Checker Checker, SymbolLocator Locator)> mergedContext)
    {
        switch (candidate.Outcome)
        {
            case LocatorOutcome.NeedsChecker:
                NotAttemptedLine("needs checker: " + candidate.Reason);
                return;
            case LocatorOutcome.Unresolved:
                if (IsGlobalOrUndeclared(record.Symbol))
                    NotAttemptedLine("global from the lib, or undeclared (no lib in the trial)");
                else
                    Mismatch("reference: resolver found nothing, checker found an in-file symbol", testCase, record, null);
                return;
        }
        if (ours is null)
        {
            Mismatch("declaration: binder bound no symbol", testCase, record, null);
            return;
        }
        if (ours == record.Symbol)
        {
            if (candidate.Outcome == LocatorOutcome.Declared)
                MatchedDeclarations++;
            else
                MatchedReferences++;
            return;
        }
        var side = candidate.Outcome == LocatorOutcome.Declared ? "declaration" : "reference";
        if (record.Symbol.Contains("Decl(lib.", StringComparison.Ordinal))
        {
            MergeTrials++;
            var (checker, locator) = mergedContext.Value;
            var symbol = checker.GetSymbolAtLocationOf(candidate.Node);
            var merged = symbol is null ? null : locator.Render(symbol, candidate.Node);
            var category = merged is null ? "no symbol" : merged == record.Symbol ? "exact" : Categorize(merged, record.Symbol);
            if (merged == record.Symbol)
                MergeMatches++;
            Mismatch(side + ": checker with libraries: " + category, testCase, record, ours + " with libraries " + (merged ?? "(none)"));
            return;
        }
        Mismatch(side + ": " + Categorize(ours, record.Symbol), testCase, record, ours);
    }

    internal static string Categorize(string ours, string theirs)
    {
        var (ourName, ourDeclarations) = Split(ours);
        var (theirName, theirDeclarations) = Split(theirs);
        if (ourDeclarations == theirDeclarations && theirDeclarations.Length > 0 &&
            !theirDeclarations.Contains("--", StringComparison.Ordinal) && !theirDeclarations.Contains(" ... and ", StringComparison.Ordinal))
            return "same declarations, display name differs (symbolToString)";
        if (ourName != theirName)
            return "different symbol";
        var ourList = ourDeclarations.Split("), ");
        var theirList = theirDeclarations.Split("), ");
        if (ourList.Length < theirList.Length && ourList.All(theirList.Contains))
            return "fewer declarations than the checker's merged symbol";
        if (ourList.Length > theirList.Length && theirList.All(ourList.Contains))
            return "more declarations than the checker's symbol";
        return "same name, declaration positions differ";
    }

    private static (string Name, string Declarations) Split(string rendered)
    {
        var body = rendered["Symbol(".Length..^1];
        var comma = body.IndexOf(", Decl(", StringComparison.Ordinal);
        return comma < 0 ? (body, "") : (body[..comma], body[(comma + 2)..]);
    }

    private static bool IsGlobalOrUndeclared(string symbol) =>
        symbol.Contains("Decl(lib.", StringComparison.Ordinal) || !symbol.Contains("Decl(", StringComparison.Ordinal);

    private static bool IsIdentifierText(string text) =>
        text.Length > 0 && text is not ("this" or "super") && !char.IsAsciiDigit(text[0]) && text.All(static c => char.IsLetterOrDigit(c) || c is '_' or '$' or '#' or '\\');

    public bool HasFailures => Ledger.HasFailures;

    private void Skip(string category, UpstreamCorpus.Case testCase, string? detail, Terminal result = Terminal.Refused)
    {
        state = result;
        Skipped[category] = Skipped.GetValueOrDefault(category) + 1;
        AddExample("skip " + category, $"{testCase.RelativePath}: {detail}");
    }

    private void Mismatch(string category, UpstreamCorpus.Case testCase, BaselineRecord record, string? ours)
    {
        Mismatched[category] = Mismatched.GetValueOrDefault(category) + 1;
        AddExample("mismatch " + category, $"{testCase.RelativePath}:{record.Line} `{record.Text}` baseline {record.Symbol} ours {ours ?? "(none)"}");
    }

    private void NotAttemptedLine(string category) => NotAttempted[category] = NotAttempted.GetValueOrDefault(category) + 1;

    private void ExtraLine(UpstreamCorpus.Case testCase, Located candidate, string? ours)
    {
        if (candidate.Symbol is null || candidate.Outcome is LocatorOutcome.NeedsChecker or LocatorOutcome.Unresolved)
            return;
        var category = candidate.Outcome == LocatorOutcome.Declared ? "declaration the baseline has no line for" : "reference the baseline has no line for";
        Extra[category] = Extra.GetValueOrDefault(category) + 1;
        AddExample("extra " + category, $"{testCase.RelativePath} `{candidate.Node.Text}` ours {ours}");
    }

    private void AddExample(string category, string example)
    {
        if (!Examples.TryGetValue(category, out var list))
            Examples[category] = list = [];
        if (list.Count < ExamplesPerCategory)
            list.Add(example);
    }

    private static int SkipTrivia(string text, int pos)
    {
        while (pos < text.Length)
        {
            var c = text[pos];
            if (char.IsWhiteSpace(c) || c == '﻿')
            {
                pos++;
            }
            else if (c == '/' && pos + 1 < text.Length && text[pos + 1] == '/')
            {
                while (pos < text.Length && text[pos] != '\n')
                    pos++;
            }
            else if (c == '/' && pos + 1 < text.Length && text[pos + 1] == '*')
            {
                var close = text.IndexOf("*/", pos + 2, StringComparison.Ordinal);
                pos = close < 0 ? text.Length : close + 2;
            }
            else
            {
                break;
            }
        }
        return pos;
    }

    public string Report(UpstreamCorpus.Selection selection, int sampleSize)
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Binder port trial: upstream {UpstreamCorpus.Revision[..7]} .symbols baselines");
        text.AppendLine(CultureInfo.InvariantCulture, $"Candidates: {selection.Candidates} test files; eligible by the selection rule: {selection.Eligible.Count}; sample: {sampleSize}");
        foreach (var (reason, count) in selection.Excluded.OrderByDescending(static pair => pair.Value).Take(12))
            text.AppendLine(CultureInfo.InvariantCulture, $"  excluded before sampling: {count,6}  {reason}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Cases run: {Cases}; compared: {Compared}; skipped: {Skipped.Values.Sum()}");
        Ledger.Summarize(text);
        foreach (var (reason, count) in Skipped.OrderByDescending(static pair => pair.Value))
            text.AppendLine(CultureInfo.InvariantCulture, $"  skipped: {count,6}  {reason}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Baseline lines in compared cases: {BaselineLines}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Checker with libraries, separate from lexical differences: {MergeMatches}/{MergeTrials} exact rendered symbols (library coordinates hidden upstream)");
        var attempted = MatchedTotal + MismatchedTotal;
        text.AppendLine(CultureInfo.InvariantCulture, $"  matched:       {MatchedTotal,7}  ({MatchedDeclarations} declaration names, {MatchedReferences} lexical references){Percent(MatchedTotal, attempted)} of attempted");
        text.AppendLine(CultureInfo.InvariantCulture, $"  mismatched:    {MismatchedTotal,7}{Percent(MismatchedTotal, attempted)} of attempted");
        foreach (var (reason, count) in Mismatched.OrderByDescending(static pair => pair.Value))
            text.AppendLine(CultureInfo.InvariantCulture, $"      {count,7}  {reason}");
        text.AppendLine(CultureInfo.InvariantCulture, $"  not attempted: {NotAttemptedTotal,7}");
        foreach (var (reason, count) in NotAttempted.OrderByDescending(static pair => pair.Value))
            text.AppendLine(CultureInfo.InvariantCulture, $"      {count,7}  {reason}");
        text.AppendLine(CultureInfo.InvariantCulture, $"  extra (ours, no baseline line): {Extra.Values.Sum()}");
        foreach (var (reason, count) in Extra.OrderByDescending(static pair => pair.Value))
            text.AppendLine(CultureInfo.InvariantCulture, $"      {count,7}  {reason}");
        text.AppendLine("Examples:");
        foreach (var (category, examples) in Examples.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            text.AppendLine("  " + category);
            foreach (var example in examples)
                text.AppendLine("    " + example);
        }
        return text.ToString();
    }

    private static string Percent(int part, int whole) => whole == 0 ? "" : string.Create(CultureInfo.InvariantCulture, $" ({100.0 * part / whole:F1}%)");
}
