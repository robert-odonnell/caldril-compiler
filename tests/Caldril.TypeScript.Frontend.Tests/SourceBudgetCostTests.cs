using System.Collections.Immutable;
using System.Text;
using Caldril.Diagnostics;
using CompilerOptions = Caldril.TypeScript.Frontend.Checking.CompilerOptions;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class SourceBudgetCostTests(ITestOutputHelper output)
{
    // A wire-contract shape: a recursive union of records, lists and options, as generated
    // service tables use it.
    private const string Spec = """
        export type Spec =
          | 'f64'
          | 'string'
          | { readonly record: readonly { readonly name: string; readonly field: Spec }[] }
          | { readonly list: Spec }
          | { readonly optional: Spec }
          | { readonly choices: readonly string[] };
        """;

    // A literal `depth` records deep, each record with a scalar field and a nested one.
    private static string Nested(int depth)
    {
        var text = new StringBuilder("\"f64\"");
        for (var i = 0; i < depth; i++)
            text.Insert(0, $"{{\"record\":[{{\"name\":\"s{i}\",\"field\":\"string\"}},{{\"name\":\"n{i}\",\"field\":{{\"list\":")
                .Append("}}]}");
        return "import type { Spec } from './spec';\nexport const value: Spec = " + text + ";\n";
    }

    private static long Charged(int depth, long limit, out TypeScriptAnalysis analysis)
    {
        ImmutableArray<TypeScriptSourceFile> files = [new("spec.ts", Spec), new("value.ts", Nested(depth))];
        var options = new TypeScriptAnalysisOptions(SourceAllocationLimit: limit, CollectOccurrences: true);
        TypeScriptCompiler.Analyze(files, options);
        var start = GC.GetAllocatedBytesForCurrentThread();
        analysis = TypeScriptCompiler.Analyze(files, options);
        return GC.GetAllocatedBytesForCurrentThread() - start;
    }

    // spec: CMP-DRIVER-008(3). A source pays for its own work: the type of each member of a
    // nested literal, as an index reads it, costs a check of that member once, not a walk out to
    // the outermost literal for every literal inside it, nor a check for every literal around
    // it. At 20 levels that work was more than 2 GB; it is a few MB.
    [Fact]
    public void NestedLiteralMembersCostTheirOwnWork()
    {
        Charged(20, 64L << 20, out var analysis);
        Assert.Empty(analysis.Refusals);
        Assert.False(analysis.Diagnostics.HasErrors, string.Join("\n", analysis.Diagnostics.Items));
        Assert.Contains(analysis.GetProjectOccurrences(), occurrence => occurrence.Symbol.Name == "name" && occurrence.Type?.Display == "string");
        // Doubling the depth multiplied the work by about 15; it now roughly doubles it.
        var shallow = Charged(10, TypeScriptCompiler.UnlimitedAllocation, out _);
        var deep = Charged(20, TypeScriptCompiler.UnlimitedAllocation, out _);
        output.WriteLine($"depth 10: {shallow} bytes; depth 20: {deep} bytes");
        Assert.True(deep < 5 * shallow, $"Doubling the nesting multiplied the analysis's allocation by {(double)deep / shallow:F2}.");
    }

    // spec: CMP-DRIVER-008(3). Whether a literal is in a const context is asked of the
    // contextual type of every literal around it. The answer allocates nothing, so the names a
    // contextual union offers add little to what the literal itself costs.
    [Fact]
    public void AWideContextualUnionAddsLittleToANestedLiteral()
    {
        static long Cost(int width)
        {
            var spec = Spec.TrimEnd(';') + string.Concat(Enumerable.Range(0, width).Select(static i => $"\n  | 'name{i}'")) + ";";
            ImmutableArray<TypeScriptSourceFile> files = [new("spec.ts", spec), new("value.ts", Nested(20))];
            var options = new TypeScriptAnalysisOptions(CollectOccurrences: true);
            TypeScriptCompiler.Analyze(files, options);
            var start = GC.GetAllocatedBytesForCurrentThread();
            Assert.Empty(TypeScriptCompiler.Analyze(files, options).Refusals);
            return GC.GetAllocatedBytesForCurrentThread() - start;
        }
        var (narrow, wide) = (Cost(0), Cost(100));
        output.WriteLine($"narrow: {narrow} bytes; wide: {wide} bytes");
        Assert.True(wide < 3 * narrow, $"A wide union multiplied the analysis's allocation by {(double)wide / narrow:F2}.");
    }

    // spec: CMP-DRIVER-008(3). The type a nested member's name gets is the same whether it is
    // read first or after the members around it.
    [Fact]
    public void ANestedMembersTypeDoesNotDependOnTheOrderOfQueries()
    {
        var source = Nested(4);
        ImmutableArray<TypeScriptSourceFile> files = [new("spec.ts", Spec), new("value.ts", source)];
        var inner = source.IndexOf("\"name\":\"s0\"", StringComparison.Ordinal) + 1;
        var field = source.IndexOf("\"field\":\"string\"", StringComparison.Ordinal) + 1;
        var outer = source.IndexOf("\"record\"", StringComparison.Ordinal) + 1;
        var direct = TypeScriptCompiler.Analyze(files);
        var innerFirst = (direct.TypeAt("value.ts", inner)?.Display, direct.TypeAt("value.ts", field)?.Display);
        var around = TypeScriptCompiler.Analyze(files);
        Assert.NotNull(around.TypeAt("value.ts", outer));
        var innerAfter = (around.TypeAt("value.ts", inner)?.Display, around.TypeAt("value.ts", field)?.Display);
        Assert.Equal(innerFirst, innerAfter);
        Assert.Equal(("string", "\"string\""), innerAfter);
        var occurrences = TypeScriptCompiler.Analyze(files, new TypeScriptAnalysisOptions(CollectOccurrences: true)).GetProjectOccurrences();
        Assert.Equal(direct.GetProjectOccurrences().Select(Row), occurrences.Select(Row));

        static string Row(TypeScriptOccurrence occurrence) => $"{occurrence.Span} {occurrence.Symbol.Key} {occurrence.Type}";
    }

    // spec: CMP-DRIVER-008(3). Parsing and binding are each source's own: they happen once, and
    // a source refused at checking becomes an empty file for the next attempt while every
    // other source keeps the tree it was parsed and bound to.
    [Fact]
    public void ARefusalWhileCheckingReusesTheOtherSourcesTrees()
    {
        var budgets = new SourceBudgets(2, TypeScriptCompiler.DefaultAllocationLimit, CancellationToken.None);
        var prepared = ParsedSources.PrepareForAnalysis([new("a.ts", "export const a = 1;"), new("b.ts", "export const b = ;")],
            CompilerOptions.Profile, budgets);
        budgets.EndPreparation();
        var first = prepared.Attempt(new DiagnosticBag(int.MaxValue), budgets);
        budgets.Refuse(1, "a test refuses it");
        var diagnostics = new DiagnosticBag(int.MaxValue);
        var second = prepared.Attempt(diagnostics, budgets);
        Assert.Same(first.Files[0], second.Files[0]);
        Assert.Same(first.Trees[0], second.Trees[0]);
        Assert.NotSame(first.Files[1], second.Files[1]);
        Assert.Empty(second.Files[1].Statements());
        Assert.Null(second.Trees[1]);
        Assert.Equal(("a.ts", "b.ts"), (second.Files[0].FileName, second.Files[1].FileName));
        Assert.DoesNotContain(diagnostics.Freeze().Items, diagnostic => diagnostic.Span.Source.Value == 2);
    }

    // spec: CMP-DRIVER-008(3). No partial work of a source refused while checking reaches the
    // others: they get the answers they get when it is refused before any checking, at its
    // parse.
    [Fact]
    public void ASourceRefusedWhileCheckingLeavesNoTraceInTheOthers()
    {
        const string user = """
            import { big } from './deep';
            export const ok: number = 1;
            export function use() { return big; }
            """;
        const string checking = """
            type Grow<N extends number, A extends unknown[] = []> = A["length"] extends N ? A : Grow<N, [...A, 0]>;
            export const big: Grow<5000> = [];
            """;
        var parsing = "export const big = " + string.Join(" + ", Enumerable.Repeat("1", 600)) + ";";
        var options = new TypeScriptAnalysisOptions(CollectOccurrences: true);
        var whileChecking = TypeScriptCompiler.Analyze([new("user.ts", user), new("deep.ts", checking)], options);
        var atParse = TypeScriptCompiler.Analyze([new("user.ts", user), new("deep.ts", parsing)], options);
        Assert.StartsWith("This source was not analyzed: TS2589", Assert.Single(whileChecking.Refusals).Message, StringComparison.Ordinal);
        Assert.Equal(DiagnosticCode.ParserNestingLimit, Assert.Single(atParse.Refusals).Code);
        Assert.Equal(Others(atParse), Others(whileChecking));
        Assert.Equal(atParse.Symbols.Select(static symbol => symbol.Key), whileChecking.Symbols.Select(static symbol => symbol.Key));
        Assert.Equal(atParse.GetProjectOccurrences().Select(Row), whileChecking.GetProjectOccurrences().Select(Row));
        Assert.Equal(atParse.TypeAt("user.ts", user.IndexOf("ok", StringComparison.Ordinal)),
            whileChecking.TypeAt("user.ts", user.IndexOf("ok", StringComparison.Ordinal)));

        static string[] Others(TypeScriptAnalysis analysis) => [.. analysis.Diagnostics.Items
            .Where(item => !analysis.Refusals.Contains(item)).Select(static item => $"{item.Span} {item.Code} {item.Message}")];
        static string Row(TypeScriptOccurrence occurrence) => $"{occurrence.Span} {occurrence.Symbol.Key} {occurrence.Type}";
    }

    // spec: CMP-DRIVER-008(3). Doubling the number of independent views
    // must not make their allocation cost grow quadratically.
    [Fact]
    public async Task GuardsClassesAndUnionsHaveBoundedAllocationGrowth()
    {
        await Compared(1);
        var small = await Compared(20);
        var large = await Compared(40);
        output.WriteLine($"20: {small} bytes, 40: {large} bytes");
        Assert.True(large < 3 * small, $"Twice the program allocated {(double)large / small:F2} times as much.");

        static async Task<long> Compared(int count)
        {
            var text = new StringBuilder();
            for (var i = 0; i < count; i++)
                text.Append(System.Globalization.CultureInfo.InvariantCulture, $$"""
                    interface N{{i}} { kind: "n"; a{{i}}: number } interface P{{i}} { kind: "p"; a{{i}}: number; b{{i}}: number }
                    class C{{i}} { a{{i}} = {{i}}; c{{i}} = "c"; }
                    const pick{{i}} = (x: P{{i}} | { c{{i}}: string }): number => "c{{i}}" in x ? 0 : x.b{{i}};
                    for (const m of [{ kind: "n", a{{i}}: 1 }, { kind: "p", a{{i}}: 1, b{{i}}: 2 }] as (N{{i}} | P{{i}})[])
                      if (m.kind === "p") console.log(pick{{i}}(m), pick{{i}}(new C{{i}}()));

                    """);
            var project = new TypeScriptProject("guards", [new("main.ts", text.ToString())], "main.ts", []) { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() };
            var before = GC.GetAllocatedBytesForCurrentThread();
            var (_, diagnostics) = CompileDiagnostics.Check(project);
            var compared = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.False(diagnostics.HasErrors, string.Join("\n", diagnostics.Items));
            Assert.True(compared > 0);
            return compared;
        }
    }
}
