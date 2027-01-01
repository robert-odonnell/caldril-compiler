namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class RegexLiteralDiagnosticTests
{
    [Theory]
    [InlineData(@"/\u{10000}/", "TS1538", @"\u{10000}")]
    [InlineData(@"/[\u{10000}]/", "TS1538", @"\u{10000}")]
    [InlineData(@"/\u{110000}/u", "TS1198", "110000")]
    [InlineData(@"/(?<x>a)(?<\u0078>b)/", "TS1515", @"\u0078")]
    [InlineData(@"/(?:(?<x>a)|b)(?<x>c)/", "TS1515", "x")]
    [InlineData(@"/(?<x>a)\k<missing>/", "TS1532", "missing")]
    [InlineData(@"/(a)\2/", "TS1533", "2")]
    [InlineData(@"/\1/", "TS1534", "1")]
    [InlineData(@"/a/gg", "TS1500", "g")]
    [InlineData(@"/a/uv", "TS1502", "v")]
    [InlineData(@"/a/𝘨", "TS1499", "𝘨")]
    [InlineData(@"/[𝘡-𝘈]/u", "TS1517", "𝘡-𝘈")]
    [InlineData(@"/[\uD835\uDE21-\uD835\uDE08]/v", "TS1517", @"\uD835\uDE21-\uD835\uDE08")]
    [InlineData(@"/a{11,10}/u", "TS1506", "11,10")]
    [InlineData(@"/a++/", "TS1507", "+")]
    [InlineData(@"/\p{sc=unknownX}/u", "TS1526", "unknownX")]
    [InlineData(@"/\p{ascii}/u", "TS1529", "ascii")]
    [InlineData(@"/\p{Sc=Unknown}/u", "TS1524", "Sc")]
    [InlineData(@"/\p{ASCII}/", "TS1530", @"\p{ASCII}")]
    [InlineData(@"/[^\q{xy}b]/v", "TS1518", @"\q{xy}")]
    [InlineData(@"/[^b\q{xy}]/v", "TS1518", @"\q{xy}")]
    [InlineData(@"/[^[b\q{xy}c]]/v", "TS1518", @"[b\q{xy}c]")]
    [InlineData(@"/[^\p{RGI_Emoji}&&\q{foo}]/v", "TS1518", @"\p{RGI_Emoji}&&\q{foo}")]
    [InlineData(@"/[^\p{RGI_Emoji}--\p{Emoji}]/v", "TS1518", @"\p{RGI_Emoji}")]
    [InlineData(@"/[a&&b--c]/v", "TS1519", "--")]
    [InlineData(@"/[\d++]/v", "TS1522", "++")]
    [InlineData(@"/[\P{L}-_]/v", "TS1516", @"\P{L}")]
    public async Task AnalyzerReportsNativeDiagnosticAtTheOffendingText(string regex, string code, string part)
    {
        var text = $"/* 🌚 */ const re = {regex};";
        var source = new TypeScriptSourceFile("main.ts", text);
        var diagnostic = Assert.Single(TypeScriptCompiler.Analyze([source]).Diagnostics.Items);
        Assert.Equal(code, diagnostic.ExternalCode);
        Assert.Equal(text.LastIndexOf(part, StringComparison.Ordinal), diagnostic.Span.Start);
        Assert.Equal(part, text[diagnostic.Span.Start..diagnostic.Span.End]);

        // Profile §1, rule 4. The TypeScript error must block even an unused literal.
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "project", source.Path, [], (source.Path, source.Text));
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == code);
    }

    [Theory]
    [InlineData(@"\u{D800}")]
    [InlineData(@"\uDFFF")]
    [InlineData(@"\uD804\uDD3D")]
    [InlineData(@"🌚")]
    public void InvalidGroupNameReportsOnlyTheFirstErrorAtEachOffset(string name)
    {
        var text = $@"/(?<{name}>a)\k<{name}>/;";
        var errors = TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items;
        Assert.Equal(new[] { 4, text.LastIndexOf(name, StringComparison.Ordinal) }, errors.Select(e => e.Span.Start));
        Assert.All(errors, error =>
        {
            Assert.Equal(error.Span.Start, error.Span.End);
            Assert.Equal("TS1514", error.ExternalCode);
        });
    }

    [Theory]
    [InlineData(@"/(?<𐊧>)\k<\uD800\uDEA7>\k<\u{102A7}>/")]
    [InlineData(@"/(?<_\uD804\uDD3D>)\k<_𑄽>/")]
    [InlineData(@"/\k<a>(?<a>foo)|(?<a>bar)/")]
    [InlineData(@"/(?<=a)(?<x>b)(?<!c)/")]
    [InlineData(@"/[(?<]\\u{10000}/")]
    [InlineData(@"/[\u{10000}]/v")]
    [InlineData(@"/[[a-z]&&[a-z]]/v")]
    [InlineData(@"/\u{10000}/u")]
    [InlineData(@"/\p{sc=Greek}\p{Script_Extensions=Latn}\p{ASCII}\p{gc=L}/u")]
    [InlineData(@"/a{000001,2}?b{9,}/u")]
    [InlineData(@"/(?=a)+/")]
    [InlineData(@"/[^\q{a|b}]/v")]
    [InlineData(@"/[^\q{xy}&&\p{L}]/v")]
    [InlineData(@"/[^\p{L}--\q{xy}]/v")]
    [InlineData(@"/[\p{L}&&[a-z]&&[^x]]/v")]
    [InlineData(@"/[a&]/v")]
    [InlineData(@"/[&a]/v")]
    public void ValidTypeScriptIsIndependentOfTheRuntimeProfile(string regex) =>
        Assert.Empty(TypeScriptCompiler.Analyze([new("main.ts", $"const re = {regex};")]).Diagnostics.Items);

    [Fact]
    public void IntersectionRetainsItsOperatorWhileRecoveringFromSubtraction()
    {
        // compiler/regularExpressionScanning.ts. Once '&&' selects intersection,
        // the later '-' is a mixed operator, not the start of a character range.
        const string text = @"/[[a]&&[b]--\P{L}-_-]/v;";
        var errors = TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items;
        Assert.Equal(["TS1519", "TS1519", "TS1519", "TS1520"], errors.Select(e => e.ExternalCode));
        Assert.Equal(["--", "-", "-", ""], errors.Select(e => text[e.Span.Start..e.Span.End]));
    }

    [Fact]
    public void AvailabilityDependsOnTheCompilerTarget()
    {
        const string text = "const re = /(?<x>a)/ds;";
        var result = NativeProgramTests.Check(new { noLib = true, target = "es2015" }, ("/a.ts", text));
        var codes = result.GetProperty("diagnostics").EnumerateArray()
            .Select(d => d[1].GetInt32()).Where(c => c is 1501 or 1503);
        Assert.Equal([1503, 1501, 1501], codes.OrderDescending());
    }
}
