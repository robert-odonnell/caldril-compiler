using System.Collections.Immutable;

namespace Caldril.TypeScript.Frontend.Tests;

// `caldril-run --entry x` for the export x of a TypeScript module.
public sealed class RunToolEntryTests
{
    private const string Lib = """
        export function deep() { console.log("deep"); }
        export function shared() { console.log("lib"); }
        """;

    private const string Main = """
        export { deep } from "./lib";
        let count = 1;
        export function main() { console.log("main", count); }
        export function hello() { console.log("hello", ++count); }
        export async function later(): Promise<string> { await Promise.resolve(1); console.log("later"); return "x"; }
        export async function fail() { await Promise.resolve(1); throw new Error("late"); }
        export function text(): string { return "abc"; }
        export function shared() { console.log("main"); }
        export function takes(n: number) { console.log(n); }
        export default function () { console.log("default"); }
        function inner() { console.log("renamed"); }
        export { inner as outer };
        console.log("top");
        """;

    private static Task<ToolRun> RunAsync(string? main, string? entry, string? expectedTrap = null, [System.Runtime.CompilerServices.CallerMemberName] string test = "") =>
        RunFilesAsync([new("main.ts", Main), new("lib.ts", Lib)], main, entry, expectedTrap, test);

    private static async Task<ToolRun> RunFilesAsync(ImmutableArray<TypeScriptSourceFile> files, string? main, string? entry, string? expectedTrap, string test, TestLevel level = TestLevel.Level4)
    {
        var compilation = entry == null
            ? TypeScriptProjects.Compile(level, new TypeScriptProject("App", files, main, [])
                { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() })
            : await TypeScriptProjects.LinkHostAsync(level, "App", files, main == null ? entry switch
            {
                "add" or "read" => ["state.ts." + entry],
                "use" when files == Files => ["user.ts.use"],
                "wait" => ["user.ts.wait"],
                "deep" => ["lib.ts.deep"],
                "lib.ts.shared" => [entry],
                _ => default,
            } :
                ["main.ts.main", "main.ts.hello", "main.ts.later", "main.ts.fail", "main.ts.text",
                 "main.ts.default", "main.ts.outer", "main.ts.deep", "main.ts.shared"]);
        Assert.True(compilation.Succeeded, string.Join("\n", compilation.Diagnostics.Items.Select(d => d.Message)));
        using var directory = TestDirectories.Create(test);
        var module = Path.Combine(directory.FullName, "App.rmod");
        await File.WriteAllBytesAsync(module, Caldril.Modules.ModuleContentDigest.Serialize(compilation.Image!));
        await Toolchain.CopyRuntimeLibraryAsync(directory.FullName);
        string[] select = entry is null ? [] : ["--entry", entry];
        return await Toolchain.RunVmAsync(module, ["--allow", "console", .. select], ProgramCorpusTests.InstructionBudget, expectedTrap: expectedTrap);
    }

    // spec: CONTRACT-HOST-004(9)
    [Theory]
    [InlineData(null, "top\n")]
    [InlineData("main", "top\nmain 1\n")]
    [InlineData("hello", "top\nhello 2\n")]
    [InlineData("later", "top\nlater\n")]
    [InlineData("text", "top\n")]
    [InlineData("default", "top\ndefault\n")]
    [InlineData("outer", "top\nrenamed\n")]
    [InlineData("deep", "top\ndeep\n")]
    [InlineData("shared", "top\nmain\n")]
    public async Task AProgramsExportRunsAfterItsTopLevelCode(string? entry, string output)
    {
        var run = await RunAsync("main.ts", entry);
        Assert.Equal("", run.StandardError);
        Assert.Equal(output, run.StandardOutput.ReplaceLineEndings("\n"));
        Assert.Equal(0, run.ExitCode);
    }

    // spec: CONTRACT-HOST-004(3), CONTRACT-HOST-004(9). A returned promise or string is not the process status.
    [Theory]
    [InlineData("main.ts.hello", "top\nhello 2\n")]
    [InlineData("hello", "top\nhello 2\n")]
    [InlineData("later", "top\nlater\n")]
    [InlineData("text", "top\n")]
    [InlineData("deep", "deep\n")]
    [InlineData("lib.ts.shared", "lib\n")]
    public async Task ALibrarysExportRunsByItsNameWithOrWithoutItsFile(string entry, string output)
    {
        var run = await RunAsync(null, entry);
        Assert.Equal("", run.StandardError);
        Assert.Equal(output, run.StandardOutput.ReplaceLineEndings("\n"));
        Assert.Equal(0, run.ExitCode);
    }

    private static readonly ImmutableArray<TypeScriptSourceFile> Files =
    [
        new("state.ts", """
            console.log("state");
            let count = [1];
            export function read() { console.log("read", count.length); }
            export function add() { count.push(2); console.log("add", count.length); read(); }
            """),
        new("user.ts", """
            import { add } from "./state";
            const label = "user".toUpperCase();
            console.log(label);
            export function use() { add(); console.log(label); }
            export async function wait() { await Promise.resolve(1); console.log("waited", label); }
            """),
        new("other.ts", "import { use } from \"./user\"; console.log(\"other\"); export function other() { use(); }"),
    ];

    private static readonly ImmutableArray<TypeScriptSourceFile> Broken =
    [
        new("first.ts", "console.log(\"first\"); export const first = 1;"),
        new("broken.ts", """
            import { first } from "./first";
            export function broken() { console.log("ran"); }
            if (first === 1) throw new Error("while it starts");
            """),
        new("late.ts", "import { broken } from \"./broken\"; export function late() { broken(); }"),
    ];

    // spec: CONTRACT-HOST-004(9). The files the export needs run once, in import order, and no other file does.
    [Theory]
    [InlineData("read", "state\nread 1\n")]
    [InlineData("add", "state\nadd 2\nread 2\n")]
    [InlineData("use", "state\nUSER\nadd 2\nread 2\nUSER\n")]
    [InlineData("wait", "state\nUSER\nwaited USER\n")]
    public async Task ALibrarysExportRunsAfterTheFilesItNeeds(string entry, string output)
    {
        var run = await RunFilesAsync(Files, null, entry, null, nameof(ALibrarysExportRunsAfterTheFilesItNeeds));
        Assert.Equal("", run.StandardError);
        Assert.Equal(output, run.StandardOutput.ReplaceLineEndings("\n"));
        Assert.Equal(0, run.ExitCode);
    }

    // spec: CONTRACT-HOST-004(9)
    [Fact]
    public async Task ALibrarysFilesWithProvideRunBeforeItsExport()
    {
        ImmutableArray<TypeScriptSourceFile> files =
        [
            new("clock.ts", "export interface Clock { now(): number } export const Clocks: Provision<Clock> = Symbol(\"clocks\");"),
            new("fixed.ts", """
                import { Clocks, type Clock } from "./clock";
                const start = [5];
                export class Fixed implements Clock { now(): number { return start[0]; } }
                provide(Clocks, Fixed);
                """),
            new("use.ts", """
                import { Clocks } from "./clock";
                let times = 0;
                export function use() { console.log("use", ++times); for (const each of providers(Clocks)) console.log(each.create().now()); }
                """),
        ];
        var run = await RunFilesAsync(files, null, "use", null, nameof(ALibrarysFilesWithProvideRunBeforeItsExport), TestLevel.Level3);
        Assert.Equal("", run.StandardError);
        Assert.Equal("use 1\n5\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // spec: CONTRACT-HOST-004(9). The error of the file is the run's, and the export does not run.
    [Theory]
    [InlineData("broken")]
    [InlineData("late")]
    public async Task AnExportWhoseFileThrowsDoesNotRun(string entry)
    {
        var run = await RunFilesAsync(Broken, null, entry, "Caldril.TypeScript.Runtime.Error", nameof(AnExportWhoseFileThrowsDoesNotRun));
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("first\n", run.StandardOutput.ReplaceLineEndings("\n"));
        Assert.Contains("while it starts", run.StandardError, StringComparison.Ordinal);
    }

    // spec: CONTRACT-HOST-004(9)
    [Theory]
    [InlineData("main.ts", "inner", "exported entry function not found: inner")]
    [InlineData("main.ts", "takes", "exported entry function not found: takes")]
    [InlineData(null, "takes", "entry function must not take VM register arguments")]
    [InlineData(null, "shared", "entry function 'shared' is ambiguous: 'App/main.ts.shared', 'App/lib.ts.shared'")]
    public async Task ANameThatFitsNoOneEntryIsRefusedBeforeAnythingRuns(string? main, string entry, string message)
    {
        var run = await RunAsync(main, entry);
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("", run.StandardOutput);
        Assert.Contains(message, run.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAsyncEntryThatRejectsFailsTheRun()
    {
        var run = await RunAsync("main.ts", "fail", expectedTrap: "Caldril.TypeScript.Runtime.Error");
        Assert.Equal(1, run.ExitCode);
        Assert.Contains("late", run.StandardError, StringComparison.Ordinal);
    }
}
