using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Rdpg.Runtime;
using RdpgParserInspector;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.Tools.Hil;
using Caldril.Tools.Productions;
using Caldril.TypeScript.Frontend;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Syntax.Generated;

// productions <name>=<list of files or directory of cases>... --out <file>: which productions of the grammar, which of
// their alternatives and which operators the sources use. The parser is the one of the compiler, generated once more from
// the same grammar with its observer in place, and each file has to give the same nodes from both.
// --errors <directory>: TypeScript's records of the errors of its cases, to tell what it refuses from what it takes.
var expected = Array.IndexOf(args, "--errors") is >= 0 and var errorsAt ? new Expected(args[errorsAt + 1]) : null;
if (expected is not null) args = [.. args[..Array.IndexOf(args, "--errors")], .. args[(Array.IndexOf(args, "--errors") + 2)..]];
var outPath = args is [.., "--out", var path] ? path : "";
if (args is not (["tree", _] or ["touched", _, _, "--out", _] or ["shares", _, .., "--out", _]) && (outPath.Length == 0 || args.Length < 3))
{
    Console.Error.WriteLine("productions <name>=<file with a path on each line, or directory of TypeScript's cases>... --out <file>");
    return 2;
}
using var resource = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("TypeScript.ebnf")!);
var source = resource.ReadToEnd();
var written = Path.Combine(Path.GetTempPath(), $"productions-{Environment.ProcessId}.ebnf");
File.WriteAllText(written, source);
using var compiled = GrammarCompiler.Build(written);
File.Delete(written);
foreach (var (id, name) in compiled.Tokens)
    if (Enum.GetName((TokenKind)id) != name) throw new InvalidOperationException($"token {id} is {name} here and {(TokenKind)id} in the compiler");
var grammar = new Grammar(compiled, source);
if (args is ["tree", var shownPath])
{
    Show(Read(new(shownPath, File.ReadAllText(shownPath)), out _).Whole, 0);
    foreach (var (rule, uses) in grammar.PartOf.OrderBy(static at => at.Value.Count)) Console.WriteLine($"{uses.Count} {grammar.Names[rule]}: {string.Join(", ", uses.Take(6).Select(use => grammar.Names[use]))}");
    return 0;

    void Show(Made made, int depth)
    {
        Console.WriteLine($"{new string(' ', 2 * depth)}{grammar.Names.GetValueOrDefault(made.Kind, "")} {made.Start}-{made.End} {string.Join("  ", made.Lines.Where(line => line.Rule != made.Kind || line.Alternative != -1).Select(line => $"[{grammar.Entries.FirstOrDefault(entry => (entry.Rule, entry.Alternative) == (line.Rule, line.Alternative))?.Text} @{line.Start}-{line.End}]"))}");
        foreach (var inner in made.Inner) Show(inner, depth + 1);
    }
}
// touched <steps> <root> --out <file>: which productions the steps of a repository's files sit on.
if (args is ["touched", var stepsPath, var among, ..])
{
    var (found, kinds) = Touched.Load(stepsPath);
    var touched = new Touched(grammar);
    var clock = Stopwatch.StartNew();
    var waiting = new ConcurrentQueue<(string File, List<(int, int, int)> Steps)>(found);
    var failures = new ConcurrentQueue<string>();
    var threads = Enumerable.Range(0, int.TryParse(Environment.GetEnvironmentVariable("AT_ONCE"), out var most) ? most : 3).Select(_ => new Thread(() =>
    {
        while (waiting.TryDequeue(out var next))
            try
            {
                var text = File.ReadAllText(Path.Combine(among, next.File));
                touched.Add(next.File, text, Read(new(next.File, text), out SyntaxTree _), next.Steps, kinds);
            }
            catch (Exception error) when (error is not OutOfMemoryException) { failures.Enqueue($"{next.File}: {error.GetBaseException().GetType().Name} {error.GetBaseException().Message.Split((char)10)[0]}"); }
    }, 256 * 1024 * 1024)).ToList();
    threads.ForEach(static thread => thread.Start());
    threads.ForEach(static thread => thread.Join());
    touched.Save(outPath);
    Console.WriteLine($"{touched.Summary}, {failures.Count} failed, {clock.Elapsed.TotalSeconds:F0} s");
    foreach (var failure in failures.Take(10)) Console.WriteLine("    ! " + failure);
    return 0;
}
// shares <touched>... --out <file>: what each level refuses of each form of the grammar, over what `touched` wrote.
if (args is ["shares", ..])
{
    var shares = new Shares(grammar);
    foreach (var one in args[1..^2]) shares.Add(one);
    File.WriteAllText(outPath, shares.Text());
    return 0;
}
var sets = new List<object>();
var watch = Stopwatch.StartNew();
foreach (var argument in args[..^2])
{
    var (name, from) = (argument[..argument.IndexOf('=', StringComparison.Ordinal)], argument[(argument.IndexOf('=', StringComparison.Ordinal) + 1)..]);
    var tally = new Tally();
    var queue = new ConcurrentQueue<(string Shown, string Path, bool IsCase)>(Directory.Exists(from)
        ? Directory.EnumerateFiles(from, "*.*", SearchOption.AllDirectories).Where(static file => file.EndsWith(".ts", StringComparison.Ordinal) || file.EndsWith(".tsx", StringComparison.Ordinal)).Order(StringComparer.Ordinal).Select(file => (Path.GetRelativePath(from, file), file, true))
        : File.ReadLines(from).Select(static line => line.Split('\t')).Select(static at => (at[0], at[1], false)));
    // A deep source needs a deep stack.
    var workers = Enumerable.Range(0, int.TryParse(Environment.GetEnvironmentVariable("AT_ONCE"), out var many) ? many : 3).Select(_ => new Thread(() =>
    {
        while (queue.TryDequeue(out var file))
            foreach (var unit in file.IsCase ? Cases.Units(Path.GetFileName(file.Path), File.ReadAllText(file.Path), out Dictionary<string, string> _) : [new(file.Path, File.ReadAllText(file.Path))])
                One(tally, file.Shown, unit, file.IsCase ? expected?.Lines(file.Path, unit.Path, unit.Text) : null);
    }, 256 * 1024 * 1024)).ToList();
    workers.ForEach(static worker => worker.Start());
    workers.ForEach(static worker => worker.Join());
    Console.WriteLine($"{name}: {tally.Files:N0} files, {tally.Refused:N0} of them with syntax errors, {tally.Nodes:N0} nodes, {tally.Differences.Count} differ between the two parsers, {tally.Failures.Count} failed, {watch.Elapsed.TotalSeconds:F0} s");
    foreach (var line in tally.Differences.Concat(tally.Failures).Take(12)) Console.WriteLine("    ! " + line);
    var valid = tally.Valid;
    Console.WriteLine($"    used: {grammar.Entries.Count(entry => !entry.IsRefused && valid.ContainsKey((entry.Rule, entry.Alternative)))} of {grammar.Entries.Count(static entry => !entry.IsRefused)}, and {valid.Keys.Count(static key => key.Rule < 0)} operators");
    sets.Add(new { name, files = tally.Files, refused = tally.Refused, nodes = tally.Nodes, differ = tally.Differences.Count + tally.Failures.Count, taken = valid.Select(static at => new object?[] { at.Key.Rule, at.Key.Alternative, at.Value.Times, at.Value.Files, at.Value.Path, at.Value.Line, at.Value.Shown, at.Value.Becomes.OrderByDescending(static kind => kind.Value).Select(static kind => kind.Key), at.Value.Right }), wrong = tally.InErrors });
}
File.WriteAllText(outPath, JsonSerializer.Serialize(new
{
    entries = grammar.Entries.Select(entry => new object[] { entry.Section, entry.Production, entry.Kind, entry.Text, entry.Line, entry.Rule, entry.Alternative, entry.IsRefused, true }),
    partOf = grammar.PartOf.ToDictionary(at => grammar.Names[at.Key], at => at.Value.Select(rule => grammar.Names[rule])),
    tokens = compiled.Tokens.Select(static token => new object[] { token.Key, token.Value }),
    sets,
}, Touched.AsWritten));
return 0;

Counter Read(TypeScriptSourceFile unit, out SyntaxTree tree)
{
    tree = SyntaxParser.Parse(new SourceId(1), unit.Text, new DiagnosticBag(1000), path: unit.Path)!;
    return Observed(unit.Text, tree);
}

// Reads it once more, with the parser that says what it takes.
Counter Observed(string text, SyntaxTree tree)
{
    // The words that are names here, as the compiler's own parser reads them.
    var contextual = text.Contains("await", StringComparison.Ordinal) || text.Contains("yield", StringComparison.Ordinal);
    var names = contextual ? ContextualWords.IdentifierStarts(tree.Root, tree.Tokens, tree.ModuleOptions) : null;
    var tokens = tree.Tokens.Select(token => new LexToken((ushort)(names?.Contains(token.Span.Start) == true ? TokenKind.Identifier : token.Kind), token.Span.Start, token.Span.Length, token.NewlineBefore)).ToArray();
    var counter = new Counter(grammar);
    compiled.ParseTokens(new TokenBuffer(tokens, (ushort)TokenKind.EndOfInput), counter, counter, [ParseLimits.WorkFor(tokens.Length), 0], new long[3]);
    return counter;
}

void One(Tally tally, string shown, TypeScriptSourceFile unit, IReadOnlySet<int>? wrong)
{
    var text = unit.Text;
    try
    {
        var diagnostics = new DiagnosticBag(1000);
        var tree = SyntaxParser.Parse(new SourceId(1), text, diagnostics, path: unit.Path);
        var isValid = tree is not null && !diagnostics.HasErrors;
        // PRODUCTIONS_ERRORS=1 says where each source with a syntax error has its first.
        if (!isValid && Environment.GetEnvironmentVariable("PRODUCTIONS_ERRORS") == "1" && diagnostics.Freeze().Items.First(static item => item.IsError) is var first)
            Console.WriteLine($"{shown}:{text.AsSpan(0, first.Span.Start).Count('\n') + 1}:{first.Span.Start - text.LastIndexOf('\n', Math.Max(0, first.Span.Start - 1))}: {first.Message}");
        if (tree is null)
        {
            tally.Refuse([]);
            return;
        }
        var counter = Observed(text, tree);
        if (!isValid || !counter.IsWhole)
        {
            tally.Refuse(counter.Taken.Keys);
            return;
        }
        if (counter.Unknown.Count > 0) tally.Differences.Enqueue($"{shown}: the children of {string.Join(", ", counter.Unknown.Distinct().Take(5).Select(rule => grammar.Names.GetValueOrDefault(rule, rule.ToString(System.Globalization.CultureInfo.InvariantCulture))))} fit no way through it");
        var ours = new Dictionary<int, int>();
        var places = new Dictionary<(int Start, int End), List<int>>();
        var todo = new Stack<SyntaxNode>([tree.Root]);
        while (todo.TryPop(out var node))
        {
            ours[(int)node.Kind] = ours.GetValueOrDefault((int)node.Kind) + 1;
            if (node != tree.Root && node.Span.Length > 0) (places.TryGetValue((node.Span.Start, node.Span.End), out var here) ? here : places[(node.Span.Start, node.Span.End)] = []).Add((int)node.Kind);
            foreach (var child in node.Children)
                if (child.Node is { } inner) todo.Push(inner);
        }
        if (ours.FirstOrDefault(at => counter.Kinds.GetValueOrDefault(at.Key) != at.Value) is { Value: > 0 } other)
            tally.Differences.Enqueue($"{shown}: {(NodeKind)other.Key} is there {other.Value} times, and {counter.Kinds.GetValueOrDefault(other.Key)} times with the observer");
        // The node of TypeScript that stands at the same place, the outermost where there are several.
        var file = AstBuilder.Build(unit.Path, text, tree, asWritten: true);
        var becomes = new Dictionary<int, Dictionary<string, int>> { [(int)tree.Root.Kind] = new() { [nameof(SourceFile)] = 1 } };
        var pending = new Stack<Node>([file]);
        while (pending.TryPop(out var node))
        {
            if (node is not SourceFile && places.Remove((ErrorRanges.GetTokenPosOfNode(node, file), node.End), out var rules))
                foreach (var rule in rules)
                {
                    var kinds = becomes.TryGetValue(rule, out var known) ? known : becomes[rule] = [];
                    kinds[node.Kind.ToString()] = kinds.GetValueOrDefault(node.Kind.ToString()) + 1;
                }
            foreach (var child in node.Children) pending.Push(child);
        }
        tally.Accept(shown, text, counter, becomes, wrong);
    }
    catch (Exception error) when (error is not OutOfMemoryException)
    {
        tally.Failures.Enqueue($"{shown}: {error.GetBaseException().GetType().Name} {error.GetBaseException().Message.Split((char)10)[0]} {(error.GetBaseException().StackTrace ?? "").Split((char)10)[0].Trim()}");
    }
}

internal sealed class Used
{
    // How many of them TypeScript finds no grammar error in.
    internal long Times, Right;
    internal int Files, Line, Size = int.MaxValue;
    internal string Path = "";
    // The lines of the example: what is before it in them, the example, and what is after.
    internal string[] Shown = [];
    internal Dictionary<string, int> Becomes { get; } = [];
}

internal sealed class Tally
{
    private readonly Lock key = new();
    internal int Files, Refused;
    internal long Nodes;
    internal Dictionary<(int Rule, int Alternative), Used> Valid { get; } = [];
    // What stands in a source that has syntax errors, which says nothing about how it should be read.
    internal int InErrors { get; private set; }
    internal ConcurrentQueue<string> Differences { get; } = [];
    internal ConcurrentQueue<string> Failures { get; } = [];

    internal void Refuse(IEnumerable<(int, int)> taken)
    {
        lock (key)
        {
            (Files, Refused, InErrors) = (Files + 1, Refused + 1, InErrors + taken.Count());
        }
    }

    internal static int SizeOf(string text, int start, int end) => Around(text, start, end) is var (from, to) && end > start ? to - from + (end - start) : int.MaxValue - 1;

    // The whole lines that it stands on, and one before and after where they are short.
    private static (int From, int To) Around(string text, int start, int end)
    {
        var from = start == 0 ? 0 : text.LastIndexOf('\n', start - 1) + 1;
        var to = text.IndexOf('\n', Math.Min(end, text.Length));
        return (from, to < 0 ? text.Length : to);
    }

    internal static string[] Lines(string text, int start, int end)
    {
        var (from, to) = Around(text, start, end);
        if (from > 0 && to - from < 300) from = from < 2 ? 0 : text.LastIndexOf('\n', from - 2) + 1;
        if (to < text.Length && to - from < 300) to = text.IndexOf('\n', to + 1) is >= 0 and var next ? next : text.Length;
        string Cut(string part, int most, bool isEnd) => part.Length <= most ? part : isEnd ? "…" + part[^most..] : part[..most] + "…";
        var form = text[start..end];
        return [Cut(text[from..start], 200, isEnd: true), form.Length <= 700 ? form : form[..500] + "\n…\n" + form[^150..], Cut(text[end..to], 200, isEnd: false)];
    }

    internal void Accept(string path, string text, Counter counter, Dictionary<int, Dictionary<string, int>> becomes, IReadOnlySet<int>? wrong)
    {
        var refused = new Dictionary<(int, int), int>();
        if (wrong is { Count: > 0 })
        {
            var todo = new Stack<Made>(counter.Whole.Inner);
            while (todo.TryPop(out var made))
            {
                if (IsWrong(made.Start, made.End))
                    foreach (var (rule, alternative, _, _) in made.Lines) refused[(rule, alternative)] = refused.GetValueOrDefault((rule, alternative)) + 1;
                foreach (var inner in made.Inner) todo.Push(inner);
            }
        }
        bool IsWrong(int start, int end)
        {
            if (wrong is not { Count: > 0 }) return false;
            var first = text.AsSpan(0, Math.Min(start, text.Length)).Count('\n') + 1;
            var last = first + (end > start ? text.AsSpan(start, Math.Min(end, text.Length) - start).Count('\n') : 0);
            return wrong.Any(line => line >= first && line <= last);
        }
        lock (key)
        {
            Files++;
            Nodes += counter.Nodes;
            foreach (var (at, (times, start, end)) in counter.Taken)
            {
                var used = Valid.TryGetValue(at, out var known) ? known : Valid[at] = new();
                used.Times += times;
                used.Files++;
                used.Right += Math.Max(0, times - refused.GetValueOrDefault(at));
                // The shortest there is, on a line of its own length: a form is easier to see in little around it.
                // One that is wrong is shown only where there is no other.
                var size = SizeOf(text, start, end) is var length && IsWrong(start, end) ? (length >> 2) + int.MaxValue / 2 : length >> 1;
                if (size < used.Size) (used.Path, used.Line, used.Size, used.Shown) = (path, text.AsSpan(0, Math.Min(start, text.Length)).Count('\n') + 1, size, Lines(text, start, end));
                if (at.Alternative == -1 && becomes.TryGetValue(at.Rule, out var kinds))
                    foreach (var (kind, count) in kinds) used.Becomes[kind] = used.Becomes.GetValueOrDefault(kind) + count;
            }
        }
    }
}
