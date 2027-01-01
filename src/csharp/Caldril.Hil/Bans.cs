using System.Collections.Concurrent;
using System.Reflection;
namespace Caldril.Hil;

public enum BanKind
{
    // A program that has it is refused.
    Refuse,
    // The program is taken, and it stops where the thing is not so when it runs.
    Check,
    // Not in question.
    Form,
}

// One thing asked of a step: that one of the values is among what Traits says of it by this word, or that none is.
public sealed record Condition(string Word, IReadOnlyList<string> Values, bool IsNot)
{
    public bool Holds(IReadOnlyList<string> traits)
    {
        foreach (var trait in traits)
            if (trait.Length > Word.Length && trait[Word.Length] == ' ' && trait.StartsWith(Word, StringComparison.Ordinal))
                foreach (var value in Values)
                    if (value.EndsWith('*') ? trait.AsSpan(Word.Length + 1).StartsWith(value.AsSpan(..^1), StringComparison.Ordinal) : trait.AsSpan(Word.Length + 1).SequenceEqual(value))
                        return !IsNot;
        return IsNot;
    }

    public override string ToString() => $"{(IsNot ? "not " : "")}{Word} {string.Join(" | ", Values)}";
}

// Something the language allows that Caldril could do without. A ban only ever refuses: what it leaves means what
// TypeScript says. Settles is what an operation relies on that nothing left in the program can break, once the ban
// and the others that settle the same are all in force.
// Level is the first of the four that refuses it, 2 to 4, and null where none does.
public sealed record Ban(string Name, BanKind Kind, string Why, string Example, Relies Settles, int? Level, IReadOnlyList<IReadOnlyList<Condition>> When)
{
    public string Description { get; init; } = "";
    public string Instead { get; init; } = "";
    public IReadOnlyDictionary<string, (string Description, string Instead)> Messages { get; init; } =
        new Dictionary<string, (string, string)>(StringComparer.Ordinal);
    public bool IsRefusedAt(int level) => Level <= level;
    public bool Finds(Op op) => Finds(Traits.Of(op));
    public bool Finds(IReadOnlyList<string> traits) => When.Any(all => all.All(one => one.Holds(traits)));
}

// The candidates, as Bans.txt defines them. They are asked of finished HIL, one operation at a time, so what each would
// cost can be seen before any is chosen (Report), and none of them is needed to compile a program.
public static class Bans
{
    private static readonly IReadOnlyList<Ban> written = Read(Written);
    public static IReadOnlyList<Ban> All { get; } = [.. written.Where(static ban => ban.Kind != BanKind.Form)];
    // Forms that are not in question. How often they are used says what a runtime has to be good at.
    public static IReadOnlyList<Ban> Forms { get; } = [.. written.Where(static ban => ban.Kind == BanKind.Form)];

    public static string Written
    {
        get
        {
            using var text = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Bans.txt")!);
            return text.ReadToEnd();
        }
    }

    // A word or a value that nothing can have is refused: a ban that never finds anything looks like one that costs nothing.
    public static IReadOnlyList<Ban> Read(string text)
    {
        List<Ban> bans = [];
        List<IReadOnlyList<Condition>> when = [];
        foreach (var (line, at) in text.ReplaceLineEndings("\n").Split('\n').Select(static (line, at) => (line.Trim(), at + 1)))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var (word, rest) = line.IndexOf(' ', StringComparison.Ordinal) is > 0 and var space ? (line[..space], line[(space + 1)..].Trim()) : (line, "");
            Exception Wrong(string what) => new FormatException($"line {at}: {what}: {line}");
            if (rest.Length == 0) throw Wrong("nothing is said after the first word");
            if (word is "ban" or "check" or "form")
            {
                if (bans.Exists(ban => ban.Name == rest)) throw Wrong("there is one of this name already");
                bans.Add(new(rest, word switch { "ban" => BanKind.Refuse, "check" => BanKind.Check, _ => BanKind.Form }, "", "", Relies.None, null, when = []));
                continue;
            }
            if (bans.Count == 0) throw Wrong("it belongs to no ban");
            bans[^1] = word switch
            {
                "message" => Message(bans[^1], rest, Wrong),
                "describe" => bans[^1] with { Description = rest },
                "instead" => bans[^1] with { Instead = rest },
                "why" => bans[^1] with { Why = rest },
                "like" => bans[^1] with { Example = rest },
                "settles" => bans[^1] with { Settles = Enum.GetValues<Relies>().FirstOrDefault(fact => fact != Relies.None && Traits.Word(fact) == rest) is not Relies.None and var fact ? fact : throw Wrong("there is no such fact") },
                "from" => bans[^1] with { Level = rest is "2" or "3" or "4" ? rest[0] - '0' : throw Wrong("the levels that refuse something are 2, 3 and 4") },
                "when" => bans[^1],
                _ => throw Wrong("the line begins with none of the words that are read"),
            };
            if (word == "when") when.Add([.. rest.Split(';', StringSplitOptions.TrimEntries).Select(condition => One(condition, Wrong))]);
        }
        return bans.Find(static ban => ban.When.Count == 0) is { } empty ? throw new FormatException($"`{empty.Name}` does not say when") : bans;
    }

    // spec: CMP-HIL-001(2). Wording never changes the conditions of a refusal.
    private static Ban Message(Ban ban, string text, Func<string, Exception> wrong)
    {
        if (text.Split('|', StringSplitOptions.TrimEntries) is not [var key, { Length: > 0 } description, { Length: > 0 } advice] ||
            key.Split(' ') is not (["constructor"] or ["form" or "kind" or "member", { Length: > 0 }]))
            throw wrong("expected a message selector, description and alternative");
        var messages = new Dictionary<string, (string, string)>(ban.Messages, StringComparer.Ordinal);
        if (!messages.TryAdd(key, (description, advice))) throw wrong("duplicate message selector");
        return ban with { Messages = messages };
    }

    private static Condition One(string text, Func<string, Exception> wrong)
    {
        var isNot = text.StartsWith("not ", StringComparison.Ordinal);
        if (isNot) text = text[4..].TrimStart();
        var word = Traits.Words.Select(static one => one.Word).FirstOrDefault(word => text.StartsWith(word + " ", StringComparison.Ordinal)) ?? throw wrong($"nothing is known by the first word of `{text}`");
        var values = text[(word.Length + 1)..].Split(" | ", StringSplitOptions.TrimEntries);
        if (values.FirstOrDefault(value => value.Length == 0 || Traits.Of(word) is { } known && !value.EndsWith('*') && !known.Contains(value)) is { } unknown) throw wrong($"`{word}` is never `{unknown}`");
        return new(word, values, isNot);
    }

    // spec: CMP-HIL-001(2). Reports can also ask about lower levels.
    // spec: CMP-HIL-006(1)
    public static IEnumerable<Ban> Refusals(Op op, int level) =>
        Of(op).Where(ban => ban.IsRefusedAt(level));

    // The bans that find something in a step. Many steps are alike, and each kind is asked once.
    internal static IReadOnlyList<Ban> Of(Op op)
    {
        var traits = Traits.Of(op);
        return found.GetOrAdd(string.Join('\n', traits), static (_, traits) => [.. written.Where(ban => ban.Finds(traits))], traits);
    }

    private static readonly ConcurrentDictionary<string, IReadOnlyList<Ban>> found = [];
}
