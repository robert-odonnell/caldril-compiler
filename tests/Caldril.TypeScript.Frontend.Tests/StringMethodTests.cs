using System.Runtime.CompilerServices;
using Caldril.Bytecode;
using Caldril.Backend.Emission;
using Caldril.Modules;
using Caldril.Rmod;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Frontend.HilLowering;

namespace Caldril.TypeScript.Frontend.Tests;

// CMP-HIL-022. Check the private byte operations on a fresh HIL graph.
// The installed runtime object stays unchanged and the client uses its own module.
public sealed class StringMethodTests
{
    internal const string ByteMethods = """

        export function byte_length(s: string): number { return s.byte_length(); }
        export function byte_at(s: string, i: number): number { return s.byte_at(i); }
        export function code_points(s: string, from: number, to: number): number { return s.code_points(from, to); }
        export function advance(s: string, at: number, count: number): number { return s.advance(at, count); }
        export function index_of(s: string, find: string, at: number): number { return s.index_of(find, at); }
        export function starts_with_at(s: string, prefix: string, at: number): boolean { return s.starts_with_at(prefix, at); }
        export function cut(s: string, from: number, to: number): string { return s.cut(from, to); }
        export function parse_f64_or_nan(s: string): number { return s.parse_f64_or_nan(); }
        export function prefixBytes(s: string): string {
            return s.cut(0, s.advance(0, 2)) + s.byte_length() + s.index_of("l", 0);
        }

        """;

    private static async Task<ModuleImage> BuildAsync(string source)
    {
        var library = await Toolchain.RuntimeLibraryAsync();
        var link = HilLink.Create(library, []);
        var runtime = link.Runtime!;
        var inputs = new TypeScriptProject("probe", [
            new("bytes.ts", ByteMethods),
            new("app.ts", "import * as bytes from './bytes.ts';\n" + source),
        ], "app.ts", []) { Link = link, RuntimeLibrary = library };
        var project = new HilProject(inputs);
        var analysis = TypeScriptCompiler.Analyze(inputs.Files, new TypeScriptAnalysisOptions { Project = project });
        Assert.False(analysis.Diagnostics.HasErrors, string.Join("\n", analysis.Diagnostics.Items.Select(d => d.Message)));
        var (probe, compare) = HilCompiler.Build(analysis, "probe", global::Caldril.TypeScript.Frontend.Checking.CompilerOptions.Profile, null, null, default);
        compare();
        var helpers = probe.Modules.Single(m => m.File == "bytes.ts");
        var client = probe.Modules.Single(m => m.File == "app.ts");
        var combined = project.Combine(probe);
        // The private intrinsic check uses the unit's own function identities.
        // Build a fresh index for the extended graph.
        link.Libraries[0] = new(runtime.Code with { Modules = [.. runtime.Code.Modules, helpers] },
            runtime.Scopes, runtime.Definitions, runtime.Project, runtime.Dependencies);
        var (program, missing) = ProgramLowering.Lower(combined, client.File, project);
        Assert.Empty(missing);
        Assert.NotNull(program);
        return ModuleEmitter.Emit(program with { Identity = new(inputs.ModuleName), SourceNames = [.. project.SourceNames] });
    }

    private static async Task<ToolRun> RunAsync(string source, [CallerMemberName] string test = "")
    {
        return await Toolchain.RunImageAsync(await BuildAsync(source), test);
    }

    // Byte offsets over ASCII and wider text: "aé€😀z" is 11 bytes and 5 code points, with
    // boundaries at 0, 1, 3, 6, 10 and 11. Each method answers as its intrinsic does.
    // spec: INTRINSIC-STRING-011(1), INTRINSIC-STRING-011(2), INTRINSIC-STRING-015(1), INTRINSIC-STRING-016(1), INTRINSIC-STRING-017(1), INTRINSIC-STRING-006(1), INTRINSIC-STRING-018(1)
    [Fact]
    public async Task EachMethodWorksInTheStringsBytes()
    {
        var run = await RunAsync("""
            const s = "aé€😀z";
            console.log(`${s.length} ${bytes.byte_length(s)} ${bytes.byte_length("")}`);
            console.log(`${bytes.byte_at(s, 0)} ${bytes.byte_at(s, 1)} ${bytes.byte_at(s, 2)} ${bytes.byte_at(s, 10)}`);
            console.log(`${bytes.code_points(s, 0, 11)} ${bytes.code_points(s, 1, 10)} ${bytes.code_points(s, 3, 3)}`);
            console.log(`${bytes.advance(s, 0, 2)} ${bytes.advance(s, 3, 1)} ${bytes.advance(s, 6, 100)} ${bytes.advance(s, 11, 0)}`);
            console.log(`${bytes.index_of(s, "😀", 0)} ${bytes.index_of(s, "z", 0)} ${bytes.index_of(s, "é", 2)} ${bytes.index_of(s, "", 6)}`);
            console.log(`${bytes.starts_with_at(s, "€😀", 3)} ${bytes.starts_with_at(s, "€", 4)} ${bytes.starts_with_at(s, "a", 12)}`);
            console.log(`[${bytes.cut(s, 1, 3)}] [${bytes.cut(s, 3, 10)}] [${bytes.cut(s, 6, 6)}] [${bytes.cut(s, 0, 11)}]`);
            console.log(s.concat("!").concat(""));
            const at = bytes.index_of(s, "€", 0);
            console.log(bytes.cut(s, at, bytes.advance(s, at, 1)) + " " + bytes.code_points(s, 0, at));
            """);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        Assert.Equal(
            "6 11 0\n" +
            "97 195 169 122\n" +
            "5 3 0\n" +
            "3 6 11 11\n" +
            "6 10 -1 6\n" +
            "true false false\n" +
            "[é] [€😀] [] [aé€😀z]\n" +
            "aé€😀z!\n" +
            "€ 2\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // parse_f64_or_nan reads the whole string in Caldril's f64 notation, which is not the
    // profile's: Number(text) and parseFloat(text), written over it, are.
    // spec: INTRINSIC-STRING-019(1), INTRINSIC-STRING-019(2)
    [Fact]
    public async Task ParseF64OrNanReadsRillsNotationAndGivesNaNOtherwise()
    {
        var run = await RunAsync("""
            const texts = ["1.5", "-2.5e3", ".5", "5.", "-0", "9007199254740993", "5e-324", "inf", "-infinity", "nan",
                "", "+1", " 1", "1 ", "1x", "0x10", "Infinity", "1e309", "-1e309", "1e-400"];
            for (const text of texts) {
                console.log(`[${text}] ${bytes.parse_f64_or_nan(text)} ${Number(text)} ${parseFloat(text)}`);
            }
            """);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        Assert.Equal(
            "[1.5] 1.5 1.5 1.5\n" +
            "[-2.5e3] -2500 -2500 -2500\n" +
            "[.5] 0.5 0.5 0.5\n" +
            "[5.] 5 5 5\n" +
            "[-0] 0 0 0\n" +
            "[9007199254740993] 9007199254740992 9007199254740992 9007199254740992\n" +
            "[5e-324] 5e-324 5e-324 5e-324\n" +
            "[inf] Infinity NaN NaN\n" +
            "[-infinity] -Infinity NaN NaN\n" +
            "[nan] NaN NaN NaN\n" +
            "[] NaN 0 NaN\n" +
            "[+1] NaN 1 1\n" +
            "[ 1] NaN 1 1\n" +
            "[1 ] NaN 1 1\n" +
            "[1x] NaN NaN 1\n" +
            "[0x10] NaN 16 0\n" +
            "[Infinity] Infinity Infinity Infinity\n" +
            "[1e309] NaN Infinity Infinity\n" +
            "[-1e309] NaN -Infinity -Infinity\n" +
            "[1e-400] NaN 0 0\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task TrimRecognizesTheWholeWhitespaceSetAtBothEnds()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const spaces = "\u0009\u000a\u000b\u000c\u000d \u00a0\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200a\u2028\u2029\u202f\u205f\u3000\ufeff";
            const keep = "\u0085\u180e\u200b😀";
            const text = spaces + keep + spaces;
            console.log(text.trim() === keep);
            console.log(text.trimStart() === keep + spaces);
            console.log(text.trimEnd() === spaces + keep);
            console.log(spaces.trim() === "");
            """);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("true\ntrue\ntrue\ntrue\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // spec: INTRINSIC-STRING-020(2). A case-ignorable modifier cannot supply the cased neighbor.
    [Fact]
    public async Task CaseConversionUsesUnicodeDefaultMappings()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const lower = "a".repeat(65);
            const upper = "Z".repeat(65);
            const mixed = "😀" + lower + "é中" + upper + "😀";
            console.log(mixed.toUpperCase() === "😀" + "A".repeat(65) + "É中" + upper + "😀");
            console.log(mixed.toLowerCase() === "😀" + lower + "é中" + "z".repeat(65) + "😀");
            console.log("😀é中 ßŉﬀ 𐐨".toUpperCase());
            console.log("ΟΔΟΣ ΣΑΣ Σ İ 1ʰΣ AΣʰ".toLowerCase());
            """);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("true\ntrue\n😀É中 SSʼNFF 𐐀\nοδος σας σ i̇ 1ʰσ aςʰ\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // An offset inside a code point, outside the string or in the wrong order traps InvalidString,
    // as each intrinsic does in Caldril: no method can make a string that is not well-formed UTF-8.
    // spec: INTRINSIC-STRING-018(2), INTRINSIC-STRING-015(2), INTRINSIC-STRING-016(2), INTRINSIC-STRING-011(1)
    [Theory]
    [InlineData("bytes.cut(s, 2, 3)", "string offset is not a code-point boundary")]
    [InlineData("bytes.cut(s, 0, 7)", "string offset is not a code-point boundary")]
    [InlineData("bytes.cut(s, 6, 3)", "string range ends before it starts")]
    [InlineData("bytes.cut(s, 0, 12)", "string offset outside the string")]
    [InlineData("bytes.code_points(s, 0, 2)", "string offset is not a code-point boundary")]
    [InlineData("bytes.advance(s, 2, 1)", "string offset is not a code-point boundary")]
    [InlineData("bytes.advance(s, 0, -1)", "code-point count is negative")]
    [InlineData("bytes.index_of(s, \"a\", 12)", "string offset outside the string")]
    [InlineData("bytes.byte_at(s, 11)", "invalid string index")]
    [InlineData("bytes.byte_at(s, -1)", "invalid string index")]
    public async Task AnOffsetTheIntrinsicRefusesTrapsInvalidString(string call, string reason)
    {
        var run = await RunAsync($$"""
            const s = "aé€😀z";
            console.log("before");
            console.log({{call}});
            """);
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("before\n", run.StandardOutput.Replace("\r\n", "\n"));
        Assert.StartsWith("trap InvalidString: " + reason, run.StandardError, StringComparison.Ordinal);
    }

    // An offset or count is Caldril's i32: a number that is not an integer in its range traps
    // IntegerOverflow at the call, naming the method, the argument and the value, as a Caldril i32
    // parameter does from TypeScript. It is never truncated, and never read as
    // an offset the intrinsic would answer for (starts_with_at gives false for one outside the
    // string).
    [Theory]
    [InlineData("bytes.byte_at(s, i + 0.5)", "String.byte_at: argument 1 ('index') must be an integer from -2147483648 to 2147483647, not 1.5")]
    [InlineData("bytes.starts_with_at(s, \"a\", 2 ** 31 + i)", "String.starts_with_at: argument 2 ('at') must be an integer from -2147483648 to 2147483647, not 2147483649")]
    [InlineData("bytes.cut(s, 0, i / 0)", "String.cut: argument 2 ('toByte') must be an integer from -2147483648 to 2147483647, not Infinity")]
    [InlineData("bytes.advance(s, 0, 0 / (i - 1))", "String.advance: argument 2 ('count') must be an integer from -2147483648 to 2147483647, not NaN")]
    [InlineData("bytes.code_points(s, 0.25, 1)", "String.code_points: argument 1 ('fromByte') must be an integer from -2147483648 to 2147483647, not 0.25")]
    public async Task AnOffsetThatIsNotAnI32TrapsIntegerOverflow(string call, string message)
    {
        var run = await RunAsync($$"""
            const s = "abc";
            const i = 1;
            console.log("before");
            console.log({{call}});
            """);
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("before\n", run.StandardOutput.Replace("\r\n", "\n"));
        Assert.Contains("IntegerOverflow", run.StandardError, StringComparison.Ordinal);
        Assert.Contains(message, run.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DirectCallsAreIntrinsics()
    {
        var image = await BuildAsync("console.log(bytes.prefixBytes('héllo'));");
        var body = Assert.Single(image.Functions, f => f.Identity.Name == "prefixBytes").Body;
        var code = Instructions.Of(body.Code);
        var intrinsics = code.Where(row => row.OpCode == OpCode.CallIntrinsic).Select(row => (IntrinsicId)row.Operands[0]);
        Assert.Equal([IntrinsicId.StringAdvance, IntrinsicId.StringCut, IntrinsicId.StringByteLength, IntrinsicId.StringIndexOf],
            intrinsics.Where(id => id is IntrinsicId.StringAdvance or IntrinsicId.StringCut or IntrinsicId.StringByteLength or IntrinsicId.StringIndexOf));
        Assert.DoesNotContain(code, row => row.OpCode == OpCode.CallWindow);
        var run = await Toolchain.RunImageAsync(image);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("hé63\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // spec: CMP-HIL-022(2). TypeScript positions are UTF-16 offsets. Byte offsets count UTF-8 bytes.
    [Fact]
    public async Task LengthAndSliceCountCodeUnits()
    {
        var run = await RunAsync("""
            const s = "é😀z";
            console.log(`${s.length} ${bytes.byte_length(s)} ${s.slice(1, 3)} ${bytes.cut(s, 2, 6)}`);
            """);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        Assert.Equal("4 7 😀 😀\n", run.StandardOutput.Replace("\r\n", "\n"));
        var call = await Toolchain.CompileAsync("const s = \"ab\";\nconsole.log(s.length());\n");
        Assert.False(call.Succeeded);
    }

    // CMP-HIL-022(2). Match offsets count UTF-16 code units and returned text is literal.
    [Fact]
    public async Task ReplacementCallback()
    {
        var result = await Toolchain.CompileAndRunAsync("""
            const s = "😀aa";
            const f = (match: string, offset: number) => match + offset + "$&";
            console.log(`${s.replace("a", f)} ${s.replaceAll("a", f)}`);
            """);
        Assert.Equal("", result.StandardError);
        Assert.Equal("😀a2$&a 😀a2$&a3$&\n", result.StandardOutput);
        const string invalidSource = """
            "a".replace("a", () => 1);
            """;
        var invalid = await Toolchain.CompileAsync(invalidSource);
        // The callback returns a number where the string overload requires a string.
        var refusal = Assert.Single(invalid.Diagnostics.Items);
        Assert.Equal("TS2769", refusal.ExternalCode);
        Assert.Contains("No overload matches this call", refusal.Message, StringComparison.Ordinal);
        Assert.Equal((invalidSource.IndexOf('1'), 1), (refusal.Span.Start, refusal.Span.Length));
    }
}
