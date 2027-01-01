using Caldril.Core;
using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class TypeScriptAnalysisTests
{
    [Fact]
    public void NamesUseSymbolIdentityAndUtf16Ranges()
    {
        const string text = "/* 🔎 */ const x = 1; function f(x: string) { return x; } f(String(x));";
        var analysis = TypeScriptCompiler.Analyze([new("a.ts", "\uFEFF" + text)]);
        Assert.False(analysis.Diagnostics.HasErrors, string.Join("\n", analysis.Diagnostics.Items));
        var outer = Assert.IsType<TypeScriptSymbol>(analysis.SymbolAt("a.ts", text.IndexOf('x')));
        var inner = Assert.IsType<TypeScriptSymbol>(analysis.SymbolAt("a.ts", text.IndexOf("x:", StringComparison.Ordinal)));
        Assert.NotSame(outer, inner);
        Assert.Same(outer, analysis.SymbolAt("a.ts", text.LastIndexOf('x')));
        Assert.Same(inner, analysis.SymbolAt("a.ts", text.IndexOf("x;", StringComparison.Ordinal)));
        Assert.Equal(new SourceSpan(new SourceId(1), text.IndexOf('x'), 1), Assert.Single(outer.Declarations));
        Assert.Equal(new SourceSpan(new SourceId(1), text.LastIndexOf('x'), 1), Assert.Single(outer.References));
        Assert.Null(analysis.SymbolAt("a.ts", text.IndexOf('x') + 1));
        Assert.Null(analysis.SymbolAt("A.ts", text.IndexOf('x')));
        Assert.Null(analysis.TypeAt("a.ts", 1));
        Assert.Null(analysis.TypeAt("a.ts", text.Length));
    }

    [Fact]
    public void MemberNamesDoNotExposeCheckerIds()
    {
        const string source = "class C { #x = 2; m() { return this.#x; } } const obj = { ['key']: 1 }; obj.key;";
        var result = TypeScriptCompiler.Analyze([new("a.ts", source)]);
        var field = Assert.Single(result.Symbols, symbol => symbol.Name == "#x");
        Assert.Single(field.Declarations);
        Assert.Single(field.References);
        Assert.Equal("number", result.TypeAt("a.ts", source.LastIndexOf('#'))?.Display);
        var property = Assert.Single(result.Symbols, symbol => symbol.Name == "key");
        Assert.Single(property.Declarations);
        Assert.Single(property.References);
    }

    [Fact]
    public void ResolvesAliasesAcrossFilesAndMergesDeclarations()
    {
        const string lib = "export interface Pair { a: string } export interface Pair { b: number }";
        const string use = "import { Pair as Both } from '../lib'; const pair: Both = { a: 'a', b: 1 }; pair.b;";
        var analysis = TypeScriptCompiler.Analyze([new("src/use.ts", use), new("lib.ts", lib)]);
        Assert.False(analysis.Diagnostics.HasErrors, string.Join("\n", analysis.Diagnostics.Items));
        var pair = Assert.Single(analysis.Symbols, symbol => symbol.Name == "Pair");
        Assert.Collection(pair.Declarations,
            first => Assert.Equal(new SourceSpan(new SourceId(2), lib.IndexOf("Pair", StringComparison.Ordinal), 4), first),
            second => Assert.Equal(new SourceSpan(new SourceId(2), lib.LastIndexOf("Pair", StringComparison.Ordinal), 4), second));
        Assert.Same(pair, analysis.SymbolAt("src/use.ts", use.LastIndexOf("Both", StringComparison.Ordinal)));
        Assert.Contains(new SourceSpan(new SourceId(1), use.LastIndexOf("Both", StringComparison.Ordinal), 4), pair.References);
        Assert.Equal("number", analysis.TypeAt("src/use.ts", use.LastIndexOf('b'))?.Display);
    }

    [Theory]
    [InlineData("./node.mjs", "src/node.mts")]
    [InlineData("./node.cjs", "src/node.cts")]
    [InlineData("./node.mjs", "src/node.d.mts")]
    [InlineData("./node.cjs", "src/node.d.cts")]
    [InlineData("./node.js", "src/node.tsx")]
    [InlineData("./node.jsx", "src/node.tsx")]
    [InlineData("./node", "src/node/index.tsx")]
    [InlineData("..", "index.ts")]
    public void RuntimeExtensionsResolveToSuppliedTypeScriptFiles(string specifier, string path)
    {
        var source = $"import {{ answer }} from '{specifier}'; const n: number = answer;";
        var declaration = path.Contains(".d.", StringComparison.Ordinal)
            ? "export declare const answer: number;" : "export const answer: number = 42;";
        var analysis = TypeScriptCompiler.Analyze([new("src/page.tsx", source), new(path, declaration)], AnalysisFixtures.Jsx);
        Assert.False(analysis.Diagnostics.HasErrors, string.Join("\n", analysis.Diagnostics.Items));
        Assert.Equal(path, analysis.SymbolAt("src/page.tsx", source.LastIndexOf("answer", StringComparison.Ordinal))?.Key.Path);
    }

    [Fact]
    public void ExplicitModuleFormatsHaveSeparateScopesAndNoCrossFormatFallback()
    {
        var result = TypeScriptCompiler.Analyze([
            new("first.mts", "const local = 1;"),
            new("second.cts", "const local = 2;"),
            new("model.ts", "export const value = 1;"),
            new("main.ts", "import { value } from './model.mjs';"),
        ]);
        Assert.Equal("TS2307", Assert.Single(result.Diagnostics.Items).ExternalCode);
        Assert.Equal(2, result.Symbols.Count(symbol => symbol.Name == "local"));
    }

    [Fact]
    public void ErrorsDoNotHideOtherFilesOrNarrowedReferences()
    {
        const string source = "declare const v: string | number; if (typeof v === 'string') { v; }";
        const string bad = "const a: any = missing; const b: number = 'bad';";
        var analysis = TypeScriptCompiler.Analyze([new("bad.ts", bad), new("flow.ts", source)]);
        Assert.Contains(analysis.Diagnostics.Items, error => error.ExternalCode == "TS2304");
        Assert.Contains(analysis.Diagnostics.Items, error => error.ExternalCode == "TS2322");
        Assert.All(analysis.Diagnostics.Items, error => Assert.Equal(DiagnosticRefusal.None, error.Refusal));
        Assert.Null(analysis.SymbolAt("bad.ts", bad.IndexOf("missing", StringComparison.Ordinal)));
        Assert.True(analysis.TypeAt("bad.ts", bad.IndexOf("missing", StringComparison.Ordinal))?.IsError);
        Assert.Equal(new TypeScriptTypeInfo("any", false), analysis.TypeAt("bad.ts", bad.IndexOf("a:", StringComparison.Ordinal)));
        Assert.Equal(new TypeScriptTypeInfo("string", false), analysis.TypeAt("flow.ts", source.LastIndexOf('v')));
    }

    [Fact]
    public void AnalysisHasNoEmitterAndHonoursTypeScriptDirectives()
    {
        const string source = "// @ts-expect-error\nconst x: number = 'bad';\nconst y: any = x;";
        var result = TypeScriptCompiler.Analyze([new("source.ts", source)]);
        Assert.False(result.Diagnostics.HasErrors, string.Join("\n", result.Diagnostics.Items));
        Assert.Null(typeof(TypeScriptAnalysis).GetProperty("Image"));
        Assert.Null(typeof(TypeScriptAnalysis).GetMethod("Compile"));
        Assert.Null(typeof(TypeScriptAnalysis).GetMethod("Lower"));
    }

    [Fact]
    public void ReportsUnresolvedImportsAndHonoursCancellation()
    {
        TypeScriptSourceFile file = new("main.ts", "import { foo } from './missing'; foo();");
        var result = TypeScriptCompiler.Analyze([file]);
        Assert.Contains(result.Diagnostics.Items, error => error.ExternalCode == "TS2307");
        Assert.Throws<OperationCanceledException>(() => TypeScriptCompiler.Analyze([file], new CancellationToken(true)));
    }
    [Fact]
    public void SymbolAndPartKeysSurviveRecheckingAndUnrelatedEdits()
    {
        const string source = """
            export function parse(x: number): number;
            export function parse(x: string): string;
            export function parse(x: string | number): string | number { return x; }
            export class Service {
              read(id: string) {
                { const n = 1; }
                { const n = 2; }
                return id;
              }
            }
            """;
        var first = TypeScriptCompiler.Analyze([new("api.ts", source)]);
        var again = TypeScriptCompiler.Analyze([new("api.ts", "// more trivia\nconst added = 0;\n" + source)]);
        var parse = Assert.Single(first.Symbols, s => s.Name == "parse");
        Assert.Equal(TypeScriptSymbolKind.Function, parse.Kind);
        Assert.True(parse.IsExported);
        Assert.Equal(3, parse.Declarations.Length);
        Assert.Equal(3, parse.DeclarationKeys.Distinct().Count());
        Assert.Equal("api.ts", parse.Key.Path);
        var method = Assert.Single(first.Symbols, s => s.Name == "read");
        Assert.Equal(TypeScriptSymbolKind.Method, method.Kind);
        Assert.Equal("Service.read", method.QualifiedName);
        Assert.False(method.IsExported);
        var parameter = Assert.Single(first.Symbols, s => s.Name == "id");
        Assert.Equal(TypeScriptSymbolKind.Parameter, parameter.Kind);
        Assert.Equal("Service.read.id", parameter.QualifiedName);
        Assert.Equal(2, first.Symbols.Where(s => s.Name == "n").Select(s => s.Key).Distinct().Count());
        foreach (var symbol in first.Symbols)
        {
            var other = Assert.Single(again.Symbols, candidate => candidate.Key == symbol.Key);
            Assert.Equal(symbol.DeclarationKeys.ToArray(), other.DeclarationKeys.ToArray());
        }
    }

    [Fact]
    public void ANameExportedThroughAListKeepsTheIdentityOfTheDeclaration()
    {
        const string source = "const local = 1; const hidden = 2; export { local as publicName };";
        var result = TypeScriptCompiler.Analyze([new("api.ts", source)]);
        var symbol = Assert.Single(result.Symbols, symbol => symbol.Name == "local");
        Assert.True(symbol.IsExported);
        Assert.Equal(TypeScriptSymbolKind.Variable, symbol.Kind);
        Assert.Same(symbol, result.SymbolAt("api.ts", source.IndexOf("publicName", StringComparison.Ordinal)));
        Assert.False(Assert.Single(result.Symbols, s => s.Name == "hidden").IsExported);
    }

    [Fact]
    public void MergedScriptsKeepCanonicalKeysAndInputOrder()
    {
        var z = new TypeScriptSourceFile("z.ts", "interface Data { key: string; }");
        var a = new TypeScriptSourceFile("a.ts", "interface Data { value: number; }");
        var first = TypeScriptCompiler.Analyze([z, a], AnalysisFixtures.Scripts);
        var again = TypeScriptCompiler.Analyze([a, z], AnalysisFixtures.Scripts);
        var data = Assert.Single(first.Symbols, s => s.Name == "Data");
        var other = Assert.Single(again.Symbols, s => s.Name == "Data");
        Assert.Equal(TypeScriptSymbolKind.Interface, data.Kind);
        Assert.Equal("a.ts", data.Key.Path);
        Assert.Equal(data.Key, other.Key);
        Assert.Equal(2, data.Declarations.Length);
        Assert.Equal("z.ts", data.DeclarationKeys[0].Path);
        Assert.Equal(data.DeclarationKeys[0], other.DeclarationKeys[1]);
        Assert.Equal(data.DeclarationKeys[1], other.DeclarationKeys[0]);
    }

    [Fact]
    public void ReplacementLibrariesAreCheckedAndIsolatedFromDefaults()
    {
        const string globals = """
            interface Array<T> { length: number; [n: number]: T; }
            interface Boolean {} interface Function {} interface CallableFunction extends Function {}
            interface NewableFunction extends Function {} interface IArguments {} interface Number {}
            interface Object {} interface RegExp {} interface String { length: number; }
            """;
        const string dom = "interface Document { title: string; } declare const document: Document;";
        const string source = "const page = document.title;";
        var file = new TypeScriptSourceFile("page.ts", source);
        var options = new TypeScriptAnalysisOptions([new("types/es.d.ts", globals), new("types/dom.d.ts", dom)]);
        var result = TypeScriptCompiler.Analyze([file], options);
        Assert.False(result.Diagnostics.HasErrors, string.Join("\n", result.Diagnostics.Items));
        var doc = Assert.Single(result.Symbols, s => s.Name == "document");
        Assert.Equal("types/dom.d.ts", doc.Key.Path);
        Assert.Equal("types/dom.d.ts", result.SourcePaths[Assert.Single(doc.Declarations).Source.Value - 1]);
        Assert.Equal("string", result.TypeAt("page.ts", source.IndexOf("page", StringComparison.Ordinal))?.Display);
        var bundled = TypeScriptCompiler.Analyze([file]);
        Assert.Contains(bundled.Diagnostics.Items, d => d.Message.Contains("document", StringComparison.Ordinal));
        var noLib = TypeScriptCompiler.Analyze([new("p.ts", "console.log(1);")], new TypeScriptAnalysisOptions([]));
        Assert.Contains(noLib.Diagnostics.Items, d => d.Message.Contains("console", StringComparison.Ordinal));
        Assert.Throws<ArgumentException>(() => TypeScriptCompiler.Analyze([file], new TypeScriptAnalysisOptions([file])));
    }

    [Fact]
    public void DiagnosticsUseInputOrderAndMalformedSourcesDoNotHideTheirNeighbours()
    {
        var analysis = TypeScriptCompiler.Analyze([
            new("z.ts", "missingFirst; missingNext;"),
            new("a.ts", "const = ;"),
            new("middle.ts", "const ok = 1; missingLast;"),
        ]);
        Assert.Equal(new SourceId(1), analysis.Diagnostics.Items[0].Span.Source);
        Assert.Equal(new SourceId(1), analysis.Diagnostics.Items[1].Span.Source);
        Assert.True(analysis.Diagnostics.Items[0].Span.Start < analysis.Diagnostics.Items[1].Span.Start);
        Assert.Contains(analysis.Diagnostics.Items, d => d.Span.Source.Value == 2);
        Assert.Equal(new SourceId(3), analysis.Diagnostics.Items[^1].Span.Source);
        Assert.Single(analysis.Symbols, s => s.Name == "ok");
    }

    [Fact]
    public void FlowCutoffInOneFunctionDoesNotDisableNarrowingInTheNext()
    {
        var source = "function huge(flag: boolean, value: string | number) { " +
            string.Concat(Enumerable.Repeat("if (flag) value = 'x';\n", 2025)) +
            "return value; } function next(y: string | number) { if (typeof y === 'string') return y; return ''; }";
        var result = TypeScriptCompiler.Analyze([new("main.ts", source)]);
        var cutoff = Assert.Single(result.Diagnostics.Items);
        Assert.Equal("TS2563", cutoff.ExternalCode);
        Assert.Equal((55, 57), (cutoff.Span.Start, cutoff.Span.End));
        var read = source.LastIndexOf('y');
        // Query in caldril-index's order. Looking up the final read first would
        // cache it before navigation reaches the cutoff in the large body.
        Assert.Equal(new TypeScriptTypeInfo("string", false), Assert.Single(result.GetProjectOccurrences(),
            occurrence => occurrence.Span.Start == read).Type);
        Assert.Equal(new TypeScriptTypeInfo("string", false), result.TypeAt("main.ts", read));
    }

    [Fact]
    public void DefaultAnalysisUsesTheProfileSettingsAndAcceptsExplicitOverrides()
    {
        var file = new TypeScriptSourceFile("main.ts",
            "class A { f() {} } class B extends A { f() {} } export = A;");
        var result = TypeScriptCompiler.Analyze([file]);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS4114");
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS1203");
        var fixture = new TypeScriptAnalysisOptions(CompilerOptions: new() { Module = "preserve" });
        Assert.Empty(TypeScriptCompiler.Analyze([file], fixture).Diagnostics.Items);
    }

    [Fact]
    public void SymbolQueriesCannotAddDiagnosticsFromDeferredImportArguments()
    {
        // Pinned checkTypeReferenceOrImport stops at the unresolved outer
        // module. Looking up the inner qualifier during indexing also tries
        // to resolve its module, after semantic diagnostics are complete.
        const string text = "type T = import('./outer').Missing<typeof import('./inner').Value>;";
        var result = TypeScriptCompiler.Analyze([new("main.ts", text)]);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal("TS2307", error.ExternalCode);
        Assert.Equal("'./outer'", text[error.Span.Start..error.Span.End]);
        var site = text.IndexOf("Value", StringComparison.Ordinal);
        Assert.Null(result.SymbolAt("main.ts", site));
        Assert.True(result.TypeAt("main.ts", site)?.IsError);
        Assert.Same(error, Assert.Single(result.Diagnostics.Items));
    }

    [Fact]
    public async Task TruncationNeverSkipsRecoveryOrLaterFilesAndCompilationStillRefuses()
    {
        TypeScriptSourceFile[] files =
        [
            new("bad.ts", "const x = ; const y = ; const recovered = 1;"),
            new("later.ts", "const final: number = 2;"),
        ];
        var result = TypeScriptCompiler.Analyze([.. files], new TypeScriptAnalysisOptions(DiagnosticErrorLimit: 1));
        Assert.True(result.Diagnostics.IsTruncated);
        Assert.False(result.LimitExceeded);
        Assert.Equal(1, result.Diagnostics.ErrorCount);
        Assert.Contains(result.Symbols, symbol => symbol.Name == "recovered");
        Assert.Equal("number", result.TypeAt("later.ts", 6)?.Display);
        var compilation = TypeScriptCompiler.CompileProject(
            new("p", [.. files], "later.ts", []) { DiagnosticErrorLimit = 1, RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() });
        Assert.True(compilation.Diagnostics.IsTruncated);
        Assert.Null(compilation.Image);
    }

    [Fact]
    public void OccurrencesFollowSourceOrderAcrossInterleavedNamesAndFiles()
    {
        var result = TypeScriptCompiler.Analyze([
            new("z.ts", "const first = 1; const second = first; second; first;"),
            new("a.ts", "const last = 3; last;"),
        ]);
        var names = result.GetOccurrences();
        Assert.Equal(["first", "second", "first", "second", "first", "last", "last"], names.Select(n => n.Symbol.Name));
        Assert.Equal(names.OrderBy(n => n.Span.Source.Value).ThenBy(n => n.Span.Start), names);
    }

    [Fact]
    public void CancelledRequestsDoNotEnterOrInvalidateTheChecker()
    {
        var result = TypeScriptCompiler.Analyze([new("main.ts", "const x = 1;")]);
        var cancelled = new CancellationToken(true);
        Assert.Throws<OperationCanceledException>(() => result.TypeAt("main.ts", 6, cancelled));
        Assert.Throws<OperationCanceledException>(() => result.SymbolAt("main.ts", 6, cancelled));
        Assert.Throws<OperationCanceledException>(() => result.GetOccurrences(cancelled));
        Assert.Equal("x", result.SymbolAt("main.ts", 6)?.Name);
    }

    // spec: CMP-DRIVER-008(3). A source whose checking reaches a type limit is refused and the
    // analysis starts again without it, so the others keep a checker that still answers.
    [Fact]
    public void ASourceAtATypeLimitIsRefusedAndTheOthersStillAnswer()
    {
        const string deep = """
            type Grow<N extends number, A extends unknown[] = []> = A["length"] extends N ? A : Grow<N, [...A, 0]>;
            export const big: Grow<5000> = [];
            """;
        var result = TypeScriptCompiler.Analyze([new("ok.ts", "export const ok = 1;"), new("deep.ts", deep)]);
        var refusal = Assert.Single(result.Refusals);
        Assert.Equal((2, 0, 0), (refusal.Span.Source.Value, refusal.Span.Start, refusal.Span.Length));
        Assert.Equal(DiagnosticRefusal.Limit, refusal.Refusal);
        Assert.StartsWith("This source was not analyzed: TS2589", refusal.Message, StringComparison.Ordinal);
        Assert.Contains(refusal, result.Diagnostics.Items);
        Assert.True(result.LimitExceeded);
        Assert.DoesNotContain(result.Symbols, symbol => symbol.Name is "big" or "Grow");
        Assert.Equal("1", result.TypeAt("ok.ts", 13)?.Display);
        Assert.Equal(["ok"], result.GetProjectOccurrences().Select(name => name.Symbol.Name));
    }

    [Fact]
    public void AbortedResolutionInvalidatesEveryFurtherQuery()
    {
        var result = TypeScriptCompiler.Analyze([new("main.ts", "const x = [1, 2];")],
            new TypeScriptAnalysisOptions(QueryAllocationLimit: 1));
        Assert.Throws<ResourceLimitException>(() => result.TypeAt("main.ts", 6));
        Assert.Throws<InvalidOperationException>(() => result.TypeAt("main.ts", 6));
        Assert.Throws<InvalidOperationException>(() => result.SymbolAt("main.ts", 6));
        Assert.Throws<InvalidOperationException>(() => result.GetOccurrences());
    }

    [Fact]
    public async Task QueriesShareOnlyTheSnapshotThatOwnsThem()
    {
        const string source = "export const value: number = 4; value;";
        var result = TypeScriptCompiler.Analyze([new("same.ts", source)]);
        var site = source.LastIndexOf("value", StringComparison.Ordinal);
        var symbol = result.SymbolAt("same.ts", site);
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            Assert.Equal("number", result.TypeAt("same.ts", site)?.Display);
            var another = TypeScriptCompiler.Analyze([new("same.ts", source)]).SymbolAt("same.ts", site);
            Assert.NotSame(symbol, another);
            Assert.Equal(symbol?.Key, another?.Key);
        })));
    }
}
