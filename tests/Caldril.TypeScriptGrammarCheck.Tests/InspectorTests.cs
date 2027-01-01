using System.Diagnostics;
using System.Text.Json.Nodes;
using RdpgParserInspector;
using Xunit;

namespace Caldril.TypeScriptGrammarCheck.Tests;

/// <summary>The TypeScript grammar through rdpg's inspector: the recorded tsc and TypeScript Go references, and the compiler's elaboration of inspected trees.</summary>
public sealed class InspectorTests
{
    private const string Harness = "src/csharp/tools/TypeScriptGrammarCheck";

    private static DirectoryInfo CompilerRoot()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Caldril.Compiler.slnx")))
            root = root.Parent;
        Assert.NotNull(root);
        return root;
    }

    // spec: RDPG-CONTRACT-015(2), RDPG-CONTRACT-015(3)
    [Fact]
    public void InspectionPreservesParsingAndDetectsReferenceDifferences()
    {
        var root = CompilerRoot();
        var reference = Path.Combine(root.FullName, Harness, "reference");
        if (!Directory.Exists(Path.Combine(reference, "node_modules/typescript")))
            Run("npm", ["ci", "--prefix", reference], root.FullName);
        Run("node", [Path.Combine(Harness, "verify.mjs")], root.FullName);
    }

    // The TypeScript grammar against recorded trees of the pinned TypeScript Go
    // parser: the controls agree fact for fact, deliberately wrong grammars are
    // caught, invalid input is rejected, malformed input ends and nesting is bounded.
    [Fact]
    public void TheGrammarAgreesWithTheRecordedReferenceAndWrongGrammarsAreCaught()
    {
        var root = CompilerRoot();
        // One build of the grammar for each wrong grammar it tries.
        Run("node", [Path.Combine(Harness, "differential/verify-differential.mjs")], root.FullName, minutes: 10);
    }

    [Theory]
    [InlineData("type T = 1 | number;", "UnionType")]
    [InlineData("type T = Array<1>;", "TypeReference")]
    public async Task ElaborationExportsBothLiteralAndNamedTypeChildren(string source, string kind)
    {
        var root = CompilerRoot();
        var grammar = File.ReadAllText(Path.Combine(root.FullName, "grammar/TypeScript.ebnf"))
            .Replace("\r\n", "\n", StringComparison.Ordinal);
        var directory = Path.Combine(Path.GetTempPath(), "rdpg-export-test-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            var input = Path.Combine(directory, "input.jsonl");
            var output = Path.Combine(directory, "output.jsonl");
            File.WriteAllLines(input, [
                new JsonObject { ["schema"] = "rdpg-inspector/v1", ["grammar"] = new JsonObject { ["source"] = grammar },
                    ["capabilities"] = new JsonObject() }.ToJsonString(),
                new JsonObject { ["path"] = "minimal.ts", ["parseStatus"] = "parsed", ["source"] = source }.ToJsonString()
            ]);
            var info = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
            info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "RdpgParserInspector.TypeScript.dll"));
            info.ArgumentList.Add(input);
            info.ArgumentList.Add(output);
            using var process = Process.Start(info)!;
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(30_000))
            {
                process.Kill(entireProcessTree: true);
                Assert.Fail("Elaboration exceeded thirty seconds");
            }
            Assert.Equal(0, process.ExitCode);
            await stdout;
            Assert.Contains("0 tree export failures", await stderr);
            var elaboration = JsonNode.Parse(File.ReadAllLines(output)[1])!["elaboration"]!;
            Assert.Equal("elaborated", elaboration["status"]!.GetValue<string>());
            Assert.Null(elaboration["crash"]);
            Assert.Empty(elaboration["diagnostics"]!.AsArray());
            var nodes = elaboration["nodes"]!.AsArray();
            Assert.Contains(nodes, node => node!["kind"]!.GetValue<string>() == kind);
            var ids = nodes.Select(node => node!["id"]!.GetValue<string>()).ToHashSet();
            Assert.DoesNotContain("0", ids);
            Assert.Equal(nodes.Count, ids.Count);
            Assert.Contains(elaboration["root"]!.GetValue<string>(), ids);
            foreach (var node in nodes)
                foreach (var child in node!["children"]!.AsArray())
                    Assert.Contains(child!.GetValue<string>(), ids);
            if (kind == "UnionType")
                Assert.Equal(2, nodes.Single(node => node!["kind"]!.GetValue<string>() == kind)!["children"]!.AsArray().Count);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static void Run(string command, string[] arguments, string root, int minutes = 2)
    {
        var info = new ProcessStartInfo(command) { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        info.Environment["RDPG_INSPECTOR_DLL"] = typeof(GrammarCompiler).Assembly.Location;
        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(minutes * 60_000))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail($"{command} exceeded {minutes} minutes");
        }
        Assert.True(process.ExitCode == 0, output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult());
    }
}
