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
// checker, with the lib files upstream's baseline was produced with, and compares every
// `>text : type` line the type writer produces with the .types baseline line at the same code
// line. Every line is matched, mismatched (under a category, with examples) or not attempted
// (with the reason); a case that cannot be run is skipped with the reason. Nothing is hidden.
internal sealed partial class TypeBaselineComparison
{
    [System.Text.RegularExpressions.GeneratedRegex(@"\b(Intl|Temporal|Reflect|WebAssembly|CSS|GPUBufferUsage|GPUColorWrite|GPUMapMode|GPUShaderStage|GPUTextureUsage)\b")]
    private static partial System.Text.RegularExpressions.Regex LibNamespace();

    [System.Text.RegularExpressions.GeneratedRegex(@"\b(?:Intl|Temporal|Reflect|WebAssembly|CSS|GPUBufferUsage|GPUColorWrite|GPUMapMode|GPUShaderStage|GPUTextureUsage)\.")]
    private static partial System.Text.RegularExpressions.Regex LibQualifier();

    private static readonly int ExamplesPerCategory = int.TryParse(Environment.GetEnvironmentVariable("RILL_TS_TYPES_EXAMPLES"), out var examples) ? examples : 4;

    // A case gets its own thread (a deep stack for the checker's recursion) and a time limit.
    private const int CaseStackSize = 256 * 1024 * 1024;
    // A timed-out case fails the suite. A check taking half the limit is walked
    // unchecked for inspection only and also fails. The default is the hang backstop, which
    // no case reaches on a loaded machine. A shorter one (RILL_TS_TYPES_TIMEOUT, in seconds) is
    // for exploring a slow checker by hand.
    private static readonly TimeSpan CaseTimeout = int.TryParse(Environment.GetEnvironmentVariable("RILL_TS_TYPES_TIMEOUT"), out var seconds) ? TimeSpan.FromSeconds(seconds) : HangBackstop.Limit;

    public readonly ComparisonLedger Ledger = new();
    private Terminal state = Terminal.Completed;
    private readonly List<Observation> observations = [];

    public int Cases;
    public int Compared;
    public int BaselineLines;
    public int Matched;
    public readonly SortedDictionary<string, int> Skipped = new(StringComparer.Ordinal);
    public readonly SortedDictionary<string, int> Mismatched = new(StringComparer.Ordinal);
    public readonly SortedDictionary<string, int> NotAttempted = new(StringComparer.Ordinal);
    public readonly SortedDictionary<string, int> Extra = new(StringComparer.Ordinal);
    public readonly Dictionary<string, List<string>> Examples = new(StringComparer.Ordinal);
    public readonly SortedDictionary<string, int> LibRefusals = new(StringComparer.Ordinal);
    public int CasesFullyMatched => Ledger.Units.Count(u => u.ExpectedEqual);
    private readonly List<(double Seconds, string Path)> slowest = [];
    public readonly Dictionary<string, int> MismatchesByCase = new(StringComparer.Ordinal);
    public volatile Checker? ActiveChecker;
    // Set when the check before the type walk ran out of its time: the walk then gets the case's
    // whole time to itself.
    public volatile bool CheckTimedOut;
    internal ComparisonHooks? Hooks { get; init; }
    private Counts Totals => new(Matched, MismatchedTotal, 0, Extra.Values.Sum(), NotAttemptedTotal);

    public int MismatchedTotal => Mismatched.Values.Sum();

    public int NotAttemptedTotal => NotAttempted.Values.Sum();

    public void Run(UpstreamCorpus.Case upstreamCase)
    {
        Cases++;
        var result = new TypeBaselineComparison { Hooks = Hooks };
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                result.RunCase(TypeBaselineCase.From(upstreamCase) ?? throw new InvalidDataException("Missing baseline"));
            }
            catch (Exception error)
            {
                failure = error;
            }
        }, CaseStackSize) { IsBackground = true };
        var watch = System.Diagnostics.Stopwatch.StartNew();
        thread.Start();
        var finished = thread.Join(Hooks?.Timeout ?? CaseTimeout);
        if (!finished && result.CheckTimedOut)
            finished = thread.Join(CaseTimeout / 2);
        slowest.Add((watch.Elapsed.TotalSeconds, upstreamCase.RelativePath));
        slowest.Sort(static (a, b) => b.Seconds.CompareTo(a.Seconds));
        if (slowest.Count > 10)
            slowest.RemoveAt(slowest.Count - 1);
        if (!finished)
        {
            Hooks?.OnTimeout?.Invoke();
            // Stop the abandoned check so that it does not run on beside the next cases.
            result.ActiveChecker?.RequestCancellation();
            thread.Join(TimeSpan.FromSeconds(5));
            Ledger.Record(upstreamCase, Terminal.Timeout);
            Skip("timeout (checker did not finish in " + CaseTimeout.TotalSeconds + " s)", upstreamCase.RelativePath, null);
            return;
        }
        if (failure is not null)
        {
            Ledger.Record(upstreamCase, Terminal.Exception);
            Skip("harness failure: " + failure.GetType().Name, upstreamCase.RelativePath, failure.Message);
            return;
        }
        Ledger.Record(upstreamCase, result.state, result.Totals, result.observations);
        if (result.state is Terminal.Completed or Terminal.Refused)
            Merge(result);
        else
            Skip(result.state.ToString(), upstreamCase.RelativePath, result.Examples.Values.SelectMany(x => x).FirstOrDefault());
    }

    private void RunCase(TypeBaselineCase testCase)
    {
        var upstreamCase = testCase.Case;
        var diagnostics = new DiagnosticBag(errorLimit: 1000);
        var tree = SyntaxParser.Parse(new SourceId(1), upstreamCase.Content, diagnostics);
        if (tree is null || diagnostics.HasErrors)
        {
            state = Terminal.Refused;
            Skip("parse error in our grammar", upstreamCase.RelativePath, diagnostics.Freeze().Items.FirstOrDefault()?.Message);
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
        var records = testCase.ReadRecords();
        if (records is null)
            throw new InvalidDataException("Baseline has no section for the unit");
        var libs = testCase.Flag("nolib") == true ? [] : UpstreamLibs.Load(testCase.Value("target"), testCase.Libs);
        foreach (var lib in libs)
        {
            foreach (var refusal in lib.Refusals)
                LibRefusals[lib.Name + ": " + refusal] = 1;
        }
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
        };
        var files = libs.Where(static lib => lib.File is not null).Select(static lib => lib.File!).Append(file).ToList();
        var checker = new Checker(files, options);
        ActiveChecker = checker;
        // Upstream's harness checks the program (for the .errors.txt baseline) before it writes the
        // types, so the type walk sees the caches a full check leaves (RILL_TS_TYPES_NOCHECK=1 skips
        // it). The check gets half the case's time; a case whose check does not finish in it is
        // walked by a fresh checker that has not checked.
        if (Environment.GetEnvironmentVariable("RILL_TS_TYPES_NOCHECK") is not "1")
        {
            var checkTimedOut = false;
            void CancelPrecheck()
            {
                checkTimedOut = true;
                checker.RequestCancellation();
            }
            using var timer = new Timer(_ => CancelPrecheck(), null, CaseTimeout / 2, Timeout.InfiniteTimeSpan);
            try
            {
                Hooks?.Precheck?.Invoke(CancelPrecheck);
                checker.GetDiagnostics(file);
            }
            catch (OperationCanceledException) when (checkTimedOut)
            {
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                state = Terminal.Exception;
                AddExample("precheck exception", error.ToString());
            }
            using (var disposed = new ManualResetEvent(false))
            {
                timer.Dispose(disposed);
                disposed.WaitOne();
            }
            if (state == Terminal.Exception)
                return;
            if (checkTimedOut)
            {
                AddExample("check before the type walk timed out (walked unchecked)", upstreamCase.RelativePath);
                checker = new Checker(files, options);
                ActiveChecker = checker;
                CheckTimedOut = true;
                state = Terminal.UncheckedRetry;
            }
        }
        else
            state = Terminal.UncheckedRetry;
        var lineStarts = LineStarts(file.SourceText);
        int LineOf(int position)
        {
            var index = Array.BinarySearch(lineStarts, position);
            return index >= 0 ? index : ~index - 1;
        }
        var ours = new List<TypeRecord>();
        string? abortReason = null;
        foreach (var node in TypeWriter.Nodes(file))
        {
            try
            {
                if (TypeWriter.Write(checker, file, node, testCase.HadErrorBaseline, LineOf) is { } record)
                    ours.Add(record);
                Hooks?.Walk?.Invoke(ours);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception error)
            {
                state = Terminal.PartialWalk;
                abortReason = "checker exception: " + error.GetType().Name;
                AddExample("not attempted " + abortReason, $"{upstreamCase.RelativePath}:{LineOf(Checker.SkipTriviaAt(file.SourceText, node.Pos))} {error.Message} {error.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}");
                break;
            }
        }
        Compared++;
        BaselineLines += records.Count;
        CompareLines(upstreamCase, records, ours, abortReason);
    }

    internal void CompareLines(UpstreamCorpus.Case testCase, List<(int Line, string Text)> records, List<TypeRecord> ours, string? abortReason)
    {
        var theirs = records.GroupBy(static r => r.Line).ToDictionary(static g => g.Key, static g => g.Select(static r => r.Text).ToList());
        var mine = ours.GroupBy(static r => r.Line).ToDictionary(static g => g.Key, static g => g.ToList());
        foreach (var (line, baseline) in theirs)
        {
            var candidates = mine.GetValueOrDefault(line) ?? [];
            mine.Remove(line);
            var used = new bool[candidates.Count];
            var next = 0;
            foreach (var record in baseline)
            {
                // Pair in order: the next of ours whose source text begins the record.
                var index = -1;
                for (var k = next; k < candidates.Count; k++)
                {
                    if (!used[k] && record.StartsWith(candidates[k].SourceText + " : ", StringComparison.Ordinal))
                    {
                        index = k;
                        break;
                    }
                }
                if (index < 0)
                {
                    var reason = abortReason is not null ? "after a " + abortReason : "no node of ours with the line's source text";
                    NotAttemptedLine(reason);
                    AddExample("not attempted " + reason, $"{testCase.RelativePath}:{line + 1} >{record}");
                    continue;
                }
                used[index] = true;
                next = index + 1;
                var candidate = candidates[index];
                var theirType = record[(candidate.SourceText.Length + 3)..];
                observations.Add(new(candidate.Node!.Pos, candidate.Node.End, record, theirType == candidate.Type, candidate.Type));
                if (theirType == candidate.Type)
                {
                    Matched++;
                    continue;
                }
                var category = Categorize(candidate, theirType);
                Mismatched[category] = Mismatched.GetValueOrDefault(category) + 1;
                MismatchesByCase[testCase.RelativePath] = MismatchesByCase.GetValueOrDefault(testCase.RelativePath) + 1;
                AddExample("mismatch " + category, $"{testCase.RelativePath}:{line + 1} >{candidate.SourceText} : baseline `{theirType}` ours `{candidate.Type}`");
            }
            for (var k = 0; k < candidates.Count; k++)
            {
                if (!used[k])
                    ExtraLine(testCase, candidates[k]);
            }
        }
        foreach (var candidates in mine.Values)
        {
            foreach (var candidate in candidates)
                ExtraLine(testCase, candidate);
        }
    }

    // The mismatch categories, by what differs.
    internal static string Categorize(TypeRecord ours, string theirs)
    {
        var mine = ours.Type;
        if (LibNamespace().IsMatch(theirs))
            return LibQualifier().Replace(theirs, "") == LibQualifier().Replace(mine, "")
                ? "display: library namespace qualification only"
                : "library namespace present, further differences";
        if (ours.AutoTyped)
            return "auto-typed variable (its type comes from control flow analysis)";
        if (mine == "error" || mine.Contains("error", StringComparison.Ordinal) && !theirs.Contains("error", StringComparison.Ordinal))
            return "ours has the error type (a path not ported, or an unresolved name)";
        if (theirs == "any" && mine != "any")
            return "baseline any, ours a type";
        if (mine == "any" && theirs != "any")
            return "ours any, baseline a type";
        if (mine.Contains("unknown", StringComparison.Ordinal) && !theirs.Contains("unknown", StringComparison.Ordinal))
            return "ours unknown where the baseline has a type (inference or contextual typing)";
        var mineParts = SplitTopLevel(mine, '|');
        var theirParts = SplitTopLevel(theirs, '|');
        if (mineParts.Count > 1 && mineParts.Order(StringComparer.Ordinal).SequenceEqual(theirParts.Order(StringComparer.Ordinal)))
            return "union order differs";
        if (mineParts.Count != theirParts.Count && (mineParts.Count > 1 || theirParts.Count > 1))
            return "union constituents differ (reduction, narrowing or widening)";
        if (IsLiteral(mine) != IsLiteral(theirs))
            return "literal versus widened type (freshness, widening or narrowing)";
        if (theirs.Contains("=>", StringComparison.Ordinal) || mine.Contains("=>", StringComparison.Ordinal))
            return "function type differs";
        if (theirs.StartsWith('{') || mine.StartsWith('{'))
            return "object type differs";
        if (theirs.Contains('<', StringComparison.Ordinal) || mine.Contains('<', StringComparison.Ordinal))
            return "type arguments differ (inference or instantiation)";
        if (theirs.EndsWith("[]", StringComparison.Ordinal) || mine.EndsWith("[]", StringComparison.Ordinal) || theirs.StartsWith('[') || mine.StartsWith('['))
            return "array or tuple differs";
        return "other";
    }

    private static bool IsLiteral(string type) =>
        type.Length > 0 && (type[0] == '"' || char.IsAsciiDigit(type[0]) || type[0] == '-' && type.Length > 1 && char.IsAsciiDigit(type[1]) || type is "true" or "false");

    private static List<string> SplitTopLevel(string type, char separator)
    {
        var parts = new List<string>();
        var depth = 0;
        var start = 0;
        var inString = false;
        for (var i = 0; i < type.Length; i++)
        {
            var ch = type[i];
            if (inString)
            {
                if (ch == '\\')
                    i++;
                else if (ch == '"')
                    inString = false;
                continue;
            }
            switch (ch)
            {
                case '"':
                    inString = true;
                    break;
                case '(' or '[' or '{' or '<':
                    depth++;
                    break;
                case ')' or ']' or '}' or '>':
                    if (!(ch == '>' && i > 0 && type[i - 1] == '='))
                        depth--;
                    break;
                default:
                    if (ch == separator && depth == 0)
                    {
                        parts.Add(type[start..i].Trim());
                        start = i + 1;
                    }
                    break;
            }
        }
        parts.Add(type[start..].Trim());
        return parts;
    }

    private static int[] LineStarts(string text)
    {
        var starts = new List<int> { 0 };
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n')
                starts.Add(i + 1);
        }
        return [.. starts];
    }

    private void Merge(TypeBaselineComparison other)
    {
        Compared += other.Compared;
        BaselineLines += other.BaselineLines;
        Matched += other.Matched;
        foreach (var (target, source) in new[] { (Mismatched, other.Mismatched), (NotAttempted, other.NotAttempted), (Extra, other.Extra), (Skipped, other.Skipped), (LibRefusals, other.LibRefusals) })
        {
            foreach (var (key, count) in source)
                target[key] = target == LibRefusals ? 1 : target.GetValueOrDefault(key) + count;
        }
        foreach (var (key, count) in other.MismatchesByCase)
            MismatchesByCase[key] = MismatchesByCase.GetValueOrDefault(key) + count;
        foreach (var (key, list) in other.Examples)
        {
            foreach (var example in list)
                AddExample(key, example);
        }
    }

    public bool HasFailures => Ledger.HasFailures;

    private void Skip(string category, string path, string? detail)
    {
        Skipped[category] = Skipped.GetValueOrDefault(category) + 1;
        AddExample("skip " + category, $"{path}: {detail}");
    }

    private void NotAttemptedLine(string category) => NotAttempted[category] = NotAttempted.GetValueOrDefault(category) + 1;

    private void ExtraLine(UpstreamCorpus.Case testCase, TypeRecord candidate)
    {
        const string category = "line of ours the baseline does not have";
        Extra[category] = Extra.GetValueOrDefault(category) + 1;
        AddExample("extra " + category, $"{testCase.RelativePath}:{candidate.Line + 1} >{candidate.SourceText} : {candidate.Type}");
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
        text.AppendLine(CultureInfo.InvariantCulture, $"Checker port: upstream {UpstreamCorpus.Revision[..7]} .types baselines");
        text.AppendLine(CultureInfo.InvariantCulture, $"Candidates: {selection.Candidates} test files; eligible by the selection rule: {selection.Eligible.Count}; sample: {sampleSize}; time: {elapsed.TotalSeconds:F0} s");
        text.AppendLine(CultureInfo.InvariantCulture, $"Cases run: {Cases}; compared: {Compared}; skipped: {Skipped.Values.Sum()}");
        Ledger.Summarize(text);
        foreach (var (reason, count) in Skipped.OrderByDescending(static pair => pair.Value))
            text.AppendLine(CultureInfo.InvariantCulture, $"  skipped: {count,6}  {reason}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Baseline lines in compared cases: {BaselineLines}");
        var attempted = Matched + MismatchedTotal;
        text.AppendLine(CultureInfo.InvariantCulture, $"  matched:       {Matched,7}{Percent(Matched, attempted)} of attempted{Percent(Matched, BaselineLines)} of all lines");
        text.AppendLine(CultureInfo.InvariantCulture, $"  mismatched:    {MismatchedTotal,7}{Percent(MismatchedTotal, attempted)} of attempted");
        foreach (var (reason, count) in Mismatched.OrderByDescending(static pair => pair.Value))
            text.AppendLine(CultureInfo.InvariantCulture, $"      {count,7}  {reason}");
        text.AppendLine(CultureInfo.InvariantCulture, $"  not attempted: {NotAttemptedTotal,7}");
        foreach (var (reason, count) in NotAttempted.OrderByDescending(static pair => pair.Value))
            text.AppendLine(CultureInfo.InvariantCulture, $"      {count,7}  {reason}");
        text.AppendLine(CultureInfo.InvariantCulture, $"  extra (ours, no baseline line): {Extra.Values.Sum()}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Lib declarations the adapter refused (blanked): {LibRefusals.Count}");
        foreach (var refusal in LibRefusals.Keys.Take(20))
            text.AppendLine("  " + refusal);
        text.AppendLine("Cases with the most mismatched lines:");
        foreach (var (path, count) in MismatchesByCase.OrderByDescending(static pair => pair.Value).ThenBy(static pair => pair.Key, StringComparer.Ordinal).Take(15))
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
