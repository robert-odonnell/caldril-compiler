using System.Text.Json;
using Caldril.Tools.Hil;

namespace Caldril.Hil.Tests;

// The recordings here are written by hand, in the form of caldril-observe.
public sealed class RecordingTests
{
    private const string Start = """
        {"n":1,"module":0,"fn":0,"pc":0,"fiber":0,"depth":1,"snapshot":true,"before":{"frame 1":"main","r0":"I32 · 0"},"alloc":0,"gc":0,"after":{"r0":"I32 · 1"},"afterDepth":1,"result":"Stepped"}
        """;
    private const string Call = """
        {"n":2,"module":0,"fn":0,"pc":2,"fiber":0,"depth":1,"before":{},"alloc":0,"gc":0,"after":{"frame 2":"f","r0":"Ref · null"},"afterDepth":2,"result":"Stepped"}
        """;
    private const string Make = """
        {"n":3,"module":0,"fn":1,"pc":0,"fiber":0,"depth":2,"before":{},"alloc":1,"gc":0,"after":{"r0":"Ref · @1 P · type 3","@1":"P { x = 1 }"},"afterDepth":2,"result":"Stepped"}
        """;
    private const string Back = """
        {"n":4,"module":0,"fn":1,"pc":2,"fiber":0,"depth":2,"before":{},"alloc":0,"gc":0,"after":{"frame 2":null,"r0":"I32 · 1","@1":null},"afterDepth":1,"result":"Stepped"}
        """;
    private const string End = """
        {"n":5,"module":0,"fn":0,"pc":4,"fiber":0,"depth":1,"before":{},"alloc":0,"gc":0,"after":{"frame 1":null,"r0":null},"afterDepth":0,"result":"Finished"}
        """;

    // spec: VM-DIAG-001(1)
    [Fact]
    public void ARightRecordingHasNoProblems() => Assert.Empty(Recorded().Problems());

    [Theory]
    [InlineData("\"pc\":2,\"fiber\":0,\"depth\":1", "\"pc\":4,\"fiber\":0,\"depth\":1", "it does not follow main LOAD at 0")]
    [InlineData("\"n\":4,\"module\":0,\"fn\":1,\"pc\":2", "\"n\":4,\"module\":0,\"fn\":1,\"pc\":3", "the module has no such instruction")]
    [InlineData("\"n\":4", "\"n\":3", "it is out of order")]
    [InlineData("\"n\":5,\"module\":0,\"fn\":0,\"pc\":4", "\"n\":5,\"module\":0,\"fn\":0,\"pc\":0", "it does not follow main CALL at 2")]
    [InlineData("\"fn\":1,\"pc\":0", "\"fn\":1,\"pc\":2", "a function starts in the middle")]
    [InlineData("\"depth\":2,\"before\":{},\"alloc\":1", "\"depth\":2,\"before\":{\"r0\":\"I32 · 4\"},\"alloc\":1", "r0 is declared Ref and holds I32 · 4")]
    [InlineData("\"after\":{\"r0\":\"I32 · 1\"}", "\"after\":{\"r0\":\"I32 · 0\"}", "the change of r0 does not follow")]
    [InlineData("\"afterDepth\":2,\"result\":\"Stepped\"}\n", "\"afterDepth\":1,\"result\":\"Stepped\"}\n", "deep and is")]
    [InlineData("\"checked\":true", "\"checked\":false", "the verifier did not reach it")]
    [InlineData("\"name\":\"f\"", "\"name\":\"f\",\"error\":\"bad move\"", "f does not verify: bad move")]
    public void AProblemIsReported(string right, string wrong, string message) =>
        Assert.Contains(Recorded(change: text => text.Replace(right, wrong, StringComparison.Ordinal)).Problems(),
            problem => problem.Contains(message, StringComparison.Ordinal));

    [Fact]
    public void ARecordingThatStopsEarlySaysSo()
    {
        Assert.Null(Recorded().Limits());
        Assert.Contains("stops after 5 instructions", Recorded(outcome: "Instruction limit reached").Limits(), StringComparison.Ordinal);
        // It can match without being a pass.
        var result = Comparison.Exact(Recorded(), Recorded(outcome: "Instruction limit reached"), false);
        Assert.Empty(result.Differences);
        Assert.NotNull(result.Limits);
    }

    [Theory]
    [InlineData(false, null, 0, "PASS")]
    [InlineData(true, null, 1, "FAIL")]
    [InlineData(true, "It stops", 1, "FAIL")]
    [InlineData(false, "It stops", 3, "INCOMPLETE: no problems in the first 5 instructions. It stops.")]
    public void AnIncompleteRecordingIsNeitherAPassNorAFailure(bool found, string? limits, int expected, string text)
    {
        Assert.Equal(text, AuditReport.Verdict(found, "problems", 5, limits, out var code));
        Assert.Equal(expected, code);
    }

    [Fact]
    public void CollectionsAreADifferenceUnlessTheyAreLeftOut()
    {
        var often = Recorded(change: text => text.Replace("\"alloc\":1,\"gc\":0", "\"alloc\":1,\"gc\":1", StringComparison.Ordinal));
        Assert.Contains("collect differently", Assert.Single(Comparison.Exact(Recorded(), often, false).Differences).What, StringComparison.Ordinal);
        var (compared, allocations, excluded, differences, limits) = Comparison.Exact(Recorded(), often, true);
        Assert.Equal((5, 1, 1, 0, null), (compared, allocations, excluded, differences.Count, limits));
    }

    // Two runs can number the same reference differently. Two references are not one.
    [Theory]
    [InlineData("@1", "@7", 0)]
    [InlineData("x = 1", "x = 2", 1)]
    [InlineData("I32 · 1\"}", "I32 · 2\"}", 1)]
    [InlineData("P · type 3", "Q · type 3", 1)]
    public void ValuesAreCompared(string left, string right, int expected) =>
        Assert.Equal(expected, Comparison.Exact(Recorded(), Recorded(change: text => text.Replace(left, right, StringComparison.Ordinal)), true).Differences.Count);

    [Theory]
    [InlineData("a\\nb\\n", "Returned 0", "a\\nb\\n", "Returned 0", null)]
    [InlineData("a\\nb\\n", "Returned 0", "a\\nc\\n", "Returned 0", "Line 2 of the output differs")]
    [InlineData("a\\n", "Returned 0", "a\\n", "Trap NullDeref", "The outcomes differ")]
    [InlineData("a\\nb\\n", "Returned 0", "a\\n", "Returned 0", "Line 2 of the output differs")]
    // One that stopped early is held only to what it has.
    [InlineData("a\\nb\\n", "Returned 0", "a\\n", "Instruction limit reached", null)]
    [InlineData("a\\n", "Returned 0", "a\\nb\\n", "Instruction limit reached", "Line 2 of the output differs")]
    public void BehaviourIsTheOutputAndTheOutcome(string left, string leftOutcome, string right, string rightOutcome, string? expected)
    {
        var result = Comparison.Behaviour(Recorded(left, leftOutcome), Recorded(right, rightOutcome), false);
        Assert.Equal(expected, result.Differences.SingleOrDefault()?.What);
        Assert.Equal(rightOutcome.EndsWith("reached", StringComparison.Ordinal), result.Limits != null);
    }

    // spec: CMP-HIL-005(3,4)
    [Fact]
    public void AWrittenRecordingIsReadWithItsChecks()
    {
        var one = Written("const m = new Map([[\"a\", 1]]); console.log(m.get(\"a\")!);");
        Assert.Empty(one.Uses!);
        Assert.NotEmpty(one.Checks!);
        Assert.All(one.Checks!, check => Assert.True(check.Line > 0));
        Assert.Empty(Comparison.Behaviour(one, one, false).Differences);
        var other = Written("console.log(0);");
        var differences = Comparison.Behaviour(one, other, false).Differences;
        Assert.Contains(differences, found => found.What == "A check went");
        Assert.Empty(Comparison.Behaviour(one, other, true).Differences);
        Assert.Throws<InvalidDataException>(() => Comparison.Exact(one, one, false));
    }

    [Fact]
    public void ABatchReportsOnlyWhatIsNew()
    {
        var runtime = Visualization.RuntimePath();
        Assert.SkipUnless(runtime != null, "Build the runtime.");
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "a.ts"), "console.log(1);");
            File.WriteAllText(Path.Combine(dir.FullName, "b.ts"), "const n: number = \"a\";");
            string known = Path.Combine(dir.FullName, "known.json"), now = Path.Combine(dir.FullName, "now.json");
            int Batch(string? json, string? against) =>
                AuditReport.Batch([dir.FullName], new([], HilTests.Library.Value, runtime, 4, null), 2, json, against);
            Assert.Equal(0, Batch(known, null));
            Assert.Equal(0, Batch(null, known));
            var entries = JsonSerializer.Deserialize<AuditReport.Entry[]>(File.ReadAllText(known), JsonSerializerOptions.Web)!;
            Assert.Equal(["a.ts", "b.ts"], entries.Select(entry => entry.Program));
            Assert.NotNull(entries[1].Refused);
            File.WriteAllText(now, JsonSerializer.Serialize(entries.Select(entry => entry with { Refused = null }), JsonSerializerOptions.Web));
            Assert.Equal(1, Batch(null, now));
        }
        finally { dir.Delete(true); }
    }

    // A register that passes arguments is declared a handle. The type id or the
    // length that it passes on is not the object of the same number.
    // spec: VM-DIAG-001(1)
    [Fact]
    public void AnArgumentRegisterShowsWhatItPasses()
    {
        var (runtime, observer) = (Visualization.RuntimePath(), Environment.GetEnvironmentVariable("RILL_OBSERVE"));
        Assert.SkipUnless(runtime != null && observer != null && File.Exists(observer),
            "Build the runtime and set RILL_OBSERVE to the caldril-observe executable.");
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var input = Path.Combine(dir.FullName, "main.ts");
            File.WriteAllText(input, "for (const text of [\"one\", \"two\"]) console.log(text + text.length);");
            var made = Visualization.Examine(input, [], HilTests.Library.Value, runtime, 4, new(dir.FullName, [], [input]),
                [new(observer, 20000, null), new(observer, 20000, null, 2)]);
            Assert.Null(made.Refused);
            var (seldom, often) = (made.Runs[0], made.Runs[1]);
            Assert.Empty(seldom.Problems());
            Assert.Equal("one3\ntwo3\n", seldom.Execution!.Output);
            Assert.Contains(seldom.Execution.Events, at => seldom.Instructed(at)?.Op == "MOV" &&
                at.After.Values.Any(value => value?.StartsWith("handle · ", StringComparison.Ordinal) == true && int.TryParse(value.AsSpan(9), out _)));
            Assert.Empty(Comparison.Exact(seldom, often, true).Differences);
        }
        finally { dir.Delete(true); }
    }

    private static Recording Written(string source)
    {
        var runtime = Visualization.RuntimePath();
        Assert.SkipUnless(runtime != null, "Build the runtime.");
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            string input = Path.Combine(dir.FullName, "main.ts"), output = Path.Combine(dir.FullName, "main.html");
            File.WriteAllText(input, source);
            Assert.Equal(0, Visualization.WriteLinked(input, [], HilTests.Library.Value, output, runtime, level: 3, sources: new(dir.FullName, [], [input])));
            return Recording.Load(output);
        }
        finally { dir.Delete(true); }
    }

    private static Recording Recorded(string output = "", string outcome = "Returned 0", Func<string, string>? change = null)
    {
        const string rows = "\"handlers\":[],\"code\":[{\"pc\":0,\"op\":\"LOAD\",\"checked\":true},{\"pc\":2,\"op\":\"CALL\",\"checked\":true},{\"pc\":4,\"op\":\"RET\",\"checked\":true}]}";
        var text = "{\"loaded\":true,\"functions\":[{\"module\":0,\"id\":0,\"name\":\"main\",\"regs\":[\"I32\"],\"locals\":[]," + rows +
            ",{\"module\":0,\"id\":1,\"name\":\"f\",\"regs\":[\"Ref\"],\"locals\":[]," + rows + "],\"events\":[" +
            string.Join("\n,", Start, Call, Make, Back, End) + "],\"console\":[{\"n\":5,\"text\":\"" + output + "\"}],\"outcome\":\"" + outcome +
            "\",\"count\":5,\"filter\":\"\",\"clipped\":false}";
        using var data = JsonDocument.Parse(change?.Invoke(text) ?? text);
        return Recording.Read("main.json", data.RootElement);
    }
}
