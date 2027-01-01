using Caldril.Tools.Hil;
using Caldril.TypeScript.Frontend;
using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.Hil.Tests;

public sealed class VisualizationTests
{
    [Fact]
    public void BranchesAppearBeforeTheirOwnerAndInputsStayLocal()
    {
        const string source = """
            function choose(x: number) {
              if (x > 3) return x + 4;
              else return x - 1;
            }
            const y = choose(2);
            console.log(y);
            """;
        var recording = new HilRecording();
        var (program, compare) = HilCompiler.Described("sample", [new("sample.ts", source)], HilTests.Library.Value,
            recording: recording);
        compare();
        var steps = Visualization.Steps(recording.Emitted);
        Assert.Equal(program.Ops.Count(), steps.Length);
        var branch = Assert.Single(steps, step => step.Kind == "If");
        var owner = Array.IndexOf(steps, branch);
        Assert.Equal(["then", "else"], branch.Regions);
        var arms = steps.Take(owner).Where(step => step.Parent == owner).ToArray();
        Assert.Equal([0, 1], arms.Select(step => step.Region).Distinct());
        Assert.Equal("x > 3", Text(steps[Assert.Single(branch.Inputs)]));
        Assert.Contains(arms, step => Text(step) == "x + 4");
        Assert.Contains(arms, step => Text(step) == "x - 1");
        Assert.Equal(2, steps.Count(step => step.Result == "%1"));
        for (int i = 0; i < steps.Length; i++)
            foreach (int input in steps[i].Inputs)
            {
                Assert.True(input < i);
                Assert.Equal(steps[i].Function, steps[input].Function);
            }

        string Text(Visualization.Step step) => source[step.At.Start..step.At.End];
    }

    [Fact]
    public void ComparisonOnNamedArgumentKeepsBothShapesWithoutRuntime()
    {
        var data = Record("""
            function read(point: { readonly x: string | number }) { console.log(point.x); }
            const point = { x: 12 };
            read(point);
            """, "missing-runtime.rhil");
        var analysis = data.GetProperty("analysis");
        Assert.Contains("--runtime", analysis.GetProperty("status").GetString());
        var rows = analysis.GetProperty("rows").EnumerateArray().ToArray();
        Assert.All(rows, r => Assert.Empty(r.GetProperty("slots").EnumerateArray()));
        var row = Assert.Single(rows, r => r.GetProperty("checks").GetArrayLength() > 0);
        var check = Assert.Single(row.GetProperty("checks").EnumerateArray());
        Assert.Equal(3, check.GetProperty("at").GetProperty("line").GetInt32());
        Assert.Equal("Proven", check.GetProperty("status").GetString());
        var nodes = analysis.GetProperty("nodes");
        string MemberType(string side)
        {
            var edge = Assert.Single(nodes[check.GetProperty(side).GetInt32()].GetProperty("edges").EnumerateArray());
            return nodes[edge.GetProperty("to").GetInt32()].GetProperty("label").GetString()!;
        }
        Assert.Equal("Number", MemberType("source"));
        Assert.Equal("Union", MemberType("target"));
    }

    [Fact]
    public void AcceptedLayoutIncludesTheRecordFieldsAndArrayElement()
    {
        var runtime = Visualization.RuntimePath();
        Assert.SkipUnless(runtime != null, "Build Caldril.TypeScript.Runtime.rhil for the storage test.");
        var data = Record("""
            const sensor = { id: 42, label: "North" };
            const readings = [12, 18, 24];
            console.log(sensor.id, readings[0]);
            """, runtime);
        var analysis = data.GetProperty("analysis");
        Assert.Null(analysis.GetProperty("status").GetString());
        Assert.Empty(analysis.GetProperty("history").EnumerateArray());
        Assert.InRange(analysis.GetProperty("selected").GetInt32(), 1, analysis.GetProperty("passes").GetInt32());
        var nodes = analysis.GetProperty("nodes");
        var slots = analysis.GetProperty("rows").EnumerateArray()
            .SelectMany(r => r.GetProperty("slots").EnumerateArray()).ToArray();
        string[] Fields(string name)
        {
            var slot = slots.First(s => s.GetProperty("name").GetString() == name);
            return nodes[slot.GetProperty("node").GetInt32()].GetProperty("edges").EnumerateArray()
                .Select(edge => edge.GetProperty("label").GetString()!).ToArray();
        }
        Assert.Equal(["#0 id", "#1 label"], Fields("sensor"));
        Assert.Equal(["Element"], Fields("readings"));
    }

    [Fact]
    public void WideningAPromisedMapChangesTheValueSlotAndKeepsTheKey()
    {
        var runtime = Visualization.RuntimePath();
        Assert.SkipUnless(runtime != null, "Build Caldril.TypeScript.Runtime.rhil for the storage test.");
        var data = Record("""
            const counts = new Map<string, number>();
            counts.set("north", 12);
            const pending = Promise.resolve(counts);
            const wider: Promise<ReadonlyMap<string, number | string>> = pending;
            wider.then(result => console.log(result.get("north")));
            """, runtime);
        var analysis = data.GetProperty("analysis");
        var history = analysis.GetProperty("history");
        Assert.Equal(2, history.GetArrayLength());
        Assert.Equal(2, analysis.GetProperty("selected").GetInt32());
        Assert.Equal("Table values", Assert.Single(history[0].GetProperty("changes").EnumerateArray()).GetString());
        int conflict = Assert.Single(history[0].GetProperty("conflicts").EnumerateArray()).GetInt32();
        Assert.Equal(4, data.GetProperty("steps")[conflict].GetProperty("at").GetProperty("line").GetInt32());

        var nodes = analysis.GetProperty("nodes");
        string[] Arguments(System.Text.Json.JsonElement slots)
        {
            var slot = Assert.Single(slots.EnumerateArray());
            return nodes[slot.GetProperty("node").GetInt32()].GetProperty("edges").EnumerateArray()
                .Where(e => e.GetProperty("label").GetString()!.StartsWith("Argument ", StringComparison.Ordinal))
                .Select(e => nodes[e.GetProperty("to").GetInt32()].GetProperty("kind").GetString()!).ToArray();
        }
        Assert.Equal(["String", "Number"], Arguments(history[0].GetProperty("prior")[0]));
        Assert.Equal(["String", "Object"], Arguments(analysis.GetProperty("rows")[0].GetProperty("slots")));
    }

    // spec: CMP-HIL-005(3)
    [Fact]
    public void AChangedVariableIsCheckedOnlyWhereItsTypeMatters()
    {
        var runtime = Visualization.RuntimePath();
        Assert.SkipUnless(runtime != null, "Build Caldril.TypeScript.Runtime.rhil for the storage test.");
        var data = Record("""
            function read(point: { x: number | null }, change: () => void) {
              if (point.x === null) return 0;
              change();
              console.log(point.x);
              return point.x + 1;
            }
            const point: { x: number | null } = { x: 12 };
            read(point, () => { point.x = 3; });
            """, runtime);
        Assert.Equal(["Skipped"], Kinds(4));
        Assert.Contains("Checked", Kinds(5));
        Assert.Empty(Kinds(2));

        string[] Kinds(int line) => Checks(data, line).Select(c => c.GetProperty("kind").GetString()!)
            .Where(kind => kind != "Cast").Distinct().ToArray();
    }

    private static IEnumerable<System.Text.Json.JsonElement> Checks(System.Text.Json.JsonElement data, int line)
    {
        var rows = data.GetProperty("analysis").GetProperty("rows");
        return data.GetProperty("steps").EnumerateArray().Index()
            .Where(step => step.Item.GetProperty("at").GetProperty("line").GetInt32() == line)
            .SelectMany(step => rows[step.Index].GetProperty("runtime").EnumerateArray());
    }

    // An object file has no source text. Everything else is the same.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALinkedLibraryShowsTheCodeThatTheProgramReaches(bool project)
    {
        var runtime = Visualization.RuntimePath();
        Assert.SkipUnless(runtime != null, "Build Caldril.TypeScript.Runtime.rhil for the storage test.");
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            const string library = "export function twice(n: number): number { return n + n; }\nexport function unused(): number { return 1; }";
            string In(string name) => Path.Combine(dir.FullName, name);
            File.WriteAllText(In("math.ts"), library);
            File.WriteAllText(In("sums.rproj"), "module: sums\nlanguage: typescript\nfiles:\n  math.ts\n");
            File.WriteAllText(In("main.ts"), "import { twice } from \"sums/math.ts\";\nconsole.log(twice(21));");
            File.WriteAllText(In("app.rproj"), "module: app\nlanguage: typescript\nmain: main.ts\nfiles:\n  main.ts\nreferences:\n  sums.rhil\n");
            string[] references = [In("sums.rproj")];
            if (!project)
            {
                var made = TypeScriptCompiler.CompileHil(new("sums", [new("math.ts", library)], null, [])
                    { RuntimeLibrary = TypeScriptLibrary.Load(runtime) }, 4, HilTests.Library.Value, TestContext.Current.CancellationToken);
                File.WriteAllBytes(In("sums.rhil"), made.Library!.Bytes.ToArray());
                references = [];
            }
            Assert.Equal(0, Visualization.WriteLinked(In("app.rproj"), references, HilTests.Library.Value, In("trace.html"), runtime));
            var data = Data(File.ReadAllText(In("trace.html")));
            Assert.Null(data.GetProperty("analysis").GetProperty("status").GetString());
            var function = Assert.Single(data.GetProperty("functions").EnumerateArray(),
                f => f.GetProperty("library").GetString() == "sums");
            Assert.EndsWith("twice", function.GetProperty("name").GetString());
            var steps = data.GetProperty("steps");
            Assert.Contains("twice", steps[function.GetProperty("by").GetInt32()].GetProperty("instruction").GetString());
            var file = Assert.Single(data.GetProperty("files").EnumerateArray(), f => f.GetProperty("library").GetString() == "sums");
            Assert.Equal("sums/math.ts", file.GetProperty("path").GetString());
            Assert.Equal(project ? library : null, file.GetProperty("text").GetString());
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    // spec: VM-DIAG-001(1), VM-DIAG-011(1)
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(2000)]
    public void ObservingUsesTheEmittedModuleAndOnlyRunsWithABudget(int limit)
    {
        var runtime = Visualization.RuntimePath();
        var observer = Environment.GetEnvironmentVariable("RILL_OBSERVE");
        Assert.SkipUnless(runtime != null && observer != null && File.Exists(observer),
            "Build the runtime and set RILL_OBSERVE to the caldril-observe executable.");
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var input = Path.Combine(dir.FullName, "main.ts");
            File.WriteAllText(input, """
                const counts = new Map<string, number>();
                counts.set("north", 12);
                const pending = Promise.resolve(counts);
                const wider: Promise<ReadonlyMap<string, number | string>> = pending;
                await wider.then(result => console.log(result.get("north")));
                """);
            var output = Path.Combine(dir.FullName, "trace.html");
            Assert.Equal(0, Visualization.WriteLinked(input, [], HilTests.Library.Value, output, runtime,
                sources: new(dir.FullName, [], [input]), observation: new(observer, limit, null, limit > 3 ? 8 : 0)));
            var recording = Recording.Load(output);
            Assert.Empty(recording.Problems());
            Assert.Equal(limit == 3, recording.Limits() != null);
            var machine = Data(File.ReadAllText(output)).GetProperty("machine");
            Assert.True(machine.GetProperty("loaded").GetBoolean());
            var code = machine.GetProperty("functions").EnumerateArray().SelectMany(f => f.GetProperty("code").EnumerateArray()).ToArray();
            Assert.Contains(code, i => i.TryGetProperty("file", out var file) && file.GetString() == "main.ts");
            Assert.All(code, i => Assert.True(i.GetProperty("checked").GetBoolean()));
            if (limit == 0)
            {
                Assert.False(machine.TryGetProperty("events", out _));
                return;
            }
            var events = machine.GetProperty("events").EnumerateArray().ToArray();
            Assert.True(events[0].GetProperty("snapshot").GetBoolean());
            if (limit == 3)
            {
                Assert.Equal(limit, events.Length);
                Assert.Empty(machine.GetProperty("console").EnumerateArray());
                return;
            }
            Assert.True(events[64].GetProperty("snapshot").GetBoolean());
            Assert.Contains(events, e => e.GetProperty("fiber").GetInt32() != 0);
            Assert.Contains(events, e => e.GetProperty("gc").GetInt32() > 0);
            Assert.Equal("12\n", Assert.Single(machine.GetProperty("console").EnumerateArray()).GetProperty("text").GetString());
            Assert.Equal("Returned 0", machine.GetProperty("outcome").GetString());
        }
        finally { dir.Delete(true); }
    }

    private static System.Text.Json.JsonElement Record(string source, string runtime)
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(dir.FullName, "main.ts");
            File.WriteAllText(path, source);
            var output = Path.Combine(dir.FullName, "trace.html");
            Assert.Equal(0, Visualization.Write("main.ts", new(dir.FullName, [], [path]), HilTests.Library.Value, output, runtime));
            return Data(File.ReadAllText(output));
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    private static System.Text.Json.JsonElement Data(string page)
    {
        const string marker = "id=\"recording\">";
        int start = page.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
        using var data = System.Text.Json.JsonDocument.Parse(page[start..page.IndexOf("</script>", start, StringComparison.Ordinal)]);
        return data.RootElement.Clone();
    }

    [Fact]
    public void RecordingKeepsSourceAsDataAndExcludesUnrelatedFiles()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(dir.FullName, "main.ts");
            const string source = "const s = '</script><script>oops()</script>';\nconsole.log(s);";
            File.WriteAllText(path, source);
            File.WriteAllText(Path.Combine(dir.FullName, "other.ts"), "console.log('unrelated-file');");
            var output = Path.Combine(dir.FullName, "out", "trace.html");
            Assert.Equal(0, Visualization.Write("main.ts", new(dir.FullName, [], [path]), HilTests.Library.Value, output));
            var page = File.ReadAllText(output);
            Assert.DoesNotContain("</script><script>oops()", page);
            Assert.DoesNotContain("unrelated-file", page);
            Assert.Equal(source, Data(page).GetProperty("files")[0].GetProperty("text").GetString());
            Assert.Contains("function showGraph", page);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }
}
