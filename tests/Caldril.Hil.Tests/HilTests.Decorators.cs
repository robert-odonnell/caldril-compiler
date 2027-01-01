using Caldril.TypeScript.Frontend;
using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.Hil.Tests;

public sealed partial class HilTests
{
    // spec: CMP-HIL-006(8)
    [Theory]
    [InlineData(false, "class Gauge { @((read, context) => { const reading = read(); return read; }) get size() { return 42; } }")]
    [InlineData(false, "@mark class C {}")]
    [InlineData(false, "class C { @mark method() {} }")]
    [InlineData(false, "class C { @mark value = 1; }")]
    [InlineData(false, "class C { @mark get x() { return 1; } }")]
    [InlineData(false, "class C { @mark set x(v: number) {} }")]
    [InlineData(false, "class C { @mark accessor value = 1; }")]
    [InlineData(false, "class C { @mark static method() {} }")]
    [InlineData(false, "class C { @mark static x = 1; }")]
    [InlineData(false, "class C { @mark #f() {} }")]
    [InlineData(true, "@mark class C {}")]
    [InlineData(true, "class C { @mark method() {} }")]
    [InlineData(true, "class C { @mark value = 1; }")]
    [InlineData(true, "class C { @mark get x() { return 1; } }")]
    [InlineData(true, "class C { @mark set x(v: number) {} }")]
    [InlineData(true, "class C { @mark accessor value = 1; }")]
    [InlineData(true, "class C { @mark static method() {} }")]
    [InlineData(true, "class C { @mark static x = 1; }")]
    [InlineData(true, "class C { constructor(@mark n: number) {} }")]
    [InlineData(true, "class C { method(@mark n: number) {} }")]
    [InlineData(true, "class C { set x(@mark n: number) {} }")]
    public void OneDecoratorGivesOneRefusalFromLevelTwo(bool experimental, string declaration)
    {
        var source = "function mark(...args: unknown[]) {}\n" + declaration;
        var options = HilCompiler.Ordinary with { ExperimentalDecorators = experimental };
        var program = HilCompiler.Compile("App", [new("main.ts", source)], Library.Value, options: options);
        Assert.Empty(program.Modules.SelectMany(static module => module.Errors));
        Assert.Empty(Verifier.Check(program));
        Assert.Empty(program.Ops.SelectMany(static pair => Bans.Refusals(pair.Op, 1)));
        foreach (var level in new[] { 2, 3, 4 })
        {
            var (op, ban) = Assert.Single(program.Ops.SelectMany(pair =>
                Bans.Refusals(pair.Op, level).Select(b => (pair.Op, b))));
            Assert.Equal($"Applying a decorator is not in Caldril at level {level}. Write the call in the method or use a table for registration.",
                LevelMessages.Explain(ban, op, level));
        }
    }
}

public sealed partial class VmTests
{
    // spec: CMP-HIL-001(3), CMP-HIL-006(8)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EachDecoratorOnAnExportHasItsOwnLocation(bool metadata)
    {
        const string code = "function mark(...args: unknown[]) {}\n@mark @mark export class C { @mark static value = 1; }";
        var project = new TypeScriptProject("App", [new("main.ts", code)], null, []) { RuntimeLibrary = Runtime };
        var result = TypeScriptCompiler.CompileHil(project, 2, HilTests.Library.Value, TestContext.Current.CancellationToken, metadata);
        Assert.Null(result.Image);
        Assert.Equal(Enumerable.Range(0, code.Length).Where(i => code[i] == '@'),
            result.Diagnostics.Items.Select(static item => item.Span.Start));
        Assert.All(result.Diagnostics.Items, static item =>
            Assert.StartsWith("Applying a decorator is not in Caldril at level 2.", item.Message, StringComparison.Ordinal));
    }
}
