using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// CMP-HIL-007. A literal type's text is TypeScript's. Where the
// program would compute another text for the same expression, the place is refused.
public sealed class ComputedTextTests
{
    [Theory]
    [InlineData("const c: Capitalize<'\u019Bx'> = '\u019Bx'; console.log(c);")]
    [InlineData("type T = Uppercase<'a' | '\u0264'>; const c: T = 'A'; console.log(c);")]
    [InlineData("type T<S extends string> = Uppercase<`x${S}`>; const c: T<'\u0264'> = 'X\u0264'; console.log(c);")]
    public async Task ATextTheProgramWouldComputeOtherwiseIsRefused(string source)
    {
        var diagnostics = await CompileDiagnostics.CheckAsync(source);
        Assert.True(diagnostics.HasErrors);
        var error = Assert.Single(diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.StartsWith("Depending on a literal case mapping that differs at run time is not in Caldril at level 4.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TextsBothComputeAlikeCompile()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const c: Uppercase<"stra\u00DFe \u00E9"> = "STRASSE \u00C9";
            enum Label { Zero = `${0}`, Minus = `${-1}`, NegativeZero = `${-0}`, Joined = 'n' + -0 }
            const zero = 0;
            console.log(c === "stra\u00DFe \u00E9".toUpperCase(), Label.Zero, Label.Minus, `${zero}`, 1 / -0, Label.NegativeZero, Label.Joined, `${-0}`);
            """);
        Assert.Equal("true 0 -1 0 -Infinity 0 n0 0\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }
}
