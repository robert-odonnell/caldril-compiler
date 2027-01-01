using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Caldril.TypeScript.Frontend.Tests.Checking;

namespace Caldril.TypeScript.Frontend.Tests.Binding;

// A grammar/adapter refusal is outside the comparison. Once admitted, a unit
// must finish, even if its baseline is empty or the agreement floor is met.
[JsonConverter(typeof(JsonStringEnumConverter<Terminal>))]
internal enum Terminal { Completed, Refused, Timeout, Exception, PartialWalk, UncheckedRetry }

internal readonly record struct Counts(int Matched, int Different, int Missing, int Extra, int Unattempted)
{
    public static Counts operator -(Counts a, Counts b) => new(a.Matched - b.Matched, a.Different - b.Different,
        a.Missing - b.Missing, a.Extra - b.Extra, a.Unattempted - b.Unattempted);
}

internal sealed record Observation(int Start, int End, string Expected, bool Match, string? Actual = null);

internal sealed record UnitScore(string Path, string Configuration, string Source, Terminal State, Counts Counts,
    List<Observation> Records)
{
    public bool ExpectedEqual => State == Terminal.Completed && Counts is { Different: 0, Missing: 0, Unattempted: 0 };
    public bool Strict => ExpectedEqual && Counts is { Matched: > 0, Extra: 0 };
}

// Keep the ordered record and source span, including duplicate occurrences.
// Only completed units enter a before/after comparison. The source key also
// prevents a coincidentally identical span in a changed program from pairing.
internal sealed class CoverageChanges
{
    public int NewlyCompared, Lost, Reconfigured, ChangedSource, Shared, Gains, Losses;
    private int currentRecords, previousRecords;

    public void Compare(UnitScore? before, UnitScore? after)
    {
        if (before?.State != Terminal.Completed)
        {
            if (after?.State == Terminal.Completed)
                NewlyCompared++;
            return;
        }
        if (after?.State != Terminal.Completed)
        {
            Lost++;
            return;
        }
        if (before.Path != after.Path)
            throw new ArgumentException("Compare records from the same unit");
        if (before.Configuration != after.Configuration)
        {
            Reconfigured++;
            return;
        }
        if (before.Source != after.Source)
        {
            ChangedSource++;
            return;
        }
        var previous = before.Records.ToLookup(r => (r.Start, r.End));
        foreach (var group in after.Records.GroupBy(r => (r.Start, r.End)))
        {
            foreach (var (old, current) in previous[group.Key].Zip(group))
            {
                if (old.Expected != current.Expected)
                    continue;
                Shared++;
                if (old.Match && !current.Match)
                    Losses++;
                if (!old.Match && current.Match)
                    Gains++;
            }
        }
        currentRecords += after.Records.Count;
        previousRecords += before.Records.Count;
    }

    public override string ToString() =>
        $"Newly compared files: {NewlyCompared}, no longer compared: {Lost}, reconfigured: {Reconfigured}, source changed: {ChangedSource}\n" +
        $"Shared observations: {Shared}, gains: {Gains}, losses: {Losses}, nonshared current/prior: {currentRecords - Shared}/{previousRecords - Shared}";
}

internal sealed class ComparisonLedger
{
    public readonly List<UnitScore> Units = [];
    public bool HasFailures => Units.Any(u => u.State is not (Terminal.Completed or Terminal.Refused));

    public void Record(UpstreamCorpus.Case unit, Terminal state, Counts counts = default, List<Observation>? records = null) =>
        Units.Add(new(unit.RelativePath, unit.Configuration, UpstreamCorpus.Sha256(unit.Content), state, counts, records ?? []));

    public void Summarize(StringBuilder text)
    {
        text.AppendLine(CultureInfo.InvariantCulture, $"Files matching all expected records (extras allowed): {Units.Count(u => u.ExpectedEqual)}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Strict files (nonempty, symmetric, completed): {Units.Count(u => u.Strict)}");
        foreach (var group in Units.GroupBy(u => u.State))
            text.AppendLine(CultureInfo.InvariantCulture, $"  {group.Key}: {group.Count()}");
        foreach (var unit in Units.Where(u => u.State is not (Terminal.Completed or Terminal.Refused)))
            text.AppendLine(CultureInfo.InvariantCulture, $"  {unit.State}: {unit.Path} {unit.Configuration}");
    }

    // No second check or vote. Compare only the expectations of the other
    // configurations, keeping them out of both primary and strict scores.
    internal static bool ExpectationsDiffer(string lane, UpstreamCorpus.Case unit, string alternative)
    {
        var other = unit with { BaselinePath = alternative };
        if (lane == "TYPES")
            return !(TypeBaselineCase.From(unit)?.ReadRecords() ?? []).SequenceEqual(TypeBaselineCase.From(other)?.ReadRecords() ?? []);
        if (lane == "BINDER")
            return !(SymbolBaseline.Read(unit.BaselinePath, unit.UnitName, unit.Content) ?? [])
                .SequenceEqual(SymbolBaseline.Read(alternative, unit.UnitName, unit.Content) ?? []);
        var first = ErrorBaselineCase.From(unit).Read();
        var second = ErrorBaselineCase.From(other).Read();
        if (lane == "FLOW")
            return !FlowBaselineComparison.Decisions(first).SequenceEqual(FlowBaselineComparison.Decisions(second));
        return JsonSerializer.Serialize(first) != JsonSerializer.Serialize(second);
    }

    // The report's sidecars keep per-unit scores and the unused choices out
    // of xUnit's console output. Pass a previous .units.jsonl to compare runs.
    public string Publish(string? report, string lane, IReadOnlyList<UpstreamCorpus.Case> sample)
    {
        var summary = new StringBuilder();
        if (Environment.GetEnvironmentVariable($"RILL_TS_{lane}_PREVIOUS") is { Length: > 0 } path)
        {
            var current = Units.ToDictionary(u => u.Path, StringComparer.Ordinal);
            var changes = new CoverageChanges();
            foreach (var line in File.ReadLines(path))
            {
                var previous = JsonSerializer.Deserialize<UnitScore>(line)!;
                current.Remove(previous.Path, out var next);
                changes.Compare(previous, next);
            }
            foreach (var next in current.Values)
                changes.Compare(null, next);
            summary.AppendLine(changes.ToString());
        }
        var alternatives = sample.SelectMany(c => c.Alternatives.Select(a => new
        {
            Path = c.RelativePath, Selected = c.Configuration, Alternative = c.KeyFor(a),
            ExpectationsChanged = ExpectationsDiffer(lane, c, a),
        })).ToList();
        summary.AppendLine(CultureInfo.InvariantCulture, $"Unscored alternative configurations: {alternatives.Count} on {alternatives.Select(a => a.Path).Distinct().Count()} files");
        summary.AppendLine(CultureInfo.InvariantCulture, $"  changed baseline records: {alternatives.Count(a => a.ExpectationsChanged)} on {alternatives.Where(a => a.ExpectationsChanged).Select(a => a.Path).Distinct().Count()} files");
        if (report is { Length: > 0 })
        {
            File.WriteAllLines(report + ".units.jsonl", Units.Select(u => JsonSerializer.Serialize(u)));
            File.WriteAllLines(report + ".alternatives.jsonl", alternatives.Select(a => JsonSerializer.Serialize(a)));
            summary.AppendLine("Configuration, outcome and records in .units.jsonl, other choices in .alternatives.jsonl");
        }
        return summary.ToString();
    }
}
