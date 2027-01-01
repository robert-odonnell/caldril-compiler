using System.Diagnostics;
using Caldril.Backend.Emission;
using Caldril.TypeScript.Frontend;
using Caldril.Hil;
using Caldril.Modules;
using Caldril.Tests;
using Caldril.Tools.Hil;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Frontend.HilLowering;

namespace Caldril.Hil.Tests;

// A program by way of the HIL to a module, on the VM of this checkout, held against the lines that it says it prints.
public sealed partial class VmTests
{
    private static readonly string Here = Path.Combine(AppContext.BaseDirectory, "Vm");

    private static string Root
    {
        get
        {
            var at = AppContext.BaseDirectory;
            while (at is not null && !Directory.Exists(Path.Combine(at, "components", "caldril-vm"))) at = Path.GetDirectoryName(at);
            return at ?? "";
        }
    }

    public static TheoryData<string> Files => [.. Directory.EnumerateFiles(Here, "*.ts").Where(static file => File.ReadLines(file).Any(static line => line.StartsWith("// > ", StringComparison.Ordinal))).Select(static file => Path.GetFileName(file)!).Order(StringComparer.Ordinal)];

    [Theory, MemberData(nameof(Files))]
    public async Task RunsOnTheVm(string file)
    {
        var sources = new ProjectSources(Here, [], [Path.Combine(Here, file)]);
        var program = HilCompiler.Compile(file, sources.Files, HilTests.Library.Value, sources.Resolve);
        var (printed, errors) = await RunProgram(file, program);
        Assert.Equal(File.ReadLines(Path.Combine(Here, file)).Where(static line => line.StartsWith("// > ", StringComparison.Ordinal)).Select(static line => line[5..]), printed.TrimEnd('\n').Split('\n'));
        Assert.Equal("", errors);
    }

    // spec: TS-ASYNC-001(69)
    [Theory]
    [InlineData("const value: object = { [key]: give };")]
    [InlineData("const value: Record<string, unknown> = {}; value[key] = give;")]
    public async Task PromiseChecksComputedThen(string declaration)
    {
        var source = $$"""
            const key: string = "then";
            const give = (resolve: (n: number) => void) => resolve(4);
            {{declaration}}
            console.log(typeof await Promise.resolve(value));
            export {};
            """;
        var program = HilCompiler.Compile("main.ts", [new("main.ts", source)], HilTests.Library.Value);
        var (printed, errors) = await RunProgram("main.ts", program);
        Assert.Equal("", printed);
        Assert.Contains("TypeMismatch", errors, StringComparison.Ordinal);
        Assert.Contains("'then'", errors, StringComparison.Ordinal);
    }

    // spec: TS-DATE-001(7), CONTRACT-SERVICE-004(5). Fixing the time
    // does not grant access to it. All three reads use the wall clock.
    [Fact]
    public async Task DatesUseTheGrantedWallClock()
    {
        const string source = """
            const read = Date.now;
            console.log(Date.now(), read(), new Date().toISOString(), Date());
            """;
        var program = HilCompiler.Compile("main.ts", [new("main.ts", source)], HilTests.Library.Value);
        var denied = await RunProgram("main.ts", program, "--wall-ms", "-1");
        Assert.Empty(denied.Printed);
        Assert.Contains("GrantMissing", denied.Errors, StringComparison.Ordinal);
        var (printed, errors) = await RunProgram("main.ts", program, "--allow", "clock:invoke", "--wall-ms", "-1");
        Assert.Empty(errors);
        Assert.Equal("-1 -1 1969-12-31T23:59:59.999Z Wed Dec 31 1969 23:59:59 GMT+0000 (Coordinated Universal Time)", printed.TrimEnd());
    }

    private static async Task<(string Printed, string Errors)> RunProgram(string file, Caldril.Hil.Program program, params string[] options)
    {
        var library = Path.Combine(Root, "bin", "std", RuntimeName);
        var runTool = VmTools.Find(Root, VmTools.Names[0]);
        Assert.SkipUnless(File.Exists(library) && runTool is not null, $"{RuntimeName} or the VM is not built. Build them with: rl run dev.build");
        var (typed, notYet) = ProgramLowering.Lower(program, file, TypeScriptLibrary.Load(library));
        Assert.Empty(notYet);
        var made = Path.Combine(Path.GetTempPath(), $"hil-{Guid.NewGuid():N}.rmod");
        try
        {
            File.WriteAllBytes(made, ModuleContentDigest.Serialize(ModuleEmitter.Emit(typed!)));
            using var ran = Process.Start(new ProcessStartInfo(runTool, [made, "--allow", "console", .. options]) { RedirectStandardOutput = true, RedirectStandardError = true })!;
            var errors = ran.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            var printed = await ran.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            await ran.WaitForExitAsync(TestContext.Current.CancellationToken);
            return (printed, await errors);
        }
        finally { File.Delete(made); }
    }

    // spec: VM-LAYOUT-011(5)
    [Fact]
    public async Task ArrayWriterThroughAliasNeedsExactStorage()
    {
        const string source = """
            function replace(a: unknown[]) { const other = a; other[0] = "x"; }
            function send(b: unknown[]) { replace(b); }
            const numbers = [1, 2];
            send(numbers);
            console.log(numbers[0]);
            """;
        var program = HilCompiler.Compile("main.ts", [new("main.ts", source)], HilTests.Library.Value);
        var library = TypeScriptLibrary.Load(Path.Combine(Root, "bin", "std", RuntimeName));
        var (typed, reasons) = ProgramLowering.Lower(program, "main.ts", library);
        // The planner can give all aliases writable object slots. No
        // writer may receive a read view of an array of numbers.
        Assert.Empty(reasons);
        Assert.NotNull(typed);
        var arrays = typed.Functions.SelectMany(f => f.Locals).Where(l => l.Name is "numbers" or "a" or "b" or "other" && l.Type.IsArray).ToArray();
        Assert.NotEmpty(arrays);
        Assert.All(arrays, local => Assert.Equal(Caldril.Backend.Ir.IrType.Object.OrNull(), local.Type.ElementType()));
        var (printed, errors) = await RunProgram("main.ts", program);
        Assert.Empty(printed);
        Assert.Contains("main.ts:5:13: expected Number", errors, StringComparison.Ordinal);
    }

    // spec: INTRINSIC-014(2)
    [Theory]
    [InlineData("]")]
    [InlineData("a{")]
    [InlineData("a{,2}")]
    [InlineData(@"[\w-.]+")]
    [InlineData(@"\-\_")]
    [InlineData("(?=a)*b")]
    [InlineData("(?=a)?")]
    [InlineData(@"[\d-a]")]
    [InlineData(@"\x4")]
    [InlineData(@"\e")]
    public void RefusesLegacyPatternLiteral(string pattern)
    {
        var program = HilCompiler.Compile("main.ts", [new("main.ts", $"console.log(/{pattern}/.test('a'));")], HilTests.Library.Value);
        var library = TypeScriptLibrary.Load(Path.Combine(Root, "bin", "std", RuntimeName));
        var (typed, reasons) = ProgramLowering.Lower(program, "main.ts", library);
        Assert.Null(typed);
        Assert.Contains(reasons.Keys, reason => reason.Contains(@"\]", StringComparison.Ordinal) &&
            reason.Contains(@"\{", StringComparison.Ordinal));
    }

    private const string RuntimeName = "Caldril.TypeScript.Runtime.rhil";
}
