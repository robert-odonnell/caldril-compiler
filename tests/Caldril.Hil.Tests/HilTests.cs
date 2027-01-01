using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Caldril.Hil;
using Caldril.Tools.Hil;
using Caldril.TypeScript.Frontend;
using Caldril.TypeScript.Frontend.Hil;
using CompilerOptions = Caldril.TypeScript.Frontend.Checking.CompilerOptions;

namespace Caldril.Hil.Tests;

// Sources/<name>.ts and the high-level IL it is to become, <name>.hil. RILL_HIL_RECORD=1 writes the .hil files of the
// source tree in place of comparing them. Bans/<name>.ts states on each line which bans are to find something there.
public sealed partial class HilTests
{
    [Fact]
    public void AnOperationKeepsItsRegionsWhenOtherFieldsAreSet()
    {
        Region[] regions = [new("body", [])];
        var op = new Op(OpKind.If) { Regions = regions };
        Assert.Same(regions, op.Regions);
        op.Detail = "one";
        op.Reaches = [];
        op.Detail = null;
        Assert.Null(op.Detail);
        op.Detail = "two";
        Assert.Equal("two", op.Detail);
        Assert.Empty(op.Reaches);
        Assert.Same(regions, op.Regions);
    }

    // `a ? b : c ? d : e`, where the outer `else` works the inner one out and gives nothing.
    [Theory]
    [InlineData(OpKind.Give, true, false)]
    [InlineData(OpKind.Give, false, true)]
    [InlineData(OpKind.Return, false, false)]
    public void ASideOfAnIfThatGivesNothingIsReported(OpKind ends, bool isGivenOn, bool isWrong)
    {
        var start = new Function(0, "f", FunctionKind.Function, "main.ts");
        Op Ending(OpKind kind) => new(kind) { Operands = [Operand.Undefined] };
        var inner = new Operand.Temp(1, TypeRef.Nothing);
        List<Op> chained = [new Op(OpKind.If) { Operands = [Operand.Undefined], Result = inner, Regions = [new("then", [Ending(ends)]), new("else", [Ending(ends)])] }];
        if (isGivenOn) chained.Add(new Op(OpKind.Give) { Operands = [inner] });
        start.Body.Add(new Op(OpKind.If) { Operands = [Operand.Undefined], Result = new(2, TypeRef.Nothing), Regions = [new("then", [Ending(OpKind.Give)]), new("else", chained)] });
        var module = new Module("main.ts", start);
        module.Functions.Add(start);
        Assert.Equal(isWrong, Verifier.Check(new("one", [module])).Any(static message => message.EndsWith("is worth a value, and a side of it gives none", StringComparison.Ordinal)));
    }

    private static readonly string LibraryPath = Caldril.TypeScript.Frontend.Hil.TypeScriptDeclarations.Directory;
    internal static readonly Lazy<ImmutableArray<TypeScriptSourceFile>> Library = new(static () => ProjectSources.Library(LibraryPath, "lib.esnext.full.d.ts"));

    private static string Here(string directory) => Path.Combine(AppContext.BaseDirectory, directory);

    public static TheoryData<string> Sources => [.. Directory.EnumerateFiles(Here("Sources"), "*.ts*").Select(static path => Path.GetFileName(path)!).Order(StringComparer.Ordinal)];
    public static TheoryData<string> Banned => [.. Directory.EnumerateFiles(Here("Bans"), "*.ts*").Select(static path => Path.GetFileName(path)!).Order(StringComparer.Ordinal)];

    private static Program Compile(string directory, string file)
    {
        Assert.SkipUnless(Directory.Exists(LibraryPath), $"TypeScript's library is not at '{LibraryPath}'; set RILL_TS_UPSTREAM to its checkout.");
        return HilCompiler.Compile(file, [new(file, File.ReadAllText(Path.Combine(Here(directory), file)))], Library.Value);
    }

    [Fact]
    public void StringConstantsKeepRelaxedJsonEscapesAndLoneSurrogates()
    {
        Assert.SkipUnless(Directory.Exists(LibraryPath), $"TypeScript's library is not at '{LibraryPath}'; set RILL_TS_UPSTREAM to its checkout.");
        const string source = """function f() { return 'é<"\\\n\u0001😀\uD800\t\uDC00'; }""";
        var program = HilCompiler.Compile("main.ts", [new("main.ts", source)], Library.Value);
        var result = Assert.Single(program.Functions.SelectMany(f => f.Body), op => op.Kind == OpKind.Return);
        var literal = Assert.IsType<Operand.Constant>(Assert.Single(result.Operands));
        Assert.Equal("\"é<\\\"\\\\\\n\\u0001\\uD83D\\uDE00\\uD800\\t\\uDC00\"", literal.Text);
    }

    [Theory]
    [MemberData(nameof(Sources))]
    public void SourceBecomesTheHilBesideIt(string file)
    {
        var program = Compile("Sources", file);
        Assert.Empty(Verifier.Check(program));
        Assert.Empty(program.Modules[0].Errors);
        var text = Printer.Print(program.Modules[0]).ReplaceLineEndings("\n");
        var expected = Path.ChangeExtension(file, ".hil");
        if (Environment.GetEnvironmentVariable("RILL_HIL_RECORD") == "1")
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "../../../Sources", expected), text);
        else
            Assert.Equal(File.ReadAllText(Path.Combine(Here("Sources"), expected)).ReplaceLineEndings("\n"), text);
    }

    // Everything/ is one program that means nothing and has the least that shows each thing a step can do, and each form of
    // the language that is in use. What a change to the compiler does to any of them is seen in everything.hil.
    [Fact]
    public void OneProgramShowsEverything()
    {
        Assert.SkipUnless(Directory.Exists(LibraryPath), "TypeScript's library is not here.");
        var sources = new ProjectSources(Here("Everything"), [], ProjectSources.Sources(Here("Everything")));
        var program = HilCompiler.Compile("everything", sources.Own, Library.Value.AddRange(sources.Imported), sources.Resolve, isOwn: sources.IsOwn);
        Assert.Empty(Verifier.Check(program));
        Assert.Empty(program.Refused);
        var kinds = program.Ops.Select(static at => at.Op.Kind).ToHashSet();
        Assert.Equal([OpKind.Unsupported], Enum.GetValues<OpKind>().Where(kind => !kinds.Contains(kind)));
        Assert.Empty(Bans.All.Where(ban => !program.Ops.Any(at => ban.Finds(at.Op))).Select(static ban => ban.Name));
        var text = string.Concat(program.Modules.OrderBy(static module => module.File, StringComparer.Ordinal).Select(static module => Printer.Print(module, true))).ReplaceLineEndings("\n");
        if (Environment.GetEnvironmentVariable("RILL_HIL_RECORD") == "1")
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "../../../Everything/everything.hil"), text);
        else
            Assert.Equal(File.ReadAllText(Path.Combine(Here("Everything"), "everything.hil")).ReplaceLineEndings("\n"), text);
    }

    // The same of what needs settings of its own: each directory is a program.
    public static TheoryData<string> Settled => [.. Settings.Keys];
    private static readonly Dictionary<string, CompilerOptions> Settings = new(StringComparer.Ordinal)
    {
        ["Decorated"] = HilCompiler.Ordinary with { ExperimentalDecorators = true, EmitDecoratorMetadata = true },
        // Fields as they were before the standard had them: given a value by the constructor, and not made.
        ["Assigned"] = HilCompiler.Ordinary with { UseDefineForClassFields = false },
        // Files that are no modules, and code that is not strict.
        ["Scripts"] = HilCompiler.Ordinary with { ModuleDetection = "auto", Strict = false },
        // Files of JavaScript, for which the options say nothing.
        ["JavaScript"] = HilCompiler.Ordinary,
    };

    [Fact]
    public void EvaluatedScriptKeepsStatementValues()
    {
        var directory = Here("JavaScript");
        var script = HilCompiler.Script("value.js", File.ReadAllText(Path.Combine(directory, "value.txt")), Library.Value, new());
        Assert.Empty(Verifier.Check(script));
        var text = Printer.Print(script.Modules.Single(), true).ReplaceLineEndings("\n");
        Assert.Equal(File.ReadAllText(Path.Combine(directory, "value.hil")).ReplaceLineEndings("\n"), text);
    }

    static HilTests() => ProjectSources.WithJavaScript = true;

    // spec: CMP-HIL-005(2,6)
    [Theory]
    [InlineData("n += xs[i].length; i = i + 1;", true)]
    [InlineData("n += xs[i].length; i = i + 0.5;", false)]
    [InlineData("n += xs[i].length; i = i - 1;", false)]
    [InlineData("n += xs[i].length; i = n + 1;", false)]
    [InlineData("n += xs[i].length; [i = i + 1] = [-1];", false)]
    [InlineData("i = i + 1; n += xs[i].length;", false)]
    [InlineData("xs.pop(); n += xs[i].length; i = i + 1;", false)]
    [InlineData("let i = 3; n += xs[i].length; i = i + 1;", false)]
    [InlineData("const xs: string[] = []; n += xs[i].length; i = i + 1;", false)]
    public void WhileIndexIsInRangeOnlyUntilTheBoundChanges(string body, bool inRange)
    {
        var source = $$"""
            function count(xs: string[]) {
                let i = 0, n = 0;
                while (i < xs.length) { {{body}} }
                return n;
            }
            """;
        var program = HilCompiler.Compile("loop.ts", [new("loop.ts", source)], Library.Value);
        var at = source.IndexOf("xs[i]", StringComparison.Ordinal);
        var read = Assert.Single(program.Ops, pair => pair.Op.Kind == OpKind.ReadAt && pair.Op.At.Start == at).Op;
        Assert.Equal(inRange, !read.Relies.HasFlag(Relies.InRange));
    }

    // spec: CMP-HIL-005(2)
    [Fact]
    public void ASecondCallCanReturnAShorterArray()
    {
        const string source = """
            function count(get: () => string[]) {
                let i = 0, n = 0;
                while (i < get().length) { n += get()[i].length; i = i + 1; }
                return n;
            }
            """;
        var program = HilCompiler.Compile("loop.ts", [new("loop.ts", source)], Library.Value);
        var read = Assert.Single(program.Ops, pair => pair.Op.Kind == OpKind.ReadAt).Op;
        Assert.True(read.Relies.HasFlag(Relies.InRange));
    }

    [Theory]
    [InlineData("function* f() { yield /*\n*/ * [2]; }", true)]
    [InlineData("function* f() { yield *\n [2]; }", false)]
    [InlineData("if (true) let\n [i] = [0];", true)]
    [InlineData("exit: let\n result = 17;", false)]
    [InlineData("exit: let /*\n*/ {}", false)]
    public void LineBreaksBetweenTokens(string text, bool invalid)
    {
        var program = HilCompiler.Compile("lines", [new("lines.js", text) { Format = JavaScriptFormat.Script }], Library.Value);
        Assert.Equal(invalid, program.Modules[0].Refusal is not null);
    }

    // Early/refused.txt has programs of JavaScript that are a SyntaxError, one on a line, and taken.txt such that look like it and are none.
    // One that begins with `module:` is a module.
    [Theory]
    [InlineData("refused.txt", true)]
    [InlineData("taken.txt", false)]
    public void JavaScriptRefusesWhatTheStandardDoes(string list, bool isRefused)
    {
        Assert.SkipUnless(Directory.Exists(LibraryPath), "TypeScript's library is not here.");
        List<string> wrong = [];
        foreach (var line in File.ReadAllText(Path.Combine(Here("Early"), list)).ReplaceLineEndings("\n").Replace("let\n{ }", "let\r{ }", StringComparison.Ordinal).Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var isModule = line.StartsWith("module: ", StringComparison.Ordinal);
            var program = HilCompiler.Compile("early", [new("a.js", isModule ? line[8..] : line) { Format = isModule ? JavaScriptFormat.Module : JavaScriptFormat.Script },
                new("b.js", "export let a = 1;") { Format = JavaScriptFormat.Module }, new("b.cjs", "exports.any = 1;")], Library.Value);
            if (program.Modules[0].Refusal is not null != isRefused) wrong.Add($"{line}   {program.Modules[0].Refusal?.Message}");
        }
        Assert.Empty(wrong);
    }

    [Theory]
    [MemberData(nameof(Settled))]
    public void AProgramWithItsOwnSettingsBecomesTheHilBesideIt(string directory)
    {
        Assert.SkipUnless(Directory.Exists(LibraryPath), "TypeScript's library is not here.");
        var sources = new ProjectSources(Here(directory), [], ProjectSources.Sources(Here(directory)));
        var program = HilCompiler.Compile(directory, sources.Own, Library.Value.AddRange(sources.Imported), sources.Resolve, Settings[directory], sources.IsOwn);
        Assert.Empty(Verifier.Check(program));
        Assert.Empty(program.Refused);
        var text = string.Concat(program.Modules.OrderBy(static module => module.File, StringComparer.Ordinal).Select(static module => Printer.Print(module, true))).ReplaceLineEndings("\n");
        if (Environment.GetEnvironmentVariable("RILL_HIL_RECORD") == "1")
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "../../..", directory, "program.hil"), text);
        else
            Assert.Equal(File.ReadAllText(Path.Combine(Here(directory), "program.hil")).ReplaceLineEndings("\n"), text);
    }

    [GeneratedRegex(@"// ban: (?<names>.*)$")]
    private static partial Regex Expectation();

    [Theory]
    [MemberData(nameof(Banned))]
    public void EachLineIsFoundByTheBansItNamesAndNoOther(string file)
    {
        var program = Compile("Bans", file);
        Assert.Empty(Verifier.Check(program));
        var wanted = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (line, at) in File.ReadAllLines(Path.Combine(Here("Bans"), file)).Select(static (line, at) => (line, at + 1)))
            if (Expectation().Match(line) is { Success: true } expected)
                wanted.UnionWith(expected.Groups["names"].Value.Split(';').Select(name => $"{at:D3} {name.Trim()}"));
        var found = new SortedSet<string>(program.Ops.SelectMany(static at => Bans.All.Where(ban => ban.Finds(at.Op)).Select(ban => $"{at.Op.At.Line:D3} {ban.Name}")), StringComparer.Ordinal);
        Assert.Equal(string.Join("\n", wanted), string.Join("\n", found));
        // Every reason to refuse is one that some line shows.
        Assert.All(wanted, static line => Assert.Contains(Bans.All, ban => ban.Name == line[4..]));
    }

    // Takes each step away in turn, puts it there again, and lets it change places with the one after it. What holds the
    // HIL against its source has to notice every time, but for the steps that it lets the HIL leave out.
    [Theory]
    [MemberData(nameof(Sources))]
    public void AStepThatIsGoneOrRepeatedOrOutOfPlaceIsNoticed(string file)
    {
        Assert.SkipUnless(Directory.Exists(LibraryPath), "TypeScript's library is not here.");
        var (program, compare) = HilCompiler.Described(file, [new(file, File.ReadAllText(Path.Combine(Here("Sources"), file)))], Library.Value);
        bool Noticed()
        {
            program.Differences.Clear();
            compare();
            return program.Differences.Count > 0;
        }
        Assert.False(Noticed(), string.Join("\n", program.Differences));
        List<string> missed = [];
        var planted = 0;
        foreach (var body in program.Functions.SelectMany(static f => Bodies(f.Body)).ToList())
            for (var at = 0; at < body.Count; at++)
            {
                var op = body[at];
                if (!IsHeld(op)) continue;
                void Planted(string what, Action plant, Action undo)
                {
                    plant();
                    planted++;
                    if (!Noticed()) missed.Add($"{what}: {Printer.Print(op)} ({op.At})");
                    undo();
                }
                var place = at;
                if (!MayBeAbsent(op)) Planted("taken away", () => body.RemoveAt(place), () => body.Insert(place, op));
                Planted("repeated", () => body.Insert(place, op), () => body.RemoveAt(place));
                if (at + 1 < body.Count && body[at + 1] is var next && IsHeld(next) && !MayBeAbsent(op) && !MayBeAbsent(next))
                    Planted("out of place", () => (body[place], body[place + 1]) = (next, op), () => (body[place], body[place + 1]) = (op, next));
            }
        Assert.True(planted > 20, $"Only {planted} faults were planted.");
        Assert.Empty(missed);

        static IEnumerable<List<Op>> Bodies(List<Op> body) => body.SelectMany(static op => op.Regions).SelectMany(static region => Bodies(region.Body)).Prepend(body);
        static bool IsHeld(Op op) => op.Kind is OpKind.Read or OpKind.ReadAt or OpKind.ReadAccessor or OpKind.Write or OpKind.WriteAt or OpKind.WriteAccessor or OpKind.Store or OpKind.Call or OpKind.CallSuper or
            OpKind.CallTagged or OpKind.New or OpKind.Import or OpKind.Isolate or OpKind.Binary or OpKind.Same or OpKind.LooselySame or OpKind.InstanceOf or OpKind.Has or OpKind.TypeOf or OpKind.Text or
            OpKind.Object or OpKind.Array or OpKind.Function or OpKind.Class or OpKind.Element or OpKind.Regex or OpKind.Await or OpKind.Yield or OpKind.YieldAll or OpKind.Return or OpKind.Throw or
            OpKind.Break or OpKind.Continue or OpKind.Delete && op.Detail != "conversion";
        // A function that is declared, a class given its name, and what a call, an object or a text can do itself because
        // nothing runs in between: the function of a known method, the copy of an object, the text of a part.
        bool MayBeAbsent(Op op) => op is { Kind: OpKind.Function, Function.Kind: FunctionKind.Function } ||
            op is { Kind: OpKind.Store, Operands: [Operand.Temp named] } && program.Ops.Any(at => at.Op.Kind == OpKind.Class && at.Op.Result == named);
    }

    // At level 4 nothing is left to trust, or to check while the program runs.
    [Fact]
    public void LevelFourLeavesNoFactOpen() =>
        Assert.Empty(Caldril.Hil.Bans.All.Where(static ban => (ban.Settles != Relies.None || ban.Kind == BanKind.Check) && !ban.IsRefusedAt(4)).Select(static ban => ban.Name));

    // A ban that never finds anything looks like one that costs nothing.
    [Theory]
    [InlineData("ban x\n when does fly", "`does` is never `fly`")]
    [InlineData("ban x\n when type text | strings", "`type` is never `strings`")]
    [InlineData("ban x\n when kind truth", "nothing is known by the first word")]
    [InlineData("ban x\n when does truth;", "nothing is known by the first word")]
    [InlineData("ban x\n settles everything\n when does truth", "there is no such fact")]
    [InlineData("ban x\n why it is so", "does not say when")]
    [InlineData("ban x\n when does truth\nban x\n when does truth", "there is one of this name already")]
    [InlineData("when does truth", "it belongs to no ban")]
    [InlineData("ban x\n unless does truth", "none of the words that are read")]
    public void ADefinitionThatCanFindNothingIsRefused(string text, string message) =>
        Assert.Contains(message, Assert.Throws<FormatException>(() => Caldril.Hil.Bans.Read(text)).Message, StringComparison.Ordinal);

    [Theory]
    [InlineData("type text; not type any | unknown", "does truth,type text,type undefined", true)]
    [InlineData("type text; not type any | unknown", "does truth,type text,type any", false)]
    [InlineData("type text", "does truth,type undefined", false)]
    [InlineData("library Reflect.*", "does call,library Reflect.get", true)]
    [InlineData("library Reflect.*", "does call,library Reflection", false)]
    [InlineData("not on *", "does write,on document", false)]
    [InlineData("not on *", "does write,relies on the global", true)]
    [InlineData("by | | ||", "does binary,by |", true)]
    public void AConditionHoldsForTheValuesItNames(string when, string traits, bool holds) =>
        Assert.Equal(holds, Caldril.Hil.Bans.Read("ban x\n when " + when)[0].Finds(traits.Split(',')));

    // spec: CMP-HIL-001(2)
    [Fact]
    public void ARefusalUsesTheWordsOfItsBan()
    {
        const string text = "ban x\n when does read\n describe Reading\n instead Check first.\n";
        const string specific = " message form BindingElement | Destructuring | Give a default.\n";
        var ban = Assert.Single(Bans.Read(text + specific));
        var read = new Op(OpKind.Read) { At = new("main.ts", 1, 1, Form: "BindingElement") };
        Assert.Equal("Destructuring is not in Caldril at level 4. Give a default.", LevelMessages.Explain(ban, read, 4));
        Assert.Equal("Reading is not in Caldril at level 4. Check first.", LevelMessages.Explain(ban, new Op(OpKind.Read), 4));
        Assert.Throws<FormatException>(() => Bans.Read(text + specific + specific));
    }

    // spec: CMP-HIL-001(2)
    [Fact]
    public void EveryRefusalSuggestsAnAlternative() =>
        Assert.All(Bans.All.Where(ban => ban.Level != null), ban =>
        {
            Assert.NotEmpty(ban.Description);
            Assert.NotEmpty(ban.Instead);
        });

    [Fact]
    public void EveryBanIsShownByALine()
    {
        var shown = Directory.EnumerateFiles(Here("Bans"), "*.ts*").SelectMany(File.ReadLines).Select(static line => Expectation().Match(line)).Where(static match => match.Success)
            .SelectMany(static match => match.Groups["names"].Value.Split(';')).Select(static name => name.Trim()).ToHashSet(StringComparer.Ordinal);
        Assert.Empty(Bans.All.Select(static ban => ban.Name).Except(shown));
    }

    [Fact]
    public void AReportCountsAProgramOncePerBanAndAloneOnlyWhereNoOtherRefuses()
    {
        Assert.SkipUnless(Directory.Exists(LibraryPath), "TypeScript's library is not here.");
        var report = new Report();
        report.Add(HilCompiler.Compile("one", [new("main.ts", "export const f = (o: { a?: number }) => { delete o.a; delete o.a; };")], Library.Value));
        report.Add(HilCompiler.Compile("two", [new("main.ts", "export const f = (o: { a?: number }, x: number) => { delete o.a; return x == 1; };")], Library.Value));
        report.Add(HilCompiler.Compile("three", [new("main.ts", "export const f = (x: number) => x + 1;")], Library.Value));
        var text = report.Text();
        Assert.Contains("| `delete` | 2 | 1 | 2 | 1 | 3 |", text, StringComparison.Ordinal);
        Assert.Contains("| `==` and `!=` | 1 | 0 | 1 | 0 | 1 |", text, StringComparison.Ordinal);
        Assert.Contains("1 of 3 programs are left, and 1 of 3 files", text, StringComparison.Ordinal);
    }
}
