using Caldril.TypeScript.Frontend;
using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: INTRINSIC-014(2)
    [Theory]
    [InlineData("new RegExp(\"a(b\")", "\"a(b\"", "Invalid regular expression syntax")]
    [InlineData("RegExp(\"[\")", "\"[\"", "Invalid regular expression syntax")]
    [InlineData("new RegExp(\"(\")", "\"(\"", "Invalid regular expression syntax")]
    [InlineData("const a = \"a\"; const b = a + \"(\"; RegExp(b + a)", "b + a", "Invalid regular expression syntax")]
    [InlineData("""const p = "\\p{Lu}"; new RegExp("^" + p + "$")""", "\"^\"", "needs the u flag")]
    [InlineData("""RegExp("\\p{bad}", "u")""", "\"\\\\p", "known Unicode property")]
    [InlineData("const f = 'g'; RegExp('a', f + f)", "'a'", "each at most once")]
    [InlineData("new RegExp('a{5000}')", "'a{5000}'", "smaller patterns")]
    [InlineData("""RegExp("(a)\\1")""", "\"(a)", "backreference")]
    public void ConstantPatternIsRefusedAtItsArgument(string source, string argument, string advice)
    {
        var project = new TypeScriptProject("App", [new("main.ts", source)], null, []) { RuntimeLibrary = Runtime };
        var program = HilCompiler.Compile("App", [new("main.ts", source)], HilTests.Library.Value);
        Assert.Empty(program.Ops.SelectMany(static pair => Bans.Refusals(pair.Op, 1)));
        foreach (var level in new[] { 2, 3, 4 })
        {
            var result = TypeScriptCompiler.CompileHil(project, level, HilTests.Library.Value, TestContext.Current.CancellationToken);
            Assert.Null(result.Image);
            var item = Assert.Single(result.Diagnostics.Items);
            Assert.Equal(source.IndexOf(argument, StringComparison.Ordinal), item.Span.Start);
            Assert.Contains($"not in Caldril at level {level}", item.Message, StringComparison.Ordinal);
            Assert.Contains(advice, item.Message, StringComparison.Ordinal);
        }
    }
}
