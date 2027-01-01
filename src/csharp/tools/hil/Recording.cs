using System.Text.Json;
using System.Text.RegularExpressions;

namespace Caldril.Tools.Hil;

// A page or its data, as `hil visualize` writes them, read back. The VM's part
// has the form that caldril-observe writes (src/tools/observe in caldril-vm).
// spec: VM-DIAG-001
internal sealed class Recording
{
    internal sealed record Use(string From, string At, string What, string Holds, string Expected)
    {
        public override string ToString() => $"{At}: {What} as {Expected}, but it can hold {Holds}. Left unchecked at {From}.";
    }

    // Certain is false where the value goes on to code that the audit does not follow.
    internal sealed record Needless(string At, string Holds, string Expected, bool Certain)
    {
        public override string ToString() => $"{At}: the check that it is still {Expected} " +
            (Certain ? $"stops the program for nothing. It can hold {Holds}, and no use needs less." : $"may not be needed. It can hold {Holds}.");
    }

    internal sealed record Instruction(int Pc, string Op, int? Target, bool Checked, string? File, int Start, int End);
    internal sealed record Code(int Module, int Id, string Name, string[] Regs, string[] Locals, string? Error, int[] Handlers, Instruction[] Instructions)
    {
        internal int At(int pc) => Array.FindIndex(Instructions, one => one.Pc == pc);
    }

    // Before is the change since the event before it, and After since Before.
    internal sealed record Event(int N, int Module, int Fn, int Pc, long Fiber, int Depth, bool Snapshot, Dictionary<string, string?> Before,
        int Alloc, int Gc, int[]? Freed, Dictionary<string, string?> After, int AfterDepth, string Result);
    internal sealed record Write(int N, string Text);
    internal sealed record Run(Event[] Events, Write[] Console, string Outcome, int Count, string Filter, bool Clipped)
    {
        internal string Output => string.Concat(Console.Select(write => write.Text));

        // The recorder stops at a number of instructions, and at a size.
        internal bool Whole => !Outcome.EndsWith("limit reached", StringComparison.Ordinal);
    }

    internal sealed record Check(string File, int Line, string Kind, string? Trap, string Message)
    {
        public override string ToString() => $"{File}:{Line}: {Kind} · {(Trap == null ? "" : Trap + " · ")}{Message}";
    }

    internal required string Name { get; init; }
    internal IReadOnlyList<Use>? Uses { get; private init; }
    internal IReadOnlyList<Needless> Unneeded { get; private init; } = [];
    // Null for a recording of the VM alone, or one that was not lowered.
    internal IReadOnlyList<Check>? Checks { get; private init; }
    internal bool HasMachine { get; private init; }
    // Why the VM refused the module.
    internal string? Error { get; private init; }
    internal IReadOnlyList<Code> Functions { get; private init; } = [];
    internal Run? Execution { get; private init; }
    private Dictionary<string, string> Texts { get; init; } = [];
    private Dictionary<(int, int), Code> Known { get; init; } = [];
    private Dictionary<(int, int, int), int> Places { get; init; } = [];

    internal static bool Is(string path) => Path.GetExtension(path).ToLowerInvariant() is ".json" or ".html";

    internal static Recording Load(string path)
    {
        var text = File.ReadAllText(path);
        const string marker = "id=\"recording\">";
        if (text.IndexOf(marker, StringComparison.Ordinal) is >= 0 and var at)
        {
            var start = at + marker.Length;
            var end = text.IndexOf("</script>", start, StringComparison.Ordinal);
            if (end < 0) throw new InvalidDataException($"{path} is cut off.");
            text = text[start..end];
        }
        try
        {
            using var data = JsonDocument.Parse(text);
            return Read(Path.GetFileName(path), data.RootElement);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new InvalidDataException($"{path} is not a recording. {e.Message}", e);
        }
    }

    internal static Recording Read(string name, JsonElement data, Dictionary<string, string>? sources = null)
    {
        var texts = sources ?? new Dictionary<string, string>(StringComparer.Ordinal);
        List<Check>? checks = null;
        List<Use>? uses = null;
        List<Needless> unneeded = [];
        var machine = data;
        if (data.TryGetProperty("steps", out var steps))
        {
            foreach (var file in data.GetProperty("files").EnumerateArray())
                if (file.GetProperty("text").GetString() is { } source) texts[file.GetProperty("path").GetString()!] = source;
            var analysis = data.GetProperty("analysis");
            if (analysis.GetProperty("selected").GetInt32() > 0)
            {
                checks = [];
                foreach (var (step, row) in steps.EnumerateArray().Zip(analysis.GetProperty("rows").EnumerateArray()))
                    foreach (var check in row.GetProperty("runtime").EnumerateArray())
                    {
                        var place = step.GetProperty("at");
                        var file = place.GetProperty("file").GetString() ?? "";
                        checks.Add(new(file, place.GetProperty("line").GetInt32(), check.GetProperty("kind").GetString()!,
                            check.GetProperty("trap").GetString(), check.GetProperty("message").GetString()!));
                    }
            }
            if (data.TryGetProperty("uses", out var found) && found.ValueKind == JsonValueKind.Array)
                uses = found.Deserialize<List<Use>>(JsonSerializerOptions.Web);
            if (data.TryGetProperty("needless", out var extra) && extra.ValueKind == JsonValueKind.Array)
                unneeded = extra.Deserialize<List<Needless>>(JsonSerializerOptions.Web)!;
            machine = data.GetProperty("machine");
        }
        if (machine.ValueKind != JsonValueKind.Object) return new() { Name = name, Uses = uses, Unneeded = unneeded, Checks = checks, Texts = texts };
        var functions = machine.GetProperty("functions").EnumerateArray().Select(one => new Code(one.GetProperty("module").GetInt32(),
            one.GetProperty("id").GetInt32(), one.GetProperty("name").GetString()!, one.GetProperty("regs").Deserialize<string[]>()!,
            one.GetProperty("locals").Deserialize<string[]>()!, one.TryGetProperty("error", out var why) ? why.GetString() : null,
            one.GetProperty("handlers").Deserialize<int[]>()!,
            one.GetProperty("code").Deserialize<Instruction[]>(JsonSerializerOptions.Web)!)).ToArray();
        return new()
        {
            Name = name, Uses = uses, Unneeded = unneeded, Checks = checks, Texts = texts, HasMachine = true, Functions = functions,
            Error = machine.GetProperty("loaded").GetBoolean() ? null : machine.GetProperty("error").GetString(),
            Execution = machine.TryGetProperty("events", out _) ? machine.Deserialize<Run>(JsonSerializerOptions.Web) : null,
            Known = functions.ToDictionary(one => (one.Module, one.Id)),
            Places = functions.SelectMany(one => one.Instructions.Select((ins, i) => ((one.Module, one.Id, ins.Pc), i))).ToDictionary(),
        };
    }

    private static int Line(Dictionary<string, string> texts, string file, int start) =>
        texts.TryGetValue(file, out var text) ? text.AsSpan(0, Math.Min(start, text.Length)).Count('\n') + 1 : 0;

    internal Code? Function(Event at) => Known.GetValueOrDefault((at.Module, at.Fn));
    internal Instruction? Instructed(Event at) =>
        Places.TryGetValue((at.Module, at.Fn, at.Pc), out var i) ? Known[(at.Module, at.Fn)].Instructions[i] : null;

    internal string Describe(Event at)
    {
        var made = Instructed(at);
        var line = made?.File is { } file ? Line(Texts, file, made.Start) : 0;
        return $"{Function(at)?.Name ?? $"function {at.Module}/{at.Fn}"} {made?.Op ?? "?"} at {at.Pc}" +
            (line > 0 ? $" ({made!.File}:{line})" : "");
    }

    // How far a recording goes, where that is not to the end of the program.
    internal string? Limits()
    {
        if (Execution is not { } run) return null;
        List<string> limits = [];
        if (!run.Whole) limits.Add($"it stops after {run.Count} instructions ({run.Outcome})");
        if (run.Filter != "") limits.Add($"it has only the functions named *{run.Filter}*");
        if (run.Clipped) limits.Add("some frames had more slots than it keeps");
        if (limits.Count == 0) return null;
        var text = string.Join(", and ", limits);
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    // Puts the slots of a run together again from what changed.
    internal sealed class Slots
    {
        internal Dictionary<string, string> Now { get; private set; } = new(StringComparer.Ordinal);
        // A change that changes nothing, or takes out what was not there.
        internal string? Wrong { get; private set; }

        internal void Apply(Dictionary<string, string?> changes, bool afresh)
        {
            if (afresh) Now = new(StringComparer.Ordinal);
            Wrong = null;
            foreach (var (slot, value) in changes)
            {
                var had = Now.TryGetValue(slot, out var old);
                if (value == null ? !had : had && old == value) Wrong ??= slot;
                if (value == null) Now.Remove(slot);
                else Now[slot] = value;
            }
        }
    }

    // What cannot be so in a right recording of a right machine.
    internal IReadOnlyList<string> Problems()
    {
        List<string> problems = [];
        if (Error != null) problems.Add("The VM refused the module: " + Error);
        foreach (var code in Functions)
            if (code.Error != null) problems.Add($"{code.Name} does not verify: {code.Error}");
        if (Execution is not { } run) return problems;
        var whole = run.Filter == "";
        var slots = new Slots();
        var fibers = new Dictionary<long, (int Depth, List<Event?> Calls)>();
        for (int i = 0; i < run.Events.Length; i++)
        {
            var at = run.Events[i];
            void Wrong(string what) => problems.Add($"Instruction {at.N}, {Describe(at)}: {what}");
            if (whole ? at.N != i + 1 : i > 0 && at.N <= run.Events[i - 1].N) Wrong("it is out of order");
            if (at.Alloc < 0 || at.Gc < 0) Wrong("the heap's counts go back");
            if (Function(at) is not { } code || Instructed(at) is not { } made)
            {
                Wrong("the module has no such instruction");
                continue;
            }
            if (!made.Checked && code.Error == null) Wrong("the verifier did not reach it");
            slots.Apply(at.Before, at.Snapshot);
            if (slots.Wrong is { } before) Wrong($"the change of {before} does not follow");
            if (slots.Now.GetValueOrDefault("frame " + at.Depth) is { } name && name != code.Name) Wrong($"the frame is {name}'s");
            foreach (var (slot, value) in slots.Now)
                if (slot[0] is 'r' or 'l' && int.TryParse(slot.AsSpan(1), out var index) && (slot[0] == 'r' ? code.Regs : code.Locals) is var kinds &&
                    (index >= kinds.Length || !value.StartsWith(kinds[index] + " · ", StringComparison.Ordinal)))
                    Wrong($"{slot} is declared {kinds.ElementAtOrDefault(index) ?? "nowhere"} and holds {value}");
            slots.Apply(at.After, false);
            if (slots.Wrong is { } after) Wrong($"the change of {after} does not follow");
            if (whole) Follows(at, code);

            void Follows(Event at, Code code)
            {
                // The last instruction of each frame, or null for one that has not run yet.
                // A fiber can start with several, as a program does under its modules.
                if (!fibers.TryGetValue(at.Fiber, out var frames)) fibers[at.Fiber] = frames = (at.Depth, []);
                else if (at.Depth != frames.Depth) Wrong($"the stack was {frames.Depth} deep and is {at.Depth}");
                var calls = frames.Calls;
                if (calls.Count > at.Depth) calls.RemoveRange(at.Depth, calls.Count - at.Depth);
                while (calls.Count < at.Depth) calls.Add(null);
                if (at.Depth > 0)
                {
                    if (calls[^1] is { } last ? !Goes(last, at) : at.Pc != 0)
                        Wrong(calls[^1] is { } before ? $"it does not follow {Describe(before)}" : "a function starts in the middle");
                    calls[^1] = at;
                }
                if (at.Result == "Finished") fibers.Remove(at.Fiber);
                else fibers[at.Fiber] = (at.AfterDepth, calls);
            }
        }
        if (whole && run.Count != run.Events.Length) problems.Add($"{run.Count} instructions ran and {run.Events.Length} are recorded");
        if (run.Console.Any(write => write.N < 1 || write.N > run.Count)) problems.Add("The console has a write that no instruction made");
        return problems;
    }

    // Whether the one instruction can run after the other in the same frame.
    private bool Goes(Event from, Event to)
    {
        if ((from.Module, from.Fn) != (to.Module, to.Fn) || Instructed(from) is not { } made || Function(to) is not { } code) return false;
        // Where it goes was decided when the finally block was entered.
        if (made.Op == "END_FINALLY") return true;
        int start = code.At(made.Pc), end = code.At(to.Pc);
        // The branches after it are its table.
        if (made.Op == "BR_TABLE" && end > start && code.Instructions[(start + 1)..end].All(one => one.Op == "BR")) return true;
        return to.Pc == made.Target || code.Handlers.Contains(to.Pc) || start + 1 == end;
    }
}

// Two recordings, instruction for instruction or by what the program did.
internal static partial class Comparison
{
    internal sealed record Difference(string What, string Left, string Right);
    internal sealed record Result(int Compared, int Allocations, int Excluded, IReadOnlyList<Difference> Differences, string? Limits);

    // References and fibers are numbered as they appear. Two runs that differ
    // only in when they collect can number them differently, always in pairs.
    private sealed class Pairs
    {
        private readonly Dictionary<string, string> right = new(StringComparer.Ordinal), left = new(StringComparer.Ordinal);
        internal bool Same(string a, string b)
        {
            if (right.TryGetValue(a, out var known) || left.ContainsKey(b)) return known == b;
            right[a] = b;
            left[b] = a;
            return true;
        }
        internal string? Of(string a) => right.GetValueOrDefault(a);
        internal string? From(string b) => left.GetValueOrDefault(b);
    }

    [GeneratedRegex(@"(?<=^|· |= )@\d+(?= )|(?<=^fiber )\d+$")]
    private static partial Regex Numbers { get; }

    // The first place where two runs part.
    internal static Result Exact(Recording a, Recording b, bool ignoreCollections)
    {
        if (a.Execution is not { } left || b.Execution is not { } right)
            throw new InvalidDataException("Both recordings need an execution. Record them with --observe and --execute.");
        if (left.Filter != right.Filter) throw new InvalidDataException("The recordings are of different functions.");
        var (fibers, values) = (new Pairs(), new Pairs());
        var (mine, theirs) = (new Recording.Slots(), new Recording.Slots());
        int allocations = 0, excluded = 0, count = Math.Min(left.Events.Length, right.Events.Length);
        Result Parted(int i, string what, string x, string y) =>
            new(i, allocations, excluded, [new($"Instruction {left.Events[i].N}, {a.Describe(left.Events[i])}: {what}", x, y)], null);
        for (int i = 0; i < count; i++)
        {
            var (x, y) = (left.Events[i], right.Events[i]);
            var (p, q) = (a.Instructed(x), b.Instructed(y));
            if (!fibers.Same($"{x.Fiber}", $"{y.Fiber}") || x.Depth != y.Depth || x.Result != y.Result ||
                a.Function(x)?.Name != b.Function(y)?.Name || (p?.File, p?.Start, p?.Op) != (q?.File, q?.Start, q?.Op))
                return Parted(i, "the runs take different ways", $"{a.Describe(x)} · {x.Result}", $"{b.Describe(y)} · {y.Result}");
            foreach (var before in new[] { true, false })
            {
                mine.Apply(before ? x.Before : x.After, before && x.Snapshot);
                theirs.Apply(before ? y.Before : y.After, before && y.Snapshot);
                // A reference is paired by the slot that holds it, before its own fields.
                foreach (var slot in (before ? x.Before : x.After).Keys.Order(StringComparer.Ordinal).OrderBy(slot => slot[0] == '@').ToArray())
                    if (Differs(slot, slot[0] == '@' ? values.Of(slot) : slot) is { } found) return Parted(i, found.What, found.Left, found.Right);
                foreach (var slot in (before ? y.Before : y.After).Keys.Order(StringComparer.Ordinal))
                    if (Differs(slot[0] == '@' ? values.From(slot) : slot, slot) is { } found) return Parted(i, found.What, found.Left, found.Right);

                Difference? Differs(string? slot, string? other)
                {
                    var (value, peer) = (slot == null ? null : mine.Now.GetValueOrDefault(slot), other == null ? null : theirs.Now.GetValueOrDefault(other));
                    if (value == peer && value?.Contains('@') != true) return null;
                    if (ignoreCollections && (value == null || peer == null) && (slot ?? other)![0] == '@') return null;
                    if (value != null && peer != null && Same(value, peer)) return null;
                    return new($"{slot ?? other} differs {(before ? "before" : "after")} it", value ?? "nothing", peer ?? "nothing");
                }
            }
            if (x.Alloc != y.Alloc) return Parted(i, "the runs allocate differently", x.Alloc + " allocations", y.Alloc + " allocations");
            if (ignoreCollections) excluded += x.Gc + y.Gc;
            else if (x.Gc != y.Gc) return Parted(i, "the runs collect differently. Leave that out with --ignore gc", x.Gc + " collections", y.Gc + " collections");
            allocations += x.Alloc;
        }
        var limits = Limits(a, b);
        List<Difference> differences = [];
        // One that stops at its limit says nothing of what comes after.
        if (left.Events.Length != right.Events.Length && (left.Events.Length < right.Events.Length ? left : right).Whole)
            differences.Add(new($"One run ends after {count} instructions", left.Outcome, right.Outcome));
        else
        {
            if (Written(left, right, left.Whole && right.Whole) is { } written) differences.Add(written);
            if (left.Whole && right.Whole && left.Outcome != right.Outcome) differences.Add(new("The outcomes differ", left.Outcome, right.Outcome));
        }
        return new(count, allocations, excluded, differences, limits);

        // A value that is no longer used can be gone on one side. Using it would trap.
        bool Same(string x, string y)
        {
            if (ignoreCollections && (x.EndsWith("unavailable", StringComparison.Ordinal) || y.EndsWith("unavailable", StringComparison.Ordinal))) return true;
            var (ours, others) = (Numbers.Matches(x), Numbers.Matches(y));
            if (ours.Count != others.Count || Numbers.Replace(x, "") != Numbers.Replace(y, "")) return false;
            for (int i = 0; i < ours.Count; i++)
                if (!(ours[i].Value[0] == '@' ? values : fibers).Same(ours[i].Value, others[i].Value)) return false;
            return true;
        }
    }

    // What the program writes, how it ends, and what it makes sure of. The
    // instructions may differ, as after a change to the compiler.
    internal static Result Behaviour(Recording a, Recording b, bool ignoreChecks)
    {
        List<Difference> differences = [];
        if (a.Execution is { } left && b.Execution is { } right)
        {
            if (Written(left, right, left.Whole && right.Whole) is { } written) differences.Add(written);
            if (left.Whole && right.Whole && left.Outcome != right.Outcome) differences.Add(new("The outcomes differ", left.Outcome, right.Outcome));
        }
        else if (a.Execution != null || b.Execution != null) throw new InvalidDataException("Only one of the recordings has an execution.");
        else if (a.Checks == null || b.Checks == null) throw new InvalidDataException("The recordings have no execution and no compiled checks.");
        if (!ignoreChecks && a.Checks is { } mine && b.Checks is { } theirs)
        {
            foreach (var gone in Without(mine, theirs)) differences.Add(new("A check went", gone.ToString(), "nothing"));
            foreach (var made in Without(theirs, mine)) differences.Add(new("A check came", "nothing", made.ToString()));
        }
        return new(Math.Min(a.Execution?.Count ?? 0, b.Execution?.Count ?? 0), 0, 0, differences, Limits(a, b));

        static IEnumerable<Recording.Check> Without(IReadOnlyList<Recording.Check> all, IReadOnlyList<Recording.Check> taken)
        {
            var left = taken.CountBy(one => one).ToDictionary();
            foreach (var one in all)
                if (left.TryGetValue(one, out var n) && n > 0) left[one] = n - 1;
                else yield return one;
        }
    }

    // Where one run stops early, only as far as both go.
    private static Difference? Written(Recording.Run a, Recording.Run b, bool whole)
    {
        var (x, y) = (a.Output, b.Output);
        int same = x.AsSpan().CommonPrefixLength(y);
        if (same == x.Length && same == y.Length || !whole && (same == x.Length && !a.Whole || same == y.Length && !b.Whole)) return null;
        var line = x.AsSpan(0, same).Count('\n');
        string Of(string text) => text.Split('\n').ElementAtOrDefault(line) is { Length: > 0 } found ? found : "nothing";
        return new($"Line {line + 1} of the output differs", Of(x), Of(y));
    }

    private static string? Limits(Recording a, Recording b)
    {
        var (x, y) = (a.Limits(), b.Limits());
        return x == y ? x
            : string.Join(". ", new[] { x == null ? null : $"{a.Name}: {x}", y == null ? null : $"{b.Name}: {y}" }.Where(one => one != null));
    }
}
