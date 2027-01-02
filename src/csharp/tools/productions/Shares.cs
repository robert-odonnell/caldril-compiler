using System.Globalization;
using System.Text;
using System.Text.Json;
using Caldril.Hil;

namespace Caldril.Tools.Productions;

// How much of what is written in each form of the grammar every level refuses, over what `touched` found in any number of
// repositories. A use is refused where a step on it is one that a ban of the level finds.
internal sealed class Shares(Grammar grammar)
{
    private sealed class Share
    {
        internal long Uses;
        internal readonly long[] Refused = new long[5];
        internal readonly Dictionary<string, long> By = [];
    }

    private readonly Dictionary<(int Rule, int Alternative), Share> lines = [];
    private readonly Dictionary<string, Ban[]> known = [];
    private readonly long[] refused = new long[5];
    private long steps;
    private int files;

    internal void Add(string path)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        var root = json.RootElement;
        files += root.GetProperty("files").GetArrayLength();
        var bans = root.GetProperty("kinds").EnumerateArray().Select(kind => Of(kind[0].GetString()!)).ToList();
        foreach (var (kind, found) in root.GetProperty("kinds").EnumerateArray().Zip(bans))
        {
            steps += kind[1].GetInt64();
            for (var level = 2; level <= 4; level++)
                if (Array.Exists(found, ban => ban.IsRefusedAt(level))) refused[level] += kind[1].GetInt64();
        }
        foreach (var row in root.GetProperty("rows").EnumerateArray())
        {
            if (row[0].GetString() is not { Length: > 0 } written) continue;
            var uses = row[2].GetInt64();
            var found = row[1].GetString()!.Split(' ', StringSplitOptions.RemoveEmptyEntries).SelectMany(kind => bans[int.Parse(kind, CultureInfo.InvariantCulture)]).Distinct().ToList();
            foreach (var line in written.Split(' ').Select(static line => line.Split(':')))
            {
                var at = (int.Parse(line[0], CultureInfo.InvariantCulture), int.Parse(line[1], CultureInfo.InvariantCulture));
                var share = lines.TryGetValue(at, out var one) ? one : lines[at] = new();
                share.Uses += uses;
                for (var level = 2; level <= 4; level++)
                    if (found.Exists(ban => ban.IsRefusedAt(level))) share.Refused[level] += uses;
                foreach (var ban in found) share.By[ban.Name] = share.By.GetValueOrDefault(ban.Name) + uses;
            }
        }
    }

    private Ban[] Of(string kind) => known.TryGetValue(kind, out var bans) ? bans
        : known[kind] = [.. Bans.All.Where(ban => ban.Level != null && ban.Finds(kind.Split('\n')))];

    internal string Text()
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"# What each level refuses of each form of the grammar\n\n{files:N0} files, {steps:N0} steps. A form that no source here uses is left out.\n");
        text.AppendLine(CultureInfo.InvariantCulture, $"Steps refused: {string.Join(", ", Enumerable.Range(2, 3).Select(level => $"{100.0 * refused[level] / Math.Max(1, steps):F2} % at level {level}"))}.\n");
        text.AppendLine("| Form | Section | Uses | Refused at 2 % | at 3 % | at 4 % | Most often by |\n| --- | --- | ---: | ---: | ---: | ---: | --- |");
        foreach (var (entry, share) in grammar.Entries.Where(entry => !entry.IsRefused && lines.ContainsKey((entry.Rule, entry.Alternative)))
            .Select(entry => (entry, lines[(entry.Rule, entry.Alternative)])).OrderByDescending(static at => at.Item2.Uses))
        {
            string Part(int level) => (100.0 * share.Refused[level] / share.Uses).ToString("F1", CultureInfo.InvariantCulture);
            var form = entry.Kind == "production" ? entry.Production : $"{entry.Production}: `{entry.Text.Replace("|", "\\|", StringComparison.Ordinal)}`";
            text.AppendLine(CultureInfo.InvariantCulture, $"| {form} | {entry.Section} | {share.Uses:N0} | {Part(2)} | {Part(3)} | {Part(4)} | {string.Join("; ", share.By.OrderByDescending(static at => at.Value).Take(3).Select(at => $"{at.Key} {100.0 * at.Value / share.Uses:F1}"))} |");
        }
        return text.ToString();
    }
}
