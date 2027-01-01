using System.Text.Json;
using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed partial class NativeSafetyTests
{
    // compiler/assertedReadonlyParameterPropertyAssignment.ts. TypeScript
    // permits the assignment through 'unknown'. Caldril has no such write slot.
    private const string AssertedReadonlyWrite = """
        class ReadonlyState {
            constructor(readonly value: object) {}
            clear() { (this.value as unknown) = null; }
        }
        """;

    [Theory]
    [InlineData("let x = 1; (x satisfies number) = 2;", "x satisfies number")]
    [InlineData("let x = 1; x! = 2;", "x!")]
    [InlineData("let x = 1; ((<number>x)) = 2;", "<number>x")]
    [InlineData("let x = 1; const y = ((x as number) += 1);", "x as number")]
    [InlineData("let x = 1; (x as number)++;", "x as number")]
    public async Task AnAssertionOnANumericAssignmentKeepsTheTarget(string text, string target)
    {
        Assert.Contains(target, text, StringComparison.Ordinal);
        var run = await Toolchain.CompileAndRunAsync(text + " console.log(x);");
        Assert.Equal((0, "2\n"), (run.ExitCode, run.StandardOutput));
    }

    // spec: CMP-HIL-006(12). An assertion cannot authorize writing null to a readonly object slot.
    [Fact]
    public async Task AssertedAssignmentIsRefusedBeforeLowering()
    {
        const string text = AssertedReadonlyWrite;
        const string target = "this.value as unknown";
        var report = await CompileAsync(JsonSerializer.Serialize(new { files = new[] { new { path = "main.ts", text } } }));
        Assert.Equal("refused", report.Outcome);
        Assert.False(report.EnteredLowering);
        Assert.Empty(report.CheckerErrors!);
        Assert.Empty(report.BeforeProfileErrors!);
        var refusal = Assert.Single(report.Diagnostics, d => d.Refusal == nameof(DiagnosticRefusal.OutOfProfile));
        Assert.Equal(target, text[refusal.Start..refusal.End]);
        Assert.Contains("not in Caldril at level 4", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AssertedReadonlyWriteRemainsValidForAnalysis()
    {
        var input = new TypeScriptSourceFile("main.ts", AssertedReadonlyWrite);
        var analysis = TypeScriptCompiler.Analyze([input]);
        Assert.False(analysis.Diagnostics.HasErrors, string.Join("\n", analysis.Diagnostics.Items));
        var inspection = await Toolchain.CompileWithRuntimeAsync(new("project", [input], input.Path, []), metadataOnly: true);
        Assert.Contains(inspection.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            AssertedReadonlyWrite[d.Span.Start..d.Span.End] == "this.value as unknown");
    }

    [Theory]
    [InlineData("let n = 1; (n) = (n as number) + 1;")]
    [InlineData("class Box { value = 1; } const box = new Box(); (box as Box).value = 2;")]
    public async Task AssertionInAReadOrReceiverStillCompiles(string text)
    {
        var report = await CompileAsync(JsonSerializer.Serialize(new { files = new[] { new { path = "main.ts", text } } }));
        Assert.Equal("module", report.Outcome);
    }

    // spec: CMP-HIL-006(12)
    [Fact]
    public async Task ReadonlyIndexCannotBeOverriddenWithAnAssertion()
    {
        var result = await Toolchain.CompileAsync("const x:{readonly a:number}={a:1}; (<unknown>x['a'])=null;");
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile && d.Message.Contains("readonly"));
    }
}
