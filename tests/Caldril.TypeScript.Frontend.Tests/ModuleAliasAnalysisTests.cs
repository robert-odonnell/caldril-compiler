using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ModuleAliasAnalysisTests
{
    private const string Api = """
        function convert(x: number) { return String(x) }
        namespace convert { export const id: number = 2; export interface Opt { radix: number } }
        export = convert;
        """;

    [Fact]
    public void DottedDefaultExportProvidesBothTypeAndValueInAnalysis()
    {
        const string source = "namespace N { export class Item { count = 3; } } export default N.Item;";
        const string consumer = "import Entry from './value.ts'; const row: Entry = new Entry(); const size = row.count;";
        var analysis = TypeScriptCompiler.Analyze([new("value.ts", source), new("app.ts", consumer)]);
        Assert.Empty(analysis.Diagnostics.Items);
        var target = Assert.Single(analysis.Symbols, s => s.Name == "Item");
        Assert.Same(target, analysis.SymbolAt("app.ts", consumer.IndexOf("Entry =", StringComparison.Ordinal)));
        Assert.Same(target, analysis.SymbolAt("app.ts", consumer.LastIndexOf("Entry", StringComparison.Ordinal)));
        Assert.Equal("number", analysis.TypeAt("app.ts", consumer.IndexOf("size", StringComparison.Ordinal))?.Display);
    }

    [Fact]
    public void RequireFollowsAnExportAssignmentWithMergedMembers()
    {
        const string consumer = """
            import parse = require("./api.cjs");
            export const answer = parse(123);
            export const id = parse.id;
            const opt: parse.Opt = {radix: 8};
            export const next = opt.radix;
            """;
        var analysis = TypeScriptCompiler.Analyze([new("load.cts", consumer), new("api.cts", Api)], AnalysisFixtures.Preserve);
        Assert.Empty(analysis.Diagnostics.Items);
        var target = Assert.Single(analysis.Symbols, s => s.Name == "convert");
        Assert.True(target.IsExported);
        Assert.Same(target, analysis.SymbolAt("load.cts", consumer.IndexOf("parse(123)", StringComparison.Ordinal)));
        Assert.Equal("string", analysis.TypeAt("load.cts", consumer.IndexOf("answer", StringComparison.Ordinal))?.Display);
        Assert.Equal("number", analysis.TypeAt("load.cts", consumer.IndexOf("next", StringComparison.Ordinal))?.Display);
        Assert.Equal("api.cts", analysis.SymbolAt("load.cts", consumer.LastIndexOf("id", StringComparison.Ordinal))?.Key.Path);
    }

    [Fact]
    public void ATypeOnlyAmbientClassRetainsItsInstanceAndConstructor()
    {
        const string source = """
            import Entry from "./types.cjs";
            declare const x: import("./types.cjs");
            const fromType = x.name;
            declare const cls: typeof import("./types.cjs");
            const fromCtor = new cls().name;
            const fromDefault = new Entry().name;
            """;
        var analysis = TypeScriptCompiler.Analyze([new("use.ts", source),
            new("types.d.cts", "declare class Entry { name: string } export = Entry;")]);
        Assert.Empty(analysis.Diagnostics.Items);
        foreach (var name in new[] { "fromType", "fromCtor", "fromDefault" })
            Assert.Equal("string", analysis.TypeAt("use.ts", source.IndexOf(name, StringComparison.Ordinal))?.Display);
    }

    [Fact]
    public void InternalAliasesResolveBothNamespacesAndMembers()
    {
        const string source = """
            namespace Box { export function stringify(x: number) { return String(x); } export interface Shape { tag: string } }
            import fmt = Box.stringify;
            import Tag = Box.Shape;
            const output = fmt(1);
            const item: Tag = { tag: "v" };
            const property = item.tag;
            """;
        var analysis = TypeScriptCompiler.Analyze([new("use.ts", source)]);
        Assert.Empty(analysis.Diagnostics.Items);
        var target = Assert.Single(analysis.Symbols, s => s.Name == "stringify");
        Assert.Same(target, analysis.SymbolAt("use.ts", source.LastIndexOf("stringify", StringComparison.Ordinal)));
        Assert.Same(target, analysis.SymbolAt("use.ts", source.LastIndexOf("fmt", StringComparison.Ordinal)));
        Assert.Equal("string", analysis.TypeAt("use.ts", source.IndexOf("output", StringComparison.Ordinal))?.Display);
        Assert.Equal("string", analysis.TypeAt("use.ts", source.IndexOf("property", StringComparison.Ordinal))?.Display);
    }

    [Fact]
    public void ProvidedAmbientAndNamedModulesRetainTypes()
    {
        const string source = """
            import call = require("pkg");
            import ns = require("./api");
            const flag = call(ns.value);
            """;
        var analysis = TypeScriptCompiler.Analyze([new("use.ts", source),
            new("api.ts", "export const value: number = 10;"),
            new("pkg.d.ts", "declare module 'pkg' { function calculate(x: number): boolean; export = calculate; }")], AnalysisFixtures.Preserve);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.Equal("boolean", analysis.TypeAt("use.ts", source.IndexOf("flag", StringComparison.Ordinal))?.Display);
        Assert.Equal("number", analysis.TypeAt("use.ts", source.IndexOf("value", StringComparison.Ordinal))?.Display);
    }

    [Theory]
    [InlineData("import f = require('./api.cjs'); f(false);", "TS2345")]
    [InlineData("import f = require('./api.cjs'); f.missing;", "TS2339")]
    [InlineData("import unused = require('./absent');", "TS2307")]
    [InlineData("import ghost = NoSuch.Child;", "TS2503")]
    [InlineData("namespace Box {} import lost = Box.nothing;", "TS2694")]
    [InlineData("namespace Box {} import type lost = Box;", "TS1392")]
    [InlineData("export const a = 1; const b = 2; export = b;", "TS2309")]
    [InlineData("export * from './api.cjs';", "TS2498")]
    [InlineData("import cyc = require('./load.cjs'); export = cyc;", "TS2303")]
    public void AssignmentErrorsAreCheckerDiagnostics(string source, string code)
    {
        var analysis = TypeScriptCompiler.Analyze([new("load.cts", source), new("api.cts", Api)], AnalysisFixtures.Preserve);
        Assert.NotEmpty(analysis.Diagnostics.Items);
        Assert.All(analysis.Diagnostics.Items, d =>
        {
            Assert.Equal(code, d.ExternalCode);
            Assert.Equal(DiagnosticRefusal.None, d.Refusal);
        });
    }

    [Theory]
    [InlineData("import type E = require('./e.cjs');", "TS1361")]
    [InlineData("import type { E } from './api';", "TS1361")]
    [InlineData("import { type E } from './api';", "TS1361")]
    [InlineData("import { E } from './facade';", "TS1362")]
    public void TypeOnlyAliasesAreValidInTypeQueriesButNotConstructorCalls(string import, string code)
    {
        var source = import + " type Ctor = typeof E; const wrong = new E();";
        var analysis = TypeScriptCompiler.Analyze([new("load.ts", source),
            new("e.d.cts", "declare class E {} export = E;"),
            new("api.ts", "export class E {}"),
            new("facade.ts", "export type { E } from './api';")]);
        var error = Assert.Single(analysis.Diagnostics.Items);
        Assert.Equal(code, error.ExternalCode);
        Assert.Equal(source.LastIndexOf('E'), error.Span.Start);
    }

    [Fact]
    public async Task ACheckedAssignmentStillCannotProduceAModule()
    {
        const string source = "namespace Box { export const value = 1; } import n = Box.value; export = n;";
        var analysis = TypeScriptCompiler.Analyze([new("use.ts", source)], AnalysisFixtures.Preserve);
        Assert.Empty(analysis.Diagnostics.Items);
        var result = await Toolchain.CompileWithRuntimeAsync(new("p", [new("use.ts", source)], "use.ts", []));
        Assert.Null(result.Image);
        Assert.Equal("TS1203", Assert.Single(result.Diagnostics.Items).ExternalCode);
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.Message.Contains("Internal error", StringComparison.Ordinal));
    }
}
