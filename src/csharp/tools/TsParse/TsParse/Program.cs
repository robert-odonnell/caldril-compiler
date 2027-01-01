using System.Collections.Concurrent;
using System.Diagnostics;
using Rdpg.Runtime;
using TsParse;
using TsParse.Generated;

// tsparse: parse TypeScript with the parser rdpg generates from components/caldril-compiler/grammar/TypeScript.ebnf.
//
//   tsparse <file.ts> [--raw] [--tokens]
//       Dump the file's syntax tree to stdout and its errors to stderr.
//   tsparse <dir|file>... [--trees <dir>] [--errors] [--verbose] [--jobs N]
//       Survey: parse every .ts file (not .tsx or .d.ts; node_modules, dist,
//       out and dot-directories are skipped), report each file's first error,
//       and summarize the most common ones.
const int StackSize = 256 * 1024 * 1024;

var paths = new List<string>();
var raw = false;
var dumpTokens = false;
var allErrors = false;
var verbose = false;
string? treesDirectory = null;
var jobs = Environment.ProcessorCount;
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--raw": raw = true; break;
        case "--tokens": dumpTokens = true; break;
        case "--errors": allErrors = true; break;
        case "--verbose": verbose = true; break;
        case "--trees" when i + 1 < args.Length: treesDirectory = Path.GetFullPath(args[++i]); break;
        case "--jobs" when i + 1 < args.Length: jobs = Math.Max(1, int.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture)); break;
        case "-h" or "--help": return Usage();
        default:
            if (args[i].StartsWith("--", StringComparison.Ordinal))
            {
                Console.Error.WriteLine($"unknown option {args[i]}");
                return Usage();
            }

            paths.Add(args[i]);
            break;
    }
}

if (paths.Count == 0)
{
    return Usage();
}

if (paths.Count == 1 && File.Exists(paths[0]) && treesDirectory is null)
{
    return DumpOne(Path.GetFullPath(paths[0]));
}

return Survey();

int Usage()
{
    Console.Error.WriteLine("usage: tsparse <file.ts> [--raw] [--tokens]");
    Console.Error.WriteLine("       tsparse <dir|file>... [--trees <dir>] [--errors] [--verbose] [--jobs N]");
    return 2;
}

int DumpOne(string path)
{
    var source = File.ReadAllText(path);
    var result = OnBigStack(() => ParseFile(path, source, keepTree: true));
    var lines = new SourceLines(source);

    if (dumpTokens)
    {
        foreach (var token in result.Tokens)
        {
            Console.WriteLine($"{lines.Position(token.Start),-9} {token.Kind,-28} {(token.NewlineBefore ? "nl " : "   ")}{source.Substring(token.Start, token.Length)}");
        }

        Console.WriteLine();
    }

    if (result.Root is { } root)
    {
        Console.Write(new TreeWriter(source, lines, raw).Write(root));
    }

    foreach (var error in result.Errors)
    {
        var (line, column) = lines.LineColumn(error.Start);
        Console.Error.WriteLine($"{path}({line},{column}): error: {error.Message}");
        Console.Error.WriteLine($"    {lines.LineText(source, line)}");
        Console.Error.WriteLine($"    {new string(' ', column - 1)}^");
    }

    if (result.Crash is { } crash)
    {
        Console.Error.WriteLine($"{path}: crashed: {crash}");
    }

    Console.Error.WriteLine($"{result.Tokens.Count} tokens, {result.Errors.Count} error(s), {result.SkippedTokens} token(s) skipped, {result.Elapsed.TotalMilliseconds:F0} ms");
    return result.Clean ? 0 : 1;
}

int Survey()
{
    var files = new List<(string Path, string Root)>();
    foreach (var path in paths)
    {
        var full = Path.GetFullPath(path);
        if (File.Exists(full))
        {
            files.Add((full, Path.GetDirectoryName(full)!));
        }
        else if (Directory.Exists(full))
        {
            files.AddRange(EnumerateSources(full).Select(file => (file, full)));
        }
        else
        {
            Console.Error.WriteLine($"not found: {path}");
            return 2;
        }
    }

    files.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
    var results = new FileResult?[files.Count];
    var queue = new ConcurrentQueue<int>(Enumerable.Range(0, files.Count));
    var clock = Stopwatch.StartNew();
    var workers = Enumerable.Range(0, Math.Min(jobs, Math.Max(1, files.Count))).Select(_ =>
    {
        var worker = new Thread(() =>
        {
            while (queue.TryDequeue(out var index))
            {
                var (path, rootDirectory) = files[index];
                var source = File.ReadAllText(path);
                var result = ParseFile(path, source, keepTree: treesDirectory is not null);
                if (treesDirectory is not null && result.Root is { } root)
                {
                    var target = Path.Combine(treesDirectory, Path.GetRelativePath(rootDirectory, path) + ".tree");
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.WriteAllText(target, new TreeWriter(source, new SourceLines(source), raw).Write(root));
                }

                results[index] = result with { Root = null };
            }
        }, StackSize);
        worker.Start();
        return worker;
    }).ToList();
    workers.ForEach(worker => worker.Join());
    clock.Stop();

    var failures = new List<(FileResult Result, string Display)>();
    for (var i = 0; i < results.Length; i++)
    {
        var result = results[i]!;
        var display = Path.GetRelativePath(files[i].Root, result.Path);
        if (result.Clean)
        {
            if (verbose)
            {
                Console.WriteLine($"ok    {display}");
            }

            continue;
        }

        failures.Add((result, display));
        var reported = allErrors ? result.Errors : result.Errors.Take(1);
        if (result.Crash is { } crash)
        {
            Console.WriteLine($"CRASH {display}: {crash}");
        }

        foreach (var error in reported)
        {
            var (line, column) = result.Lines.LineColumn(error.Start);
            Console.WriteLine($"FAIL  {display}({line},{column}): {error.Message}");
            Console.WriteLine($"          {result.Lines.LineText(result.Source, line).Trim()}");
        }

        if (!allErrors && result.Errors.Count > 1)
        {
            Console.WriteLine($"          (+{result.Errors.Count - 1} more error(s) in this file)");
        }
    }

    var totalLines = results.Sum(r => r!.LineCount);
    var clean = results.Count(r => r!.Clean);
    var crashed = results.Count(r => r!.Crash is not null);
    Console.WriteLine();
    Console.WriteLine($"Parsed {files.Count} file(s), {totalLines:N0} lines, in {clock.Elapsed.TotalSeconds:F1}s: " +
        $"{clean} clean, {files.Count - clean - crashed} with errors, {crashed} crashed.");

    if (failures.Count > 0)
    {
        Console.WriteLine();
        Console.WriteLine("First errors, most common first:");
        foreach (var group in failures
                     .Where(f => f.Result.Errors.Count > 0)
                     .GroupBy(f => f.Result.Errors[0].Message)
                     .OrderByDescending(g => g.Count())
                     .ThenBy(g => g.Key, StringComparer.Ordinal))
        {
            var example = group.First();
            var (line, column) = example.Result.Lines.LineColumn(example.Result.Errors[0].Start);
            Console.WriteLine($"  {group.Count(),5}  {group.Key}");
            Console.WriteLine($"         e.g. {example.Display}({line},{column})");
        }
    }

    if (failures.Count > 0)
    {
        // A file's first error hides the rest; this counts them all, cascades
        // included, so a construct that is never first still shows up.
        Console.WriteLine();
        Console.WriteLine("All errors (cascades included), most common first:");
        foreach (var group in failures
                     .SelectMany(f => f.Result.Errors.Select(e => (f.Display, f.Result, Error: e)))
                     .GroupBy(e => e.Error.Message)
                     .OrderByDescending(g => g.Count())
                     .ThenBy(g => g.Key, StringComparer.Ordinal)
                     .Take(25))
        {
            var example = group.First();
            var (line, column) = example.Result.Lines.LineColumn(example.Error.Start);
            Console.WriteLine($"  {group.Count(),5}  in {group.Select(e => e.Display).Distinct().Count(),4} file(s)  {group.Key}");
            Console.WriteLine($"         e.g. {example.Display}({line},{column})");
        }
    }

    return failures.Count == 0 ? 0 : 1;
}

static IEnumerable<string> EnumerateSources(string directory)
{
    var pending = new Stack<string>([directory]);
    while (pending.TryPop(out var current))
    {
        foreach (var child in Directory.EnumerateDirectories(current))
        {
            var name = Path.GetFileName(child);
            if (name is "node_modules" or "dist" or "out" || name.StartsWith('.'))
            {
                continue;
            }

            pending.Push(child);
        }

        foreach (var file in Directory.EnumerateFiles(current, "*.ts"))
        {
            if (file.EndsWith(".ts", StringComparison.OrdinalIgnoreCase) &&
                !file.EndsWith(".d.ts", StringComparison.OrdinalIgnoreCase))
            {
                yield return file;
            }
        }
    }
}

static FileResult ParseFile(string path, string source, bool keepTree)
{
    var clock = Stopwatch.StartNew();
    var lines = new SourceLines(source);
    var tokens = Lex(source, out var lexErrors);
    var errors = lexErrors
        .Select(error => TypeScriptLexer.DiagnosticFor(source, error) is { } diagnostic
            ? new ParseError(diagnostic.Start, diagnostic.Start + diagnostic.Length, $"TS{diagnostic.Code}: {diagnostic.Message}")
            : new ParseError(error.Start, error.Start + error.Length, $"lexer: {(TypeScriptLexerError)error.Code}"))
        .ToList();

    var buffer = new TokenBuffer(
        [.. tokens.Select(token => new LexToken((ushort)token.Kind, token.Start, token.Length, token.NewlineBefore))],
        (ushort)TokenKind.EndOfInput);
    var sink = new TreeSink(source);

    // Parsing runs on a 256 MB stack, so nesting is bounded by that, not by
    // the runtime's default limit.
    var parser = new TypeScriptParser(buffer, sink) { NestingLimit = 1_000_000 };

    SyntaxNode? root = null;
    string? crash = null;
    try
    {
        parser.Parse();
        root = sink.Root;
    }
    catch (Exception exception) when (exception is not OutOfMemoryException)
    {
        crash = exception.ToString();
    }

    var lexicalPositions = errors.Select(error => error.Start).ToHashSet();
    errors.AddRange(sink.Errors.Where(error => !lexicalPositions.Contains(error.Start)));
    errors.Sort((a, b) => a.Start.CompareTo(b.Start));
    clock.Stop();
    return new FileResult(
        path,
        source,
        lines,
        source.Count(c => c == '\n') + 1,
        tokens,
        keepTree ? root : null,
        errors,
        sink.SkippedTokens,
        crash,
        clock.Elapsed);
}

// The tokens of the lexer generated from the grammar's @lexer block.
static List<Token> Lex(string source, out IReadOnlyList<LexError> errors)
{
    var lexer = new TypeScriptLexer(source.AsMemory());
    var tokens = new List<Token>();
    LexToken token;
    do
    {
        token = lexer.Next();
        tokens.Add(new Token((TokenKind)token.Kind, token.Start, token.Length, token.NewlineBefore));
    }
    while (token.Kind != (ushort)TokenKind.EndOfInput);

    errors = lexer.Errors;
    return tokens;
}

static T OnBigStack<T>(Func<T> work)
{
    T result = default!;
    var thread = new Thread(() => result = work(), StackSize);
    thread.Start();
    thread.Join();
    return result;
}

internal sealed record FileResult(
    string Path,
    string Source,
    SourceLines Lines,
    int LineCount,
    List<Token> Tokens,
    SyntaxNode? Root,
    List<ParseError> Errors,
    int SkippedTokens,
    string? Crash,
    TimeSpan Elapsed)
{
    public bool Clean => Errors.Count == 0 && Crash is null;
}
