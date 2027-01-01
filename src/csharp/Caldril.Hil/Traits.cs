using System.Collections.Concurrent;
namespace Caldril.Hil;

// What can be asked of one step of a program, as words. A ban is made of these (Bans.txt), and so is the table that says
// how often each kind of step is there: what has no word here cannot be banned.
public static class Traits
{
    // The words, in the order they are written.
    public static IReadOnlyList<(string Word, string Meaning)> Words { get; } =
    [
        ("does", "What the step does."),
        ("how", "In which way: what an operator works on, what a claim is written as, why a view is doubted, what a variable is declared with."),
        ("by", "The operator, or the kind of loop."),
        ("name", "The name of the library or the host that it uses, and `__proto__` where it is the member."),
        ("on", "The name from outside the program whose member it is."),
        ("type", "What the value can be. For a step with two values, what either of them can be."),
        ("to", "What the program says that the value is, with `as` or `!`."),
        ("with", "What an object, a list or a call is made of."),
        ("calls", "What the program shows of the function that runs."),
        ("library", "The function of the library that runs."),
        ("asks", "The grant it needs from the host."),
        ("is", "What else is known of it."),
        ("relies on", "What it takes to be so, without anything having made sure."),
        ("in", "The form of TypeScript that asks for the value: the `if` around a condition, the call around an argument."),
        ("origin", "A syntax or library use that the operation alone does not distinguish."),
        ("form", "The form of TypeScript that the step is written as."),
    ];

    private static readonly ConcurrentDictionary<OpKind, string> kinds = [];
    private static readonly (Kinds Kind, string Word)[] types =
    [
        (Kinds.Undefined, "undefined"), (Kinds.Null, "null"), (Kinds.Boolean, "boolean"), (Kinds.Number, "number"), (Kinds.BigInt, "bigint"), (Kinds.String, "text"), (Kinds.Symbol, "symbol"),
        (Kinds.Object, "object"), (Kinds.Function, "function"), (Kinds.Array, "array"), (Kinds.Unknown, "unknown"), (Kinds.Any, "any"),
    ];
    private static readonly (Relies Fact, string Word)[] facts =
    [
        (Relies.PlainMember, "plain data"), (Relies.DeclaredMember, "the declared member"), (Relies.FixedGlobal, "the global"), (Relies.InRange, "the range"), (Relies.KeyPresent, "the key"),
        (Relies.Unchanged, "the test"), (Relies.AllShown, "all members"), (Relies.Converts, "the conversion"), (Relies.ClaimHolds, "the claim"), (Relies.ViewHolds, "the view"), (Relies.HasObject, "the object"), (Relies.FirstValue, "the first value"), (Relies.PredicateHolds, "the type test"), (Relies.OverloadHolds, "the overload"),
        (Relies.NoHoles, "every item"), (Relies.SameLength, "the length"), (Relies.LibraryHolds, "the library"),
    ];

    public static string Word(OpKind kind) => kinds.GetOrAdd(kind, static kind => string.Concat(kind.ToString().Select(static (letter, at) => at > 0 && char.IsUpper(letter) ? " " + char.ToLowerInvariant(letter) : char.ToLowerInvariant(letter).ToString())));
    public static string Word(Relies fact) => facts.Single(one => one.Fact == fact).Word;

    // The values that a word can have, where there is a list of them.
    internal static IReadOnlyCollection<string>? Of(string word) => word switch
    {
        "does" => [.. Enum.GetValues<OpKind>().Select(Word)],
        "type" or "to" => [.. types.Select(static one => one.Word)],
        "relies on" => [.. facts.Select(static one => one.Word)],
        _ => null,
    };

    // The value goes from one place to another, or is asked whether it is true: what matters is who asks.
    private static bool IsAsked(Op op) => op.Kind is OpKind.Truth or OpKind.View || op is { Kind: OpKind.Claim, Detail: "any" };

    // Each as "word value", in the order of Words. Two steps with the same are the same to every ban.
    public static IReadOnlyList<string> Of(Op op)
    {
        List<string> said = ["does " + Word(op.Kind)];
        if (op.Detail is { } detail && op.Kind is OpKind.Claim or OpKind.View or OpKind.Binary or OpKind.Call or OpKind.Read or OpKind.ReadAt or OpKind.ReadAccessor or OpKind.Write or OpKind.WriteAt or OpKind.WriteAccessor) said.Add("how " + op.Detail);
        if (op is { Kind: OpKind.Declare, Variable: { } variable }) said.Add("how " + variable.Kind.ToString().ToLowerInvariant());
        if (op.Kind is OpKind.Unary or OpKind.Binary or OpKind.Same or OpKind.LooselySame or OpKind.ForEach) said.Add("by " + op.Name);
        // A name of the program itself says nothing to a ban, and there is no end to them.
        if (op.Kind == OpKind.Global && !op.IsOpen && !op.Name!.Contains('#', StringComparison.Ordinal) || op.Kind is OpKind.Read or OpKind.Write && op.Name == "__proto__") said.Add("name " + op.Name);
        if (op.Operands is [Operand.Outside outside, ..]) said.Add("on " + (outside.Name.Contains('"', StringComparison.Ordinal) ? "a module" : outside.Name));
        var values = op.Kind switch
        {
            _ when op.From is { } from => from.Kinds,
            OpKind.Unary or OpKind.Binary or OpKind.Same or OpKind.LooselySame => op.Operands.Aggregate(Kinds.None, static (kinds, one) => kinds | one.TypeOf.Kinds),
            OpKind.Read or OpKind.ReadAt or OpKind.Write or OpKind.WriteAt or OpKind.Delete or OpKind.ForEach or OpKind.Items or OpKind.Await or OpKind.Throw or OpKind.TypeOf when op.Operands is [not Operand.Outside, ..] => op.Operands[0].TypeOf.Kinds,
            _ => Kinds.None,
        };
        foreach (var (kind, word) in types)
            if (values.HasFlag(kind)) said.Add("type " + word);
        if (op.Kind == OpKind.Claim)
            foreach (var (kind, word) in types)
                if (op.Result!.Type.Kinds.HasFlag(kind)) said.Add("to " + word);
        foreach (var kind in op.Parts.Select(static part => part.Kind).Where(static kind => kind is not (PartKind.Item or PartKind.Member or PartKind.Prototype or PartKind.Text)).Distinct().Order())
            said.Add("with " + Word(kind));
        if (op.Parts.Any(static part => part.Kind == PartKind.Prototype || part.Name == "__proto__")) said.Add("with __proto__");
        if (op.Target is { } target)
        {
            said.Add("calls " + Word(target));
            if (target is Target.Library library) said.Add("library " + library.Name);
        }
        if (Grants.Of(op) is { } grant) said.Add("asks " + grant);
        // spec: CMP-HIL-005(3). A literal set can be rechecked by value.
        if (op.CheckLiteral && op.Relies.HasFlag(Relies.Unchanged)) said.Add("is a literal test");
        if (op.IsOpen) said.Add("is open");
        if (op.StartsFiber) said.Add("is a fiber started");
        if (op.RunsLater) said.Add("is run later");
        if (op.Class?.BaseText is not null && op.Kind == OpKind.Class) said.Add("is derived");
        if (op.Kind == OpKind.Class && op.Class!.IsMadeAnew) said.Add("is made anew");
        if (op.Kind == OpKind.Function && op.Function!.Captures.Count > 0) said.Add("is capturing");
        if (op.Kind == OpKind.Function && op.Function!.IsAsync) said.Add("is async");
        if (op.Kind == OpKind.Function && op.Function!.IsGenerator) said.Add("is a generator");
        if (op.Variable is { IsCaptured: true, Changes: true }) said.Add("is shared with a function");
        foreach (var (fact, word) in facts)
            if (op.Relies.HasFlag(fact)) said.Add("relies on " + word);
        if (IsAsked(op) && op.At.In is { } around) said.Add("in " + around);
        if (op.PatternError != null) said.Add("origin unsupported pattern");
        if (op.PatternError?.Code == "legacy syntax") said.Add("origin legacy syntax");
        if (op.At.Origin is { } origin) said.Add("origin " + origin);
        if (op.At.Form is { } form) said.Add("form " + form);
        return said;
    }

    private static string Word(PartKind kind) => kind == PartKind.Computed ? "computed key" : kind.ToString().ToLowerInvariant();

    private static string Word(Target target) => target switch
    {
        Target.One or Target.OneOf { Functions.Count: 1 } => "a known function",
        Target.OneOf { Functions.Count: > 1 } => "one of several methods",
        Target.Through => "through an interface",
        Target.Value => "a function value",
        Target.Library => "the library",
        Target.Package => "a package",
        _ => "something not known",
    };
}
