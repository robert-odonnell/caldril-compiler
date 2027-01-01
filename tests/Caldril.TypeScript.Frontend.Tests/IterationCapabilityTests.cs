using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class IterationCapabilityTests
{
    // CMP-SOURCE-006. These operations used to be diagnosed while generating
    // a function body. Even inspection must report independent occurrences.
    [Fact]
    public async Task InspectionChecksAllRuntimeRequirementsWithoutAnImage()
    {
        const string source = """
            const values = [1];
            values.length++;
            class User {}
            const users = new Array<User>(3);
            """;

        var result = await InspectAsync(source);
        Assert.Null(result.Image);
        Assert.Equal(["values.length++", "new Array<User>(3)"],
            result.Diagnostics.Items.Select(d => source[d.Span.Start..d.Span.End]));
        Assert.All(result.Diagnostics.Items, d =>
        {
            Assert.Equal(DiagnosticRefusal.OutOfProfile, d.Refusal);
            Assert.StartsWith("An array operation that can leave a hole is not in Caldril at level 4.", d.Message);
        });
    }

    // The library's types refuse these: a second refusal would only repeat TypeScript's.
    [Theory]
    [InlineData("const a = new Array<number>(1, 'bad');", "TS2345")]
    [InlineData("const a = new Array<number>(\"a\");", "TS2769")]
    [InlineData("function f(n: number | undefined): void { const a = new Array<number>(n); }", "TS2769")]
    [InlineData("function* g(): Generator<number, void, number> { yield 1; } g().next(1, 2);", "TS2345")]
    [InlineData("const d: Record<string, number> = {}; for (const x of d) console.log(1);", "TS2488")]
    [InlineData("const d: Record<string, number> = {}; const s = new Set<number>(d);", "TS2769")]
    public async Task AnArgumentTheLibraryDoesNotTakeIsRefusedOnce(string source, string code)
    {
        var item = Assert.Single((await InspectAsync(source)).Diagnostics.Items, static item => item.IsError);
        Assert.Equal((code, DiagnosticRefusal.None), (item.ExternalCode, item.Refusal));
    }

    [Fact]
    public async Task AnOptionalMapTakesACallbackWithoutAResult()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function f(a?: number[]): void {
                const none = a?.map(x => { console.log(x); });
                const more = a?.map(x => x + 1);
                console.log(none === undefined ? -1 : none.length, more?.join() ?? "none");
            }
            f([1, 2]); f();
            const plain = [3].map(x => { console.log(x); });
            console.log(plain.length);
            """);
        Assert.Equal("1\n2\n2 2,3\n-1 none\n3\n1\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("function render<T>(xs: T[]) { return xs.flat(); }")]
    [InlineData("function* g() { yield 1; } g().throw(3);")]
    [InlineData("function* g(): Generator<Record<string, number> | Record<string, boolean> | number, void, unknown> {}")]
    [InlineData("function send(g: Generator<number, void, Record<string, number> | Record<string, boolean> | number>) {}")]
    public async Task GenericAndGeneratorSignaturesCompile(string source)
    {
        var inspection = await InspectAsync(source);
        Assert.Null(inspection.Image);
        Assert.Empty(inspection.Diagnostics.Items);
        var compiled = await Toolchain.CompileAsync(source);
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
    }

    [Theory]
    [InlineData("new ArrayBuffer(1).transfer();", "ArrayBuffer.transfer")]
    [InlineData("new Uint8Array(1).toLocaleString();", "Uint8Array.toLocaleString")]
    public async Task CompilationReportsUnavailableRepresentations(string source, string message)
    {
        var inspection = await InspectAsync(source);
        Assert.Null(inspection.Image);
        Assert.Empty(inspection.Diagnostics.Items);
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.NotBuiltYet, error.Refusal);
        Assert.StartsWith($"Caldril cannot yet compile {message}.", error.Message);
    }

    [Fact]
    public async Task InspectionRejectsAnUntestableAssertion()
    {
        var result = await InspectAsync("interface Read { read(): number } const r = { } as Read;");
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.StartsWith("Asserting an object type without a distinguishing tag is not in Caldril at level 4.", error.Message);
    }

    [Fact]
    public async Task AMapEntryHasOnlyTwoPositions()
    {
        var result = await InspectAsync("const m = new Map<string, number>(); for (const [k, v, w] of m) {}");
        Assert.Equal("TS2493", Assert.Single(result.Diagnostics.Items).ExternalCode);
    }

    [Fact]
    public async Task AnUnresolvedReceiverDoesNotInventAnIteratorDiagnostic()
    {
        var result = await InspectAsync("async function f() { for await (const n of missing.stream.read()) {} }");
        Assert.Contains(result.Diagnostics.Items, diagnostic => diagnostic.ExternalCode == "TS2304");
        Assert.DoesNotContain(result.Diagnostics.Items, diagnostic =>
            diagnostic.Message.Contains("represented element type", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UserMembersAndConsumedCursorsAreNotLibraryRefusals()
    {
        const string source = """
            class BufferView { length = 0; entries(): number { return 1; } }
            const view = new BufferView();
            view.length++;
            const n = view.entries();
            const xs = [n];
            const copy = [...xs.values()];
            const units = xs.map(x => { copy.push(x); });
            for (const i of xs.keys()) { copy[i] = n; }
            const m = new Map<number, number>();
            for (const { 0: key, length } of m) { copy[key] = length; }
            const bytes = Uint8Array.from(new Uint8Array(1).values());
            """;
        var project = new TypeScriptProject("Iteration", [new("iteration.ts", source)], "iteration.ts", [])
        {
            RuntimeLibrary = await Toolchain.RuntimeLibraryAsync(),
        };
        var result = Toolchain.Level3.Value.Compile(project, metadataOnly: true);
        Assert.Null(result.Image);
        Assert.False(result.Diagnostics.HasErrors, string.Join("\n", result.Diagnostics.Items));
    }

    private static async Task<TypeScriptCompilation> InspectAsync(string source) => await Toolchain.CompileWithRuntimeAsync(
        new TypeScriptProject("Iteration", [new("iteration.ts", source)], "iteration.ts", []), metadataOnly: true);
}
