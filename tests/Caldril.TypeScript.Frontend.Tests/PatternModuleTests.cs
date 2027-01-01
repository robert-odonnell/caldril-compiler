namespace Caldril.TypeScript.Frontend.Tests;

public sealed class PatternModuleTests
{
    [Fact]
    public void MoreSpecificAttributesWinBeforeTheLongestPrefix()
    {
        const string definitions = """
            declare module "data/*.db" with { type: "db" } {
                export const storage: "external";
            }
            declare module "*.db" with { type: "db"; embed: "true" } {
                export const storage: "embedded";
            }
            """;
        const string source = """
            import { storage as disk } from "data/a.db" with { type: "db" };
            import { storage as memory } from "data/a.db" with { type: "db", embed: "true" };
            const a: "external" = disk;
            const b: "embedded" = memory;
            """;
        var result = TypeScriptCompiler.Analyze([new("db.d.ts", definitions), new("page.ts", source), ModuleAttributeTypeTests.AttributeDeclarations]);
        Assert.Empty(result.Diagnostics.Items);
        var storage = result.SymbolAt("db.d.ts", definitions.LastIndexOf("storage", StringComparison.Ordinal));
        Assert.NotNull(storage);
        Assert.Same(storage, result.SymbolAt("page.ts", source.LastIndexOf("memory", StringComparison.Ordinal)));
    }

    [Fact]
    public void EquivalentPatternsMergeRegardlessOfPropertyOrder()
    {
        var analysis = TypeScriptCompiler.Analyze([
            ModuleAttributeTypeTests.AttributeDeclarations,
            new("a.d.ts", "declare module '*.asset' with { type: 'css', format: 'module' } { export const a: string; }"),
            new("b.d.ts", "declare module '*.asset' with { format: 'module', type: 'css' } { export const b: string; }"),
            new("page.ts", """
                import { a, b } from './sheet.asset' with { type: 'css', format: 'module' };
                const both: string = a + b;
                """)]);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.Single(Assert.Single(analysis.Symbols, s => s.Name == "b").Declarations);
    }

    [Theory]
    [InlineData("import * as sheet from './sheet.asset';")]
    [InlineData("import * as sheet from './sheet.asset' with { type: 'text' };")]
    [InlineData("type Css = typeof import('./sheet.asset');")]
    public void RequiredAttributesCannotBeIgnored(string source)
    {
        var analysis = TypeScriptCompiler.Analyze([
            new("defs.d.ts", "declare module '*.asset' with { type: 'css' } {}"),
            new("page.ts", source), ModuleAttributeTypeTests.AttributeDeclarations]);
        Assert.Contains(analysis.Diagnostics.Items, d => d.ExternalCode == "TS2307");
    }

    [Fact]
    public void UnresolvedSideEffectImportReportsTheModuleSpecifier()
    {
        const string text = "import './missing.css';";
        var analysis = TypeScriptCompiler.Analyze([new("page.ts", text)]);
        var error = Assert.Single(analysis.Diagnostics.Items);
        Assert.Equal("TS2882", error.ExternalCode);
        Assert.Equal(text.IndexOf("'./", StringComparison.Ordinal), error.Span.Start);
    }

    [Fact]
    public void DynamicImportsUseTheWithOptionAndFallbackForPlainRequests()
    {
        var analysis = TypeScriptCompiler.Analyze([
            ModuleAttributeTypeTests.AttributeDeclarations,
            new("defs.d.ts", """
                interface ImportCallOptions { with?: ImportAttributes }
                declare module '*.asset' { export const kind: 'plain'; }
                declare module 'typed/*.asset' with { type: 'css' } { export const kind: 'css'; }
                """),
            new("page.ts", """
                async function load() {
                    const plain = await import('typed/a.asset');
                    const sheet = await import('typed/a.asset', ({ with: { type: 'css' } }));
                    const options = { with: { type: 'css' as const } };
                    const other = await import('typed/b.asset', options);
                    const a: 'plain' = plain.kind;
                    const b: 'css' = sheet.kind;
                    const c: 'css' = other.kind;
                }
                """)]);
        Assert.Empty(analysis.Diagnostics.Items);
    }
}
