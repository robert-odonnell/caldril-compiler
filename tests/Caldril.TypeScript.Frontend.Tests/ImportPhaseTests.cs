using Caldril.Core;
using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ImportPhaseTests
{
    // The pinned importDeferInvalidDefault, importDeferInvalidNamed and
    // importSource4 baselines mark the entire invalid clause.
    [Theory]
    [InlineData("defer foo", "TS18058")]
    [InlineData("defer foo, * as ns", "TS18058")]
    [InlineData("defer { foo }", "TS18059")]
    [InlineData("source * as ns", "TS18112")]
    [InlineData("source { foo }", "TS18112")]
    [InlineData("source foo, { bar }", "TS18112")]
    public void InvalidBindingReportsOnlyThePhaseError(string clause, string code)
    {
        var text = $"import {clause} from './missing.js'; const after = 1;";
        var analysis = TypeScriptCompiler.Analyze([new("use.ts", text)]);
        var error = Assert.Single(analysis.Diagnostics.Items);
        Assert.Equal(code, error.ExternalCode);
        Assert.Equal(new SourceSpan(new SourceId(1), "import ".Length, clause.Length), error.Span);
        Assert.Equal(DiagnosticRefusal.None, error.Refusal);
        Assert.Contains(analysis.Symbols, symbol => symbol.Name == "after");
    }

    [Fact]
    public void SourcePhaseBindsTheAmbientModuleSourceWithoutResolvingTheAsset()
    {
        const string declarations = "interface AbstractModuleSource { readonly tag: string }";
        const string text = "import source wasm from './absent.wasm'; const tag = wasm.tag;";
        var analysis = TypeScriptCompiler.Analyze([new("use.ts", text), new("global.d.ts", declarations)]);
        Assert.False(analysis.Diagnostics.HasErrors, string.Join("\n", analysis.Diagnostics.Items));
        var binding = Assert.Single(analysis.Symbols, symbol => symbol.Name == "wasm");
        Assert.Single(binding.Declarations);
        Assert.Single(binding.References);
        var use = text.LastIndexOf("wasm", StringComparison.Ordinal);
        Assert.Same(binding, analysis.SymbolAt("use.ts", use));
        Assert.Equal(new TypeScriptTypeInfo("AbstractModuleSource", false), analysis.TypeAt("use.ts", use));
        Assert.Equal("string", analysis.TypeAt("use.ts", text.LastIndexOf("tag", StringComparison.Ordinal))?.Display);
    }

    [Fact]
    public void DeferredNamespaceAndAnOrdinaryDefaultNamedSourceStillResolveTheirModule()
    {
        const string text = """
            import defer * as api from "./lib";
            import source from "./lib";
            const result = source(api.value);
            """;
        const string lib = "export const value = 1; export default function show(n: number): string { return 'ok'; }";
        var analysis = TypeScriptCompiler.Analyze([new("use.ts", text), new("lib.ts", lib)]);
        Assert.False(analysis.Diagnostics.HasErrors, string.Join("\n", analysis.Diagnostics.Items));
        Assert.Equal("string", analysis.TypeAt("use.ts", text.IndexOf("result", StringComparison.Ordinal))?.Display);
        Assert.Equal("lib.ts", analysis.SymbolAt("use.ts", text.LastIndexOf("value", StringComparison.Ordinal))?.Key.Path);
    }
}
