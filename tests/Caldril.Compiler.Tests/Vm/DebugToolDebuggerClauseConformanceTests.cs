using Caldril.Compiler.Tests.Driver;
using System.Text.Json;

namespace Caldril.Compiler.Tests.Vm;

public sealed partial class DebugToolDebuggerTests
{
    // spec: VM-DIAG-012(4)
    [Fact]
    public async Task SeparateProtocolPipeLeavesProgramInputAndOutputOnStandardStreams()
    {
        using var directory = new TemporaryDirectory();
        var (module, _) = await PublishAsync(directory, "pipe-console", """
            fn main() -> i32 {
              @print_string("waiting-for-line\n");
              let line = @service_request(@grant_lookup(1), 4, new array<u8>(0), 0);
              let bytes = @result_get<array<u8> >(line);
              @print_i32(bytes[4] as i32);
              return 0;
            }
            """);
        var client = new AdapterClient(module) { PipeName = "caldril-conformance-" + Guid.NewGuid().ToString("N") };
        await client.StartAsync();
        try
        {
            await client.RequestAsync("initialize", new { adapterID = "caldril" });
            Assert.NotNull(await client.EventAsync("initialized"));
            await client.RequestAsync("launch", new { program = module });
            await client.SendProgramInputAsync("Z");
            await client.RequestAsync("configurationDone");
            Assert.NotNull(await client.EventAsync("terminated"));
            await client.RequestAsync("disconnect");
        }
        finally { await client.StopAsync(); }
        Assert.Contains("90", await client.ProgramStandardOutput!, StringComparison.Ordinal);
        Assert.DoesNotContain("90", client.OutputEvents, StringComparison.Ordinal);
        var prompt = await RunPromptWithProgramLineAsync(module);
        Assert.True(prompt.ExitCode == 0, prompt.StandardOutput + prompt.StandardError);
        Assert.Contains("90", prompt.StandardOutput, StringComparison.Ordinal);
    }

    // spec: VM-DIAG-012(1), VM-DIAG-012(5), VM-DIAG-012(6)
    [Fact]
    public async Task BothFrontendsStepOverTheSameCallAndAdapterPreservesFrameBytesAndResponseOrder()
    {
        using var directory = new TemporaryDirectory();
        var (module, source) = await PublishAsync(directory, "equivalent", Program);
        var prompt = await RunPromptAsync(module, "break equivalent.rill:10\nrun\nnext\nprint total\ninfo stop\nquit\n");
        Assert.Contains("total: i32 1", prompt.StandardOutput, StringComparison.Ordinal);
        var client = new AdapterClient(module) { ExerciseHeaderFraming = true };
        await client.StartAsync();
        try
        {
            await StopAtAsync(client, module, source, 10);
            client.Messages.Clear();
            Assert.True((await client.RequestAsync("next", new { threadId = 1 })).GetProperty("success").GetBoolean());
            Assert.NotNull(await client.EventAsync("stopped"));
            Assert.Equal("response", client.Messages[0].GetProperty("type").GetString());
            Assert.Equal("next", client.Messages[0].GetProperty("command").GetString());
            var frame = await TopFrameAsync(client);
            Assert.Equal(11, frame.GetProperty("line").GetInt32());
            var total = await client.RequestAsync("evaluate", new { expression = "total", frameId = frame.GetProperty("id").GetInt32() });
            Assert.Equal("1", total.GetProperty("body").GetProperty("result").GetString());
            await client.RequestAsync("pause");
            Assert.NotNull(await client.EventAsync("stopped"));
            Assert.Equal(frame.GetProperty("line").GetInt32(), (await TopFrameAsync(client)).GetProperty("line").GetInt32());
            Assert.True(client.HeadersUseCrLf);
        }
        finally { await client.StopAsync(); }
    }

    // spec: VM-DIAG-012(8), VM-DIAG-012(11), VM-DIAG-013(1), VM-DIAG-013(7)
    [Fact]
    public async Task AdapterExpandsNestedArraysObjectsAndRecords()
    {
        using var directory = new TemporaryDirectory();
        var (module, source) = await PublishAsync(directory, "expand", AggregateProgram);
        var client = new AdapterClient(module);
        await client.StartAsync();
        try
        {
            await StopAtAsync(client, module, source, AggregateStopLine);
            var stoppedFrame = await TopFrameAsync(client);
            foreach (var expression in new[] { "box.values[1]", "item.first", "matrix[0].values[1]" })
            {
                var evaluated = await client.RequestAsync("evaluate", new { expression, frameId = 1 });
                Assert.True(evaluated.GetProperty("success").GetBoolean(), evaluated.ToString());
                Assert.Equal("22", evaluated.GetProperty("body").GetProperty("result").GetString());
            }
            foreach (var expression in new[] { "box.noSuchField", "matrix[0].values[99]", "item.noSuchField" })
                Assert.False((await client.RequestAsync("evaluate", new { expression, frameId = 1 })).GetProperty("success").GetBoolean());
            foreach (var expression in new[] { "box", "item", "matrix" })
            {
                var value = await client.RequestAsync("evaluate", new { expression, frameId = 1 });
                var reference = value.GetProperty("body").GetProperty("variablesReference").GetInt32();
                Assert.True(reference > 0);
                var children = await client.RequestAsync("variables", new { variablesReference = reference });
                Assert.NotEmpty(children.GetProperty("body").GetProperty("variables").EnumerateArray());
            }
            var afterInspection = await TopFrameAsync(client);
            Assert.Equal(stoppedFrame.GetProperty("instructionPointerReference").GetString(),
                afterInspection.GetProperty("instructionPointerReference").GetString());
            var unchanged = await client.RequestAsync("evaluate", new { expression = "box.values[1]", frameId = 1 });
            Assert.Equal("22", unchanged.GetProperty("body").GetProperty("result").GetString());
        }
        finally { await client.StopAsync(); }
    }

    // spec: VM-DIAG-012(9), VM-DIAG-012(12)
    [Theory]
    [InlineData("text")]
    [InlineData("values")]
    public async Task ShortenedPreviewsReportOmissionAndClipboardReturnsAllContent(string expression)
    {
        using var directory = new TemporaryDirectory();
        var (module, source) = await PublishAsync(directory, "preview", AggregateProgram);
        var client = new AdapterClient(module);
        await client.StartAsync();
        try
        {
            await StopAtAsync(client, module, source, AggregateStopLine);
            var value = await client.RequestAsync("evaluate", new { expression, frameId = 1 });
            var preview = value.GetProperty("body").GetProperty("result").GetString()!;
            Assert.DoesNotContain('\n', preview);
            Assert.Contains("…", preview, StringComparison.Ordinal);
            var copied = await client.RequestAsync("evaluate", new { expression, frameId = 1, context = "clipboard" });
            var full = copied.GetProperty("body").GetProperty("result").GetString()!;
            if (expression == "text")
            {
                Assert.StartsWith("\"opening", preview, StringComparison.Ordinal);
                Assert.Contains("220", preview, StringComparison.Ordinal);
                Assert.Equal(LongDebugText, full);
            }
            else
            {
                Assert.Contains("11", preview, StringComparison.Ordinal);
                Assert.Contains("6", preview, StringComparison.Ordinal); // Ten parts minus the four shown.
                Assert.DoesNotContain("…", full, StringComparison.Ordinal);
                foreach (var number in Enumerable.Range(1, 10).Select(n => (n * 11).ToString(System.Globalization.CultureInfo.InvariantCulture)))
                    Assert.Contains(number, full, StringComparison.Ordinal);
            }
        }
        finally { await client.StopAsync(); }
    }

    // spec: VM-DIAG-012(12)
    [Fact]
    public async Task CopyingAnAggregateIncludesPartsOmittedFromItsCollapsedPreview()
    {
        using var directory = new TemporaryDirectory();
        var (module, source) = await PublishAsync(directory, "copy-array", AggregateProgram);
        var client = new AdapterClient(module);
        await client.StartAsync();
        try
        {
            await StopAtAsync(client, module, source, AggregateStopLine);
            var copied = await client.RequestAsync("evaluate", new { expression = "values", frameId = 1, context = "clipboard" });
            Assert.True(copied.GetProperty("success").GetBoolean());
            var full = copied.GetProperty("body").GetProperty("result").GetString()!;
            Assert.DoesNotContain("…", full, StringComparison.Ordinal);
            Assert.Contains("110", full, StringComparison.Ordinal);
            Assert.Contains("55", full, StringComparison.Ordinal);
        }
        finally { await client.StopAsync(); }
    }

    // spec: VM-DIAG-012(10)
    [Fact]
    public async Task AdvancingInvalidatesReferencesEvenAfterANewValueReusesTheReferenceTable()
    {
        using var directory = new TemporaryDirectory();
        var (module, source) = await PublishAsync(directory, "stale", AggregateProgram);
        var client = new AdapterClient(module);
        await client.StartAsync();
        try
        {
            await StopAtAsync(client, module, source, AggregateStopLine);
            var old = await client.RequestAsync("evaluate", new { expression = "values", frameId = 1 });
            var reference = old.GetProperty("body").GetProperty("variablesReference").GetInt32();
            await client.RequestAsync("next", new { threadId = 1 });
            Assert.NotNull(await client.EventAsync("stopped"));
            Assert.False((await client.RequestAsync("variables", new { variablesReference = reference })).GetProperty("success").GetBoolean());
            await client.RequestAsync("evaluate", new { expression = "box", frameId = 1 });
            Assert.False((await client.RequestAsync("variables", new { variablesReference = reference })).GetProperty("success").GetBoolean());
        }
        finally { await client.StopAsync(); }
    }

    private static readonly string LongDebugText = "opening" + new string('x', 213);
    // The saved modules leave `pair` unwritten: a struct is no longer a value the VM holds.
    private static string AggregateProgram => """
        class Box { mut values: array<i32>; constructor(values: array<i32>) { this.values = values; } }
        struct Pair(first: i32, second: i32);
        record Record(first: i32, second: i32);
        fn main() -> i32 {
          let values = [11,22,33,44,55,66,77,88,99,110];
          let box = new Box(values);
          let pair = Pair(22, 33);
          let item = new Record(22, 33);
          let matrix = new array<Box>(1); matrix[0] = box;
          let text = "TEXT";
          @print_i32(0);
          @print_i32(1);
          return 0;
        }
        """.Replace("TEXT", LongDebugText, StringComparison.Ordinal);
    private const int AggregateStopLine = 11;

    private static async Task StopAtAsync(AdapterClient client, string module, string source, int line)
    {
        Assert.True((await client.RequestAsync("initialize", new { adapterID = "caldril" })).GetProperty("success").GetBoolean());
        Assert.NotNull(await client.EventAsync("initialized"));
        Assert.True((await client.RequestAsync("launch", new { program = module })).GetProperty("success").GetBoolean());
        var placed = await client.RequestAsync("setBreakpoints", new { source = new { path = source }, breakpoints = new[] { new { line } } });
        Assert.True(placed.GetProperty("body").GetProperty("breakpoints")[0].GetProperty("verified").GetBoolean());
        Assert.True((await client.RequestAsync("configurationDone")).GetProperty("success").GetBoolean());
        Assert.NotNull(await client.EventAsync("stopped"));
    }

    private static async Task<JsonElement> TopFrameAsync(AdapterClient client) =>
        (await client.RequestAsync("stackTrace", new { threadId = 1 })).GetProperty("body").GetProperty("stackFrames")[0];

    private static async Task<VmProgram.ToolRun> RunPromptWithProgramLineAsync(string module)
    {
        using var process = System.Diagnostics.Process.Start(DebugToolStartInfo(module, adapter: false))
            ?? throw new InvalidOperationException("Could not start prompt fixture.");
        using var timeout = HangBackstop.Start();
        var error = process.StandardError.ReadToEndAsync(timeout.Token);
        var output = new System.Text.StringBuilder();
        try
        {
            await process.StandardInput.WriteLineAsync("run");
            await process.StandardInput.FlushAsync();
            while (true)
            {
                var line = await process.StandardOutput.ReadLineAsync(timeout.Token);
                Assert.NotNull(line);
                output.AppendLine(line);
                if (line.Contains("waiting-for-line", StringComparison.Ordinal)) break;
            }
            await process.StandardInput.WriteLineAsync("Z");
            await process.StandardInput.FlushAsync();
            process.StandardInput.Close();
            output.Append(await process.StandardOutput.ReadToEndAsync(timeout.Token));
            await process.WaitForExitAsync(timeout.Token);
            return new VmProgram.ToolRun(process.ExitCode, output.ToString(), await error);
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
    }
}
