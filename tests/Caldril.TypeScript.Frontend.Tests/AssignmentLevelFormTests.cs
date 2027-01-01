using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Syntax;

namespace Caldril.TypeScript.Frontend.Tests;

// parseAssignmentExpressionOrHigher reads a yield expression and an arrow function, async or
// not, only where an assignment expression stands, and returns either whole. The grammar
// says so with `@attach(assignment)` on YieldExpression, ArrowFunction and BranchArrowFunction, and
// MisplacedYield reports TS1109 where a yield is passed over. Each form is tried as the
// operand of every operator, followed by every operator, and in the places that take an
// assignment expression. AssignmentLevelForms.tsv records the pinned parser's diagnostics
// for every case (tsoracle, `code:start`); the parser must refuse exactly the cases it
// refuses (profile section 1 rule 4), with its first error where the pinned parser reports
// its first, and with its code wherever the grammar gives one.
public sealed class AssignmentLevelFormTests(ITestOutputHelper output)
{
    private const string Record = "AssignmentLevelForms.tsv";

    // Forms whose end can take more: an operator after one continues its operand or body.
    private static readonly string[] OpenForms =
        ["yield 0", "yield* b", "(x) => x", "x => x", "async (x) => x", "async x => x", "(x: any): any => x", "<T,>(x: T) => x"];

    // Forms that end where nothing more can be read into them.
    private static readonly string[] ClosedForms = ["yield", "() => {}", "async () => {}", "x => {}"];

    private static readonly string[] BinaryOperators =
    [
        "||", "??", "&&", "|", "^", "&", "==", "!=", "===", "!==", "<", ">", "<=", ">=", "instanceof", "in",
        "<<", ">>", ">>>", "+", "-", "*", "/", "%", "**",
        "=", "+=", "-=", "*=", "/=", "%=", "**=", "<<=", ">>=", ">>>=", "&=", "|=", "^=", "&&=", "||=", "??=",
    ];

    private static readonly string[] PrefixOperators =
        ["delete ", "void ", "typeof ", "+", "-", "~", "!", "await ", "++", "--", "<any>", "new "];

    private static readonly string[] Continuations =
        ["++", "--", "!", ".x", "?.x", "[0]", "(0)", "`t`", " as any", " satisfies any", " ? a : b", ", b"];

    // Places that take an assignment expression: each form stands there (and as the right
    // operand of every assignment operator, above).
    private static readonly string[] AssignmentPlaces =
    [
        "let v = {0};", "a({0});", "({0});", "return {0};", "[{0}];", "({ p: {0} });",
        "a ? {0} : b;", "a ? b : {0};", "[...{0}];", "`${{0}}`;", "a, {0};",
    ];

    // Places that take a left-hand-side expression.
    private static readonly string[] LeftHandSidePlaces = ["class C extends {0} {}", "@{0} class D {}"];

    // An async generator, so that `yield` and `await` are both keywords.
    private static string Unit(string statement) =>
        "async function* g(): any { let a: any, b: any; " + statement + " }";

    public static IEnumerable<string> Cases()
    {
        string[] forms = [.. OpenForms, .. ClosedForms];
        foreach (var form in forms)
        {
            foreach (var op in BinaryOperators)
            {
                yield return Unit($"a {op} {form};");
                yield return Unit($"{form} {op} b;");
            }
            foreach (var op in PrefixOperators)
                yield return Unit($"{op}{form};");
            foreach (var next in Continuations)
                yield return Unit($"{form}{next};");
            foreach (var place in AssignmentPlaces)
                yield return Unit(place.Replace("{0}", form, StringComparison.Ordinal));
            foreach (var place in LeftHandSidePlaces)
                yield return Unit(place.Replace("{0}", form, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void EveryFormIsRefusedWhereThePinnedParserRefusesIt()
    {
        var recorded = Read();
        Assert.Equal(Cases().ToArray(), recorded.Keys.ToArray());

        var failures = new List<string>();
        var differences = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            [DecoratorEnd] = 0, [SlashAfterBlock] = 0, [OperatorAfterYield] = 0, [AssignmentAfterBlock] = 0, [NameAfterNumber] = 0,
        };
        var coded = 0;
        var refused = 0;
        foreach (var (text, expected) in recorded)
        {
            var diagnostics = new DiagnosticBag();
            SyntaxParser.Parse(new SourceId(1), text, diagnostics);
            var errors = diagnostics.Freeze().Items.Where(static d => d.Severity == DiagnosticSeverity.Error).ToArray();
            if (expected.Count == 0)
            {
                if (errors.Length != 0)
                    failures.Add($"{text}\trefused: {errors[0].Span.Start} {errors[0].Message}");
                continue;
            }

            refused++;
            if (errors.Length == 0)
            {
                failures.Add($"{text}\taccepted; the pinned parser reports {Describe(expected[0])}");
                continue;
            }

            var (code, start) = expected[0];
            var first = errors[0];
            if (KnownDifference(text, code, start, first) is { } difference)
            {
                differences[difference]++;
                continue;
            }
            if (first.Span.Start != start)
                failures.Add($"{text}\tfirst error at {first.Span.Start} ({first.Message}); the pinned parser's {Describe(expected[0])}");
            else if (first.ExternalCode is { } external)
            {
                coded++;
                if (external != "TS" + code)
                    failures.Add($"{text}\t{external} at {start}; the pinned parser's {Describe(expected[0])}");
            }
        }

        output.WriteLine($"{recorded.Count} cases, {refused} refused by the pinned parser; {coded} first errors carry a TypeScript code; " +
            string.Join(", ", differences.Select(static pair => $"{pair.Value} {pair.Key}")) + ".");
        // Each difference is still there: when one goes, drop it.
        Assert.All(differences.Values, static count => Assert.True(count > 0));
        Assert.True(failures.Count == 0, string.Join('\n', failures));
    }

    // Refused by both, but not first at the same place or with the same code, for reasons
    // outside the assignment level.
    private const string DecoratorEnd = "decorators followed by no declaration";
    private const string SlashAfterBlock = "slashes after a block-bodied arrow function";
    private const string OperatorAfterYield = "binary operators after a bare yield";
    private const string AssignmentAfterBlock = "assignments after a block-bodied arrow function";
    private const string NameAfterNumber = "names right after a numeric literal";

    private static string? KnownDifference(string text, int code, int start, Diagnostic first)
    {
        // `@x => x class D {}`: the pinned parser reports TS1146 where the decorator ends,
        // before the space; the grammar where the next token begins.
        if (code == 1146 && start < text.Length && text[start] == ' ' && first.Span.Start == start + 1)
            return DecoratorEnd;
        // `() => {} / b`: the lexer reads a slash after `}` as a regular expression (TS1161);
        // the pinned parser's scanner reads a division there and stops at it (TS1005).
        if (code == 1005 && first.ExternalCode == "TS1161" && first.Span.Start == start && text[start] == '/')
            return SlashAfterBlock;
        if (first.Span.Start != start || first.ExternalCode != "TS1005")
            return null;
        // `yield || b`: the pinned parser takes a binary operator after `yield` for the start
        // of a missing operand (isStartOfExpression) and reports TS1109 there; the grammar ends
        // the statement there, and reports TS1005.
        if (code == 1109 && text.AsSpan(0, start).TrimEnd().EndsWith(" yield", StringComparison.Ordinal))
            return OperatorAfterYield;
        // `() => {} = b`: the pinned parser has a message of its own for `=` after `}` (TS2809).
        if (code == 2809)
            return AssignmentAfterBlock;
        // `yield 0.x`: the pinned parser's scanner reports a name right after a number (TS1351).
        if (code == 1351)
            return NameAfterNumber;
        return null;
    }

    // With RILL_TS_AST_ORACLE set, the record is checked against the pinned parser itself;
    // RILL_UPDATE_ASSIGNMENT_LEVEL_FORMS=1 rewrites it from the pinned parser's answers.
    [Fact]
    public async Task TheRecordIsThePinnedParsersAnswer()
    {
        var executable = Environment.GetEnvironmentVariable("RILL_TS_AST_ORACLE");
        if (string.IsNullOrEmpty(executable) || !File.Exists(executable))
            Assert.Skip("Set RILL_TS_AST_ORACLE to the pinned Go tsoracle executable.");

        using var oracle = Process.Start(new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardInput = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
        })!;
        var answers = new List<(string Text, List<(int Code, int Start)> Diagnostics)>();
        foreach (var text in Cases())
        {
            var input = JsonSerializer.Serialize(new { path = "a.ts", source = text, ast = false, bind = false });
            await oracle.StandardInput.WriteLineAsync(input.AsMemory(), TestContext.Current.CancellationToken);
            var line = await oracle.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken);
            using var response = JsonDocument.Parse(line ?? throw new EndOfStreamException(text));
            if (response.RootElement.TryGetProperty("error", out var error))
                Assert.Fail($"{text} oracle failure {error}");
            answers.Add((text, [.. response.RootElement.GetProperty("diagnostics").EnumerateArray()
                .Select(static d => (d.GetProperty("code").GetInt32(), d.GetProperty("start").GetInt32()))]));
        }
        oracle.StandardInput.Close();
        await oracle.WaitForExitAsync(TestContext.Current.CancellationToken);

        var written = string.Concat(answers.Select(static answer =>
            answer.Text + string.Concat(answer.Diagnostics.Select(static d => $"\t{d.Code}:{d.Start}")) + "\n"));
        if (Environment.GetEnvironmentVariable("RILL_UPDATE_ASSIGNMENT_LEVEL_FORMS") == "1")
            File.WriteAllText(Path.Combine(TestDirectory(), Record), written);
        Assert.Equal(written, File.ReadAllText(Path.Combine(TestDirectory(), Record)).ReplaceLineEndings("\n"));
    }

    private static string Describe((int Code, int Start) diagnostic) => $"TS{diagnostic.Code} at {diagnostic.Start}";

    private static Dictionary<string, List<(int Code, int Start)>> Read()
    {
        var recorded = new Dictionary<string, List<(int Code, int Start)>>(StringComparer.Ordinal);
        foreach (var line in File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, Record)))
        {
            var fields = line.Split('\t');
            recorded.Add(fields[0], [.. fields.Skip(1).Select(static field =>
            {
                var parts = field.Split(':');
                return (int.Parse(parts[0], CultureInfo.InvariantCulture), int.Parse(parts[1], CultureInfo.InvariantCulture));
            })]);
        }
        return recorded;
    }

    // This file's directory in the checkout, where the record is kept.
    private static string TestDirectory()
    {
        for (var current = new DirectoryInfo(AppContext.BaseDirectory); current is not null; current = current.Parent)
        {
            if (File.Exists(Path.Combine(current.FullName, "Caldril.Compiler.slnx")))
                return Path.Combine(current.FullName, "tests", "Caldril.TypeScript.Frontend.Tests");
        }
        throw new DirectoryNotFoundException("Could not find the compiler above the test output.");
    }
}
