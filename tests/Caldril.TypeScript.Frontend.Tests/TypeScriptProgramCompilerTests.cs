using System.Text.Json;
using Caldril.Diagnostics;
using Caldril.Modules;
using Caldril.Tools.CompileTool;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class TypeScriptProgramCompilerTests
{
    private static readonly Lazy<Task<TypeScriptProgramCompilerOptions>> Inputs = new(async () =>
        new(await Toolchain.RuntimeLibraryAsync()));

    private static async Task<TypeScriptProgramCompiler> Compiler(TypeScriptProgramLimits? limits = null, TypeScriptLevel? level = null) =>
        new(await Inputs.Value with { Limits = limits ?? new(), Level = level });

    // spec: CMP-DRIVER-008(2), CMP-DRIVER-008(3)
    [Fact]
    public async Task HostLinkUsesTheCheckedObjectAndTheSameBudget()
    {
        var library = new TypeScriptProgramInput("Guest", [new("guest.ts", "export function main(): number { return 42; }")]);
        var compiler = await Compiler(level: Toolchain.Level4.Value);
        var linked = compiler.CompileHost(library, "App", ["guest.ts.main"]);
        Assert.Equal(TypeScriptProgramOutcome.Succeeded, linked.Outcome);
        var obj = compiler.Compile(library);
        var guest = global::Caldril.TypeScript.Frontend.TypeScriptLibrary.Read(obj.Module);
        var expected = TypeScriptCompiler.CompileProject(new TypeScriptProject("App", [], null, [guest])
        {
            Host = new TypeScriptHost("Guest", ["guest.ts.main"]),
            RuntimeLibrary = (await Inputs.Value).RuntimeLibrary,
        });
        Assert.Equal(ModuleContentDigest.Serialize(expected.Image!), linked.Module.ToArray());
        var missing = compiler.CompileHost(library, "App", ["guest.ts.absent"]);
        Assert.Equal(TypeScriptProgramOutcome.Refused, missing.Outcome);
        Assert.Empty(missing.Module.ToArray());
        var limited = await Compiler(new(MaxAllocatedBytes: 1), Toolchain.Level4.Value);
        Assert.Equal(TypeScriptProgramOutcome.LimitExceeded, limited.CompileHost(library, "App", ["guest.ts.main"]).Outcome);
        Assert.Equal(TypeScriptProgramOutcome.Cancelled, compiler.CompileHost(library, "App", ["guest.ts.main"],
            new CancellationToken(true)).Outcome);
    }

    // spec: CMP-DRIVER-008(2)
    [Fact]
    public async Task SingleFileBytesMatchCompileToolAndRun()
    {
        const string source = "\uFEFFconsole.log('answer', 6 * 7);";
        var facade = (await Compiler(level: Toolchain.Level4.Value)).Compile("hello", "hello.ts", source);
        Assert.Equal(TypeScriptProgramOutcome.Succeeded, facade.Outcome);
        Assert.Empty(facade.Diagnostics);

        using var directory = TestDirectories.Create("facade-bytes");
        var root = directory.FullName;
        var std = Directory.CreateDirectory(Path.Combine(root, "std")).FullName;
        var inputs = await Inputs.Value;
        await File.WriteAllBytesAsync(Path.Combine(std, Caldril.TypeScript.Runtime.RuntimeModule.FileName), inputs.RuntimeLibrary.Bytes);
        await File.WriteAllTextAsync(Path.Combine(root, "hello.ts"), source);
        using var error = new StringWriter();
        var exit = await new CompileToolApplication(TextWriter.Null, error, root, std).RunAsync(["compile", "hello.ts", "--level", "4"]);
        Assert.True(exit == 0, error.ToString());
        Assert.Equal(await File.ReadAllBytesAsync(Path.Combine(root, "hello.rmod")), facade.Module.ToArray());
        var image = Path.Combine(root, "facade.rmod");
        await File.WriteAllBytesAsync(image, facade.Module);
        var run = await Toolchain.RunVmAsync(image, ["--allow", "console"],
            ProgramCorpusTests.InstructionBudget);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("answer 42", run.StandardOutput.TrimEnd());
    }

    // spec: CMP-DRIVER-008(1)
    [Fact]
    public async Task ResolvesImportsFromLogicalPathsInMemory()
    {
        var result = (await Compiler(level: Toolchain.Level4.Value)).Compile(new("logical", [
            new("virtual/fs-free/main.ts", "import { square } from './math.ts'; console.log(square(9));"),
            new("virtual/fs-free/math.ts", "export function square(n: number): number { return n * n; }")
        ], "virtual/fs-free/main.ts"));
        Assert.Equal(TypeScriptProgramOutcome.Succeeded, result.Outcome);
        Assert.False(result.Module.IsEmpty);
    }

    // spec: CMP-DRIVER-008(1)
    [Fact]
    public async Task InvalidConstructionInputThrowsArgumentException()
    {
        var inputs = await Inputs.Value;
        var units = (await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Units", [], ("one.ts", "export const one = 1;"))).Module;
        _ = new TypeScriptProgramCompiler(inputs with { References = [units] });
        Assert.Throws<ArgumentException>(() => new TypeScriptProgramCompiler(inputs with { RuntimeLibrary = units }));
        Assert.Throws<ArgumentNullException>(() => new TypeScriptProgramCompiler(inputs with { RuntimeLibrary = null! }));
        _ = new TypeScriptProgramCompiler(inputs with { References = [units, units] });
        var other = (await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Units", [], ("one.ts", "export const one = 2;"))).Module;
        Assert.Throws<ArgumentException>(() => new TypeScriptProgramCompiler(inputs with { References = [units, other] }));
    }

    // spec: CMP-SOURCE-006(4)
    // spec: CMP-DRIVER-008(2)
    [Theory]
    [InlineData("namespace M { export const value = 1; } const copy = M;")]
    [InlineData("const obj: { [key: number]: number } = {};")]
    [InlineData("const p = new Promise<number>(async resolve => { resolve(1); });")]
    [InlineData("const copy = [globalThis.Math];")]
    [InlineData("const x = { ...{} as Record<string, number>, a: 1 };")]
    [InlineData("const copy = [console];")]
    [InlineData("const copy = Object;")]
    [InlineData("console?.log(1);")]
    [InlineData("declare namespace N { export const x: number; }")]
    [InlineData("class A { 'get:x' = 1; } console.log(new A()['get:x']);")]
    public async Task DefaultCompilerAcceptsTheseForms(string source)
    {
        var result = (await Compiler()).Compile("accepted", "accepted.ts", source);
        Assert.Equal(TypeScriptProgramOutcome.Succeeded, result.Outcome);
        Assert.False(result.Module.IsEmpty);
    }

    [Theory]
    [InlineData("var x = 1;", "A var declaration", DiagnosticRefusal.OutOfProfile)]
    [InlineData("/// <reference path='ghost.ts' />\nlet x = 1;", "ghost.ts", DiagnosticRefusal.None)]
    [InlineData("with ({}) {}", "'with' statements are not allowed", DiagnosticRefusal.None)]
    [InlineData("class C { value; }", "implicitly has an 'any' type", DiagnosticRefusal.None)]
    [InlineData("module M { export const value = 1; }", "should not be declared using the 'module' keyword", DiagnosticRefusal.None)]
    [InlineData("const copy = Array;", "cannot yet compile `Array`", DiagnosticRefusal.NotBuiltYet)]
    [InlineData("const copy = Map;", "cannot yet compile `Map`", DiagnosticRefusal.NotBuiltYet)]
    [InlineData("const copy = Set;", "cannot yet compile `Set`", DiagnosticRefusal.NotBuiltYet)]
    [InlineData("const copy = Promise;", "cannot yet compile `Promise`", DiagnosticRefusal.NotBuiltYet)]
    [InlineData("Promise.reject(1);", "Ignoring a promise", DiagnosticRefusal.OutOfProfile)]
    [InlineData("Math.sumPrecise('abc');", "is not assignable", DiagnosticRefusal.None)]
    [InlineData("function reject(e: unknown) { Promise.reject(e); }", "Ignoring a promise", DiagnosticRefusal.OutOfProfile)]
    [InlineData("let n: number = 'x';", "is not assignable", DiagnosticRefusal.None)]
    [InlineData("import { x } from './absent.ts'; console.log(x);", "absent.ts", DiagnosticRefusal.None)]
    public async Task RefusalKindComesFromTheProducer(string source, string message, DiagnosticRefusal kind)
    {
        var result = (await Compiler()).Compile("refused", "refused.ts", source);
        Assert.Equal(TypeScriptProgramOutcome.Refused, result.Outcome);
        Assert.True(result.Module.IsEmpty);
        Assert.Contains(result.Diagnostics, d => d.Message.Contains(message, StringComparison.Ordinal) && d.Refusal == kind);
    }

    // spec: CMP-SOURCE-009(4)
    // spec: CMP-DRIVER-008(6)
    [Fact]
    public async Task RefusalJsonAndFacadeUseTheSameUtf16Locations()
    {
        const string path = "refused.ts";
        const string source = "\uFEFF// first line\r\nconst emoji = '😀'; var x = 1;";
        var result = (await Compiler()).Compile("refused", path, source);
        var refused = Assert.Single(result.Diagnostics, d => d.Refusal == DiagnosticRefusal.OutOfProfile);
        Assert.Equal(path, refused.Path);
        Assert.Equal(source.IndexOf("x = 1", StringComparison.Ordinal) - 1, refused.Start);
        Assert.Equal("x = 1".Length, refused.Length);
        Assert.Equal(2, refused.Line);
        Assert.Equal(source.IndexOf("x = 1", StringComparison.Ordinal) - source.IndexOf('\n'), refused.Column);
        Assert.Equal($"RILL{refused.Code:D4}", refused.PublishedCode);

        using var directory = TestDirectories.Create("facade-diagnostics");
        await File.WriteAllTextAsync(Path.Combine(directory.FullName, path), source);
        using var output = new StringWriter();
        var exit = await CompileToolApplication.CreateDefault(output, TextWriter.Null, directory.FullName).RunAsync(
            ["compile", path, "--metadata", "--diagnostics-out", "diagnostics.json"]);
        Assert.Equal((int)CompileToolExitCode.CompilationFailed, exit);
        using var rows = JsonDocument.Parse(output.ToString());
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory.FullName, "diagnostics.json")));
        foreach (var entries in new[] { json.RootElement, rows.RootElement[0].GetProperty("diagnostics") })
        {
            var published = Assert.Single(entries.EnumerateArray(), row => row.TryGetProperty("refusal", out _));
            Assert.Equal("out-of-profile", published.GetProperty("refusal").GetString());
            Assert.Equal(refused.PublishedCode, published.GetProperty("code").GetString());
            Assert.Equal(refused.Start, published.GetProperty("start").GetInt32());
            Assert.Equal(refused.Length, published.GetProperty("length").GetInt32());
            Assert.Equal(refused.Line, published.GetProperty("line").GetInt32());
            Assert.Equal(refused.Column, published.GetProperty("column").GetInt32());
        }
    }

    // spec: CMP-DRIVER-008(6)
    [Fact]
    public async Task FixesHaveResolvedLogicalPathsAndOffsets()
    {
        const string main = "import { n } from './value.ts'; console.log(n == 1);";
        var result = (await Compiler()).Compile(new("fix", [
            new("virtual/main.ts", main), new("virtual/value.ts", "export const n = 1;")
        ], "virtual/main.ts"));
        var diagnostic = Assert.Single(result.Diagnostics, d => !d.Fixes.IsEmpty);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, diagnostic.Refusal);
        var edit = Assert.Single(Assert.Single(diagnostic.Fixes).Edits);
        Assert.Equal("virtual/main.ts", edit.Path);
        Assert.Equal("===", edit.Replacement);
        Assert.Equal(main.IndexOf("==", StringComparison.Ordinal), edit.Start);
        Assert.Equal(2, edit.Length);
    }

    // spec: CMP-DRIVER-008(3)
    [Fact]
    public async Task CountsErrorsAfterTheCap()
    {
        const string source = "var a = 1; var b = 2; var c = 3; var d = 4;";
        var result = (await Compiler(new(DiagnosticErrorLimit: 2))).Compile("cap", "cap.ts", source);
        Assert.Equal(TypeScriptProgramOutcome.Refused, result.Outcome);
        Assert.Equal(2, result.SuppressedErrorCount);
        Assert.Equal(2, result.Diagnostics.Count(d => d.Refusal == DiagnosticRefusal.OutOfProfile));
        Assert.Single(result.Diagnostics, d => d.Code == (int)DiagnosticCode.TooManyErrors);
    }

    // spec: CMP-DRIVER-008(3)
    [Fact]
    public async Task ChecksTheTotalUtf8SizeBeforeParsing()
    {
        var result = (await Compiler(new(MaxSourceBytes: 7))).Compile(new("large", [
            new("a.ts", "éé"), new("b.ts", "😀")
        ], "b.ts"));
        Assert.Equal(TypeScriptProgramOutcome.LimitExceeded, result.Outcome);
        Assert.True(result.Module.IsEmpty);
        Assert.Equal(DiagnosticRefusal.Limit, Assert.Single(result.Diagnostics).Refusal);
        Assert.Contains("UTF-8 size limit", Assert.Single(result.Diagnostics).Message, StringComparison.Ordinal);
    }

    // spec: CMP-DRIVER-008(3)
    [Fact]
    public async Task ChecksTheAllocationBudget()
    {
        var result = (await Compiler(new(MaxAllocatedBytes: 128))).Compile("allocation", "main.ts", "console.log(42);");
        Assert.Equal(TypeScriptProgramOutcome.LimitExceeded, result.Outcome);
        Assert.True(result.Module.IsEmpty);
        Assert.Equal(DiagnosticRefusal.Limit, Assert.Single(result.Diagnostics).Refusal);
        Assert.Contains("allocation budget", Assert.Single(result.Diagnostics).Message, StringComparison.Ordinal);
    }

    // spec: CMP-DRIVER-008(3)
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExistingWorkAndDepthLimitsReturnLimitExceeded(bool parserLimit)
    {
        var source = parserLimit
            ? "const x = " + new string('(', 19_999) + "1" + new string(')', 19_999) + ";"
            : "type T0 = number;\n" + string.Concat(Enumerable.Range(1, 256).Select(i => $"type T{i} = T{i - 1}[];\n")) + "const xs: T256 = [];";
        var result = (await Compiler()).Compile("deep", "deep.ts", source);
        Assert.Equal(TypeScriptProgramOutcome.LimitExceeded, result.Outcome);
        Assert.True(result.Module.IsEmpty);
        Assert.Equal((int)(parserLimit ? DiagnosticCode.ParserNestingLimit : DiagnosticCode.HirLoweringError),
            Assert.Single(result.Diagnostics).Code);
    }

    // spec: CMP-DRIVER-008(2)
    [Fact]
    public async Task PreCancelledCallReturnsAnOutcome()
    {
        var result = (await Compiler()).Compile("cancel", "main.ts", "console.log(1);", new CancellationToken(true));
        Assert.Equal(TypeScriptProgramOutcome.Cancelled, result.Outcome);
        Assert.True(result.Module.IsEmpty);
        Assert.Empty(result.Diagnostics);
    }

    // spec: CMP-DRIVER-008(4)
    [Fact]
    public async Task ObservesTimerCancellationAndRestoresTheThreadBudget()
    {
        var compiler = await Compiler();
        var source = string.Concat(Enumerable.Range(0, 25_000).Select(i => $"const v{i} = {i};\n"));
        var (result, next) = await Task.Run(() =>
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.CancelAfter(TimeSpan.FromMilliseconds(10));
            var cancelled = compiler.Compile("slow", "slow.ts", source, cancellation.Token);
            return (cancelled, compiler.Compile("next", "next.ts", "console.log(1);"));
        }).WaitAsync(HangBackstop.Limit);
        Assert.Equal(TypeScriptProgramOutcome.Cancelled, result.Outcome);
        Assert.True(result.Module.IsEmpty);
        Assert.Equal(TypeScriptProgramOutcome.Succeeded, next.Outcome);
    }

    // spec: CMP-DRIVER-008(5)
    [Fact]
    public async Task ParallelCompilesMatchSerialCompiles()
    {
        var compiler = await Compiler();
        var inputs = Enumerable.Range(0, 32).Select(i => new TypeScriptProgramInput($"parallel{i}", [
            new("main.ts", $"import {{ twice }} from './lib.ts'; console.log(twice({i}));"),
            new("lib.ts", "export function twice(n: number): number { return n * 2; }"),
        ], "main.ts")).ToArray();
        var serial = inputs.Select(input => compiler.Compile(input)).ToArray();
        Parallel.For(0, inputs.Length, i =>
        {
            var result = compiler.Compile(inputs[i]);
            Assert.Equal(TypeScriptProgramOutcome.Succeeded, result.Outcome);
            Assert.Equal(serial[i].Module.ToArray(), result.Module.ToArray());
        });
    }

    // spec: CMP-DRIVER-008(5)
    [Fact]
    public async Task SameSourcesProduceIdenticalBytesOnDifferentInstances()
    {
        var one = await Compiler(level: Toolchain.Level4.Value);
        var two = await Compiler(level: Toolchain.Level4.Value);
        const string source = "function f<T>(x: T): T { return x; } console.log(f(42));";
        var first = one.Compile("same", "main.ts", source);
        Assert.Equal(TypeScriptProgramOutcome.Succeeded, first.Outcome);
        Assert.Equal(first.Module.ToArray(), one.Compile("same", "main.ts", source).Module.ToArray());
        Assert.Equal(first.Module.ToArray(), two.Compile("same", "main.ts", source).Module.ToArray());
    }
}
