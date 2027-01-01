using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ModuleAttributeTypeTests
{
    // The ES5 library supplies this global. The fixed Caldril library does
    // not, so supply it in projects that expect a clean attribute check.
    internal static readonly TypeScriptSourceFile AttributeDeclarations =
        new("attributes.d.ts", "interface ImportAttributes { [key: string]: string }");

    [Theory]
    [InlineData(",")]
    [InlineData(";")]
    [InlineData("\n")]
    public async Task AmbientAttributesUseTypeLiteralSeparatorsAndBindPropertyNames(string separator)
    {
        var text = $"declare module '*.asset' with {{ type: 'text'{separator} format: 'raw'; }} {{ export const content: string; }}";
        var analysis = TypeScriptCompiler.Analyze([new("ambient.d.ts", text), AttributeDeclarations]);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.Equal(TypeScriptSymbolKind.Property,
            analysis.SymbolAt("ambient.d.ts", text.IndexOf("format", StringComparison.Ordinal))?.Kind);
        Assert.Contains(analysis.Symbols, s => s.Name == "content");
        var result = await Toolchain.CompileWithRuntimeAsync(new("p", [new("input.ts", text)], "input.ts", []));
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items, d => d.ExternalCode == "TS1551");
        Assert.Equal($"{{ type: 'text'{separator} format: 'raw'; }}", text[error.Span.Start..error.Span.End]);
        Assert.All(result.Diagnostics.Items, d => Assert.Equal(DiagnosticRefusal.None, d.Refusal));
    }

    [Theory]
    [InlineData("readonly type: 'css'", "TS1558", "readonly")]
    [InlineData("public type: 'svg'", "TS1070", "public")]
    [InlineData("type(): 'css'", "TS1552", "type")]
    [InlineData("type", "TS1553", "type")]
    [InlineData("0: 'css'", "TS1554", "0")]
    [InlineData("type: 'css' | 'scss'", "TS1555", "'css'")]
    [InlineData("type?: 'css'", "TS1556", "type")]
    [InlineData("'resolution-mode': 'require'", "TS1557", "'resolution-mode'")]
    public void AttributeErrorsAreCheckedAndKeepModuleContents(string member, string code, string token)
    {
        var text = $"declare module '*.asset' with {{ {member} }} {{ export const content: string; }}";
        var analysis = TypeScriptCompiler.Analyze([new("ambient.d.ts", text)]);
        var error = Assert.Single(analysis.Diagnostics.Items, d => d.ExternalCode == code);
        Assert.Equal(text.IndexOf(token, StringComparison.Ordinal), error.Span.Start);
        Assert.All(analysis.Diagnostics.Items, d => Assert.Equal(DiagnosticRefusal.None, d.Refusal));
        Assert.Contains(analysis.Symbols, s => s.Name == "content");
    }

    [Fact]
    public void AugmentationCannotHaveAttributes()
    {
        var analysis = TypeScriptCompiler.Analyze([
            new("ambient.d.ts", "declare module '*.asset' { export interface Existing {} }"),
            new("augment.ts", "export {}; declare module 'file.asset' with { type: 'css' } { export interface Added {} }")]);
        Assert.Contains(analysis.Diagnostics.Items, d => d.ExternalCode == "TS1551");
    }

    [Fact]
    public void HostImportAttributesConstrainAmbientPatterns()
    {
        var analysis = TypeScriptCompiler.Analyze([new("ambient.d.ts", """
            interface ImportAttributes { type: 'text' }
            declare module '*.asset' with { type: 'css' } {}
            """)]);
        Assert.Contains(analysis.Diagnostics.Items, d => d.ExternalCode == "TS2322");
    }
}
