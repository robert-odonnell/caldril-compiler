using Caldril.Compiler.Tests.Driver;
using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Caldril.Tools.CompileTool;

namespace Caldril.Compiler.Tests.Vm;

// `caldril-debug`, end to end: the prompt and the Debug Adapter Protocol server over
// the same debugged session (VM-DIAG-009, CONTRACT-HOST-008).
public sealed partial class DebugToolDebuggerTests
{
    // add() on lines 1-4, main() from line 6; the call is on line 10.
    private const string Program = """
        fn add(a: i32, b: i32) -> i32 {
          let sum = a + b;
          return sum;
        }

        fn main() -> i32 {
          let mut total = 0;
          let mut index = 1;
          while (index <= 3) {
            total = add(total, index);
            index = index + 1;
          }
          @print_i32(total);
          return total;
        }
        """;

    // spec: VM-DIAG-010(2), VM-DIAG-011(1), VM-DIAG-011(2), VM-DIAG-011(4), CMP-DRIVER-005(6)
    [Fact]
    public async Task ThePromptBreaksByLineAndNamesTheStoppedFramesLocals()
    {
        using var directory = new TemporaryDirectory();
        var (modulePath, _) = await PublishAsync(directory, "prompt", Program);

        var session = await RunPromptAsync(modulePath, """
            break prompt.rill:10
            run
            info locals
            print index
            next
            print total
            bt
            delete 1
            continue
            """);

        // The loop would hit the breakpoint again, so it is deleted before the
        // program is let run to its end.
        Assert.Equal(6, session.ExitCode);
        Assert.Contains("the program returned 6", session.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("breakpoint 1 at prompt.rill:10", session.StandardOutput, StringComparison.Ordinal);
        // The stop names the line and shows it.
        Assert.Contains("prompt.rill:10", session.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("total = add(total, index);", session.StandardOutput, StringComparison.Ordinal);
        // Locals carry the names the source gave them (CMP-DRIVER-005).
        Assert.Contains("mut total: i32 0", session.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("mut index: i32 1", session.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("index: i32 1", session.StandardOutput, StringComparison.Ordinal);
        // `next` runs the call out, so the sum is in by the following line.
        Assert.Contains("total: i32 1", session.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("#0 main", session.StandardOutput, StringComparison.Ordinal);
    }

    // spec: VM-DIAG-013(2)
    [Fact]
    public async Task ThePromptTellsUndefinedFromNullInATypeScriptProgram()
    {
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "Absent.ts"), """
            function show(a: string | undefined, b: string | null): number {
              const n = 1;
              return n;
            }
            show(undefined, null);
            """);
        var modulePath = Path.Combine(directory.Path, "Absent.rmod");
        using var errors = new StringWriter(CultureInfo.InvariantCulture);
        var compiler = CompileToolApplication.CreateDefault(TextWriter.Null, errors, directory.Path);
        var exit = await compiler.RunAsync(["compile", "--level", "4", "Absent.ts", "-o", "Absent.rmod"]);
        Assert.True(exit == 0, errors.ToString());

        var session = await RunPromptAsync(modulePath, """
            break Absent.ts:3
            run
            info locals
            continue
            """);
        Assert.Contains("string undefined", session.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("string null", session.StandardOutput, StringComparison.Ordinal);
    }

    // `count` is declared in counter(), changed in the closure and read in both; the inner `count`
    // of show() is another variable, and `r1` is a name the prompt also has a meaning for.
    private const string TypeScriptProgram = """
        function counter(start: number): () => number {
          let count = start;
          return () => {
            count += 2;
            return count;
          };
        }
        function show(count: number, names: string[]): number {
          let total = 0;
          const r1 = names.length;
          {
            const count = "inner";
            total++;
          }
          return count + r1 + total;
        }
        function run(): void {
          const next = counter(5);
          next();
          show(7, ["a", "b"]);
        }
        run();
        """;

    private static async Task<string> CompileTypeScriptAsync(TemporaryDirectory directory, params string[] options)
    {
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "Names.ts"), TypeScriptProgram);
        using var errors = new StringWriter(CultureInfo.InvariantCulture);
        var compiler = CompileToolApplication.CreateDefault(TextWriter.Null, errors, directory.Path);
        var exit = await compiler.RunAsync(["compile", "--level", "4", "Names.ts", "-o", "Names.rmod", .. options]);
        Assert.True(exit == 0, errors.ToString());
        return Path.Combine(directory.Path, "Names.rmod");
    }

    // spec: VM-DIAG-011(4), VM-DIAG-012(11), CMP-DRIVER-005(6)
    [Fact]
    public async Task ThePromptNamesATypeScriptProgramsVariablesWhereTheyHoldAValue()
    {
        using var directory = new TemporaryDirectory();
        var modulePath = await CompileTypeScriptAsync(directory, "--debug");
        var session = await RunPromptAsync(modulePath, """
            break Names.ts:5
            break Names.ts:10
            break Names.ts:13
            break Names.ts:15
            run
            print count
            continue
            print count
            print r1
            continue
            print count
            print names[1]
            continue
            print count
            print r1
            info locals
            continue
            """);
        var answers = session.StandardOutput.Split('\n').Where(static line => line.StartsWith("(caldril-debug)", StringComparison.Ordinal))
            .Select(static line => line["(caldril-debug)".Length..].Trim()).ToArray();
        Assert.Contains("mut count: number 7", answers);                // in the closure
        Assert.Contains("arg count: number 7", answers);
        Assert.Contains("let count: string \"inner\"", answers);
        Assert.Contains("[1]: string \"b\"", session.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("let r1: number 2", answers);
        Assert.Single(answers, static answer => answer.StartsWith("let r1", StringComparison.Ordinal));   // not before its declaration
        Assert.DoesNotContain("Names has no names", session.StandardOutput, StringComparison.Ordinal);
    }

    // spec: CMP-DRIVER-005(11), VM-DIAG-011(4), VM-DIAG-012(11), VM-DIAG-013(4)
    [Fact]
    public async Task ThePromptShowsAFilesModuleVariablesOnceTheyHoldAValue()
    {
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "state.ts"), """
            export let shared = 5;
            export function raise(): number {
              shared++;
              return shared;
            }
            """);
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "main.ts"), """
            import { raise } from "./state.ts";
            let count = 1;
            const names: string[] = ["a", "b"];
            let late!: number;
            class Counter { static total = 1; }
            function bump(count: string): number {
              Counter.total += names.length;
              return Counter.total;
            }
            function read(): number {
              late = count;
              return late + raise();
            }
            bump("x");
            const after = 9;
            read();
            function last(): number { return after; }
            last();
            """);
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "app.rproj"), "module: App\nlanguage: typescript\nmain: main.ts\nfiles:\n  state.ts\n  main.ts\n");
        using var errors = new StringWriter(CultureInfo.InvariantCulture);
        var compiler = CompileToolApplication.CreateDefault(TextWriter.Null, errors, directory.Path);
        var exit = await compiler.RunAsync(["compile", "--level", "3", "app.rproj", "--debug", "-o", "App.rmod"]);
        Assert.True(exit == 0, errors.ToString());

        var session = await RunPromptAsync(Path.Combine(directory.Path, "App.rmod"), """
            break main.ts:8
            break main.ts:12
            break state.ts:4
            run
            print count
            print Counter.total
            print names[1]
            print late
            print after
            info module
            continue
            print count
            print late
            print after
            continue
            info module
            print count
            quit
            """, directory.Path);
        var stops = session.StandardOutput.Split("breakpoint ").Skip(4).ToArray();   // after the three it set
        Assert.Equal(3, stops.Length);
        Assert.Contains("arg count: string \"x\"", stops[0], StringComparison.Ordinal);   // the parameter hides the file's
        Assert.Contains("mut Counter.total: number 3", stops[0], StringComparison.Ordinal);
        Assert.Contains("[1]: string \"b\"", stops[0], StringComparison.Ordinal);
        Assert.Contains("nothing named late here", stops[0], StringComparison.Ordinal);    // not assigned yet
        Assert.Contains("nothing named after here", stops[0], StringComparison.Ordinal);   // not declared yet
        Assert.Contains("mut count: number 1", stops[0], StringComparison.Ordinal);           // info module
        Assert.DoesNotContain("shared", stops[0], StringComparison.Ordinal);               // another file's
        Assert.Contains("mut count: number 1", stops[1], StringComparison.Ordinal);
        Assert.Contains("mut late: number 1", stops[1], StringComparison.Ordinal);
        Assert.Contains("let after: number 9", stops[1], StringComparison.Ordinal);
        Assert.Contains("mut shared: number 6", stops[2], StringComparison.Ordinal);
        Assert.Contains("nothing named count here", stops[2], StringComparison.Ordinal);
    }

    // A constant arrow that the program only calls is a function, so the module's state holds no
    // variable for it. The prompt leaves it out, and stops in it as in any function.
    // spec: CMP-DRIVER-005(11)
    [Fact]
    public async Task AConstantArrowThatIsOnlyCalledIsAFunctionAndNoVariable()
    {
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "main.ts"), """
            const unit = 2;
            let calls = 0;
            const scale = (n: number, by: number) => {
              calls++;
              return n * unit + by;
            };
            const held = (n: number) => n + calls;
            function use(n: number): number {
              const scaled = scale(n, 5);
              const again = held;
              return again(scaled);
            }
            use(3);
            """);
        using var errors = new StringWriter(CultureInfo.InvariantCulture);
        var compiler = CompileToolApplication.CreateDefault(TextWriter.Null, errors, directory.Path);
        var exit = await compiler.RunAsync(["compile", "--level", "4", "main.ts", "--debug", "-o", "Main.rmod"]);
        Assert.True(exit == 0, errors.ToString());

        var session = await RunPromptAsync(Path.Combine(directory.Path, "Main.rmod"), """
            break main.ts:5
            run
            backtrace
            info locals
            info module
            print scale
            continue
            quit
            """, directory.Path);
        var stop = session.StandardOutput.Split("breakpoint 1").Last();
        Assert.Contains("#0 scale  main.ts:5", stop, StringComparison.Ordinal);
        Assert.Contains("#1 use  main.ts:9", stop, StringComparison.Ordinal);
        Assert.Contains("arg n: number 3", stop, StringComparison.Ordinal);
        Assert.Contains("arg by: number 5", stop, StringComparison.Ordinal);
        Assert.Contains("let unit: number 2", stop, StringComparison.Ordinal);   // read as a literal, and still listed
        Assert.Contains("mut calls: number 1", stop, StringComparison.Ordinal);
        Assert.Contains("let held: ", stop, StringComparison.Ordinal);
        Assert.DoesNotContain("let scale", stop, StringComparison.Ordinal);
        Assert.Contains("nothing named scale here", stop, StringComparison.Ordinal);
        Assert.Contains("the program returned 0", stop, StringComparison.Ordinal);
    }

    // spec: CMP-DRIVER-005(1), CMP-DRIVER-005(9)
    [Fact]
    public async Task ThePromptReportsNamesThatAreMissingOrOfAnotherBuild()
    {
        using var directory = new TemporaryDirectory();
        const string session = "break Names.ts:15\nrun\nprint count\ninfo locals\nquit\n";
        var modulePath = await CompileTypeScriptAsync(directory);
        var release = await File.ReadAllBytesAsync(modulePath);
        Assert.False(File.Exists(Path.ChangeExtension(modulePath, ".rdbg")));
        var missing = await RunPromptAsync(modulePath, session);
        Assert.Matches("no variable names for .*Names.*: there is no .rdbg file beside the module", missing.StandardOutput);
        Assert.Contains("this program carries no names", missing.StandardOutput, StringComparison.Ordinal);

        await CompileTypeScriptAsync(directory, "--debug");
        Assert.NotEqual(release, await File.ReadAllBytesAsync(modulePath));
        await CompileTypeScriptAsync(directory);   // the names of the debug build are still there
        Assert.Equal(release, await File.ReadAllBytesAsync(modulePath));
        var mismatched = await RunPromptAsync(modulePath, session);
        Assert.Contains("Names.rdbg is not used: it is not from the build of Names that is loaded", mismatched.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("this program carries no names", mismatched.StandardOutput, StringComparison.Ordinal);
        Assert.DoesNotContain("arg count", mismatched.StandardOutput, StringComparison.Ordinal);
    }

    // spec: CMP-EMIT-013(2)
    [Fact]
    public async Task ThePromptFindsStandaloneTypeScriptInTheExplicitSourceDirectory()
    {
        using var directory = new TemporaryDirectory();
        var src = Directory.CreateDirectory(Path.Combine(directory.Path, "src")).FullName;
        var artifacts = Directory.CreateDirectory(Path.Combine(directory.Path, "artifacts")).FullName;
        var sourcePath = Path.Combine(src, "Entry.ts");
        await File.WriteAllTextAsync(sourcePath, "// actual source\nfunction example(): number { return 1; }\nexample();\n");
        await File.WriteAllTextAsync(Path.Combine(artifacts, "Entry.ts"), "// unrelated source\nfunction example(): number { return 2; }\nexample();\n");

        using var errors = new StringWriter(CultureInfo.InvariantCulture);
        var compiler = CompileToolApplication.CreateDefault(TextWriter.Null, errors, directory.Path);
        var exit = await compiler.RunAsync(["compile", "--level", "4", "src/Entry.ts", "-o", "artifacts/Probe.rmod"]);
        Assert.True(exit == 0, errors.ToString());

        var session = await RunPromptAsync(Path.Combine(artifacts, "Probe.rmod"), """
            break Entry.ts:3
            run
            list
            info sources
            quit
            """, directory.Path, "--source-path", "src");
        Assert.Equal(0, session.ExitCode);
        Assert.Contains("breakpoint 1 at Entry.ts:3", session.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("actual source", session.StandardOutput, StringComparison.Ordinal);
        Assert.Contains(sourcePath, session.StandardOutput, StringComparison.Ordinal);
        Assert.DoesNotContain("unrelated source", session.StandardOutput, StringComparison.Ordinal);
    }

    // spec: VM-DIAG-012(2)
    [Fact]
    public async Task ABareLineNeedsAStoppedFrameToNameItsDocument()
    {
        using var directory = new TemporaryDirectory();
        var (modulePath, _) = await PublishAsync(directory, "prompt", Program);

        var session = await RunPromptAsync(modulePath, """
            break 11
            break prompt.rill:10
            run
            break 11
            delete 1
            delete 2
            continue
            """);

        Assert.Equal(6, session.ExitCode);
        // Before the program starts there is no frame, so nothing names the
        // document a bare line belongs to and the request is refused.
        Assert.Contains("nothing to break on at 11", session.StandardOutput, StringComparison.Ordinal);
        // Stopped in main, the same bare line resolves against that frame's
        // document and reports the document it landed in.
        Assert.Contains("breakpoint 2 at prompt.rill:11", session.StandardOutput, StringComparison.Ordinal);
    }

    // spec: VM-DIAG-011(1), VM-DIAG-011(2), CMP-DRIVER-005(6)
    [Fact]
    public async Task ThePromptFollowsACallAndRunsItOut()
    {
        using var directory = new TemporaryDirectory();
        var (modulePath, _) = await PublishAsync(directory, "into", Program);

        var session = await RunPromptAsync(modulePath, """
            break add
            run
            bt
            info locals
            finish
            info stop
            quit
            """);

        // Stopped inside the callee, with its parameters named and its caller
        // beneath it.
        Assert.Contains("breakpoint 1, add at into.rill:2", session.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("#0 add", session.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("#1 main", session.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("arg a: i32 0", session.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("arg b: i32 1", session.StandardOutput, StringComparison.Ordinal);
        // finish lands back in the caller.
        Assert.Contains("main at into.rill:10", session.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("depth 1", session.StandardOutput, StringComparison.Ordinal);
    }

    // spec: VM-DIAG-010(2), CMP-DRIVER-005(1)
    [Fact]
    public async Task ThePromptSteppingByInstructionReportsOpcodesAndDisassembles()
    {
        using var directory = new TemporaryDirectory();
        var (modulePath, _) = await PublishAsync(directory, "instructions", Program);

        var session = await RunPromptAsync(modulePath, """
            break instructions.rill:7
            run
            stepi
            disassemble
            list
            info names
            quit
            """);

        Assert.Contains("pc=0x", session.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("vm.fn main", session.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("has names", session.StandardOutput, StringComparison.Ordinal);
        // `list` marks the line the selected frame stands on.
        Assert.Contains("->", session.StandardOutput, StringComparison.Ordinal);
    }

    // spec: VM-DIAG-011(1), VM-DIAG-011(2), VM-DIAG-012(7), VM-DIAG-012(11), CMP-DRIVER-005(6)
    [Fact]
    public async Task TheAdapterStopsAtABreakpointAndReportsNamedVariables()
    {
        using var directory = new TemporaryDirectory();
        var (modulePath, sourcePath) = await PublishAsync(directory, "adapter", Program);

        var client = new AdapterClient(modulePath);
        await client.StartAsync();
        try
        {
            var initialize = await client.RequestAsync("initialize", new { adapterID = "caldril" });
            Assert.True(initialize.GetProperty("success").GetBoolean());
            Assert.True(initialize.GetProperty("body")
                .GetProperty("supportsConfigurationDoneRequest").GetBoolean());
            Assert.NotNull(await client.EventAsync("initialized"));

            Assert.True((await client.RequestAsync("launch", new { program = modulePath }))
                .GetProperty("success").GetBoolean());

            var set = await client.RequestAsync("setBreakpoints", new
            {
                source = new { path = sourcePath },
                breakpoints = new[] { new { line = 10 } }
            });
            var placed = set.GetProperty("body").GetProperty("breakpoints")[0];
            Assert.True(placed.GetProperty("verified").GetBoolean());
            Assert.Equal(10, placed.GetProperty("line").GetInt32());

            Assert.True((await client.RequestAsync("configurationDone")).GetProperty("success").GetBoolean());
            var stopped = await client.EventAsync("stopped");
            Assert.NotNull(stopped);
            Assert.Equal("breakpoint", stopped!.Value.GetProperty("body").GetProperty("reason").GetString());

            var trace = await client.RequestAsync("stackTrace", new { threadId = 1 });
            var frame = trace.GetProperty("body").GetProperty("stackFrames")[0];
            Assert.Equal("main", frame.GetProperty("name").GetString());
            Assert.Equal(10, frame.GetProperty("line").GetInt32());
            var frameId = frame.GetProperty("id").GetInt32();

            var scopes = await client.RequestAsync("scopes", new { frameId });
            var localsReference = scopes.GetProperty("body").GetProperty("scopes")[0]
                .GetProperty("variablesReference").GetInt32();

            var variables = await client.RequestAsync(
                "variables", new { variablesReference = localsReference });
            var names = variables.GetProperty("body").GetProperty("variables")
                .EnumerateArray()
                .Select(variable => variable.GetProperty("name").GetString())
                .ToArray();
            Assert.Contains("total", names);
            Assert.Contains("index", names);

            var evaluated = await client.RequestAsync(
                "evaluate", new { expression = "index", frameId });
            Assert.True(evaluated.GetProperty("success").GetBoolean());
            Assert.Equal("1", evaluated.GetProperty("body").GetProperty("result").GetString());
            Assert.Equal("i32", evaluated.GetProperty("body").GetProperty("type").GetString());

            // A name the frame does not hold is a failed request, not a guess.
            var missing = await client.RequestAsync(
                "evaluate", new { expression = "nosuchname", frameId });
            Assert.False(missing.GetProperty("success").GetBoolean());

            // A disassembly names each instruction by its own program
            // counter, not by its place in the listing.
            var disassembly = await client.RequestAsync(
                "disassemble", new { memoryReference = "0x0", instructionCount = 4 });
            var instructions = disassembly.GetProperty("body").GetProperty("instructions");
            Assert.True(instructions.GetArrayLength() > 1);
            Assert.Equal("0x00000000", instructions[0].GetProperty("address").GetString());
            Assert.NotEqual(
                instructions[0].GetProperty("address").GetString(),
                instructions[1].GetProperty("address").GetString());
            Assert.False(string.IsNullOrWhiteSpace(
                instructions[0].GetProperty("instruction").GetString()));

            // Stepping into the call deepens the stack.
            Assert.True((await client.RequestAsync("stepIn", new { threadId = 1 }))
                .GetProperty("success").GetBoolean());
            Assert.NotNull(await client.EventAsync("stopped"));
            var deeper = await client.RequestAsync("stackTrace", new { threadId = 1 });
            Assert.True(deeper.GetProperty("body").GetProperty("totalFrames").GetInt32() >= 1);

            Assert.True((await client.RequestAsync("disconnect")).GetProperty("success").GetBoolean());
        }
        finally
        {
            await client.StopAsync();
        }
    }

    // spec: VM-DIAG-012(2), VM-DIAG-012(3)
    [Fact]
    public async Task TheAdapterRunsToTheEndAndForwardsTheProgramsOutput()
    {
        using var directory = new TemporaryDirectory();
        // SERVICE-IO-001(1), VM-DIAG-012(3): the adapter delivers a separate stderr event.
        var (modulePath, sourcePath) = await PublishAsync(directory, "output", """
            fn main() -> i32 {
              @print_i32(6);
              @service_request(@grant_lookup(1), 7, new array<u8>(4), 0);
              return 6;
            }
            """);

        var client = new AdapterClient(modulePath);
        await client.StartAsync();
        try
        {
            await client.RequestAsync("initialize", new { adapterID = "caldril" });
            await client.EventAsync("initialized");
            await client.RequestAsync("launch", new { program = modulePath });

            // A line with no code cannot carry a breakpoint, and says so.
            var set = await client.RequestAsync("setBreakpoints", new
            {
                source = new { path = sourcePath },
                breakpoints = new[] { new { line = 9999 } }
            });
            Assert.False(set.GetProperty("body").GetProperty("breakpoints")[0]
                .GetProperty("verified").GetBoolean());

            await client.RequestAsync("configurationDone");

            // Nothing stops it, so it runs to its end: the program's own
            // output arrives as an event rather than on the protocol stream.
            var output = await client.EventAsync("output", limit: 40);
            Assert.NotNull(output);
            var exited = await client.EventAsync("exited", limit: 40);
            Assert.NotNull(exited);
            Assert.Equal(6, exited!.Value.GetProperty("body").GetProperty("exitCode").GetInt32());
            Assert.NotNull(await client.EventAsync("terminated", limit: 40));
            var writes = client.Messages.Where(message =>
                message.TryGetProperty("event", out var name) && name.GetString() == "output")
                .Select(message => message.GetProperty("body"))
                .Select(body => (body.GetProperty("category").GetString(), body.GetProperty("output").GetString()));
            // First, what the debugger itself has to say: which modules it has no names for.
            Assert.Equal([("console", "no variable names for Prelude: there is no .rdbg file beside the module, which caldril-compile compile --debug writes.\n"),
                ("stdout", "6\n"), ("stderr", "\n"), ("stdout", "the program returned 6\n")], writes);

            await client.RequestAsync("disconnect");
        }
        finally
        {
            await client.StopAsync();
        }
    }

    // The saved module, and the source it was compiled from: the debugger shows its lines.
    private static async Task<(string ModulePath, string SourcePath)> PublishAsync(
        TemporaryDirectory directory,
        string name,
        string source)
    {
        var sourcePath = Path.Combine(directory.Path, name + ".rill");
        var modulePath = VmProgram.Publish("caldril-debug/" + name, directory.Path);
        // The saved module records offsets in the LF source from which it
        // was compiled. A CRLF checkout must publish those same offsets.
        await File.WriteAllTextAsync(sourcePath, source.Replace("\r\n", "\n", StringComparison.Ordinal), Encoding.UTF8);
        return (modulePath, sourcePath);
    }

    private static ProcessStartInfo DebugToolStartInfo(string modulePath, bool adapter)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = VmProgram.LocateVmTool("caldril-debug.exe"),
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add(modulePath);
        startInfo.ArgumentList.Add("--allow");
        startInfo.ArgumentList.Add("console");
        if (adapter)
            startInfo.ArgumentList.Add("--dap");
        return startInfo;
    }

    private static async Task<VmProgram.ToolRun> RunPromptAsync(
        string modulePath,
        string commands,
        string? workingDirectory = null,
        params string[] arguments)
    {
        var startInfo = DebugToolStartInfo(modulePath, adapter: false);
        if (workingDirectory is not null)
            startInfo.WorkingDirectory = workingDirectory;
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);
        using var process = Process.Start(startInfo) ??
            throw new InvalidOperationException("Could not start caldril-debug.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        foreach (var command in commands.Split('\n'))
            await process.StandardInput.WriteLineAsync(command.Trim());
        process.StandardInput.Close();

        using var timeout = HangBackstop.Start();
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
            throw new Xunit.Sdk.XunitException(
                $"caldril-debug did not exit within {HangBackstop.Text}." +
                $"{Environment.NewLine}{await output}{Environment.NewLine}{await error}");
        }
        return new VmProgram.ToolRun(process.ExitCode, await output, await error);
    }

    // A Debug Adapter Protocol client: Content-Length framed JSON both ways.
    private sealed class AdapterClient : IAsyncDisposable, IDisposable
    {
        private readonly string modulePath;
        private Process? process;
        private Stream? input;
        private Stream? output;
        private int seq;
        private NamedPipeClientStream? pipe;
        internal string? PipeName { get; init; }
        internal Task<string>? ProgramStandardOutput { get; private set; }
        internal bool ExerciseHeaderFraming { get; init; }
        internal bool HeadersUseCrLf { get; private set; } = true;
        internal List<JsonElement> Messages { get; } = [];

        internal AdapterClient(string modulePath) => this.modulePath = modulePath;

        internal StringBuilder OutputEventText { get; } = new();

        internal string OutputEvents => OutputEventText.ToString();

        internal async Task StartAsync()
        {
            var start = DebugToolStartInfo(modulePath, adapter: true);
            if (PipeName is not null)
            {
                start.ArgumentList.Add("--dap-pipe");
                // .NET's pipe client is a Windows named pipe on Windows and a Unix
                // domain socket at <temp>/CoreFxPipe_<name> elsewhere, which is
                // what caldril-debug serves on each (components/caldril-vm/src/tools/host/protocol_pipe.cpp).
                start.ArgumentList.Add(OperatingSystem.IsWindows()
                    ? @"\\.\pipe\" + PipeName
                    : Path.Combine(Path.GetTempPath(), "CoreFxPipe_" + PipeName));
            }
            process = Process.Start(start) ??
                throw new InvalidOperationException("Could not start caldril-debug --dap.");
            if (PipeName is not null)
            {
                pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
                await pipe.ConnectAsync((int)HangBackstop.Limit.TotalMilliseconds);
                input = pipe;
                output = pipe;
                ProgramStandardOutput = process.StandardOutput.ReadToEndAsync();
            }
            else
            {
                input = process.StandardInput.BaseStream;
                output = process.StandardOutput.BaseStream;
            }
        }

        internal async Task SendProgramInputAsync(string line)
        {
            await process!.StandardInput.WriteLineAsync(line);
            await process.StandardInput.FlushAsync();
        }

        internal async Task<JsonElement> RequestAsync(string command, object? arguments = null)
        {
            var requestSeq = ++seq;
            var message = arguments is null
                ? JsonSerializer.Serialize(new { seq = requestSeq, type = "request", command })
                : JsonSerializer.Serialize(new { seq = requestSeq, type = "request", command, arguments });
            if (ExerciseHeaderFraming) message = "\r\n" + message + "\r\n";
            var body = Encoding.UTF8.GetBytes(message);
            var header = Encoding.ASCII.GetBytes(ExerciseHeaderFraming
                ? $"X-Conformance-Ignored: yes\nContent-Length: {body.Length}\n\n"
                : $"Content-Length: {body.Length}\r\n\r\n");
            await input!.WriteAsync(header);
            await input.WriteAsync(body);
            await input.FlushAsync();

            for (var attempt = 0; attempt < 40; ++attempt)
            {
                var received = await ReadAsync();
                if (received.GetProperty("type").GetString() == "response" &&
                    received.GetProperty("request_seq").GetInt32() == requestSeq)
                {
                    return received;
                }
            }
            throw new Xunit.Sdk.XunitException($"No response to '{command}' arrived.");
        }

        internal async Task<JsonElement?> EventAsync(string name, int limit = 20)
        {
            for (var attempt = 0; attempt < limit; ++attempt)
            {
                var received = await ReadAsync();
                if (received.GetProperty("type").GetString() == "event" &&
                    received.GetProperty("event").GetString() == name)
                {
                    return received;
                }
            }
            return null;
        }

        // Every message is recorded as it passes, so a test can assert on the
        // program's output without racing the event it is waiting for.
        private async Task<JsonElement> ReadAsync()
        {
            using var timeout = HangBackstop.Start();
            var length = 0;
            while (true)
            {
                var line = await ReadLineAsync(timeout.Token);
                if (line is null)
                    throw new Xunit.Sdk.XunitException("The adapter's stream ended.");
                if (line.Length == 0)
                    break;
                var parts = line.Split(':', 2);
                if (parts.Length == 2 &&
                    parts[0].Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
                {
                    length = int.Parse(parts[1].Trim(), CultureInfo.InvariantCulture);
                }
            }

            var body = new byte[length];
            var read = 0;
            while (read < length)
            {
                var got = await output!.ReadAsync(body.AsMemory(read, length - read), timeout.Token);
                if (got == 0)
                    throw new Xunit.Sdk.XunitException("The adapter's stream ended mid-message.");
                read += got;
            }
            var document = JsonDocument.Parse(body);
            var element = document.RootElement.Clone();
            Messages.Add(element);
            if (element.TryGetProperty("event", out var name) &&
                name.GetString() == "output" &&
                element.TryGetProperty("body", out var eventBody) &&
                eventBody.TryGetProperty("output", out var text))
            {
                OutputEventText.Append(text.GetString());
            }
            return element;
        }

        private async Task<string?> ReadLineAsync(CancellationToken cancellationToken)
        {
            var line = new List<byte>();
            var one = new byte[1];
            while (true)
            {
                var got = await output!.ReadAsync(one.AsMemory(0, 1), cancellationToken);
                if (got == 0)
                    return line.Count == 0 ? null : Encoding.ASCII.GetString(line.ToArray());
                if (one[0] == (byte)'\n')
                {
                    HeadersUseCrLf &= line.Count > 0 && line[^1] == (byte)'\r' &&
                        (line.Count == 1 || line[^2] != (byte)'\r');
                    return Encoding.ASCII.GetString(line.ToArray()).TrimEnd('\r');
                }
                line.Add(one[0]);
            }
        }

        internal async Task StopAsync()
        {
            if (process is null)
                return;
            try
            {
                process.StandardInput.Close();
                if (pipe is not null) await pipe.DisposeAsync();
                using var timeout = HangBackstop.Start();
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (Exception)
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            finally
            {
                process.Dispose();
                process = null;
            }
        }

        public ValueTask DisposeAsync() => new(StopAsync());
        public void Dispose() => StopAsync().GetAwaiter().GetResult();
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        internal TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"caldril-debug-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        internal string Path { get; }

        public void Dispose()
        {
            for (var attempt = 0; attempt < 10; ++attempt)
            {
                try
                {
                    if (!Directory.Exists(Path))
                        return;
                    Directory.Delete(Path, recursive: true);
                    return;
                }
                catch (IOException)
                {
                    Thread.Sleep(50);
                }
                catch (UnauthorizedAccessException)
                {
                    Thread.Sleep(50);
                }
            }
        }
    }
}
