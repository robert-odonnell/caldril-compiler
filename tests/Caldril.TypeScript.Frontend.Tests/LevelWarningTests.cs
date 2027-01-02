using System.Collections.Immutable;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class LevelWarningTests
{
    private const string Guarded = """
        function firstLength(rows: number[][]): number {
            if (rows.length > 0) return (rows[0]) && rows[0].length;
            return 0;
        }
        """;

    private static readonly Lazy<ImmutableArray<TypeScriptSourceFile>> Declarations = new(() =>
        TypeScriptDeclarations.Read(Path.Combine(AppContext.BaseDirectory, "typescript"), "lib.esnext.full.d.ts", required: true));

    private static TypeScriptCompilation Compile(TypeScriptProject project, int level, bool inspect) =>
        level == 0 ? TypeScriptCompiler.CompileProject(project, inspect) :
        TypeScriptCompiler.CompileHil(project, level, Declarations.Value, TestContext.Current.CancellationToken, inspect);

    // spec: CMP-SOURCE-006(1,2,5), CMP-HIL-001(6)
    private static void CheckWarnings(TypeScriptProject project, params DiagnosticCode[] codes)
    {
        var reference = Compile(project, 0, false);
        Assert.True(reference.Succeeded, TypeScriptProjects.Describe(reference));
        Assert.Equal(codes, reference.Diagnostics.Items.Select(item => item.Code));
        foreach (var level in new[] { 0, 2, 3, 4 })
        foreach (var inspect in new[] { false, true })
        {
            var result = Compile(project, level, inspect);
            Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
            // A library is an object that a program links; only a program is a module of its own.
            Assert.Equal(inspect, (project.MainFile == null ? (object?)result.Library : result.Image) == null);
            Assert.Equal(0, result.Diagnostics.ErrorCount);
            Assert.Equal(codes.Length, result.Diagnostics.Items.Length);
            foreach (var (expected, actual) in reference.Diagnostics.Items.Zip(result.Diagnostics.Items))
            {
                Assert.Equal(DiagnosticSeverity.Warning, actual.Severity);
                Assert.Equal((expected.Code, expected.Span, expected.Message), (actual.Code, actual.Span, actual.Message));
                Assert.Equal(expected.Fixes.ToArray(), actual.Fixes.ToArray());
                if (expected.Data is CompositionDiagnosticData composition)
                {
                    var data = Assert.IsType<CompositionDiagnosticData>(actual.Data);
                    Assert.Equal(composition.Declaration, data.Declaration);
                    Assert.Equal(composition.Route.ToArray(), data.Route.ToArray());
                }
            }
        }
    }

    // spec: CMP-HIL-005(1,6). A range proof does not turn a read into an optional one.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OnlyTheValueProducingReadWarns(bool library)
    {
        var source = (library ? "export " : "") + Guarded + "\n" + """
            function test(rows: number[][]): number { if (rows[0]) return 1; return 0; }
            function optional(rows: number[][]): number | undefined { return rows[0] && rows[0].length; }
            """;
        var project = new TypeScriptProject("Rows", [new("rows.ts", source)], library ? null : "rows.ts", [])
            { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() };
        CheckWarnings(project, DiagnosticCode.IndexFallbackWarning);
    }

    // spec: CMP-SOURCE-009(6). Only a library publishes a declared field to other projects.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnUnusablePositionWarnsOnlyInALibrary(bool library)
    {
        const string source = "export abstract class C { declare readonly x: ArrayLike<number>; }";
        var project = new TypeScriptProject("Api", [new("api.ts", source)], library ? null : "api.ts", [])
            { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() };
        CheckWarnings(project, library ? [DiagnosticCode.NamedTypeExportWarning] : []);
    }

    // spec: CMP-SOURCE-009(5), CMP-HIL-001(6)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LinkedCompositionKeepsItsRouteAndSourceOrder(bool library)
    {
        var contract = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Contract", [], ("api.ts", """
            export interface GeneratorContract { build(): string; }
            /** @composes generator */
            export async function compose(generator: GeneratorContract): Promise<string> { return generator.build(); }
            """));
        var source = """
            import { compose, GeneratorContract } from "Contract/api.ts";
            class Bad implements GeneratorContract { readonly state = 1; build(): string { return "bad"; } }
            function make(): GeneratorContract { return new Bad(); }
            export async function run(): Promise<void> { await compose(make()); }
            """ + "\n" + Guarded;
        var project = new TypeScriptProject("Client", [new("main.ts", source)], library ? null : "main.ts", [contract.Module])
            { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() };
        CheckWarnings(project, DiagnosticCode.IneligibleGenerator, DiagnosticCode.IndexFallbackWarning);
    }

    // spec: CMP-SOURCE-009(5). Local functions have the same eligibility contract as imports.
    [Fact]
    public async Task LocalCompositionChecksEligibilityBeforeCallingTheGenerator()
    {
        const string definitions = """
            interface GeneratorContract { build(): string; }
            /** @composes generator */
            function compose(generator: GeneratorContract): string { return generator.build(); }
            class Bad implements GeneratorContract { readonly state = 1; build(): string { return "bad"; } }
            """;
        var file = new TypeScriptSourceFile("main.ts", definitions + "\nfunction run(): string { return compose(new Bad()); } console.log(run());");
        var project = new TypeScriptProject("Local", [file], file.Path, []) { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() };
        var straight = project with { Files = [new(file.Path, definitions + "\ncompose(new Bad());")] };
        foreach (var level in new[] { 2, 3, 4 })
        foreach (var inspect in new[] { false, true })
        {
            var result = Compile(project, level, inspect);
            Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
            Assert.Equal(DiagnosticCode.IneligibleGenerator, Assert.Single(result.Diagnostics.Items).Code);
            if (!inspect)
            {
                var run = await Toolchain.RunImageAsync(result.Image!, nameof(LocalCompositionChecksEligibilityBeforeCallingTheGenerator),
                    expectedTrap: "TypeMismatch");
                Assert.Contains("instance field 'state'", run.StandardError, StringComparison.Ordinal);
            }
            var refused = Compile(straight, level, inspect);
            Assert.False(refused.Succeeded);
            Assert.IsType<CompositionDiagnosticData>(Assert.Single(refused.Diagnostics.Items).Data);
        }
    }

    // spec: CMP-HIL-005(7)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AProvenKeyStillWarns(bool library)
    {
        var source = (library ? "export " : "") + """
            function size(rows: Record<string, number[]>): number {
                if ('x' in rows) return rows['x'] && rows['x'].length;
                return 0;
            }
            """;
        var project = new TypeScriptProject("Keys", [new("keys.ts", source)], library ? null : "keys.ts", [])
            { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() };
        CheckWarnings(project, DiagnosticCode.IndexFallbackWarning);
    }

    // spec: CMP-HIL-005(6,7), CMP-SOURCE-007(2)
    [Theory]
    [InlineData("number[][]", "rows[0]", "InvalidArray")]
    [InlineData("Record<string, number[]>", "rows['x']", "TypeMismatch")]
    public async Task RequiredReadTrapsOrIsRefused(string type, string read, string trap)
    {
        var empty = type == "number[][]" ? "[]" : "{}";
        var source = $"function size(rows: {type}): number {{ return ({read}) && {read}.length; }} console.log(size({empty}));";
        var project = new TypeScriptProject("Required", [new("main.ts", source)], "main.ts", [])
            { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() };
        foreach (var level in new[] { 2, 3, 4 })
        foreach (var inspect in new[] { false, true })
        {
            var result = Compile(project, level, inspect);
            var item = Assert.Single(result.Diagnostics.Items);
            if (level == 4)
            {
                Assert.False(result.Succeeded);
                Assert.True(item.IsError);
                Assert.Contains("not in Caldril", item.Message, StringComparison.Ordinal);
                continue;
            }
            Assert.True(result.Succeeded, item.Message);
            Assert.Equal(DiagnosticCode.IndexFallbackWarning, item.Code);
            Assert.Equal($"({read})", source.Substring(item.Span.Start, item.Span.Length));
            if (!inspect)
                await Toolchain.RunImageAsync(result.Image!, nameof(RequiredReadTrapsOrIsRefused), expectedTrap: trap);
        }
    }

    // spec: CMP-HIL-005(6). A predicate with a required result must read it before the test.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnArrayPredicateWarnsAtTheRead(bool library)
    {
        const string source = """
            export function pick(rows: number[][]): number[] {
                return [0].filter((x): number[] => rows[x]);
            }
            """;
        var project = new TypeScriptProject("Pick", [new("pick.ts", source)], library ? null : "pick.ts", [])
            { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() };
        foreach (var level in new[] { 0, 2, 3, 4 })
        foreach (var inspect in new[] { false, true })
        {
            var result = Compile(project, level, inspect);
            var diagnostic = Assert.Single(result.Diagnostics.Items);
            Assert.Equal(level is 2 or 3, result.Succeeded);
            Assert.Equal(level is 0 or 4 ? DiagnosticCode.TypeCheckError : DiagnosticCode.IndexFallbackWarning, diagnostic.Code);
            Assert.Equal("rows[x]", source.Substring(diagnostic.Span.Start, diagnostic.Span.Length));
        }
    }

    // spec: CMP-HIL-005(1). The read itself can produce undefined before the temporary is checked.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NoReadWarningWhenTheConsumerHandlesAbsenceThroughALocal(bool library)
    {
        const string source = """
            export function size(rows: number[][]): number {
                const value = rows[0] && rows[0].length;
                return value ?? 0;
            }
            """;
        var project = new TypeScriptProject("Rows", [new("rows.ts", source)], library ? null : "rows.ts", [])
            { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() };
        foreach (var level in new[] { 0, 2, 3, 4 })
        foreach (var inspect in new[] { false, true })
        {
            var result = Compile(project, level, inspect);
            Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
            Assert.Empty(result.Diagnostics.Items);
        }
    }

    // spec: CMP-SOURCE-006(5), CMP-HIL-001(2). Truncation must not restore a rejected read's warning.
    [Fact]
    public async Task ARefusedLibraryReadDoesNotWarnEvenPastTheErrorLimit()
    {
        var source = "export " + Guarded + "\n" + """
            export function second(rows: number[][]): number { return (rows[1]) && rows[1].length; }
            export function third(rows: number[][]): number { return (rows[2]) && rows[2].length; }
            """;
        var project = new TypeScriptProject("Rows", [new("rows.ts", source)], null, [])
            { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync(), DiagnosticErrorLimit = 1 };
        foreach (var inspect in new[] { false, true })
        {
            var result = Compile(project, 4, inspect);
            Assert.False(result.Succeeded);
            Assert.True(result.Diagnostics.IsTruncated);
            Assert.Equal(1, result.Diagnostics.ErrorCount);
            Assert.Equal(1, result.Diagnostics.SuppressedErrorCount);
            Assert.Equal([DiagnosticCode.IndexFallbackWarning, DiagnosticCode.TypeCheckError, DiagnosticCode.TooManyErrors],
                result.Diagnostics.Items.Select(item => item.Code));
        }
    }

    // spec: CMP-HIL-001(1). Compiling checks deferred import arguments even in unused aliases.
    [Fact]
    public async Task DeferredImportArgumentsAreCheckedOnEveryCompilationRoute()
    {
        var project = new TypeScriptProject("Imports", [
            new("main.ts", "type Wrapped<T> = import('./lib').Box<T['ctx']>;"),
            new("lib.ts", "export interface Box<T> { value: T }")], "main.ts", [])
            { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() };
        foreach (var level in new[] { 0, 2, 3, 4 })
        foreach (var inspect in new[] { false, true })
        {
            var result = Compile(project, level, inspect);
            Assert.False(result.Succeeded);
            Assert.Equal("TS2536", Assert.Single(result.Diagnostics.Items).ExternalCode);
        }
    }
}
