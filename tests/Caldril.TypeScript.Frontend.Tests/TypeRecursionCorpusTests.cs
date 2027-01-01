using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Caldril.Compiler.Driver;
using Caldril.Tools.CompileTool;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests;

[Trait("Tier", "Weekly")]
public sealed partial class TypeRecursionCorpusTests(ITestOutputHelper output)
{
    private static readonly JsonSerializerOptions DiagnosticJson = new() { PropertyNameCaseInsensitive = true };

    // Every recursion and expansion case of the pinned upstream tree ends within its wall
    // limit with a module or a diagnostic. spec: CMP-DRIVER-008(3–4)
    // Each upstream source is passed to caldril-compile as one physical file, as in the
    // original reproductions. Upstream harness directives are source comments.
    [GeneratedRegex("infinit|recursiv|deep|expand|excessiv|circular|selfreferen", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RecursionCase();

    private static readonly string[] AdditionalCases =
    [
        "compiler/crossProductUnionIntersectionRepeatedPropDeclarationsNoOOM1.ts",
        "compiler/declarationEmitOversizedCachedType.ts",
        "compiler/inferenceOuterResultNotIncorrectlyInstantiatedWithInnerResult.ts",
        "compiler/templateLiteralTypeExcessiveLength.ts",
        "compiler/unionSubtypeReductionErrors.ts",
    ];

    private static readonly Lazy<Task<string>> WorkingDirectory = new(async () =>
    {
        var root = TestDirectories.Shared("type-recursion-corpus");
        var std = Directory.CreateDirectory(Path.Combine(root, "std")).FullName;
        var runtime = (await Toolchain.RuntimeLibraryBuild.Value).Path;
        File.Copy(runtime, Path.Combine(std, Path.GetFileName(runtime)));
        return root;
    });

    public static IEnumerable<TheoryDataRow<string>> Cases()
    {
        if (!UpstreamCorpus.IsAvailable)
        {
            yield return new TheoryDataRow<string>("") { Skip = UpstreamCorpus.MissingMessage };
            yield break;
        }
        var paths = Directory.EnumerateFiles(UpstreamCorpus.CasesPath, "*", SearchOption.AllDirectories)
            .Where(path => RecursionCase().IsMatch(Path.GetFileName(path)))
            .Select(path => Path.GetRelativePath(UpstreamCorpus.CasesPath, path).Replace('\\', '/'));
        foreach (var path in paths.Union(AdditionalCases, StringComparer.Ordinal).Order(StringComparer.Ordinal))
            yield return new TheoryDataRow<string>(path);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task CompilesOrReportsDiagnostics(string relativePath)
    {
        // The cross product approaches the allocation limit. Recursive collections
        // require both TypeScript and profile comparisons of generic signatures.
        // Allow for other test classes compiling concurrently in both cases.
        var collections = relativePath == "compiler/complexRecursiveCollections.ts";
        var limit = TimeSpan.FromSeconds(collections ||
            relativePath == "compiler/crossProductUnionIntersectionRepeatedPropDeclarationsNoOOM1.ts" ? 25 : 10);
        var root = await WorkingDirectory.Value;
        using var directory = TestDirectories.Create("type-recursion");
        var source = Path.Combine(UpstreamCorpus.CasesPath, relativePath);
        if (Path.GetExtension(source) == ".tsx")
        {
            var copy = Path.Combine(directory.FullName, Path.GetFileNameWithoutExtension(source) + ".ts");
            File.Copy(source, copy);
            source = copy;
        }
        var diagnosticsFile = Path.Combine(directory.FullName, "diagnostics.json");
        var module = Path.Combine(directory.FullName, "program.rmod");
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in new[]
        {
            typeof(CompileToolApplication).Assembly.Location, "compile", "--lang", "typescript",
            source, "-o", module, "--diagnostics-out", diagnosticsFile,
        })
            start.ArgumentList.Add(argument);
        if (collections)
        {
            // The final invalid augmentation follows over 300 profile errors.
            start.ArgumentList.Add("--error-limit");
            start.ArgumentList.Add("500");
        }

        var time = Stopwatch.StartNew();
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(limit);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            Assert.Fail($"{relativePath} exceeded {limit.TotalSeconds} seconds.\n{await stderr}");
        }

        var transcript = (await stdout) + (await stderr);
        Assert.True(process.ExitCode is 0 or 1, $"{relativePath} exited with {process.ExitCode}.\n{transcript}");
        Assert.True(File.Exists(diagnosticsFile), transcript);
        await using var json = File.OpenRead(diagnosticsFile);
        var diagnostics = await JsonSerializer.DeserializeAsync<PartDiagnostic[]>(json, DiagnosticJson) ?? [];
        Assert.DoesNotContain(diagnostics, diagnostic =>
            diagnostic.Message.Contains("internal error", StringComparison.OrdinalIgnoreCase) ||
            diagnostic.Message.Contains("internal compiler error", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("internal compiler error", transcript, StringComparison.OrdinalIgnoreCase);
        if (process.ExitCode == 0)
            Assert.True(File.Exists(module));
        else
            Assert.Contains(diagnostics, diagnostic => diagnostic.Severity == "error");
        if (relativePath == "compiler/declarationEmitOversizedCachedType.ts")
            Assert.Contains(diagnostics, diagnostic => diagnostic.Path == source && diagnostic.Start > 0 &&
                diagnostic.Message.Contains("Expanded type size exceeds", StringComparison.Ordinal));
        if (relativePath == "compiler/templateLiteralTypeExcessiveLength.ts")
            Assert.Contains(diagnostics, diagnostic => diagnostic.ExternalCode == "TS2589");
        if (collections)
        {
            Assert.Equal(1, process.ExitCode);
            Assert.False(File.Exists(module));
            // All nine pin errors in source order under moduleDetection force.
            Assert.Equal(["TS2344", "TS2320", "TS2320", "TS2320", "TS2430", "TS2430", "TS2430", "TS2430", "TS2664"],
                diagnostics.Select(diagnostic => diagnostic.ExternalCode).OfType<string>());
        }
        output.WriteLine($"{relativePath}\t{time.Elapsed.TotalSeconds:F3}s\t{(process.ExitCode == 0 ? "compiled" : "diagnostics")}");
    }
}
