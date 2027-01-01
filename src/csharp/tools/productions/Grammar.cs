using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using RdpgParserInspector;

namespace Caldril.Tools.Productions;

// One line of the list: a production of the grammar, one of its alternatives, a part of it that can be left out or
// repeated. Rule and Alternative are its place in the rules that the generator makes of the grammar, where a part is a rule
// without a name (Shapes).
internal sealed record Entry(string Section, string Production, string Kind, string Text, int Line, int Rule, int Alternative, bool IsRefused);

// The grammar the parser is generated from, as a list of what a source can use of it, in the order it is written.
internal sealed partial class Grammar
{
    internal IReadOnlyList<Entry> Entries { get; }
    internal IReadOnlySet<int> Operators { get; }
    internal IReadOnlySet<int> Unnamed { get; }
    internal IReadOnlyDictionary<int, string> Names { get; }
    internal IReadOnlySet<(int Rule, int Alternative)> Listed { get; }
    internal Shapes Shapes { get; }
    // The productions that each one is written in.
    internal IReadOnlyDictionary<int, IReadOnlyList<int>> PartOf { get; }

    [GeneratedRegex(@"^// =+\n// (?<title>[^\n]+)\n// =+$", RegexOptions.Multiline)]
    private static partial Regex Heading();

    internal Grammar(GrammarCompiler compiled, string source)
    {
        source = source.ReplaceLineEndings("\n");
        var headings = Heading().Matches(source).Select(static at => (at.Index, Title: at.Groups["title"].Value)).ToList();
        string SectionAt(int position) => headings.LastOrDefault(heading => heading.Index <= position).Title ?? "Tokens";
        int LineAt(int position) => source.AsSpan(0, position).Count('\n') + 1;
        var metadata = System.Text.Json.JsonSerializer.SerializeToNode(compiled.Metadata)!;
        var rules = metadata["rules"]!.AsArray().Select(static rule => rule!).Where(static rule => (bool)rule["reachable"]!).ToList();
        (int Start, int End) SpanOf(JsonNode node) => ((int)node["span"]!["start"]!, (int)node["span"]!["end"]!);
        string TextOf(JsonNode node) => Space().Replace(Comment().Replace(source[SpanOf(node).Start..Math.Min(source.Length, SpanOf(node).End)], ""), " ").Trim();

        // Some rules are only there to look ahead, and no source is ever made of them. Others read what TypeScript refuses, to
        // say so in its words.
        var byId = rules.ToDictionary(static rule => (int)rule["id"]!);
        bool Rejects(JsonNode rule) => !(bool)rule["synthetic"]! && source[SpanOf(rule).Start..Math.Min(source.Length, SpanOf(rule).End)].Contains("@reject", StringComparison.Ordinal);
        bool IsRefused(JsonNode production) => production["symbols"]!.AsArray().Any(symbol => (string)symbol!["kind"]! == "Terminal" ? compiled.Tokens[(int)symbol["id"]!] == "Error" : byId.TryGetValue((int)symbol["id"]!, out var to) && (string)symbol["kind"]! == "NonTerminal" && Rejects(to));
        // An expression rule has its operators and suffixes in a table of their own, and what is written of it is its operand.
        var named = rules.Where(static rule => !(bool)rule["synthetic"]!).ToLookup(static rule => (string)rule["name"]!, static rule => (int)rule["id"]!);
        IEnumerable<int> Within(int rule) => byId[rule] is var from && (bool)from["prattRule"]! ? named[Operand().Match(TextOf(from)).Groups["name"].Value]
            : (from["productions"]?.AsArray() ?? []).Where(production => !IsRefused(production!)).SelectMany(static production => production!["symbols"]!.AsArray()).Where(static symbol => (string)symbol!["kind"]! == "NonTerminal").Select(static symbol => (int)symbol!["id"]!);
        var reached = new HashSet<int>();
        var todo = new Stack<int>(rules.Where(rule => (bool)rule["isStart"]! || ((string)rule["name"]!).EndsWith("Suffix", StringComparison.Ordinal)).Select(static rule => (int)rule["id"]!));
        while (todo.TryPop(out var next))
            if (reached.Add(next) && byId.ContainsKey(next))
                foreach (var inner in Within(next)) todo.Push(inner);
        rules.RemoveAll(rule => !reached.Contains((int)rule["id"]!));
        var written = rules.Where(static rule => !(bool)rule["synthetic"]! && !(bool)rule["virtualRule"]!).ToList();
        Operators = written.Where(static rule => (bool)rule["prattRule"]!).Select(static rule => (int)rule["id"]!).ToHashSet();
        Unnamed = rules.Where(static rule => (bool)rule["synthetic"]!).Select(static rule => (int)rule["id"]!).ToHashSet();
        Shapes = new(byId.Where(static rule => rule.Value["productions"] is not null).ToDictionary(static rule => rule.Key, rule => (IReadOnlyList<IReadOnlyList<Symbol>>)[.. rule.Value["productions"]!.AsArray().Select(production =>
            (IReadOnlyList<Symbol>)[.. production!["symbols"]!.AsArray().Select(symbol => ((string)symbol!["kind"]!, (int)symbol["id"]!) switch
            {
                ("Terminal", var id) => new Symbol(SymbolKind.Token, ~id),
                ("NonTerminal", var id) => new Symbol((bool)byId[id]["synthetic"]! ? SymbolKind.Part : SymbolKind.Rule, id),
                ("Epsilon", _) => new Symbol(SymbolKind.Nothing, 0),
                var (kind, _) => throw new InvalidOperationException($"a symbol is of the kind {kind}"),
            })])]), Operators, Operators.Concat(Operators.SelectMany(Within)).ToHashSet());
        Names = written.ToDictionary(static rule => (int)rule["id"]!, static rule => (string)rule["name"]!);
        var partOf = written.ToDictionary(static rule => (int)rule["id"]!, static _ => new List<int>());
        foreach (var rule in written)
        {
            // Through the rules without a name that it is written with.
            var (seen, more) = (new HashSet<int>(), new Stack<int>([(int)rule["id"]!]));
            while (more.TryPop(out var next))
                if (seen.Add(next) && byId.ContainsKey(next))
                    foreach (var symbol in Within(next))
                        if (Unnamed.Contains(symbol)) more.Push(symbol);
                        else if (seen.Add(~symbol) && partOf.TryGetValue(symbol, out var uses)) uses.Add((int)rule["id"]!);
        }
        PartOf = partOf.ToDictionary(static at => at.Key, static at => (IReadOnlyList<int>)at.Value);
        List<Entry> entries = [];
        foreach (var rule in written.OrderBy(rule => SpanOf(rule).Start))
        {
            var (name, id, span) = ((string)rule["name"]!, (int)rule["id"]!, SpanOf(rule));
            var refused = Rejects(rule);
            entries.Add(new(SectionAt(span.Start), name, "production", name, LineAt(span.Start), id, -1, refused));
            // What is written in brackets, braces or parentheses inside it has a rule of its own, without a name.
            var parts = rules.Where(other => other == rule || (bool)other["synthetic"]! && SpanOf(other) is var inner && inner.Start >= span.Start && inner.End <= span.End).ToList();
            foreach (var part in parts)
                if (!(bool)part["prattRule"]! && part["productions"] is JsonArray { Count: > 1 } alternatives)
                    foreach (var alternative in alternatives.Select(static at => at!).Where(static at => at["symbols"]!.AsArray().Any(static symbol => (string)symbol!["kind"]! != "Epsilon")))
                        entries.Add(new(SectionAt(span.Start), name, part == rule ? "alternative" : "part", TextOf(alternative), LineAt(SpanOf(alternative).Start), (int)part["id"]!, (int)alternative["index"]!, refused || IsRefused(alternative)));
        }
        // The operators that are only a token. One with more to it is a production.
        var tokens = metadata["tokens"]!.AsArray().Where(static token => token!["spelling"] is not null).ToLookup(static token => ((string)token!["spelling"]!).Trim('"'), static token => (int)token!["id"]!);
        foreach (Match level in Level().Matches(source))
            foreach (Match fixity in Fixity().Matches(source, level.Index).TakeWhile(at => at.Index < level.Index + level.Length))
                foreach (Match spelling in Spelling().Matches(source, fixity.Groups["tokens"].Index).TakeWhile(at => at.Index < fixity.Index + fixity.Length))
                    foreach (var token in tokens[spelling.Groups["text"].Value].Take(1))
                        entries.Add(new("Expression operators", level.Groups["name"].Value, "operator", fixity.Groups["kind"].Value == "prefix" ? $"{spelling.Groups["text"].Value} x" : $"x {spelling.Groups["text"].Value} y",
                            LineAt(spelling.Index), ~token, fixity.Groups["kind"].Value == "prefix" ? Counter.Prefix : Counter.Infix, false));
        Entries = [.. entries.DistinctBy(static entry => (entry.Rule, entry.Alternative))];
        Listed = Entries.Select(static entry => (entry.Rule, entry.Alternative)).ToHashSet();
    }

    [GeneratedRegex(@"@level (?<name>\w+)\s*\{[^{}]*(\{[^{}]*\}[^{}]*)*\}")]
    private static partial Regex Level();
    [GeneratedRegex(@"@(?<kind>left|right|prefix)\b[^:]*:(?<tokens>[^;]*);")]
    private static partial Regex Fixity();
    [GeneratedRegex("\"(?<text>[^\"]+)\"")]
    private static partial Regex Spelling();
    [GeneratedRegex(@"= (?<name>\w+) ?;?$")]
    private static partial Regex Operand();
    [GeneratedRegex(@"//[^\n]*")]
    private static partial Regex Comment();
    [GeneratedRegex(@"\s+")]
    private static partial Regex Space();
}
