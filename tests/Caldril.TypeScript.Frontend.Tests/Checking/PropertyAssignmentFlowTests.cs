namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class PropertyAssignmentFlowTests
{
    // conformance/salsa/typeFromPropertyAssignment36.ts and
    // conformance/classes/propertyMemberDeclarations/strictPropertyInitialization.ts.
    // Profile §1 rule 4. The checker must reject even a program that
    // would also fail a target rule about properties on functions.
    [Theory]
    [InlineData("function f(b: boolean) { function d() {} if (b) d.q = false; d.q; }", 63, "q")]
    [InlineData("const d = function () {}; if (!!false) d.expando = 1; d.expando;", 56, "expando")]
    [InlineData("function d() {} d.q; d.q = 1;", 18, "q")]
    [InlineData("function d() {} if (!!false) d.q = 1; d[\"q\"];", 40, "\"q\"")]
    [InlineData("function d() {} if (!!false) d.q = 1; (() => d.q)();", 47, "q")]
    [InlineData("function d() {} if (!!false) d.q = 1; const n: number = d.q;", 58, "q")]
    [InlineData("class Meter { level: number; constructor() { console.log(this.level); this.level = 1; } } new Meter();", 62, "level")]
    [InlineData("class Meter { level: number; constructor() { this.level = this.level; } }", 63, "level")]
    [InlineData("class Meter { #level: number; constructor() { const n = this.#level; this.#level = 1; } }", 61, "#level")]
    [InlineData("class Late { first = this.prepare(); second: number; constructor() { console.log(this.second); this.second = 2; console.log(this.second); } prepare(): number { this.second = 9; return 1; } } new Late();", 86, "second")]
    [InlineData("class Meter { level: number; constructor() { console.log(this[\"level\"]); this.level = 1; } } new Meter();", 62, "\"level\"")]
    [InlineData("class Meter { level: number; constructor() { this.level += 1; this.level = 1; } } new Meter();", 50, "level")]
    [InlineData("class Meter { level: number; constructor() { this.level++; this.level = 1; } } new Meter();", 50, "level")]
    public async Task AnEarlyReadReportsThePropertyAndKeepsItsDeclaredType(string text, int start, string token)
    {
        var source = new TypeScriptSourceFile("main.ts", text);
        var analysis = TypeScriptCompiler.Analyze([source]);
        var error = Assert.Single(analysis.Diagnostics.Items);
        Assert.Equal("TS2565", error.ExternalCode);
        Assert.Equal((start, start + token.Length), (error.Span.Start, error.Span.End));
        Assert.Equal(token, text[error.Span.Start..error.Span.End]);

        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "project", source.Path, [], (source.Path, source.Text));
        Assert.Null(result.Image);
        var diagnostic = Assert.Single(result.Diagnostics.Items, d => d.ExternalCode == "TS2565");
        Assert.Equal((error.Span.Start, error.Span.End), (diagnostic.Span.Start, diagnostic.Span.End));
    }

    [Theory]
    [InlineData("function d() {} d.q = 1; d.q;")]
    [InlineData("function f(b: boolean) { function d() {} if (b) d.q = false; else d.q = true; return d.q; }")]
    [InlineData("function d() {} if (!!false) d.q = 1; const later = () => d.q;")]
    [InlineData("function f(b: boolean) { function d() {} if (b) d.q = 1; return d; } f(true).q;")]
    [InlineData("function d() {} if (!!false) d.q = undefined; d.q;")]
    [InlineData("function d() {} if (!!false) d[\"q\"] = 1; d.q;")]
    [InlineData("class Meter { level: number; constructor() { this.level = 1; console.log(this.level); } } new Meter();")]
    [InlineData("class C { x?: number; constructor() { this.x; } }")]
    [InlineData("class C { x!: number; constructor() { this.x; } }")]
    [InlineData("class Meter { level: number; constructor() { const read = () => this.level; this.level = 1; console.log(read()); } } new Meter();")]
    public void AReadWithNoDefiniteAssignmentObligationIsAllowed(string text)
    {
        Assert.Empty(TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items);
    }
}
