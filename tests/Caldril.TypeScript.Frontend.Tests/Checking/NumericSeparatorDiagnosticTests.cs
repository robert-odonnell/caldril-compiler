namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class NumericSeparatorDiagnosticTests
{
    // Reduced from numberLiteralsWithLeadingZeros and propertyAccessNumericLiterals.
    public static TheoryData<string> LeadingZeroCases()
    {
        var cases = new TheoryData<string> { "0_8.8e5.toString();", "0_1;", "// 🐟\nconst value = 0_1.2;" };
        foreach (var prefix in new[] { "0_0", "0_00", "0_0_0", "0_1", "0_01", "0_0_1", "0_8", "0_08", "0_0_8" })
        {
            cases.Add(prefix + ".5_5;");
            cases.Add(prefix + "e5_5;");
            cases.Add(prefix + ".5_5e5_5;");
        }
        return cases;
    }

    [Theory]
    [MemberData(nameof(LeadingZeroCases))]
    public async Task SeparatorAfterTheInitialZeroIsASyntaxError(string text)
    {
        var source = new TypeScriptSourceFile("main.ts", text);
        var error = Assert.Single(TypeScriptCompiler.Analyze([source]).Diagnostics.Items);
        Assert.Equal("TS6188", error.ExternalCode);
        Assert.Equal("Numeric separators are not allowed here.", error.Message);
        Assert.Equal((text.IndexOf('_'), 1), (error.Span.Start, error.Span.Length));

        // Profile §1 rule 4. A TypeScript syntax error must stop compilation before lowering.
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "project", source.Path, [], (source.Path, source.Text));
        Assert.Null(result.Image);
        var refusal = Assert.Single(result.Diagnostics.Items);
        Assert.Equal((error.ExternalCode, error.Span), (refusal.ExternalCode, refusal.Span));
    }

    [Fact]
    public void OtherNumericFragmentsCanContainSeparators()
    {
        const string text = "const values = [0.5_5, 0e5_5, 1_000.25e-3, 0x1_2, 0b1_0, 0o1_0, 10_000n, '0_1']; // 0_0";
        Assert.Empty(TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items);
    }
}
