using Caldril.Backend.Ir;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Frontend.HilLowering;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;
using static Caldril.TypeScript.Frontend.Tests.RuntimeIr.IrPrograms;

namespace Caldril.TypeScript.Frontend.Tests.RuntimeIr;

// Strings: the byte-level primitives (Ir/Strings.cs), and the code-point operations of the runtime
// library built on them (Library/). Expected output follows Caldril's TypeScript profile.
public sealed class StringTests
{
    // The byte primitives over UTF-8 storage: "é😀" is 6 bytes, "é" begins
    // with 195, bytes 1..2 of "héllo" are "é"; starts-with-at is false, not a
    // trap, outside the string.
    [Fact]
    public async Task TheBytePrimitivesSeeUtf8()
    {
        var run = await RunMainAsync(main =>
        [
            PrintNumber(ByteLength(Text("é😀"))),
            PrintNumber(ByteAt(Text("é"), Num(0))),
            PrintBoolean(StartsWithAt(Text("abc"), Text("bc"), Num(1))),
            PrintBoolean(StartsWithAt(Text("abc"), Text("bc"), Num(5))),
            PrintBoolean(StartsWithAt(Text("abc"), Text(""), Num(3))),
        ]);

        AssertOutput(run, "6\n195\ntrue\nfalse\ntrue\n");
    }

    // Comparison is by code point. "\uFFFF" orders before "😀" (U+1F600)
    // here; JavaScript compares UTF-16 units and orders it after, so
    // `"\uFFFF" < "😀"` is false in JavaScript and true in the profile. The VM's
    // result is exactly -1, 0 or 1 (INTRINSIC-STRING-005(2)), so the
    // backend converts it without normalizing: "a" against "z" and a proper
    // prefix ("ab" against "abcd") once had library-dependent magnitudes.
    // spec: INTRINSIC-STRING-005(2)
    [Fact]
    public async Task StringsCompareByCodePoint()
    {
        string[][] pairs = [["a", "b"], ["b", "a"], ["a", "a"], ["\uFFFF", "😀"], ["é", "z"], ["ab", "abc"],
            ["a", "z"], ["ab", "abcd"], ["abcd", "ab"], ["", "abc"]];
        var run = await RunMainAsync(main =>
            pairs.Select(pair => PrintNumber(new IrExpression.StringCompare(Text(pair[0]), Text(pair[1])))));

        AssertOutput(run, "-1\n1\n0\n-1\n1\n-1\n-1\n-1\n1\n-1\n");
    }

    // StringParseF64OrNan is the VM's correctly rounded decimal parse: Number("1.5"),
    // 1 / Number("-0"), Number("0.1"), and NaN for text that is not a number.
    [Fact]
    public async Task ParsingADecimalIsTheVmParse()
    {
        var run = await RunMainAsync(main =>
        [
            PrintNumber(Parse("1.5")),
            PrintNumber(Div(Num(1), Parse("-0"))),
            PrintNumber(Parse("0.1")),
            PrintNumber(Parse("abc")),
            PrintNumber(Parse("1e400")),
            PrintNumber(Parse("")),
        ]);

        AssertOutput(run, "1.5\n-Infinity\n0.1\nNaN\nNaN\nNaN\n");
    }

    [Fact]
    public async Task AByteReadOutsideTheStringTraps()
    {
        var run = await RunMainAsync(main =>
        [
            Do(Print(Text("before"))),
            PrintNumber(ByteAt(Text("é"), Num(2))),
        ]);

        Assert.Equal(1, run.ExitCode);
        Assert.Equal("before\n", run.StandardOutput);
        Assert.StartsWith("trap InvalidString:", run.StandardError);
    }

    private const string E = "a😀b😀c";
    private const string A = "héllo wörld";
    private const string C = "e\u0301te\u0301";
    private const string J = "日本語テキスト";
    private const string W = " \t\u00A0 x y \u3000\n";

    private static readonly double NaN = BitConverter.Int64BitsToDouble(0x7FF8000000000000);

    // The profile defines these results for string methods.
    // - every length and position counts code points ("😀".length is 1);
    // - at and codePointAt answer "" and -1 where JavaScript has undefined;
    // - split("") splits code points, so "a😀b" has 3 parts, not 4.
    private static readonly (string Label, Func<RuntimeLibrary, IrExpression> Value)[] Cases =
    [
        ("length A", l => l.StringLength(Text(A))), ("length E", l => l.StringLength(Text(E))), ("length C", l => l.StringLength(Text(C))),
        ("length J", l => l.StringLength(Text(J))), ("length empty", l => l.StringLength(Text(""))), ("length emoji", l => l.StringLength(Text("😀"))),
        ("charAt E 1", l => l.CharAt(Text(E), Num(1))), ("charAt E 2", l => l.CharAt(Text(E), Num(2))), ("charAt E -1", l => l.CharAt(Text(E), Num(-1))),
        ("charAt E 99", l => l.CharAt(Text(E), Num(99))), ("charAt E 1.9", l => l.CharAt(Text(E), Num(1.9))), ("charAt E NaN", l => l.CharAt(Text(E), Num(NaN))),
        ("charAt C 1", l => l.CharAt(Text(C), Num(1))),
        ("codePointAt E 1", l => l.CodePointAt(Text(E), Num(1))), ("codePointAt E 0", l => l.CodePointAt(Text(E), Num(0))),
        ("codePointAt E 5", l => l.CodePointAt(Text(E), Num(5))), ("codePointAt C 1", l => l.CodePointAt(Text(C), Num(1))),
        ("slice E 1 3", l => l.Slice(Text(E), Num(1), Num(3))), ("slice E -2", l => l.Slice(Text(E), Num(-2), Num(double.PositiveInfinity))),
        ("slice E 2 -1", l => l.Slice(Text(E), Num(2), Num(-1))), ("slice E 3 1", l => l.Slice(Text(E), Num(3), Num(1))),
        ("slice A -100 2", l => l.Slice(Text(A), Num(-100), Num(2))), ("slice E -inf inf", l => l.Slice(Text(E), Num(double.NegativeInfinity), Num(double.PositiveInfinity))),
        ("substring E 3 1", l => l.Substring(Text(E), Num(3), Num(1))), ("substring E -5 2", l => l.Substring(Text(E), Num(-5), Num(2))),
        ("substring E 2", l => l.Substring(Text(E), Num(2), Num(double.PositiveInfinity))), ("substring E NaN 2", l => l.Substring(Text(E), Num(NaN), Num(2))),
        ("indexOf E 😀", l => l.IndexOf(Text(E), Text("😀"), Num(0))), ("indexOf E 😀 2", l => l.IndexOf(Text(E), Text("😀"), Num(2))),
        ("indexOf E b😀c", l => l.IndexOf(Text(E), Text("b😀c"), Num(0))), ("indexOf E x", l => l.IndexOf(Text(E), Text("x"), Num(0))),
        ("indexOf E empty 3", l => l.IndexOf(Text(E), Text(""), Num(3))), ("indexOf E empty 99", l => l.IndexOf(Text(E), Text(""), Num(99))),
        ("indexOf A wö", l => l.IndexOf(Text(A), Text("wö"), Num(0))), ("indexOf J テキ", l => l.IndexOf(Text(J), Text("テキ"), Num(0))),
        ("indexOf E a -5", l => l.IndexOf(Text(E), Text("a"), Num(-5))),
        ("lastIndexOf E 😀", l => l.LastIndexOf(Text(E), Text("😀"), Num(double.PositiveInfinity))), ("lastIndexOf E 😀 2", l => l.LastIndexOf(Text(E), Text("😀"), Num(2))),
        ("lastIndexOf E empty 2", l => l.LastIndexOf(Text(E), Text(""), Num(2))), ("lastIndexOf E empty", l => l.LastIndexOf(Text(E), Text(""), Num(double.PositiveInfinity))),
        ("lastIndexOf E a -5", l => l.LastIndexOf(Text(E), Text("a"), Num(-5))), ("lastIndexOf E zz", l => l.LastIndexOf(Text(E), Text("zz"), Num(double.PositiveInfinity))),
        ("lastIndexOf E 😀 NaN", l => l.LastIndexOf(Text(E), Text("😀"), Num(NaN))), ("lastIndexOf E c", l => l.LastIndexOf(Text(E), Text("c"), Num(double.PositiveInfinity))),
        ("includes E b😀", l => l.Includes(Text(E), Text("b😀"), Num(0))), ("includes E 😀 4", l => l.Includes(Text(E), Text("😀"), Num(4))),
        ("includes A wörld", l => l.Includes(Text(A), Text("wörld"), Num(0))),
        ("startsWith E a😀", l => l.StartsWith(Text(E), Text("a😀"), Num(0))), ("startsWith E 😀 1", l => l.StartsWith(Text(E), Text("😀"), Num(1))),
        ("startsWith E 😀 2", l => l.StartsWith(Text(E), Text("😀"), Num(2))), ("startsWith E empty 99", l => l.StartsWith(Text(E), Text(""), Num(99))),
        ("endsWith E 😀c", l => l.EndsWith(Text(E), Text("😀c"), Num(double.PositiveInfinity))), ("endsWith E 😀 4", l => l.EndsWith(Text(E), Text("😀"), Num(4))),
        ("endsWith E b 3", l => l.EndsWith(Text(E), Text("b"), Num(3))), ("endsWith E E 5", l => l.EndsWith(Text(E), Text(E), Num(5))),
        ("endsWith E x", l => l.EndsWith(Text(E), Text("x"), Num(double.PositiveInfinity))), ("endsWith E 😀 0", l => l.EndsWith(Text(E), Text("😀"), Num(0))),
        ("padStart E 8 -", l => l.PadStart(Text(E), Num(8), Text("-"))), ("padStart 7 3 0", l => l.PadStart(Text("7"), Num(3), Text("0"))),
        ("padStart x 5 😀é", l => l.PadStart(Text("x"), Num(5), Text("😀é"))), ("padStart x 4 empty", l => l.PadStart(Text("x"), Num(4), Text(""))),
        ("padStart abc 2 *", l => l.PadStart(Text("abc"), Num(2), Text("*"))), ("padStart x 3", l => l.PadStart(Text("x"), Num(3), Text(" "))),
        ("padEnd x 4 ab", l => l.PadEnd(Text("x"), Num(4), Text("ab"))), ("padEnd E 6 é", l => l.PadEnd(Text(E), Num(6), Text("é"))),
        ("padEnd x NaN", l => l.PadEnd(Text("x"), Num(NaN), Text("y"))),
        ("repeat 😀 3", l => l.Repeat(Text("😀"), Num(3))), ("repeat ab 0", l => l.Repeat(Text("ab"), Num(0))), ("repeat ab 2.9", l => l.Repeat(Text("ab"), Num(2.9))),
        ("repeat empty 5", l => l.Repeat(Text(""), Num(5))), ("repeat xy 5", l => l.Repeat(Text("xy"), Num(5))), ("repeat ab NaN", l => l.Repeat(Text("ab"), Num(NaN))),
        ("trim W", l => l.Trim(Text(W))), ("trimStart W", l => l.TrimStart(Text(W))), ("trimEnd W", l => l.TrimEnd(Text(W))),
        ("trim marks", l => l.Trim(Text("\uFEFF\u2028a\u2029"))), ("trim empty", l => l.Trim(Text(""))), ("trim abc", l => l.Trim(Text("abc"))),
        ("trim nel", l => l.Trim(Text("\u0085a"))), ("trim spaces", l => l.Trim(Text("   "))), ("trimEnd é", l => l.TrimEnd(Text("é \u2003"))),
        ("toUpperCase A", _ => RuntimeLibrary.ToUpperCase(Text(A))), ("toUpperCase ABC", _ => RuntimeLibrary.ToUpperCase(Text("ABC"))), ("toUpperCase abc😀", _ => RuntimeLibrary.ToUpperCase(Text("abc😀"))),
        ("toLowerCase", _ => RuntimeLibrary.ToLowerCase(Text("HÉLLO Wörld"))), ("toLowerCase none", _ => RuntimeLibrary.ToLowerCase(Text("é😀"))),
        ("split a,b,,c", l => Split(l, "a,b,,c", ",")), ("split E 😀", l => Split(l, E, "😀")), ("split a😀b empty", l => Split(l, "a😀b", "")),
        ("split abc empty 2", l => Split(l, "abc", "", 2)), ("split empty ,", l => Split(l, "", ",")), ("split empty empty", l => Split(l, "", "")),
        ("split a,b,c , 2", l => Split(l, "a,b,c", ",", 2)), ("split a,b , 0", l => Split(l, "a,b", ",", 0)), ("split a--b-- --", l => Split(l, "a--b--", "--")),
        ("split é,ü ,", l => Split(l, "é,ü", ",")), ("split ab cd", l => Split(l, "ab", "cd")), ("split a,b , -1", l => Split(l, "a,b", ",", -1)),
        ("fromCodePoint 65", l => l.FromCodePoint(Num(65))), ("fromCodePoint 233", l => l.FromCodePoint(Num(233))), ("fromCodePoint 1F600", l => l.FromCodePoint(Num(0x1F600))),
        ("fromCodePoint 7FF", l => l.FromCodePoint(Num(0x7FF))), ("fromCodePoint 800", l => l.FromCodePoint(Num(0x800))), ("fromCodePoint FFFF", l => l.FromCodePoint(Num(0xFFFF))),
        ("fromCodePoint 10000", l => l.FromCodePoint(Num(0x10000))), ("fromCodePoint 10FFFF", l => l.FromCodePoint(Num(0x10FFFF))),
    ];

    private const string Expected =
        "length A: 11\n" +
        "length E: 5\n" +
        "length C: 5\n" +
        "length J: 7\n" +
        "length empty: 0\n" +
        "length emoji: 1\n" +
        "charAt E 1: [😀]\n" +
        "charAt E 2: [b]\n" +
        "charAt E -1: []\n" +
        "charAt E 99: []\n" +
        "charAt E 1.9: [😀]\n" +
        "charAt E NaN: [a]\n" +
        "charAt C 1: [\u0301]\n" +
        "codePointAt E 1: 128512\n" +
        "codePointAt E 0: 97\n" +
        "codePointAt E 5: -1\n" +
        "codePointAt C 1: 769\n" +
        "slice E 1 3: [😀b]\n" +
        "slice E -2: [😀c]\n" +
        "slice E 2 -1: [b😀]\n" +
        "slice E 3 1: []\n" +
        "slice A -100 2: [hé]\n" +
        "slice E -inf inf: [a😀b😀c]\n" +
        "substring E 3 1: [😀b]\n" +
        "substring E -5 2: [a😀]\n" +
        "substring E 2: [b😀c]\n" +
        "substring E NaN 2: [a😀]\n" +
        "indexOf E 😀: 1\n" +
        "indexOf E 😀 2: 3\n" +
        "indexOf E b😀c: 2\n" +
        "indexOf E x: -1\n" +
        "indexOf E empty 3: 3\n" +
        "indexOf E empty 99: 5\n" +
        "indexOf A wö: 6\n" +
        "indexOf J テキ: 3\n" +
        "indexOf E a -5: 0\n" +
        "lastIndexOf E 😀: 3\n" +
        "lastIndexOf E 😀 2: 1\n" +
        "lastIndexOf E empty 2: 2\n" +
        "lastIndexOf E empty: 5\n" +
        "lastIndexOf E a -5: 0\n" +
        "lastIndexOf E zz: -1\n" +
        "lastIndexOf E 😀 NaN: 3\n" +
        "lastIndexOf E c: 4\n" +
        "includes E b😀: true\n" +
        "includes E 😀 4: false\n" +
        "includes A wörld: true\n" +
        "startsWith E a😀: true\n" +
        "startsWith E 😀 1: true\n" +
        "startsWith E 😀 2: false\n" +
        "startsWith E empty 99: true\n" +
        "endsWith E 😀c: true\n" +
        "endsWith E 😀 4: true\n" +
        "endsWith E b 3: true\n" +
        "endsWith E E 5: true\n" +
        "endsWith E x: false\n" +
        "endsWith E 😀 0: false\n" +
        "padStart E 8 -: [---a😀b😀c]\n" +
        "padStart 7 3 0: [007]\n" +
        "padStart x 5 😀é: [😀é😀éx]\n" +
        "padStart x 4 empty: [x]\n" +
        "padStart abc 2 *: [abc]\n" +
        "padStart x 3: [  x]\n" +
        "padEnd x 4 ab: [xaba]\n" +
        "padEnd E 6 é: [a😀b😀cé]\n" +
        "padEnd x NaN: [x]\n" +
        "repeat 😀 3: [😀😀😀]\n" +
        "repeat ab 0: []\n" +
        "repeat ab 2.9: [abab]\n" +
        "repeat empty 5: []\n" +
        "repeat xy 5: [xyxyxyxyxy]\n" +
        "repeat ab NaN: []\n" +
        "trim W: [x y]\n" +
        "trimStart W: [x y \u3000\n" +
        "]\n" +
        "trimEnd W: [ \u0009\u00A0 x y]\n" +
        "trim marks: [a]\n" +
        "trim empty: []\n" +
        "trim abc: [abc]\n" +
        "trim nel: [\u0085a]\n" +
        "trim spaces: []\n" +
        "trimEnd é: [é]\n" +
        "toUpperCase A: [HÉLLO WÖRLD]\n" +
        "toUpperCase ABC: [ABC]\n" +
        "toUpperCase abc😀: [ABC😀]\n" +
        "toLowerCase: [héllo wörld]\n" +
        "toLowerCase none: [é😀]\n" +
        "split a,b,,c: 4[a|b||c]\n" +
        "split E 😀: 3[a|b|c]\n" +
        "split a😀b empty: 3[a|😀|b]\n" +
        "split abc empty 2: 2[a|b]\n" +
        "split empty ,: 1[]\n" +
        "split empty empty: 0[]\n" +
        "split a,b,c , 2: 2[a|b]\n" +
        "split a,b , 0: 0[]\n" +
        "split a--b-- --: 3[a|b|]\n" +
        "split é,ü ,: 2[é|ü]\n" +
        "split ab cd: 1[ab]\n" +
        "split a,b , -1: 2[a|b]\n" +
        "fromCodePoint 65: [A]\n" +
        "fromCodePoint 233: [é]\n" +
        "fromCodePoint 1F600: [😀]\n" +
        "fromCodePoint 7FF: [߿]\n" +
        "fromCodePoint 800: [ࠀ]\n" +
        "fromCodePoint FFFF: [\uFFFF]\n" +
        "fromCodePoint 10000: [𐀀]\n" +
        "fromCodePoint 10FFFF: [\U0010FFFF]\n";

    [Fact]
    public async Task TheLibraryStringMethodsCountCodePoints()
    {
        var run = await RunWithLibraryAsync((library, main) =>
        {
            var parts = main.Local("parts", IrType.ArrayOf(IrType.String));
            return Cases.SelectMany(@case => Show(library, parts, @case.Label, @case.Value(library)));
        });

        AssertOutput(run, Expected);
    }

    // An uncaught error reports the shared code and the message the library threw.
    [Theory]
    [InlineData("repeat -1")]
    [InlineData("repeat Infinity")]
    [InlineData("repeat too long")]
    [InlineData("padStart too long")]
    [InlineData("fromCodePoint -1")]
    [InlineData("fromCodePoint 1.5")]
    [InlineData("fromCodePoint 0x110000")]
    [InlineData("fromCodePoint a lone surrogate")]
    public async Task ARangeErrorFails(string error)
    {
        var run = await RunWithLibraryAsync((library, main) =>
        [
            Do(Print(Text("before"))),
            Do(Print(error switch
            {
                "repeat -1" => library.Repeat(Text("ab"), Num(-1)),
                "repeat Infinity" => library.Repeat(Text(""), Num(double.PositiveInfinity)),
                "repeat too long" => library.Repeat(Text("ab"), Num(1 << 28)),
                "padStart too long" => library.PadStart(Text("ab"), Num(1e10), Text(" ")),
                "fromCodePoint -1" => library.FromCodePoint(Num(-1)),
                "fromCodePoint 1.5" => library.FromCodePoint(Num(1.5)),
                "fromCodePoint 0x110000" => library.FromCodePoint(Num(0x110000)),
                _ => library.FromCodePoint(Num(0xD800)),
            })),
            Do(Print(Text("after"))),
        ]);

        Assert.Equal(1, run.ExitCode);
        Assert.Equal("before\n", run.StandardOutput);
        var message = error switch
        {
            "repeat -1" or "repeat Infinity" => "Invalid count value",
            "repeat too long" or "padStart too long" => "Invalid string length",
            "fromCodePoint a lone surrogate" => "a lone surrogate code point has no UTF-8 form",
            _ => "Invalid code point",
        };
        Assert.StartsWith($"trap Caldril.TypeScript.Runtime.Error: {message}\n", run.StandardError);
    }

    //   try { "ab".repeat(-1); } catch (e) { console.log((e as Error).message); }   prints the RangeError's message
    [Fact]
    public async Task ARangeErrorIsCaughtWithItsMessage()
    {
        var run = await RunWithLibraryAsync((library, main) =>
        {
            var e = main.Local("e", IrType.String);
            return
            [
                new IrStatement.Try(
                    [Do(Print(library.Repeat(Text("ab"), Num(-1))))],
                    new IrCatch(e, [Do(Print(new IrExpression.Local(e)))]),
                    null),
                Do(Print(Text("after"))),
            ];
        });

        Assert.Equal(0, run.ExitCode);
        Assert.Equal("Invalid count value\nafter\n", run.StandardOutput);
    }

    // Each helper is defined once however often it is used, and a helper's
    // own helpers follow it. Leave space for the shared validation body.
    [Fact]
    public void TheLibraryDefinesEachHelperOnce()
    {
        var functions = new List<IrFunction>();
        var library = new RuntimeLibrary(() => { functions.Add(null!); return functions.Count; }, (index, function) => functions[index - 1] = function)
        {
            LocalExport = (file, name, result, args) =>
            {
                Assert.Equal(("string.ts", "checkedCodePoint"), (file, name));
                return Call(0, result, args);
            },
        };
        var first = library.FromCodePoints(ArrayOf(IrType.Number, Num(97)));
        var second = library.FromCodePoints(ArrayOf(IrType.Number, Num(98), Num(99)));

        Assert.Equal(first is IrExpression.Call { Callee: IrCallee.Function { Index: var a } } ? a : -1,
            second is IrExpression.Call { Callee: IrCallee.Function { Index: var b } } ? b : -2);
        Assert.Equal(["String.fromCodePoints", "String.fromCodePoint"], functions.Select(static f => f.Name));
        Assert.Throws<ArgumentException>(() => library.CodePointText(Text("1")));
        Assert.Throws<RuntimeExportUnavailableException>(() => new RuntimeLibrary(() => 0, (_, _) => { }).Slice(Text(E), Num(1), Num(2)));
    }

    // ---- helpers ------------------------------------------------------------

    private static IrExpression Split(RuntimeLibrary library, string text, string separator, double limit = 4294967295) =>
        library.Split(Text(text), Text(separator), Num(limit));

    // Prints "label: value": a string in brackets, an array as its length and
    // its elements joined by "|" in brackets.
    private static IEnumerable<IrStatement> Show(RuntimeLibrary library, IrLocal parts, string label, IrExpression value)
    {
        IrExpression shown;
        if (value.Type == IrType.String)
            shown = Concat(Text("["), Concat(value, Text("]")));
        else if (value.Type == IrType.Number)
            shown = NumberText(value);
        else if (value.Type == IrType.Boolean)
            shown = Intrinsic(Caldril.Rmod.IntrinsicId.BoolToString, IrType.String, value);
        else
        {
            yield return Set(parts, value);
            shown = Concat(NumberText(Length(Get(parts))), Concat(Text("["), Concat(library.ArrayJoin(Get(parts), Text("|")), Text("]"))));
        }
        yield return Do(Print(Concat(Text(label + ": "), shown)));
    }

    // Exercise raw IR operands, including ill-formed text which cannot be
    // written in a source file. Treat the requested TypeScript helpers as
    // entries in a single checked graph and call their local function ids.
    internal static async Task<ToolRun> RunWithLibraryAsync(
        Func<RuntimeLibrary, IrFunctionBuilder, IEnumerable<IrStatement>> body,
        [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var runtime = await Toolchain.RuntimeLibraryAsync();
        var link = HilLink.Create(runtime, []);
        var inputs = new TypeScriptProject("program", [new("main.ts", "export {};")], "main.ts", [])
            { Link = link, RuntimeLibrary = runtime };
        var project = new HilProject(inputs);
        var analysis = TypeScriptCompiler.Analyze(inputs.Files, new TypeScriptAnalysisOptions { Project = project });
        Assert.False(analysis.Diagnostics.HasErrors);
        var (client, compare) = HilCompiler.Build(analysis, inputs.ModuleName, global::Caldril.TypeScript.Frontend.Checking.CompilerOptions.Profile, null, null, default);
        compare();
        var entry = client.Modules.Single();
        Dictionary<(string, string), int> requested = [];
        _ = Build(1, (file, name, result, args) =>
        {
            if (!requested.ContainsKey((file, name)))
            {
                var path = RuntimeModule.Identity + "/" + file;
                var function = Assert.IsType<Caldril.Hil.Operand.Code>(link.Runtime!.Definitions[(path, name)]).Function;
                if (!entry.Requests.Any(request => request.File == path)) entry.Requests.Add(new(path, path));
                requested.Add((file, name), project.Functions.Count);
                project.Functions.Add((function, name));
            }
            return Call(0, result, args);
        });
        var (program, missing) = ProgramLowering.Lower(project.Combine(client), entry.File, project);
        Assert.Empty(missing);
        Assert.NotNull(program);
        var (main, helpers) = Build(program.Functions.Length, (file, name, result, args) =>
        {
            var id = program.Exports!.Functions[requested[(file, name)]];
            return Call(id, result, args);
        });
        return await Toolchain.EmitAndRunAsync(() => program with
        {
            Identity = new(inputs.ModuleName),
            SourceNames = [.. project.SourceNames],
            Functions = [main, .. program.Functions.Skip(1), .. helpers],
            Exports = program.Exports is { } exports ? exports with { Functions = [] } : null,
        }, test);

        (IrFunction Main, List<IrFunction> Helpers) Build(int first, Func<string, string, IrType, IrExpression[], IrExpression> call)
        {
            List<IrFunction> functions = [];
            var library = new RuntimeLibrary(() => { functions.Add(null!); return first + functions.Count - 1; },
                (index, function) => functions[index - first] = function) { LocalExport = call };
            var main = new IrFunctionBuilder("main", IrType.ExitCode);
            return (main.Build([.. body(library, main)]), functions);
        }
    }

    private static IrExpression Parse(string text) =>
        Intrinsic(Caldril.Rmod.IntrinsicId.StringParseF64OrNan, IrType.Number, Text(text));
}
