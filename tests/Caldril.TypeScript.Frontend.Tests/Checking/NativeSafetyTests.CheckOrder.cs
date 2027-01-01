using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed partial class NativeSafetyTests
{
    // compiler/checkOrderCircularDefaults.ts.
    // The entry point does not dictate the order of type resolution.
    [Theory]
    [InlineData(false, "a.ts")]
    [InlineData(true, "b.ts")]
    public async Task CircularDefaultsFollowTheDependencyOrder(bool reverse, string expectedPath)
    {
        var a = new { path = "a.ts", text = "import type { B } from './b'; export interface A<T = B> { a: T }" };
        var b = new { path = "b.ts", text = "import type { A } from './a'; export interface B<U = A> { b: U }" };
        var files = reverse ? new[] { b, a } : new[] { a, b };
        var analysis = TypeScriptCompiler.Analyze([.. files.Select(f => new TypeScriptSourceFile(f.path, f.text))]);
        Assert.Equal(files.Select(f => f.path), analysis.SourcePaths);
        var error = Assert.Single(analysis.Diagnostics.Items);
        Assert.Equal("TS2716", error.ExternalCode);
        Assert.Equal(expectedPath, analysis.SourcePaths[error.Span.Source.Value - 1]);
        Assert.Equal((53, 54), (error.Span.Start, error.Span.End));

        var result = await CompileAsync(JsonSerializer.Serialize(new { main = a.path, files }));
        Assert.False(result.EnteredLowering);
        Assert.Equal("rejected", result.Outcome);
        Assert.Contains(result.CheckerErrors!, row => row.SequenceEqual(new object[] { expectedPath, 2716, 53, 54 }));
    }

    [Theory]
    [InlineData("import './a.ts'; import './b.ts';", "a.ts")]
    [InlineData("import './b.ts'; import './a.ts';", "b.ts")]
    [InlineData("type B = import('./b.ts').B; import './a.ts';", "a.ts")]
    public async Task FirstImportBreaksTheCycleWithoutReorderingPublishedDiagnostics(string imports, string expectedPath)
    {
        var files = new[]
        {
            new { path = "main.ts", text = imports + " const x: number = 'bad';" },
            new { path = "a.ts", text = "import type { B } from './b.ts'; export interface A<T = B> { a: T }" },
            new { path = "b.ts", text = "import type { A } from './a.ts'; export interface B<U = A> { b: U }" },
        };
        var result = await CompileAsync(JsonSerializer.Serialize(new { main = "main.ts", files }));
        Assert.False(result.EnteredLowering);
        Assert.Equal("main.ts", result.Diagnostics[0].Path);
        var circular = Assert.Single(result.CheckerErrors!, row => (int)row[1] == 2716);
        Assert.Equal(expectedPath, circular[0]);
        Assert.Equal((56, 57), ((int)circular[2], (int)circular[3]));
    }

    // compiler/nestedCallContextualTypeCheckOrder.ts. A nested ordinary
    // function has its own receiver. A nested arrow uses the generator's.
    [Theory]
    [InlineData("", true)]
    [InlineData("function other(this: {}) { void this; }", true)]
    [InlineData("void this;", false)]
    [InlineData("const arrow = () => this;", false)]
    public async Task AGeneratorOnlyNeedsAnImplicitReceiverWhenItUsesThis(string body, bool rejected)
    {
        var text = $$"""
            declare function outer<T>(g: (this: {}) => Generator<(x: T) => void>, v: T): void;
            declare function wrap<U>(f: U): U;
            outer(function*() { {{body}} yield wrap(x => x.toFixed()); }, 1);
            """;
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", text)]);
        var result = await CompileAsync(JsonSerializer.Serialize(new { files = new[] { new { path = "main.ts", text } } }));
        if (!rejected)
        {
            Assert.Empty(analysis.Diagnostics.Items);
            Assert.Empty(result.CheckerErrors!);
            return;
        }

        // spec: CMP-HIL-006(4). The argument error precedes level checks.
        var start = text.IndexOf("function*", StringComparison.Ordinal);
        var argument = Assert.Single(analysis.Diagnostics.Items, d => d.ExternalCode == "TS2345");
        Assert.Equal((start, start + 8), (argument.Span.Start, argument.Span.End));
        Assert.Contains(result.CheckerErrors!, row => row.SequenceEqual(new object[] { "main.ts", 2345, start, start + 8 }));
        Assert.False(result.EnteredLowering);
        Assert.Equal("rejected", result.Outcome);
    }
}
