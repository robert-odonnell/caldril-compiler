using System.Runtime.CompilerServices;

namespace Caldril.TypeScript.Frontend.Tests;

// Level 3 checks indexed reads, assertions and array holes at run time.
// Refusal tests below keep the default level 4.
public sealed class RuntimeLibraryTests
{
    private static async Task<string> RunAsync(string source, [CallerMemberName] string test = "")
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    // Exercise each range check through the public member.
    [Theory]
    [InlineData("\"\".repeat(Infinity)", "Invalid repeat count")]
    [InlineData("String.fromCodePoint(0x110000)", "Invalid code point")]
    [InlineData("String.fromCodePoint(0xd800, -1)", "Invalid code point")]
    [InlineData("Infinity.toFixed(-1)", "Invalid digits for toFixed: use a whole number from 0 to 100.")]
    [InlineData("(1.5).toString(37)", "Invalid radix")]
    [InlineData("Math.imul(1.5, 1)", "Expected a 32-bit integer word")]
    public async Task TheProgramCatchesTheLibraryRangeError(string expression, string message)
    {
        var output = await RunAsync($$"""
            try { {{expression}}; }
            catch (e) {
                if (e instanceof RangeError) console.log(e instanceof Error, e.name, e.message);
            }
            """);
        Assert.Equal($"true RangeError {message}\n", output);
    }

    // The length of a text has no limit of its own. The host's allocation budget stops it.
    [Theory]
    [InlineData("\"ab\".repeat(268435456)")]
    [InlineData("\"x\".padStart(Infinity)")]
    [InlineData("\"x\".padEnd(Infinity)")]
    public async Task ATextBeyondTheBudgetTraps(string expression)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level4.Value, $"console.log(({expression}).length);", expectedTrap: "BudgetExhausted");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains("BudgetExhausted", run.StandardError, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"x\".replace(\"y\", directive)", "x")]
    [InlineData("\"x\".replaceAll(\"y\", directive)", "x")]
    [InlineData("(1.5).toString(2)", "1.1")]
    [InlineData("NaN.toExponential(1.5)", "NaN")]
    [InlineData("Infinity.toPrecision(0)", "Infinity")]
    public async Task ReplacementAndFormattingReturnValues(string expression, string expected)
    {
        var output = await RunAsync($"const directive = \"$&\"; console.log({expression});");
        Assert.Equal(expected + "\n", output);
    }

    [Fact]
    public async Task ParseIntRoundsAndEmptyReduceThrowsTypeError()
    {
        var output = await RunAsync("""
            console.log(parseInt("20000000000001", 16));
            const empty: number[] = [];
            try { empty.reduce((a, b) => a + b); }
            catch (e) {
                if (e instanceof TypeError) console.log(e instanceof Error, e.name, e.message);
            }
            """);
        Assert.Equal("9007199254740992\n" +
            "true TypeError Reduce of empty array with no initial value\n", output);
    }

    [Fact]
    public async Task EmptyLiteralsAllocateAtTheirInferredElementType()
    {
        var output = await RunAsync("""
            function parts(root: boolean): string[] {
                const collected = [];
                collected.push("end");
                collected.unshift("start");
                const result = root ? [] : [...collected];
                result.push("tail");
                return result;
            }
            console.log(parts(false).join("/"));
            console.log(parts(true).join("/"));
            const mixed = [];
            mixed.push(7);
            mixed.push("eight");
            console.log(mixed.join(","));
            """);
        Assert.Equal("start/end/tail\ntail\n7,eight\n", output);
    }

    [Theory]
    [InlineData("const xs = []; const alias = xs; xs.push(1);", "Variable 'xs' implicitly has type 'any[]'")]
    [InlineData("const xs = []; xs.push(1); const ints: number[] = xs; xs.push('x');", "Sharing the evolving array 'xs' across incompatible element types is not in Caldril at level 4.")]
    [InlineData("let xs = []; xs.push(1); const texts: string[] = []; xs = texts;", "Writing or deleting a field through an incompatible type is not in Caldril at level 4.")]
    public async Task UnresolvedReadsAndNarrowerArrayAliasesAreRefused(string source, string reason)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains(reason, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ArrayEditsAndSearchRetainIdentityAndOrder()
    {
        var output = await RunAsync("""
            const xs = [1, 2, 3];
            const alias = xs;
            console.log(xs.reverse() === alias);
            console.log(xs.shift());
            console.log(xs.unshift(...xs));
            console.log(xs.splice(-3, 1, 7, 8).join());
            console.log(alias.join());
            console.log(xs.splice(1, 3).join());
            console.log(xs.fill(9, -1) === alias);
            console.log(xs.join());
            console.log(xs.find(x => x > 1) ?? -1);
            console.log(xs.findLast(x => x > 1) ?? -1);
            console.log(xs.find(x => x < 0) === undefined);
            console.log([[1, 2], [3]].flat().join());
            console.log(xs.flatMap(x => [x, -x]).join());
            """);
        Assert.Equal("true\n3\n4\n1\n2,7,8,2,1\n7,8,2\ntrue\n2,9\n2\n9\ntrue\n1,2,3\n2,-2,9,-9\n", output);
    }

    [Fact]
    public async Task IntegerRadicesUseBinary64Digits()
    {
        var output = await RunAsync("""
            for (const r of [2, 3, 7, 16, 36]) console.log((1e24).toString(r));
            console.log(`${(-255).toString(16)} ${(35).toString(36)} ${(-0).toString(2)}`);
            console.log(`${(1.25).toString(10)} ${(1.25).toString()} ${(-0).toString()}`);
            console.log(`${(1 / 0).toString(3)} ${(0 / 0).toString(2)}`);
            """);
        Assert.Equal("11010011110000100001101111001110110011001110110110100000000000000000000000000000\n" +
            "110112111011220022020121201011001100000000000000000\n21134501161546523613000000000\n" +
            "d3c21bcecceda0000000\n4iuaj6s1qvc00000\n-ff z 0\n1.25 1.25 0\nInfinity NaN\n", output);
    }

    // The SHA-256 of these 175 newline-terminated lines.
    // This covers both ends of the safe range and every digit of MAX_VALUE.
    [Fact]
    public async Task AllIntegerRadicesMatchRecordedOutputAtBinary64Boundaries()
    {
        var output = await RunAsync("""
            for (let radix = 2; radix <= 36; radix++) {
                for (const n of [36, -9007199254740991, 9007199254740992, 1e24, Number.MAX_VALUE])
                    console.log(n.toString(radix));
            }
            """);
        var digest = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(output));
        Assert.Equal("ea08d73f81b327cc698f930d6cee219c02aaf590d79df6cfc39d08562a8db224", Convert.ToHexStringLower(digest));
    }

    [Fact]
    public async Task RadicesTruncateAndOutOfRangeValuesThrow()
    {
        var output = await RunAsync("""
            for (const r of [1, 37, 2.5, 0 / 0, 16]) {
                try { console.log((2.5).toString(r)); }
                catch (e) { if (e instanceof RangeError) console.log(e.message); }
            }
            """);
        Assert.Equal("Invalid radix\nInvalid radix\n10.1\nInvalid radix\n2.8\n", output);
    }

    [Fact]
    public async Task FormatExactBinary64()
    {
        var output = await RunAsync("""
            console.log((1.005).toFixed(2));
            console.log((2.55).toFixed(1));
            console.log((-1.25).toFixed(1));
            console.log((0.9995).toPrecision(3));
            console.log((9999).toExponential(2));
            console.log((1e-7).toPrecision(3));
            console.log((19.75).toFixed());
            console.log((0.00001).toFixed(2));
            console.log((0.5).toFixed(0));
            console.log((0).toExponential(2));
            console.log((0.1).toPrecision(75));
            console.log(Number.MIN_VALUE.toExponential(20));
            console.log(Number.MAX_VALUE.toPrecision(30));
            """);
        Assert.Equal("1.00\n2.5\n-1.3\n1.00\n1.00e+4\n1.00e-7\n20\n0.00\n1\n0.00e+0\n0.100000000000000005551115123125782702118158340454101562500000000000000000000\n4.94065645841246544177e-324\n1.79769313486231570814527423732e+308\n", output);
    }

    [Theory]
    [InlineData("""console.log("abc".split().join("|"));""", "TS2554")]
    [InlineData("""function split(s: string | undefined): string { return "abba".split(s, 2).join(":"); }""", "TS2769")]
    [InlineData("""console.log("ab".split(undefined, 0).length);""", "TS2769")]
    public async Task SplitRequiresASeparator(string source, string code)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.Equal(code, Assert.Single(compilation.Diagnostics.Items).ExternalCode);
    }

    [Fact]
    public async Task ConvertAndReplace()
    {
        var output = await RunAsync("""
            console.log(Number(" +12.25e1 "));
            console.log(Number("-Infinity"));
            console.log(Number.isNaN(Number("12.3xyz")));
            console.log(Number.isNaN(Number("1e+")));
            console.log(Number(true) + Number(false));
            console.log(Number.parseFloat("3.5tail") + Number.parseInt("ff", 16));
            console.log(Number.isFinite(Infinity));
            console.log(Number.isInteger(3.5));
            console.log("mississippi".replace("ss", "!"));
            console.log("aaa".replaceAll("aa", "b"));
            console.log("abc".replaceAll("", "-"));
            console.log("".replace("", "hi"));
            console.log("abc".split(",").join("|"));
            console.log(" a ".trimStart().trimEnd().repeat(2).padStart(4, ".").padEnd(5, "!"));
            """);
        Assert.Equal("122.5\n-Infinity\ntrue\ntrue\n1\n258.5\nfalse\nfalse\nmi!issippi\nba\n-a-b-c-\nhi\nabc\n..aa!\n", output);
    }

    [Fact]
    public async Task ConstructAndCopyArrays()
    {
        var output = await RunAsync("""
            const nums = Array.of(4, 2, 1);
            const copy = Array.from(nums);
            nums[0] = 0;
            console.log(copy.includes(4));
            console.log(copy.indexOf(2));
            console.log(copy.findIndex(x => x === 1));
            console.log(Array.from("a😀b").join("|"));
            const set = new Set<number>([1, 1, 3]);
            console.log(Array.from(set).join());
            const map = new Map<string, number>([["first", 7], ["second", 9]]);
            console.log(Array.from(map.values()).join());
            console.log(Array.from({length: 4}, (_, i) => i * 2).join());
            console.log(Array.from(copy, (x, i) => x + i).join());
            console.log(Array.isArray(nums));
            console.log(Array.isArray("x"));
            console.log(new Array<number>(2).fill(7).join());
            """);
        Assert.Equal("true\n1\n2\na|😀|b\n1,3\n7,9\n0,2,4,6\n4,3,3\ntrue\nfalse\n7,7\n", output);
    }

    [Fact]
    public async Task JoinProfileTasks()
    {
        var output = await RunAsync("""
            async function work(x: number): Promise<number> { return x * 2; }
            const tasks = [work(3), Promise.resolve(1)];
            const all = Promise.all(tasks);
            tasks[0] = work(7);
            console.log((await all).join());
            const p = Promise.resolve(4);
            console.log(Promise.resolve(p) === p);
            console.log(await p);
            await Promise.resolve();
            const set = new Set<Promise<number>>([Promise.resolve(3), Promise.resolve(6)]);
            console.log((await Promise.all(set)).join());
            const map = new Map<string, Promise<number>>([["a", p]]);
            console.log((await Promise.all(map.values())).join());
            const wide = await Promise.resolve<number | string>(4);
            if (typeof wide === "number") console.log(wide + 1);
            """);
        Assert.Equal("6,1\ntrue\n4\n3,6\n4\n5\n", output);
    }

    [Fact]
    public async Task UtilityTypeValues()
    {
        var output = await RunAsync("""
            type Pair = { a: number; b: number };
            function sum(x: number, y: number): number { return x + y; }
            type Args = Parameters<typeof sum>;
            const value: ReturnType<typeof sum> = sum(2, 4);
            const a: Pick<Pair, "a"> = {a: value};
            const b: Omit<Pair, "a"> = {b: 2};
            const pair: Readonly<Pair> = {a: a.a, b: b.b};
            const p: Partial<Pair> = {a: 3};
            const req: Required<Partial<Pair>> = {a: 5, b: 4};
            const n: NonNullable<number | null> = 7;
            const arg: Args[0] = 5;
            console.log(pair.a + pair.b + (p.a ?? 0) + req.a + n + arg);
            const dict: Record<string, number> = {start: 2};
            dict["end"] = 3;
            dict["start"] = dict["start"]! + 4;
            console.log(dict["start"]! + dict["end"]!);
            """);
        Assert.Equal("28\n9\n", output);
    }

    [Fact]
    public async Task ProjectMapEntriesAndVisitLiveIterables()
    {
        var output = await RunAsync("""
            const m = new Map<number, string>([[1, "a"], [2, "b"]]);
            const out = Array.from(m, ([key, value], index) => {
                if (index === 0) { m.delete(2); m.set(3, "c"); }
                return key + value + index;
            });
            console.log(out.join());
            const size: undefined[] = [undefined];
            function makeMapper(): (v: undefined, i: number) => number {
                size.push(undefined, undefined);
                return (_, i) => { size.length = 0; return i; };
            }
            console.log(Array.from(size, makeMapper()).join());
            const list = [4, 1];
            console.log(Array.from(list, (v, i) => { if (i === 0) list.push(6); return v; }).join());
            const s = new Set<string>(["a", "b"]);
            console.log(Array.from(s, (v, i) => { if (i === 0) s.add("c"); return v + i; }).join());
            """);
        Assert.Equal("1a0,3c1\n0\n4,1,6\na0,b1,c2\n", output);
    }

    // spec: CMP-HIL-005(6)
    [Fact]
    public async Task LengthGrowthLeavesHolesEvenWhenUndefinedIsAnElement()
    {
        const string source = "const size: undefined[] = [undefined];\nsize.length = 3;";
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        var error = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal("An array operation that can leave a hole is not in Caldril at level 4. " +
            "Initialize every item. Use push to append or write an existing index.", error.Message);
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, expectedTrap: "InvalidArray");
        Assert.Equal(1, run.ExitCode);
        Assert.StartsWith("trap InvalidArray: main.ts:2:1: NoHoles", run.StandardError, StringComparison.Ordinal);
    }

    // ToIntegerOrInfinity and ToInt32 give +0 for -0 (and for -0.5), so no position or word is -0.
    [Theory]
    [InlineData("Math.imul(z, 1)", "Math.imul(1, z)", "Math.imul(z, z)")]
    [InlineData("[7].lastIndexOf(7, z)", "[7].lastIndexOf(7, h)", "['x'].lastIndexOf('x', z)")]
    [InlineData("[7].indexOf(7, z)", "[7].indexOf(7, h)", "new Int8Array([7]).indexOf(7, z)")]
    [InlineData("new Int8Array([7]).lastIndexOf(7, h)", "new Float64Array([7]).lastIndexOf(7, z)", "Math.clz32(z) - 32")]
    [InlineData("'ab'.lastIndexOf('', z)", "'ab'.lastIndexOf('', h)", "''.lastIndexOf('', z)")]
    public async Task AWordOrAPositionIsNeverNegativeZero(params string[] expressions)
    {
        var tests = string.Join(", ", expressions.Select(e => $"1 / ({e})"));
        Assert.Equal("Infinity Infinity Infinity\n", await RunAsync($"const [z, h] = [-0, -0.5]; console.log({tests});"));
    }

    [Fact]
    public async Task MathWordsAndNarrowFloats()
    {
        var output = await RunAsync("""
            console.log(Math.hypot(3, 4));
            console.log(Math.hypot(...[NaN, Infinity]));
            console.log(Math.clz32(0) + Math.clz32(1));
            console.log(Math.imul(0xffffffff, 0xffffffff));
            console.log(Math.imul(-2147483648, 3));
            console.log(Math.fround(1 + 2 ** -24));
            console.log(Math.fround(1 + 3 * 2 ** -24));
            console.log(Math.fround(1e-40));
            console.log(Math.f16round(1.00048828125));
            console.log(Math.f16round(65520));
            """);
        Assert.Equal("5\nInfinity\n63\n1\n-2147483648\n1\n1.000000238418579\n9.99994610111476e-41\n1\nInfinity\n", output);
    }

    [Fact]
    public async Task SumPreciselyAcrossBinary64Range()
    {
        var output = await RunAsync("""
            console.log(Object.is(Math.sumPrecise([]), -0));
            console.log(Object.is(Math.sumPrecise([-0, -0]), -0));
            console.log(Object.is(Math.sumPrecise([-0, 0]), -0));
            console.log(Math.sumPrecise([1e100, 1, -1e100]));
            console.log(Math.sumPrecise([Number.MAX_VALUE, Number.MAX_VALUE, -Number.MAX_VALUE]));
            console.log(Math.sumPrecise([-Number.MAX_VALUE, -Number.MAX_VALUE]));
            console.log(Math.sumPrecise([Number.MIN_VALUE, -Number.MIN_VALUE]));
            console.log(Math.sumPrecise([1, Number.EPSILON / 2]));
            console.log(Math.sumPrecise([1, Number.EPSILON / 2, Number.MIN_VALUE]));
            console.log(Math.sumPrecise(new Set<number>([1, 2, 3])));
            const m = new Map<string, number>([["x", 8], ["y", -3]]);
            console.log(Math.sumPrecise(m.values()));
            console.log(Math.sumPrecise([Infinity, -Infinity]));
            console.log(Math.sumPrecise([NaN, Infinity]));
            """);
        Assert.Equal("true\ntrue\nfalse\n1\n1.7976931348623157e+308\n-Infinity\n0\n1\n1.0000000000000002\n6\n5\nNaN\nNaN\n", output);
    }

    // Math.sumPrecise takes an iterable of numbers.
    [Theory]
    [InlineData("Math.sumPrecise(1);")]
    [InlineData("Math.sumPrecise('123');")]
    [InlineData("Math.sumPrecise(['123']);")]
    [InlineData("Math.sumPrecise(...['123'] as [string]);")]
    [InlineData("globalThis.Math['sumPrecise'](new BigInt64Array(2));")]
    [InlineData("Math.sumPrecise();", "TS2554")]
    public async Task SumPreciseRequiresANumericIterable(string source, string code = "TS2345")
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        Assert.Equal(code, Assert.Single(result.Diagnostics.Items).ExternalCode);
    }

    // The empty text, the radix prefixes (rounded as a decimal is) and what stays NaN, for the direct
    // call, the conversion as a value and a union's member.
    [Fact]
    public async Task NumberReadsEmptyTextAndRadixPrefixes()
    {
        var output = await RunAsync("""
            const numbers = (texts: string[]) => texts.map(t => Number(t)).join(" ");
            console.log(numbers(["", "  ", "\u00a0\ufeff\n"]));
            console.log(numbers(["0x10", "0XfF", "0o17", "0B101", " 0x1f\t", "0x0000000000000000001"]));
            console.log(numbers(["-0x10", "+0x10", "0x", "0b2", "0o8", "0x1g", "0x 1", "0x1.8", "+", "-", ".", "1e", "1_000", "infinity"]));
            console.log(numbers(["010", "5.", "+.5e1", "+Infinity", "-Infinity"]), Object.is(Number(" -0 "), -0));
            console.log(numbers(["0x20000000000001", "0x20000000000003", "0x3fffffffffffff", "0b1" + "0".repeat(1023), "0x1" + "0".repeat(256)]));
            const convert: (value: string) => number = Number;
            const mixed: (string | number)[] = ["", "0x10", 3];
            console.log(convert("0b11"), convert(" "), mixed.map(v => Number(v)).join(" "));
            """);
        Assert.Equal("0 0 0\n16 255 15 5 31 1\nNaN NaN NaN NaN NaN NaN NaN NaN NaN NaN NaN NaN NaN NaN\n10 5 5 Infinity -Infinity true\n" +
            "9007199254740992 9007199254740996 18014398509481984 8.98846567431158e+307 Infinity\n3 0 0 16 3\n", output);
    }

    // spec: CMP-HIL-022(2,5,9)
    [Fact]
    public async Task ProfileLibraryBoundaryValues()
    {
        var output = await RunAsync("""
            console.log(Number.isNaN(Number("Infinity!")));
            console.log(Number("-1e-999"));
            console.log(Number.parseInt("20000000000000", 16));
            try { console.log(Number.parseInt("20000000000001", 16)); }
            catch (e) { if (e instanceof Error) console.log("too large"); }
            console.log((-0).toFixed(2));
            console.log((1e21).toFixed(1));
            const replaced = "😀x".replaceAll("", "|");
            console.log(Array.from(replaced, c => c.charCodeAt(0)).join());
            console.log("ab".replace("a", "$5"));
            console.log(new Array<boolean>(2).fill(false).join());
            try { console.log((2).toFixed(-1)); } catch (e) { if (e instanceof RangeError) console.log(e.message); }
            try { console.log(Math.imul(1.5, 2)); } catch (e) { if (e instanceof RangeError) console.log(e.message); }
            function replace(text: string): string { return "aba".replaceAll("a", text); }
            try { console.log(replace("$&")); } catch (e) { if (e instanceof RangeError) console.log("directive"); }
            const rows: Record<string, string | undefined> = {};
            console.log(rows["missing"]);
            """);
        Assert.Equal("true\n-0\n9007199254740992\n9007199254740992\n0.00\n1e+21\n124,55357,124,56832,124,120,124\n$5b\nfalse,false\nInvalid digits for toFixed: use a whole number from 0 to 100.\nExpected a 32-bit integer word\naba\nundefined\n", output);
    }

    [Fact]
    public async Task JoinWritesOnlySeparatorsForUninitializedSlots() =>
        Assert.Equal("::\n", await RunAsync("""console.log(new Array<string>(3).join(":"));"""));

    [Theory]
    [InlineData("console.log(String.fromCodePoint(0xD800).charCodeAt(0));", "55296")]
    [InlineData("console.log('a'.replace('a', '$&'));", "a")]
    [InlineData("const a: Record<string, 'x'> = {v:'x'}; const b: Record<string, string> = a; console.log(b === a);", "true")]
    [InlineData("class S { a: number = 1; } const ss = [new S()]; console.log(ss.join());", "[object Object]")]
    [InlineData("class S { a: number = 1; } class C extends S { b: number = 2; } const cs: C[] = [new C()]; const ss: S[] = cs; console.log(ss.length);", "1")]
    [InlineData("class C { private toString(): string { return \"c\"; } } const xs = [new C()]; console.log(xs.join());", "c")]
    [InlineData("const m = [Math]; console.log(m.length);", "1")]
    [InlineData("console.log(`\\uD800`.charCodeAt(0));", "55296")]
    public async Task SupportedLibraryValuesRunAtLevelFour(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("const a: 'x'[] = ['x']; a.unshift('y');", "not assignable")]
    [InlineData("const a: 'x'[] = ['x']; const b: 'y'[] = ['y']; a.unshift(...b);", "not assignable")]
    [InlineData("function f(d: Record<string, number>): void { d.x = undefined; }", "not assignable")]
    [InlineData("function f(d: Record<string, number>, k: string): void { d[k] = undefined; }", "not assignable")]
    [InlineData("const a: Record<string, 'x'> = {a:'y'};", "not assignable")]
    [InlineData("console.log(new Array<1>(3).join());", "An array operation that can leave a hole is not in Caldril at level 4.")]
    [InlineData("class C {} const a = new Array<C>(3);", "An array operation that can leave a hole is not in Caldril at level 4.")]
    [InlineData("console.log('a'.localeCompare('b', undefined));", "Using the host's default collation is not in Caldril at level 4.")]
    public async Task LibraryRefusalsNameTheRule(string source, string reason)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains(reason, StringComparison.Ordinal));
    }

    [Fact]
    public async Task AFixedPropertyCanCallAGenericAlgorithm()
    {
        var output = await RunAsync("""
            function sorted<T>(xs: readonly T[], compare: (a: T, b: T) => number): T[] {
                return xs.slice().sort(compare);
            }
            interface Algorithm { sort: (xs: readonly number[]) => number[]; }
            const algorithm: Algorithm = {sort: xs => sorted(xs, (a, b) => a - b)};
            const {sort} = algorithm;
            console.log(sort([3, 1, 2]).join());
            """);
        Assert.Equal("1,2,3\n", output);
    }

    [Fact]
    public async Task DictionaryReadsDistinguishMissingAndZero()
    {
        var output = await RunAsync("""
            type Counts = Record<string, number | undefined>;
            function count(d: Counts, key: string): number {
                const n = d[key];
                return n === undefined ? -1 : n;
            }
            const counts: Counts = {zero: 0};
            console.log(count(counts, "zero"), count(counts, "absent"), counts.absent);
            function lookup<T>(d: Record<string, T | undefined>, key: string): T | undefined { return d[key]; }
            console.log(lookup(counts, "absent") === undefined, lookup(counts, "zero")!);
            counts.absent = 4;
            console.log(counts.absent!);
            const finite: Record<"one" | "two", number> = {one: 1, two: 2};
            const array: number[] = [4];
            const tuple: [number, string] = [8, "eight"];
            const sum: number = finite.one + finite["two"] + array[0] + tuple[0];
            console.log(sum);
            """);
        Assert.Equal("0 -1 undefined\ntrue 0\n4\n15\n", output);
    }

    [Fact]
    public async Task WritingAtTheLengthAppendsAnItem()
    {
        Assert.Equal("1,2\n", await RunAsync("const a = [1]; a[a.length] = 2; console.log(a.join());"));
    }

    [Fact]
    public async Task AssertingAMissingDictionaryEntryTraps()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, "const d: Record<string, string> = {}; console.log(d['missing']!);", expectedTrap: "TypeMismatch");
        Assert.NotEqual(0, run.ExitCode);
        Assert.StartsWith("trap TypeMismatch: main.ts:1:51: KeyPresent", run.StandardError);
    }

    [Fact]
    public async Task StringSpreadFromAndIterationUseCodePoints()
    {
        var output = await RunAsync("""
            const s = "A😀e\u0301";
            const a = ["<", ...s, ..."", ">"];
            console.log(a.length, a.join("|"), Array.from(s).join("|"));
            for (const point of s) console.log(point);
            function copy<S extends string>(input: S): void {
                const wide: (number | string)[] = [0, ...input];
                let count = 0;
                for (const point of input) count++;
                console.log(count, wide.join("|"), Array.from(input).join("|"));
            }
            copy("😀x");
            """);
        Assert.Equal("6 <|A|😀|e|́|> A|😀|e|́\nA\n😀\ne\ń\n2 0|😀|x 😀|x\n", output);
    }

    [Fact]
    public async Task LibraryEdgeCases()
    {
        var output = await RunAsync("""
            function convert(x: string | boolean): number { return Number(x); }
            console.log(convert("2.5") + convert(true));
            function sum(x: number[] | number): number {
                if (Array.isArray(x)) return x[0];
                return x;
            }
            console.log(sum([5]) + sum(3));
            console.log([[[1, 2]], [[3]]].flat(2).join());
            console.log([[1, 2]].flat(0)[0].join());
            console.log([1, 2].flat().flatMap(x => x + 1).join());
            function split(s: string | undefined): string { return "abba".split(s ?? ",", 2).join(":"); }
            console.log(split(undefined));
            console.log(split("b"));
            console.log("ab".split(",", 0).length);
            const d: Record<string, number> = {value: 3};
            d.value = d.value! + 4;
            console.log(d.value);
            async function bad(e: Error): Promise<number> { throw e; }
            const first = new Error("first");
            try { await Promise.all([bad(first), bad(new Error("second"))]); }
            catch (e) { if (e instanceof Error) console.log(e === first); }
            const done = await Promise.all([Promise.resolve(), Promise.resolve()]);
            console.log(done.length);
            console.log(done[0] === undefined);
            function fmt(d: number | undefined): string { return (2.5).toFixed(d); }
            console.log(fmt(undefined) + ":" + fmt(2));
            function pad(fill: string | undefined): string { return "x".padStart(3, fill); }
            console.log(pad(undefined) + pad("0"));
            const mixed: (number | string | undefined)[] = [1, "1", undefined, NaN];
            console.log(mixed.includes(NaN));
            console.log(mixed.indexOf(NaN));
            console.log(mixed.indexOf(undefined));
            const nullable: Record<string, string | undefined> = {a: undefined};
            console.log(nullable.a === undefined);
            const changing = [7, 8];
            console.log(changing.find((v, i) => { changing[i] = 0; return true; }) ?? -1);
            const empty = await Promise.all([]);
            console.log(empty.length);
            """);
        Assert.Equal("3.5\n8\n1,2,3\n1,2\n2,3\nabba\na:\n0\n7\ntrue\n2\ntrue\n3:2.50\n  x00x\ntrue\n-1\n2\ntrue\n7\n0\n", output);
    }

    // An array is the VM array itself: literals of every element type, nested arrays,
    // reads and writes by index (compound ones included), length, and identity under `===`.
    // An array of a union: each element is widened into the union carrier (with the unions
    // slice).
    [Fact]
    public async Task AnArrayOfAUnionHoldsEitherMember()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const a = [1, "x", 2];
            console.log(a.length);
            for (const v of a) { if (typeof v === "string") { console.log("text " + v); } else { console.log(v + 1); } }
            """);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("3\n2\ntext x\n3\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task ArrayLiteralsAreIndexedMeasuredAndWritten()
    {
        var output = await RunAsync("""
            const xs = [1.5, 2, 3];
            const words: string[] = ["a", "b"];
            const flags = [true, false];
            const grid: number[][] = [[1, 2], [3, 4, 5], []];
            xs[1] = 20;
            xs[2] += 0.5;
            xs[0]++;
            words[0] = words[1] + "!";
            grid[1][0] *= 10;
            console.log(xs[0] + xs[1] + xs[2]);
            console.log(xs.length + words.length + flags.length);
            console.log(words[0] + words[1]);
            console.log(flags[0] && !flags[1]);
            console.log(grid.length + grid[1].length + grid[2].length);
            console.log(grid[1][0] + grid[0][1]);
            const same = xs;
            same[0] = -1;
            console.log(xs[0]);
            console.log(xs === same && xs !== xs.slice());
            const empty: number[] = [];
            console.log(empty.length);
            """);

        Assert.Equal("""
            26
            7
            b!b
            true
            6
            32
            -1
            true
            0
            """.ReplaceLineEndings("\n") + "\n", output);
    }

    // push and pop change the array in place, so an alias sees them; slice and concat make
    // new arrays, with slice's negative and out-of-range positions clamped.
    [Fact]
    public async Task PushPopSliceAndConcatWorkInPlaceOrCopy()
    {
        var output = await RunAsync("""
            const a = [1, 2];
            const alias = a;
            console.log(a.push(3, 4));
            console.log(alias.length);
            console.log(a.push(...a));
            console.log(alias.join(","));
            console.log(a.pop());
            console.log(a.length);
            const s = a.slice(1, 3);
            s[0] = 99;
            console.log(s.join(",") + " " + a.join(","));
            console.log(a.slice().join(",") + "|" + a.slice(-2).join(",") + "|" + a.slice(2, -1).join(",") + "|" + a.slice(5, 1).length);
            console.log(a.slice(-100, 100).length + " " + a.slice(1.7).join(","));
            const c = a.concat([7], [8, 9], []);
            console.log(c.join(",") + " " + a.length);
            console.log([0].concat(...[[1, 2], [3]]).join(","));
            const copy = a.slice();
            console.log(copy === a);
            """);

        Assert.Equal("""
            4
            4
            8
            1,2,3,4,1,2,3,4
            4
            7
            99,3 1,2,3,4,1,2,3
            1,2,3,4,1,2,3|2,3|3,4,1,2|0
            7 2,3,4,1,2,3
            1,2,3,4,1,2,3,7,8,9 7
            0,1,2,3
            false
            """.ReplaceLineEndings("\n") + "\n", output);
    }

    // includes finds NaN and indexOf does not; both count a negative fromIndex from the end.
    // join gives each element the text String(x) gives it.
    [Fact]
    public async Task IncludesUsesSameValueZeroAndIndexOfStrictEquality()
    {
        var output = await RunAsync("""
            const none: number[] = [];
            const xs = [NaN, 1, -0, 2];
            console.log(xs.includes(NaN));
            console.log(xs.indexOf(NaN));
            console.log(xs.includes(0));
            console.log(xs.indexOf(0));
            console.log(xs.includes(2, -1));
            console.log(xs.includes(1, -1));
            console.log(xs.indexOf(2, -1));
            console.log(xs.indexOf(1, 2));
            console.log(xs.indexOf(1, -100));
            const words = ["a", "b", "a"];
            console.log(words.indexOf("a", 1) + " " + words.includes("c"));
            console.log([1, 2, 3].join() + "|" + [1, 2, 3].join(" - ") + "|" + ["x"].join("+") + "|" + none.join() + "|" + [true, false].join("&"));
            console.log([0.1 + 0.2, 1e21, -0, 1e-7].join(" "));
            """);

        Assert.Equal("""
            true
            -1
            true
            2
            true
            false
            3
            -1
            1
            2 false
            1,2,3|1 - 2 - 3|x||true&false
            0.30000000000000004 1e+21 0 1e-7
            """.ReplaceLineEndings("\n") + "\n", output);
    }

    // forEach, map, filter, some, every, findIndex and reduce, with callbacks taking one, two or
    // three of the element, its index and the array; some stops at the first match.
    [Fact]
    public async Task CallbacksSeeTheElementItsIndexAndTheArray()
    {
        var output = await RunAsync("""
            const xs = [3, 1, 4, 1, 5];
            xs.forEach((x, i) => console.log(`${i}:${x}`));
            console.log(xs.map(x => x * 2).join(","));
            console.log(xs.map((x, i, all) => x + i * all.length).join(","));
            console.log(xs.map(x => `<${x}>`).join(""));
            console.log(xs.map(x => x > 2).join(","));
            console.log(xs.filter(x => x !== 1).join(","));
            console.log(xs.filter((x, i) => i % 2 === 0).join(","));
            console.log(xs.some(x => x > 4) + " " + xs.some(x => x > 5));
            console.log(xs.every(x => x > 0) + " " + xs.every(x => x > 1));
            console.log(xs.findIndex(x => x === 1) + " " + xs.findIndex(x => x === 9));
            console.log(xs.reduce((sum, x) => sum + x));
            console.log(xs.reduce((sum, x) => sum + x, 100));
            console.log(xs.reduce((text, x, i) => text + i + "=" + x + ";", ""));
            console.log(xs.reduce((best, x) => (x > best ? x : best)));
            console.log(["ab", "c", "def"].map(w => w.length).reduce((a, b) => a * b, 1));
            const empty: number[] = [];
            console.log(empty.map(x => x).length + " " + empty.some(x => x > 0) + " " + empty.every(x => x > 0) + " " + empty.reduce((a, b) => a + b, 7));
            let calls = 0;
            const counted = [1, 2, 3].some(x => { calls++; return x === 2; });
            console.log(counted + " " + calls);
            """);

        Assert.Equal("""
            0:3
            1:1
            2:4
            3:1
            4:5
            6,2,8,2,10
            3,6,14,16,25
            <3><1><4><1><5>
            true,false,true,false,true
            3,4,5
            3,4,5
            true false
            true false
            1 -1
            14
            114
            0=3;1=1;2=4;3=1;4=5;
            5
            6
            0 false true 7
            true 2
            """.ReplaceLineEndings("\n") + "\n", output);
    }

    // A callback may take a base class of the element type, and a function declaration or a
    // closure value serves as a callback.
    [Fact]
    public async Task ACallbackMayTakeFewerParametersOrABaseClassOfTheElement()
    {
        var output = await RunAsync("""
            class Shape {
              name: string;
              constructor(name: string) { this.name = name; }
              area(): number { return 0; }
            }
            class Square extends Shape {
              side: number;
              constructor(side: number) { super("square"); this.side = side; }
              override area(): number { return this.side * this.side; }
            }
            const squares = [new Square(3), new Square(1), new Square(2)];
            squares.forEach((s: Shape) => console.log(s.name));
            console.log(squares.map((s: Shape, i) => s.area() + i).join(","));
            console.log(squares.filter((s: Shape) => s.area() > 1).length);
            squares.sort((a: Shape, b: Shape) => a.area() - b.area());
            console.log(squares.map(s => s.side).join(","));
            console.log(squares.reduce((total: number, s: Shape) => total + s.area(), 0));
            console.log([1, 2, 3].map(() => 0).join(","));
            function double(n: number): number { return n * 2; }
            console.log([1, 2, 3].map(double).join(","));
            const offset = 10;
            const shift = (n: number): number => n + offset;
            console.log([1, 2].map(shift).join(","));
            """);

        Assert.Equal("""
            square
            square
            square
            9,2,6
            2
            1,2,3
            14
            0,0,0
            2,4,6
            11,12
            """.ReplaceLineEndings("\n") + "\n", output);
    }

    // sort is stable and in place, and returns the array. Strings use code-point order. A comparator's NaN counts as 0.
    [Fact]
    public async Task SortIsStableInPlaceAndByTextWithoutAComparator()
    {
        var output = await RunAsync("""
            const words = ["pear", "fig", "apple", "kiwi", "date", "plum"];
            const byLength = words.slice().sort((a, b) => a.length - b.length);
            console.log(byLength.join(","));
            console.log(words.slice().sort((a, b) => b.length - a.length).join(","));
            const sorted = words.sort();
            console.log(sorted === words);
            console.log(words.join(","));
            console.log(["😀", "\uE000", "z"].sort().join(","));
            console.log([10, 9, 1, 100, 25, -5].sort((a, b) => a - b).join(","));
            console.log([3, 2, 1].sort(() => 0).join(","));
            console.log([2, 1].sort(() => NaN).join(","));
            const one: number[] = [1];
            console.log(one.sort((a, b) => b - a).join(","));
            const many: number[] = [];
            for (let i = 0; i < 100; i++) many.push((i * 37) % 101);
            many.sort((a, b) => a - b);
            let ordered = true;
            for (let i = 1; i < many.length; i++) if (many[i - 1] > many[i]) ordered = false;
            console.log(ordered + " " + many[0] + " " + many[99]);
            """);

        Assert.Equal("""
            fig,pear,kiwi,date,plum,apple
            apple,pear,kiwi,date,plum,fig
            true
            apple,date,fig,kiwi,pear,plum
            z,😀,
            -5,1,9,10,25,100
            3,2,1
            2,1
            1
            true 0 100
            """.ReplaceLineEndings("\n") + "\n", output);
    }

    // Elements a callback appends are not visited, and an element a
    // callback removes before it is reached is skipped.
    [Fact]
    public async Task AVisitingMethodFixesTheLengthWhenItStarts()
    {
        var output = await RunAsync("""
            const xs = [1, 2, 3];
            xs.forEach((x, i, a) => { if (i === 0) { a.push(4); } console.log(x); });
            console.log(xs.length);
            const ys = [1, 2, 3, 4];
            let visited = 0;
            ys.forEach(y => { visited++; if (ys.length > 2) { ys.pop(); } });
            console.log(visited + " " + ys.length);
            const zs = [1, 2, 3, 4];
            console.log(zs.filter(z => { if (zs.length > 2) { zs.pop(); } return true; }).join(","));
            const total = [1, 2, 3].reduce((sum, x, i, a) => { if (i === 1) { a.push(100); } return sum + x; }, 0);
            console.log(total);
            """);

        Assert.Equal("""
            1
            2
            3
            4
            2 2
            1,2
            6
            """.ReplaceLineEndings("\n") + "\n", output);
    }

    // for…of reads the length on every turn, so elements appended during the loop are
    // visited; the variable is a new binding on each turn; a string is visited by code point;
    // break and continue apply to the loop.
    [Fact]
    public async Task ForOfVisitsArraysByIndexAndStringsByCodePoint()
    {
        var output = await RunAsync("""
            const xs = [1, 2, 3];
            let sum = 0;
            for (const x of xs) {
              if (x === 2) continue;
              sum += x;
            }
            console.log(sum);
            const grown = [1, 2];
            for (const g of grown) {
              if (g < 4) grown.push(g + 2);
              console.log(g);
            }
            const fns: (() => number)[] = [];
            for (const x of xs) fns.push(() => x * 10);
            let last = 0;
            for (let x of xs) { x = x + 1; last = x; }
            console.log(fns.map(f => f()).join(",") + " " + last);
            for (const ch of "ab😀é") console.log(ch);
            let count = 0;
            for (const c of "") count++;
            console.log(count);
            const grid = [[1, 2], [3]];
            for (const row of grid) {
              for (const v of row) {
                if (v === 2) break;
                console.log(v);
              }
            }
            """);

        Assert.Equal("""
            4
            1
            2
            3
            4
            5
            10,20,30 4
            a
            b
            😀
            é
            0
            1
            3
            """.ReplaceLineEndings("\n") + "\n", output);
    }

    // A spread is copied when it is reached: `[...a, a.push(5)]` holds a's elements from
    // before the push. Spreads also fill rest parameters (Math.max, String.fromCodePoint).
    [Fact]
    public async Task SpreadSplicesArraysAndCopiesWhenReached()
    {
        var output = await RunAsync("""
            const a = [1, 2];
            const b = [3];
            const all = [...a, 0, ...b, ...a];
            console.log(all.join(","));
            const copy = [...a];
            copy.push(9);
            console.log(a.join(",") + " " + copy.join(","));
            const reached = [...a, a.push(5)];
            console.log(reached.join(",") + " " + a.join(","));
            console.log(Math.max(...all) + " " + Math.min(...all, -1));
            const empty: number[] = [];
            console.log([...empty].length + " " + [...empty, ...b].join(","));
            console.log(String.fromCodePoint(...[72, 105]));
            """);

        Assert.Equal("""
            1,2,0,3,1,2
            1,2 1,2,9
            1,2,3 1,2,5
            3 -1
            0 3
            Hi
            """.ReplaceLineEndings("\n") + "\n", output);
    }

    // Declarations and assignments: holes, defaults, rest, nested patterns over arrays and over
    // literals (a literal source is evaluated whole before any target is written, so a swap
    // works), element targets, and a pattern in a for…of head.
    [Fact]
    public async Task ArrayDestructuringHasAStaticShape()
    {
        var output = await RunAsync("""
            let ys2: number[] = [];
            const xs = [10, 20, 30, 40];
            const [a, b, ...rest] = xs;
            console.log(a + b + " " + rest.join(","));
            const [, second, , fourth] = xs;
            console.log(second + fourth);
            const [p = 1, q = 2, r = 3, s = 4, t = 5] = xs;
            console.log(`${p} ${q} ${r} ${s} ${t}`);
            const [n, w] = [1, "one"];
            console.log(w + n);
            const [[g, h], [i]] = [[1, 2], [3]];
            let u = 0;
            let v = 0;
            let z = 0;
            [u, [v, z]] = [1, [u, 2]];
            console.log(`${u} ${v} ${z}`);
            [u = 5, , ...ys2] = [7, 8, 9];
            console.log(u + " " + ys2.join(","));
            console.log(g + h + i);
            const pairs = [[1, 2], [3, 4]];
            for (const [x, y] of pairs) console.log(x * y);
            const [first, ...more] = [7, 8, 9].slice(0, 1);
            console.log(first + " " + more.length);
            let m = 1;
            let k = 2;
            [m, k] = [k, m];
            console.log(`${m} ${k}`);
            [m, k] = xs;
            console.log(m + k);
            const ys = [1, 2, 3];
            [ys[0], ys[2]] = [ys[2], ys[0]];
            console.log(ys.join(","));
            let head = 0;
            let tail: number[] = [];
            [head, ...tail] = xs;
            console.log(head + " " + tail.join(","));
            const captured = [5, 6];
            const [c1, c2] = captured;
            const read = () => c1 + c2;
            console.log(read());
            """);

        Assert.Equal("""
            30 30,40
            60
            10 20 30 40 5
            one1
            1 0 2
            7 9
            6
            2
            12
            7 0
            2 1
            30
            3,2,1
            10 20,30,40
            11
            """.ReplaceLineEndings("\n") + "\n", output);
    }

    // Arrays as class fields, parameters, results and closure arguments.
    [Fact]
    public async Task ArraysAreFieldsParametersAndResults()
    {
        var output = await RunAsync("""
            class Stack {
              items: number[] = [];
              push(value: number): void { this.items.push(value); }
              pop(): number { return this.items.pop()!; }
              size(): number { return this.items.length; }
            }
            const stack = new Stack();
            stack.push(1);
            stack.push(2);
            stack.push(3);
            console.log(stack.pop() + stack.pop());
            console.log(stack.size());
            function range(n: number): number[] {
              const out: number[] = [];
              for (let i = 0; i < n; i++) out.push(i);
              return out;
            }
            function sum(values: number[]): number {
              let total = 0;
              for (const v of values) total += v;
              return total;
            }
            console.log(sum(range(5)));
            const apply = (values: number[], f: (n: number) => number): number[] => values.map(f);
            console.log(apply([1, 2], n => n * n).join(","));
            const matrix: string[][] = [];
            for (let r = 0; r < 2; r++) {
              const row: string[] = [];
              for (let c = 0; c < 3; c++) row.push(`${r}${c}`);
              matrix.push(row);
            }
            console.log(matrix.map(row => row.join(" ")).join(" / "));
            """);

        Assert.Equal("""
            5
            1
            10
            1,4
            00 01 02 / 10 11 12
            """.ReplaceLineEndings("\n") + "\n", output);
    }

    // An array literal takes the array type its context expects, so a Shape[] holds Circles.
    [Fact]
    public async Task ArraysOfAClassHoldItsDerivedInstances()
    {
        var output = await RunAsync("""
            class Animal {
              name: string;
              constructor(name: string) { this.name = name; }
              speak(): string { return "..."; }
            }
            class Dog extends Animal {
              constructor() { super("dog"); }
              override speak(): string { return "woof"; }
            }
            class Cat extends Animal {
              constructor() { super("cat"); }
              override speak(): string { return "meow"; }
            }
            const animals: Animal[] = [new Dog(), new Cat()];
            animals.push(new Dog(), new Animal("fish"));
            console.log(animals.map(a => a.name + ":" + a.speak()).join(" "));
            const dog = new Dog();
            animals[3] = dog;
            console.log(animals.indexOf(dog) + " " + animals.includes(dog));
            function names(list: Animal[]): string { return list.map(a => a.name).join(","); }
            console.log(names([new Cat(), dog]));
            """);

        Assert.Equal("""
            dog:woof cat:meow dog:woof fish:...
            3 true
            cat,dog
            """.ReplaceLineEndings("\n") + "\n", output);
    }

    // The string methods with their optional arguments absent and present, on ASCII text,
    // where code points and UTF-16 units agree.
    [Fact]
    public async Task StringMethodsUseProfileDefaults()
    {
        var output = await RunAsync("""
            const s = "  Hello, World  ";
            const t = s.trim();
            console.log(`[${t}] [${s.trimStart()}] [${s.trimEnd()}] [${"\t\n x \r".trim()}]`);
            console.log(t.length + " " + t.charAt(1) + "[" + t.charAt(99) + "]" + t[0] + t[t.length - 1]);
            console.log(t.slice(0, 5) + "|" + t.slice(-5) + "|" + t.slice(7, -1) + "|" + t.slice(3) + "|" + t.slice(5, 2) + "|");
            console.log(t.substring(7) + "|" + t.substring(5, 0) + "|" + t.substring(-3, 2));
            console.log(t.indexOf("o") + " " + t.indexOf("o", 5) + " " + t.indexOf("z") + " " + t.indexOf("") + " " + t.lastIndexOf("o") + " " + t.lastIndexOf("o", 5));
            console.log(t.includes("World") + " " + t.includes("world") + " " + t.includes("H", 1));
            console.log(t.startsWith("Hell") + " " + t.startsWith("World", 7) + " " + t.endsWith("ld") + " " + t.endsWith("Hello", 5));
            console.log("7".padStart(3, "0") + " " + "ab".padEnd(5, "xy") + "|" + "x".padStart(3) + "|" + "long".padStart(2) + "|" + "a".padEnd(4, ""));
            console.log("ab".repeat(3) + "[" + "x".repeat(0) + "]");
            console.log(t.toLowerCase() + " " + t.toUpperCase());
            console.log("a,b,,c".split(",").length + " " + "a,b,c".split(",", 2).join("+") + " " + "abc".split("").join(".") + " " + "abc".split("x").length + " " + "".split(",").length);
            console.log(t.codePointAt(0)! + " " + t.at(0)! + t.at(-1)! + " " + t.at(1.9)!);
            console.log(String.fromCodePoint(72, 105) + String.fromCodePoint(0x1F600) + String.fromCodePoint(233));
            """);

        Assert.Equal("""
            [Hello, World] [Hello, World  ] [  Hello, World] [x]
            12 e[]Hd
            Hello|World|Worl|lo, World||
            World|Hello|He
            4 8 -1 0 8 4
            true false false
            true true true true
            007 abxyx|  x|long|a
            ababab[]
            hello, world HELLO, WORLD
            4 a+b a.b.c 1 1
            72 Hd e
            Hi😀é
            """.ReplaceLineEndings("\n") + "\n", output);
    }

    // Math: one VM intrinsic per function (identical results on every host), and
    // the helpers for round's ties and the signed zeros of min and max.
    [Fact]
    public async Task MathIsTheVmsMath()
    {
        var output = await RunAsync("""
            console.log(Math.floor(-1.5) + " " + Math.ceil(-1.5) + " " + Math.trunc(-1.7) + " " + Math.round(-1.5) + " " + Math.round(2.5) + " " + 1 / Math.round(-0.4));
            console.log(Math.abs(-3) + " " + Math.abs(-0) + " " + Math.sign(-2) + " " + Math.sign(0) + " " + Math.sqrt(16) + " " + Math.cbrt(-27));
            console.log(Math.pow(2, 10) + " " + Math.pow(2, 0.5) + " " + 2 ** -1);
            console.log(Math.min() + " " + Math.max() + " " + Math.min(3, 1, 2) + " " + Math.max(1, 3, 2) + " " + Math.max(1, NaN) + " " + 1 / Math.min(0, -0) + " " + 1 / Math.max(-0, 0));
            console.log(Math.sin(0) + " " + Math.cos(Math.PI) + " " + Math.tan(1) + " " + Math.asin(1) + " " + Math.acos(0.5) + " " + Math.atan(1) + " " + Math.atan2(1, -1));
            console.log(Math.sinh(1) + " " + Math.cosh(1) + " " + Math.tanh(0.5) + " " + Math.asinh(1) + " " + Math.acosh(2) + " " + Math.atanh(0.5));
            console.log(Math.exp(1) + " " + Math.expm1(1e-10) + " " + Math.log(10) + " " + Math.log1p(1e-10) + " " + Math.log2(1024) + " " + Math.log10(1e-3));
            console.log(Math.E + " " + Math.LN10 + " " + Math.LN2 + " " + Math.LOG2E + " " + Math.LOG10E + " " + Math.PI + " " + Math.SQRT1_2 + " " + Math.SQRT2);
            """);

        Assert.Equal("""
            -2 -1 -1 -1 3 -Infinity
            3 0 -1 0 4 -3
            1024 1.4142135623730951 0.5
            Infinity -Infinity 1 3 NaN -Infinity Infinity
            0 -1 1.5574077246549023 1.5707963267948966 1.0471975511965979 0.7853981633974483 2.356194490192345
            1.1752011936438014 1.5430806348152437 0.46211715726000974 0.881373587019543 1.3169578969248166 0.5493061443340548
            2.718281828459045 1.00000000005e-10 2.302585092994046 9.999999999500001e-11 10 -3
            2.718281828459045 2.302585092994046 0.6931471805599453 1.4426950408889634 0.4342944819032518 3.141592653589793 0.7071067811865476 1.4142135623730951
            """.ReplaceLineEndings("\n") + "\n", output);
    }

    // Number's constants and predicates, parseInt with and without a radix, parseFloat,
    // and the global isNaN, isFinite, NaN and Infinity.
    [Fact]
    public async Task NumberAndTheGlobalFunctions()
    {
        var output = await RunAsync("""
            console.log(Number.isInteger(5) + " " + Number.isInteger(5.5) + " " + Number.isInteger(Infinity) + " " + Number.isSafeInteger(2 ** 53) + " " + Number.isSafeInteger(2 ** 53 - 1));
            console.log(Number.isFinite(1 / 0) + " " + Number.isFinite(1) + " " + Number.isNaN(0 / 0) + " " + Number.isNaN(1) + " " + isNaN(NaN) + " " + isFinite(-Infinity));
            console.log(Number.EPSILON + " " + Number.MAX_SAFE_INTEGER + " " + Number.MIN_SAFE_INTEGER + " " + Number.MAX_VALUE + " " + Number.MIN_VALUE);
            console.log(Number.POSITIVE_INFINITY + " " + Number.NEGATIVE_INFINITY + " " + Number.NaN + " " + NaN + " " + Infinity + " " + -Infinity);
            console.log(parseInt("  -42abc") + " " + parseInt("ff", 16) + " " + parseInt("0x1A") + " " + parseInt("101", 2) + " " + parseInt("z", 36) + " " + parseInt("9", 37) + " " + parseInt("") + " " + parseInt("12", 0));
            console.log(parseInt("123456789012345678901234567890") + " " + parseInt("-0") + " " + parseInt("  7"));
            console.log(parseFloat("3.14xyz") + " " + parseFloat(".5") + " " + parseFloat("-Infinityx") + " " + parseFloat("1e400") + " " + parseFloat("1e-400") + " " + parseFloat("abc") + " " + parseFloat("  2e3 "));
            console.log(Number.parseFloat("2.5") + Number.parseInt("7") + Number.parseInt("10", 8));
            """);

        Assert.Equal("""
            true false false false true
            false true true false true false
            2.220446049250313e-16 9007199254740991 -9007199254740991 1.7976931348623157e+308 5e-324
            Infinity -Infinity NaN NaN Infinity -Infinity
            -42 255 26 5 35 NaN NaN 12
            1.2345678901234568e+29 0 7
            3.14 0.5 -Infinity Infinity 0 NaN 2000
            17.5
            """.ReplaceLineEndings("\n") + "\n", output);
    }

    // Check number formatting, template escapes, line continuations and line breaks.
    [Fact]
    public async Task StringConvertsAndTemplatesJoin()
    {
        var output = await RunAsync("""
            console.log(String(1e21) + " " + String(0.1 + 0.2) + " " + String(-0) + " " + String(1000000) + " " + String(1e-7) + " " + String(true) + " " + String("s"));
            const name = "world";
            const n = 3;
            console.log(`hello ${name}, ${n} + ${n} = ${n + n}; ${n > 2} ${1 / 3}`);
            console.log(`${name}` + `` + `x${""}y`);
            console.log(`a${n}${n}b` === "a33b");
            console.log(`line one
            line two`);
            console.log(`tab\there \`tick\` \${literal} back\\slash \u00e9 \x41 \0end`.length);
            console.log(`tab\there \`tick\` \${literal} back\\slash \u00e9 \u{1F600} \x41`);
            console.log(`continued \
            line`);
            const parts = [1, 2].map(i => `<${i}>`);
            console.log(parts.join(""));
            """);

        Assert.Equal("""
            1e+21 0.30000000000000004 0 1000000 1e-7 true s
            hello world, 3 + 3 = 6; true 0.3333333333333333
            worldxy
            true
            line one
            line two
            46
            tab	here `tick` ${literal} back\slash é 😀 A
            continued line
            <1><2>
            """.ReplaceLineEndings("\n") + "\n", output);
    }

    // A destructured binding a closure captures is shared, as any captured binding is; a
    // compound assignment's array and index are evaluated once; helpers compose inside
    // closures and callbacks.
    [Fact]
    public async Task ArrayCodeComposesWithClosuresAndCalls()
    {
        var output = await RunAsync("""
            let [q1, q2] = [1, 2];
            const r = () => q1 + q2;
            q1 = 5;
            console.log(r());
            const arr = [10, 20];
            function g(a: number[]): number[] { console.log("g"); return a; }
            function i(): number { console.log("i"); return 1; }
            g(arr)[i()] += 5;
            g(arr)[0]++;
            console.log(arr.join(","));
            const nested = [[3, 1], [2]].map(row => row.slice().sort((a, b) => a - b).map(v => v * 10));
            console.log(nested.map(row => row.join("+")).join(" "));
            const counters = [1, 2, 3].map(start => { let n = start; return () => { n += 1; return n; }; });
            console.log(counters.map(c => c() + c()).join(","));
            const fs: ((n: number) => number)[] = [x => x + 1, x => x * 2];
            console.log(fs.reduce((acc, f) => f(acc), 5));
            const words = "the quick brown fox".split(" ");
            console.log(words.map(w => w.charAt(0).toUpperCase() + w.slice(1)).join(" "));
            console.log(words.filter(w => w.length > 3).map(w => w.length).reduce((a, b) => a + b, 0));
            """);

        Assert.Equal("""
            7
            g
            i
            g
            11,25
            10+30 20
            5,7,9
            12
            The Quick Brown Fox
            10
            """.ReplaceLineEndings("\n") + "\n", output);
    }

    // Observe individual UTF-16 code units numerically so the console never has to encode a lone surrogate.
    [Fact]
    public async Task StringPositionsCountUtf16Units()
    {
        var output = await RunAsync("""
            const s = "é😀a";
            console.log(s.length);
            console.log(s.charAt(1).charCodeAt(0));
            console.log(s.slice(1));
            console.log(s.indexOf("a"));
            console.log(s.codePointAt(1)!);
            console.log(s.at(-2)!.charCodeAt(0));
            console.log(s[1].charCodeAt(0));
            console.log("😀😀".padEnd(4, "é") + "|" + "x".padStart(3, "😀"));
            console.log("a😀b".split("").length);
            console.log("é".toUpperCase());
            """);

        Assert.Equal("""
            4
            55357
            😀a
            3
            128512
            56832
            55357
            😀😀|😀x
            4
            É
            """.ReplaceLineEndings("\n") + "\n", output);
    }


    // at(i) and codePointAt(p) are declared `T | undefined`, as in TypeScript, and give the
    // absent value outside the array or string (phase-3/14, item 16): counting from the end for
    // a negative index, for arrays of numbers, strings, booleans and class instances, and for a
    // readonly array.
    [Fact]
    public async Task AtAndCodePointAtGiveUndefinedOutside()
    {
        var output = await RunAsync("""
            class Sq { side: number; constructor(side: number) { this.side = side; } }
            const s = "aé";
            const xs = [10, 20, 30];
            const shapes = [new Sq(2), new Sq(3)];
            console.log((s.at(1) ?? "none") + " " + (s.at(-1) ?? "none") + " " + (s.at(2) ?? "none") + " " + (s.at(-3) === undefined));
            console.log((s.codePointAt(1) ?? -1) + " " + (s.codePointAt(2) === undefined) + " " + (s.codePointAt(-1) ?? -1));
            console.log((xs.at(0) ?? -1) + " " + (xs.at(-1) ?? -1) + " " + (xs.at(1.7) ?? -1) + " " + (xs.at(3) ?? -1) + " " + (xs.at(-4) === undefined));
            const first = shapes.at(0);
            if (first !== undefined) console.log(first.side);
            const last = shapes.at(-1);
            console.log((last === undefined ? 0 : last.side) + " " + (shapes.at(2) === undefined));
            const view: readonly number[] = xs;
            console.log((view.at(-2) ?? -1) + " " + (["x", "y"].at(-2) ?? "none") + " " + ([true].at(0) ?? false));
            """);

        Assert.Equal("é é none true\n233 true -1\n10 30 20 -1 true\n2\n3 true\n20 x true\n", output);
    }

    // Assigning an array's length up to its current one truncates it in place, so an alias sees
    // the shorter array; `-=` and `--` read the length first (phase-3/14, item 18). A length
    // that is not an integer from 0 to 2^32 - 1 throws a RangeError whose message
    // omits the error kind (phase-3/14, item 7).
    [Fact]
    public async Task AssigningLengthTruncatesTheArrayInPlace()
    {
        var output = await RunAsync("""
            const xs = [1, 2, 3, 4, 5];
            const alias = xs;
            xs.length = 3;
            console.log(xs.length + " " + alias.join(","));
            xs.length -= 1;
            console.log(xs.join(","));
            xs.length--;
            console.log(xs.join(",") + " " + xs.length);
            xs.length = 1;
            xs.length = 1;
            console.log(xs.join(","));
            xs.length = -0;
            console.log(xs.length);
            xs.push(7, 8);
            console.log(xs.join(","));
            class Stack { items: string[] = ["a", "b", "c"]; clear(): void { this.items.length = 0; } }
            const st = new Stack();
            st.clear();
            console.log(st.items.length);
            try { xs.length = -1; } catch (e) { if (e instanceof Error) console.log(e.message); }
            try { xs.length = 1.5; } catch (e) { if (e instanceof Error) console.log(e.message); }
            console.log(xs.length);
            """);

        Assert.Equal("3 1,2,3\n1,2\n1 1\n1\n0\n7,8\n0\nInvalid array length\nInvalid array length\n2\n", output);
    }

    // A read or write outside an array or string, or at an index that is not an integer, traps
    // after the output before it (profile Q2: the element type stays T; JavaScript gives
    // undefined, or grows the array). So do `pop()!` on an empty array, the string read s[i], and an
    // assignment to an array's length beyond the current one (phase-3/14, items 16 and 18).
    // reduce of an empty array without an initial value, a lone surrogate and an array length
    // that is not an integer from 0 to 2^32 - 1 fail with TypeError or RangeError,
    // which a program can catch. Uncaught, each ends the run under the program's error code
    // with the error's message (the kind is the object's `name`, 14 item 7).
    [Theory]
    [InlineData("const a = [1, 2]; console.log(a[2]);", "trap InvalidArray: main.ts:2:31: InRange")]
    [InlineData("const a = [1, 2]; console.log(a[0.5]);", "trap InvalidArray: main.ts:2:31: InRange")]
    [InlineData("const a = [1, 2]; console.log(a[-1]);", "trap InvalidArray: main.ts:2:31: InRange")]
    [InlineData("const a: number[] = []; a.pop()!;", "trap TypeMismatch: main.ts:2:25: expected a value of type number")]
    [InlineData("const [x, y] = [1, 2].slice(1); console.log(x + y);", "trap InvalidArray: main.ts:2:11: InRange")]
    [InlineData("const s = \"ab\"; console.log(s[2]);", "trap InvalidArray: main.ts:2:29: InRange")]
    [InlineData("const a = [1]; a.length = 2;", "trap InvalidArray: main.ts:2:16: NoHoles")]
    [InlineData("const a = [1]; a.length = -1;", "trap Caldril.TypeScript.Runtime.Error: Invalid array length")]
    [InlineData("const a: number[] = []; console.log(a.reduce((x, y) => x + y));", "trap Caldril.TypeScript.Runtime.Error: Reduce of empty array with no initial value")]
    [InlineData("console.log(\"x\".repeat(-1));", "trap Caldril.TypeScript.Runtime.Error: Invalid repeat count")]
    public async Task AReadOutsideTrapsAndBadInputFails(string body, string error)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, "console.log(\"before\");\n" + body + "\nconsole.log(\"after\");",
            expectedTrap: error.Split(':')[0]["trap ".Length..]);

        Assert.NotEqual(0, run.ExitCode);
        Assert.Equal("before\n", run.StandardOutput.Replace("\r\n", "\n"));
        Assert.Contains(error, run.StandardError);
    }

    // Math functions are shared, while a String intrinsic read
    // binds the string at the read and gives a new closure each time.
    [Fact]
    public async Task MathFunctionsAreValuesAndStringByteMethodsArePrivate()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const values = [-3, 2].map(Math.abs);
            console.log(values.join(), Math.abs === Math.abs);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("3,2 true\n", run.StandardOutput.Replace("\r\n", "\n"));

        // CMP-HIL-022. The byte methods belong to the runtime's own declarations.
        var result = await Toolchain.CompileAsync("""
            let text = "aé";
            const bytes = text.byte_length;
            const cut = text.cut;
            const same = bytes === text.byte_length;
            text = "z";
            console.log(bytes(), cut(1, 3), same);
            """);
        Assert.Null(result.Image);
        Assert.Equal(["TS2339", "TS2339", "TS2339"], result.Diagnostics.Items.Select(d => d.ExternalCode));
    }

    // What lowering cannot represent yet, or the profile leaves out, is refused at its source.
    [Theory]
    [InlineData("const xs = [1]; const f = xs.map; console.log(xs.length);", "Taking a method that uses `this` off its receiver is not in Caldril at level 4.")]
    [InlineData("class S { a: number = 1; } const ss = [new S()]; ss.sort();", "Caldril cannot yet compile Array.sort.")]
    [InlineData("const xs = [1]; xs.length += 1;", "An array operation that can leave a hole is not in Caldril at level 4.")]
    [InlineData("const xs = [1]; xs.length++;", "An array operation that can leave a hole is not in Caldril at level 4.")]
    [InlineData("class S { a: number = 1; } const s = new S(); console.log(`${s}`);", "Implicitly converting an object to text or a number is not in Caldril at level 4.")]
    [InlineData("console.log(`\\1`);", "Octal escape sequences are not allowed. Use the syntax '\\x01'.")]
    public async Task WhatLoweringCannotRepresentIsRefused(string source, string message)
    {
        var compilation = await Toolchain.CompileAsync(source);

        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, diagnostic => diagnostic.Message.Contains(message, StringComparison.Ordinal));
    }

    // The library declares only what is lowered: anything else is an
    // ordinary type error. A readonly array's length is read-only, and it has no mutating
    // methods.
    [Theory]
    [InlineData("const r: readonly number[] = [1]; r.length = 0;", "TS2540: Cannot assign to 'length' because it is a read-only property.")]
    [InlineData("const r: readonly number[] = [1]; r.push(2);", "TS2339: Property 'push' does not exist on type 'readonly number[]'.")]
    [InlineData("const s = \"ab\"; s[0] = \"c\";", "TS2542: Index signature in type 'String' only permits reading.")]
    public async Task TheLibraryDeclaresOnlyWhatIsLowered(string source, string message)
    {
        var compilation = await Toolchain.CompileAsync(source);

        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, diagnostic => diagnostic.Matches(message));
    }

    // A destructuring assignment is checked target by target, by the checker's own
    // checkDestructuringAssignment, not by relating the whole value to the pattern's tuple type.
    [Theory]
    [InlineData("const c = 1; let d = 2; [c, d] = [3, 4]; console.log(c + d);", "TS2588: Cannot assign to 'c' because it is a constant.")]
    [InlineData("let s = \"\"; const xs = [1]; [s] = xs; console.log(s);", "TS2322: Type 'number' is not assignable to type 'string'.")]
    [InlineData("class P { readonly x: number = 1; } const p = new P(); [p.x] = [2]; console.log(p.x);", "TS2540: Cannot assign to 'x' because it is a read-only property.")]
    public async Task ADestructuringAssignmentIsCheckedTargetByTarget(string source, string message)
    {
        var compilation = await Toolchain.CompileAsync(source);

        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, diagnostic => diagnostic.Matches(message));
    }

    // A readonly array is the same VM array, read through the members that do not change it.
    [Fact]
    public async Task AReadonlyArrayIsReadThroughTheSameArray()
    {
        var output = await RunAsync("""
            const xs = [3, 1, 2];
            const view: readonly number[] = xs;
            xs.push(4);
            console.log(view.length + " " + view[3] + " " + view.map(x => x * 2).join(",") + " " + view.indexOf(1));
            console.log(view.slice().sort((a, b) => a - b).join(",") + " " + view.join(","));
            """);

        Assert.Equal("4 4 6,2,4,8 1\n1,2,3,4 3,1,2,4\n", output);
    }
}
