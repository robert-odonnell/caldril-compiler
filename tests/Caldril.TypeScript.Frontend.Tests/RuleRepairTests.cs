namespace Caldril.TypeScript.Frontend.Tests;

// The repairs of the selected level (Repairs/VariableRepairs.cs): what each writes, and
// whether it is the fix. The edited program is run where a test gives its output, which is what
// JavaScript prints for the program as it was written.
public sealed class RuleRepairTests
{
    private static async Task<RepairSession> SessionAsync(string source) =>
        RepairSession.OfSource(new("main", [new("main.ts", source)], "main.ts", []) { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() }, Toolchain.Level4.Value);

    // `let` for `var`, where nothing can tell.
    [Theory]
    [InlineData("var x = 1; x = x + 1; console.log(x);", "2")]
    [InlineData("var x: number | undefined; console.log(x);", "undefined")]
    [InlineData("for (var i = 0; i < 2; i++) console.log(i); for (var i = 5; i < 6; i++) console.log(i);", "0\n1\n5")]
    [InlineData("var seen = new Map<number, number>(); function f(n: number) { seen.set(n, n); return seen.size; } console.log(f(1), f(2));", "1 2")]
    [InlineData("function f() { return x; } var x = 3; console.log(f());", "3")]
    [InlineData("for (const n of [1, 2]) { var twice = n * 2; console.log(twice); }", "2\n4")]
    [InlineData("function f(x: number) { return x; } { var x = 1; console.log(x); } console.log(f(4));", "1\n4")]
    public async Task VarBecomesLetWhereNothingCanTell(string source, string expected)
    {
        var session = await SessionAsync(source);
        var lets = session.Repairs.Where(static repair => repair.Name == "let").ToList();
        Assert.NotEmpty(lets);
        Assert.All(lets, repair => Assert.True(session.IsTheFix(repair, new(50)), session.Check(repair, new(50)).Reason));
        var fixedSource = session.Apply([.. lets], new(50)).Files[0].Text;
        Assert.Equal(source.Replace("var ", "let ", StringComparison.Ordinal), fixedSource);
        await PrintsAsync(fixedSource, expected);
    }

    // It is offered, and may change what the program does.
    [Theory]
    [InlineData("const later: (() => number)[] = []; for (var i = 0; i < 2; i++) later.push(() => i); console.log(later[0]());")]
    [InlineData("for (const n of [1, 2]) { var last: number | undefined; console.log(last); last = n; }")]
    [InlineData("console.log(f()); var x = 3; function f() { return g(); } function g() { return x; }")]
    [InlineData("var x: number = f(); function f() { return typeof x === 'number' ? 1 : 2; } console.log(x);")]
    [InlineData("const f = () => x; console.log(f()); var x = 3;")]
    [InlineData("export var x = 3; console.log(x);")]
    [InlineData("switch (Math.abs(1)) { case 1: var x = 1; console.log(x); break; default: x = 2; console.log(x); }")]
    public async Task ItIsNotTheFixWhereSomethingCan(string source)
    {
        var session = await SessionAsync(source);
        Assert.False(Assert.Single(session.Repairs, static repair => repair.Name == "let").PreservesMeaning);
    }

    // The name is used outside the block, or no block is there.
    [Theory]
    [InlineData("{ var x = 1; } console.log(x);")]
    [InlineData("for (var i = 0; i < 2; i++) { } console.log(i);")]
    [InlineData("if (Math.abs(1) > 0) var x = 1;")]
    [InlineData("var x = 1; { var x = 2; } console.log(x);")]
    public async Task ItIsNotOfferedWhereTheNameWouldBeLost(string source) =>
        Assert.DoesNotContain((await SessionAsync(source)).Repairs, static repair => repair.Name == "let");

    [Theory]
    [InlineData("const a: number = 1; const b: number = 2; console.log(a == b, a != b);", "false true")]
    [InlineData("const a: string = 'x'; console.log(a == 'x');", "true")]
    [InlineData("const [a, b] = [1, 2]; const o = { a }; console.log(o.a, b);", "1 2")]
    [InlineData("const a = Array<number>(2).fill(3); console.log(a.length, a.at(0));", "2 3")]
    [InlineData("try { throw RangeError('far'); } catch (e) { console.log(e instanceof RangeError); }", "true")]
    [InlineData("console.log(Error('x').message);", "x")]
    [InlineData("function f(s: string, b?: boolean) { console.log(!s, !!s.trim(), !(b)); } f(''); f('x', true);", "true false true\nfalse true false")]
    [InlineData("const xs: number[] = []; const m = new Map<string, number>(); console.log(xs.length ? 1 : 2, !m.size);", "2 true")]
    [InlineData("console.log(!new Uint8Array(0).length, !!new Uint8Array(2).length);", "true true")]
    public async Task OnlyLooseComparisonsNeedAnEdit(string source, string expected)
    {
        var session = await SessionAsync(source);
        if (source.Contains("==", StringComparison.Ordinal))
        {
            Assert.NotEmpty(session.Repairs);
            Assert.All(session.Repairs, repair => Assert.Equal("strict-equality", repair.Name));
            Assert.All(session.Repairs, repair => Assert.True(session.IsTheFix(repair, new(50))));
            source = session.Apply(session.Repairs, new(50)).Files[0].Text;
        }
        else Assert.Empty(session.Repairs);
        await PrintsAsync(source, expected);
    }

    [Fact]
    public async Task StrictEqualityCanChangeTheResultForTwoAbsentValues()
    {
        const string source = "const a: number | null = Math.abs(1) > 0 ? 1 : null; const b: number | undefined = Math.abs(1) > 0 ? 1 : undefined; console.log(a == b);";
        var session = await SessionAsync(source);
        var repair = Assert.Single(session.Repairs);
        Assert.Equal("strict-equality", repair.Name);
        Assert.False(session.IsTheFix(repair, new(50)));
    }

    // spec: TS-ARRAY-013(6)
    [Theory]
    [InlineData("Array<number>(2)")]
    [InlineData("new Array<number>(2)")]
    [InlineData("Array<number>(2).fill(3, 1)")]
    [InlineData("new Array<number>(2).fill(3, 1)")]
    public async Task InsertingNewCannotInitializeTheArraySlots(string expression)
    {
        var session = await SessionAsync($"const a = {expression}; console.log(a.length);");
        Assert.Null(session.Compilation.Image);
        Assert.Contains(session.Compilation.Diagnostics.Items, static diagnostic =>
            diagnostic.Message.Contains("An array operation that can leave a hole", StringComparison.Ordinal));
        Assert.DoesNotContain(session.Repairs, static repair => repair.Name == "insert-new");
    }

    [Fact]
    public async Task APlainClassNeedsNew()
    {
        var session = await SessionAsync("class PlainError { } const e = PlainError(); console.log(e instanceof PlainError);");
        var repair = Assert.Single(session.Repairs);
        Assert.Equal("insert-new", repair.Name);
        Assert.False(repair.PreservesMeaning);
    }

    // spec: CMP-HIL-014(7), CMP-DRIVER-009(2)
    [Fact]
    public async Task RemovingANullBaseIsOnlyASuggestion()
    {
        var session = await SessionAsync("class A extends null {}");
        var repair = Assert.Single(session.Repairs);
        Assert.Equal("remove-extends", repair.Name);
        Assert.False(session.IsTheFix(repair, new(50)));
        Assert.Equal(RepairState.Valid, session.Check(repair, new(50)).State);
        Assert.DoesNotContain("extends", session.Apply([repair], new(50)).Files[0].Text, StringComparison.Ordinal);
    }

    private const string Kinds = """
        class Box { n: number | undefined; constructor(n: number | undefined) { this.n = n; } get size(): number { return 0; } }
        function show(x: number | undefined, s: string, f: boolean | undefined, box: Box) {
          console.log(CODE);
        }
        show(undefined, "", undefined, new Box(undefined));
        show(0, "", false, new Box(0));
        show(NaN, "a", true, new Box(NaN));
        show(-0, "a", true, new Box(2));
        show(3, "a", true, new Box(3));
        """;

    // spec: CMP-HIL-001(1). Ordinary truth tests need no repair. Check the equivalent explicit test too.
    [Theory]
    [InlineData("x ? 1 : 2", "x !== undefined && x !== 0 && x === x ? 1 : 2", "2\n2\n2\n2\n1")]
    [InlineData("x && s", "(x !== undefined && x !== 0 && x === x ? s : x)", "undefined\n0\nNaN\n-0\na")]
    [InlineData("s || \"none\"", "(s !== \"\" ? s : \"none\")", "none\nnone\na\na\na")]
    [InlineData("box.n || 7", "(box.n !== undefined && box.n !== 0 && box.n === box.n ? box.n : 7)", "7\n7\n7\n2\n3")]
    [InlineData("[0, 1, NaN].filter(n => n).length", "[0, 1, NaN].filter(n => n !== 0 && n === n).length", "1\n1\n1\n1\n1")]
    [InlineData("x ||= 7", "(x !== undefined && x !== 0 && x === x ? x : (x = 7))", "7\n7\n7\n7\n3")]
    [InlineData("x &&= 7", "(x !== undefined && x !== 0 && x === x ? (x = 7) : x)", "undefined\n0\nNaN\n-0\n7")]
    public async Task TruthyIsJavaScriptsTest(string code, string repaired, string expected)
    {
        var source = Kinds.Replace("CODE", code, StringComparison.Ordinal);
        var session = await SessionAsync(source);
        if (code.Contains(" || ", StringComparison.Ordinal))
        {
            Assert.Contains(session.Repairs, static repair => repair.Name == "nullish" && !repair.PreservesMeaning);
            if (code.StartsWith("s ", StringComparison.Ordinal))
            {
                var fix = Assert.Single(session.Repairs, static repair => repair.Name == "truthy");
                Assert.True(session.IsTheFix(fix, new(50)));
                await PrintsAsync(session.Apply([fix], new(50)).Files[0].Text, expected);
            }
        }
        else
        {
            Assert.Empty(session.Repairs);
            await PrintsAsync(source, expected);
        }
        await PrintsAsync(Kinds.Replace("CODE", repaired, StringComparison.Ordinal), expected);
    }

    private const string Views = """
        interface View { n: number; s: string | undefined; b: bigint | null; f: boolean | undefined; }
        abstract class Shape { abstract sides: number; }
        class Square extends Shape { sides = 4; }
        class Cell<T> { constructor(public readonly n: number, public value: T) { } }
        class Pair { static total = 2; left = new Cell(0, "a"); }
        namespace Limits { export const most: number = Math.abs(3); }
        function show(v: View, shape: Shape, cell: Cell<string>, pair: Pair, part: Pick<Pair, "left"> & { n: number }, xs: number[], text: string, m: Map<string, number>) {
          console.log(CODE);
        }
        show({ n: 1, s: "", b: 0n, f: false }, new Square(), new Cell(NaN, "b"), new Pair(), { left: new Cell(1, "c"), n: 1 }, [], "x", new Map<string, number>());
        """;

    // spec: CMP-DRIVER-009(2). A property read can run a getter. Never duplicate it automatically.
    [Theory]
    [InlineData("v.n ? 1 : 2", "v.n !== 0 && v.n === v.n ? 1 : 2", "1")]
    [InlineData("v.s ? 1 : 2", "(v.s ?? \"\") !== \"\" ? 1 : 2", "2")]
    [InlineData("!v.b", "!((v.b ?? 0n) !== 0n)", "true")]
    [InlineData("v.s || \"none\"", "(v.s !== undefined && v.s !== \"\" ? v.s : \"none\")", "none")]
    [InlineData("shape.sides ? 1 : 2", "shape.sides !== 0 && shape.sides === shape.sides ? 1 : 2", "1")]
    [InlineData("part.n ? 1 : 2", "part.n !== 0 && part.n === part.n ? 1 : 2", "1")]
    [InlineData("cell.n ? 1 : 2", "cell.n !== 0 && cell.n === cell.n ? 1 : 2", "2")]
    [InlineData("pair.left.n || 7", "(pair.left.n !== 0 && pair.left.n === pair.left.n ? pair.left.n : 7)", "7")]
    [InlineData("Pair.total ? 1 : 2", "Pair.total !== 0 && Pair.total === Pair.total ? 1 : 2", "1")]
    [InlineData("Limits.most ? 1 : 2", "Limits.most !== 0 && Limits.most === Limits.most ? 1 : 2", "1")]
    [InlineData("text.length || 7", "(text.length !== 0 ? text.length : 7)", "1")]
    public async Task APropertyReadIsNotRepeatedByAFix(string code, string repaired, string expected)
    {
        var session = await SessionAsync(Views.Replace("CODE", code, StringComparison.Ordinal));
        Assert.DoesNotContain(session.Repairs, static repair => repair.PreservesMeaning);
        await PrintsAsync(Views.Replace("CODE", repaired, StringComparison.Ordinal), expected);
    }

    // Why a class's field is read freely: an object with a getter of its own cannot stand in for an instance.
    [Fact]
    public async Task AnObjectWithAGetterIsNoInstance() => Assert.Contains(
        (await Toolchain.CompileAtLevelAsync(Toolchain.Level4.Value, "class Cell { n = 0; } const c: Cell = { get n() { return 1; } }; console.log(c.n);")).Diagnostics.Items, static item => item.IsError);

    // A falsy operand keeps its sign.
    [Fact]
    public async Task TheFalsyValueItselfIsKept()
    {
        var session = await SessionAsync("function f(n: number) { return 1 / (n && 1); } console.log(f(-0), f(0), f(4));");
        var text = session.Apply(session.Repairs, new(50)).Files[0].Text;
        Assert.Empty(session.Repairs);
        await PrintsAsync(text, "-Infinity Infinity 1");
    }

    // The other test is offered beside it, and an accessor could answer differently each time.
    [Theory]
    [InlineData("x || 7", "nullish", "x ?? 7")]
    public async Task ASuggestionIsNeverTheFix(string code, string name, string repaired)
    {
        var session = await SessionAsync(Kinds.Replace("CODE", code, StringComparison.Ordinal));
        var repair = Assert.Single(session.Repairs, repair => repair.Name == name);
        Assert.Equal(RepairState.Valid, session.Check(repair, new(50)).State);
        Assert.False(session.IsTheFix(repair, new(50)));
        Assert.Contains($"console.log({repaired});", session.Apply([repair], new(50)).Files[0].Text, StringComparison.Ordinal);
    }

    // Neither operand needs a repair.
    [Fact]
    public async Task TheOperandsOfOneConditionNeedNoRepair()
    {
        var session = await SessionAsync(Kinds.Replace("CODE", "x && box.n ? 1 : 2", StringComparison.Ordinal));
        Assert.Empty(session.Repairs);
        await PrintsAsync(session.Files[0].Text, "2\n2\n2\n2\n1");
    }

    // A call is evaluated once and its fallback is only evaluated if needed.
    [Fact]
    public async Task AComputedFallbackKeepsEvaluationOrder()
    {
        var session = await SessionAsync("""
            let count = 0;
            function read(): string { count++; return count === 1 ? "first" : ""; }
            function fallback(): string { count++; return "last"; }
            function pick() { return read() || fallback(); }
            console.log(pick(), count, pick(), count);
            """);
        var suggestion = Assert.Single(session.Repairs);
        Assert.Equal("nullish", suggestion.Name);
        Assert.False(session.IsTheFix(suggestion, new(50)));
        await PrintsAsync(session.Files[0].Text.Replace("return read() || fallback();",
            "const value = read(); return value ? value : fallback();", StringComparison.Ordinal), "first 1 last 3");
    }

    // A write through a getter and the middle of a longer chain cannot be repaired by replacing just a name.
    [Theory]
    [InlineData("box.n ||= 7")]
    [InlineData("box.size && x && s")]
    public async Task NothingIsOfferedForTheMiddleOfAnExpression(string code)
    {
        var session = await SessionAsync(Kinds.Replace("CODE", code, StringComparison.Ordinal));
        Assert.DoesNotContain(session.Repairs, static repair => repair.Edits[0].Span.Length == 1);
    }

    private static async Task PrintsAsync(string source, string expected)
    {
        var result = await Toolchain.RunLevel4Async(source, nameof(RuleRepairTests));
        Assert.True(result.ExitCode == 0, result.StandardError);
        Assert.Equal(expected, result.StandardOutput.ReplaceLineEndings("\n").TrimEnd('\n'));
    }
}
