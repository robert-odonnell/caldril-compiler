using System.Globalization;
using System.Text;
using System.Text.Json;
namespace Caldril.Hil;

// What each ban would cost over a set of programs, and what it would make certain. It is made from the programs each
// time, and nothing of it is kept.
public sealed class Report
{
    internal sealed class Count
    {
        public HashSet<string> Programs { get; init; } = [];
        public HashSet<string> Files { get; init; } = [];
        public int Places { get; set; }
        public List<string> First { get; init; } = [];
    }

    private readonly Dictionary<Ban, Count> bans = Bans.All.ToDictionary(static ban => ban, static _ => new Count());
    private readonly Dictionary<Ban, Count> forms = Bans.Forms.ToDictionary(static form => form, static _ => new Count());
    private readonly Dictionary<Relies, int> relied = [];
    private readonly Dictionary<Relies, HashSet<string>> reliedIn = [];
    private readonly Dictionary<string, HashSet<string>> grants = [];
    private readonly HashSet<string> programs = [], files = [];
    private int functions, operations, certain, proven;

    // Only the files that `counts` takes are counted, where it is given.
    public void Add(Program program, Func<string, bool>? counts = null)
    {
        programs.Add(program.Name);
        foreach (var module in program.Modules)
            if (counts?.Invoke(module.File) != false) files.Add(program.Name + "/" + module.File);
        foreach (var f in program.Functions.Where(f => counts?.Invoke(f.File) != false))
        {
            functions++;
            proven += f.ProvenViews;
        }
        foreach (var grant in program.Functions.Where(f => counts?.Invoke(f.File) != false).SelectMany(static f => f.Effects.Grants).Distinct())
            (grants.TryGetValue(grant, out var asking) ? asking : grants[grant] = []).Add(program.Name);
        foreach (var (_, op) in program.Ops)
        {
            if (counts?.Invoke(op.At.File) == false) continue;
            operations++;
            if (op.Relies == Relies.None && !op.IsOpen) certain++;
            foreach (var one in Each(op.Relies))
            {
                relied[one] = relied.GetValueOrDefault(one) + 1;
                (reliedIn.TryGetValue(one, out var names) ? names : reliedIn[one] = []).Add(program.Name);
            }
            foreach (var ban in Bans.Of(op)) Take((ban.Kind == BanKind.Form ? forms : bans)[ban], program, op);
        }
    }

    private static void Take(Count count, Program program, Op op)
    {
        count.Places++;
        count.Programs.Add(program.Name);
        if (count.Files.Add(program.Name + "/" + op.At.File) && count.First.Count < 4) count.First.Add($"{program.Name}/{op.At}");
    }

    private sealed record Saved(HashSet<string> Programs, HashSet<string> Files, int[] Totals, Dictionary<string, Count> Bans, Dictionary<string, Count> Forms,
        Dictionary<Relies, int> Relied, Dictionary<Relies, HashSet<string>> ReliedIn, Dictionary<string, HashSet<string>> Grants);

    // What was counted, to be added to other counts later: a set too large for one run is counted in several.
    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(new Saved(programs, files, [functions, operations, certain, proven],
        bans.ToDictionary(static entry => entry.Key.Name, static entry => entry.Value), forms.ToDictionary(static entry => entry.Key.Name, static entry => entry.Value), relied, reliedIn, grants)));

    public void Load(string path)
    {
        var saved = JsonSerializer.Deserialize<Saved>(File.ReadAllText(path))!;
        programs.UnionWith(saved.Programs);
        files.UnionWith(saved.Files);
        (functions, operations, certain, proven) = (functions + saved.Totals[0], operations + saved.Totals[1], certain + saved.Totals[2], proven + saved.Totals[3]);
        foreach (var (counts, given) in new[] { (bans, saved.Bans), (forms, saved.Forms) })
            foreach (var (ban, count) in counts)
                if (given.TryGetValue(ban.Name, out var more))
                {
                    count.Programs.UnionWith(more.Programs);
                    count.Files.UnionWith(more.Files);
                    count.Places += more.Places;
                    count.First.AddRange(more.First.Take(1));
                }
        foreach (var (one, count) in saved.Relied) relied[one] = relied.GetValueOrDefault(one) + count;
        foreach (var (one, names) in saved.ReliedIn) (reliedIn.TryGetValue(one, out var known) ? known : reliedIn[one] = []).UnionWith(names);
        foreach (var (grant, names) in saved.Grants) (grants.TryGetValue(grant, out var known) ? known : grants[grant] = []).UnionWith(names);
    }

    private static IEnumerable<Relies> Each(Relies flags) => Enum.GetValues<Relies>().Where(one => one != Relies.None && flags.HasFlag(one));

    public string Text()
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"# What each ban costs\n\n{programs.Count} programs, {files.Count} files, {functions} functions, {operations:N0} operations. {proven:N0} values moved to a place of another type and are proven to fit it for good.\n");
        text.AppendLine("A program is lost where the ban finds something in it. *Alone* counts the programs, or files, that no other ban here would refuse. A check refuses nothing: the program stops there when it runs.\n");
        text.AppendLine("| Ban | Programs | Alone | Files | Alone | Places | Why | First found |\n| --- | ---: | ---: | ---: | ---: | ---: | --- | --- |");
        var refusing = bans.Where(static entry => entry.Key.Kind == BanKind.Refuse).ToList();
        foreach (var (ban, count) in bans.OrderByDescending(static entry => entry.Value.Programs.Count).ThenByDescending(static entry => entry.Value.Places))
        {
            string Alone(HashSet<string> names, Func<Count, HashSet<string>> of) => ban.Kind == BanKind.Check ? "check"
                : names.Count(name => !refusing.Exists(other => other.Key != ban && of(other.Value).Contains(name))).ToString(CultureInfo.InvariantCulture);
            text.AppendLine(CultureInfo.InvariantCulture, $"| {ban.Name} | {count.Programs.Count} | {Alone(count.Programs, static other => other.Programs)} | {count.Files.Count} | {Alone(count.Files, static other => other.Files)} | {count.Places} | {ban.Why} | {string.Join("<br>", count.First.Take(2))} |");
        }
        var left = programs.Count(name => !refusing.Exists(entry => entry.Value.Programs.Contains(name)));
        text.AppendLine(CultureInfo.InvariantCulture, $"\nWith every one of them in force {left} of {programs.Count} programs are left, and {files.Count(name => !refusing.Exists(entry => entry.Value.Files.Contains(name)))} of {files.Count} files have nothing that any of them finds.\n");
        text.AppendLine("| Level | Files it refuses nothing in | % | Programs |\n| --- | ---: | ---: | ---: |");
        for (var level = 2; level <= 4; level++)
        {
            var (here, whole) = (new HashSet<string>(files), new HashSet<string>(programs));
            foreach (var (ban, count) in refusing.Where(entry => entry.Key.IsRefusedAt(level)))
            {
                here.ExceptWith(count.Files);
                whole.ExceptWith(count.Programs);
            }
            text.AppendLine(CultureInfo.InvariantCulture, $"| {level} | {here.Count} | {100.0 * here.Count / Math.Max(1, files.Count):F1} | {whole.Count} |");
        }
        text.AppendLine();
        text.AppendLine("## What is taken for granted\n");
        text.AppendLine(CultureInfo.InvariantCulture, $"{certain:N0} operations ({100.0 * certain / Math.Max(1, operations):F0} %) take nothing for granted. The others rely on:\n");
        text.AppendLine("| Relied on | Operations | Programs | Made certain by |\n| --- | ---: | ---: | --- |");
        foreach (var (one, count) in relied.OrderByDescending(static entry => entry.Value))
            text.AppendLine(CultureInfo.InvariantCulture, $"| {Printer.Word(one)} | {count:N0} | {reliedIn[one].Count} | {string.Join("; ", Bans.All.Where(ban => ban.Settles.HasFlag(one)).Select(static ban => ban.Name))} |");
        text.AppendLine("\n## What the host is asked for\n\n| Grant | Programs |\n| --- | ---: |");
        foreach (var (grant, count) in grants.OrderByDescending(static entry => entry.Value.Count).ThenBy(static entry => entry.Key, StringComparer.Ordinal))
            text.AppendLine(CultureInfo.InvariantCulture, $"| {grant} | {count.Count} |");
        text.AppendLine("\n## Forms used\n\n| Form | Programs | Files | Places |\n| --- | ---: | ---: | ---: |");
        foreach (var (form, count) in forms.OrderByDescending(static entry => entry.Value.Places))
            text.AppendLine(CultureInfo.InvariantCulture, $"| {form.Name} | {count.Programs.Count} | {count.Files.Count} | {count.Places:N0} |");
        return text.ToString();
    }
}
