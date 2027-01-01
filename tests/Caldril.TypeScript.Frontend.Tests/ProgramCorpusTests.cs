namespace Caldril.TypeScript.Frontend.Tests;

// The program corpus (engineering/typescript-evolution/phase-3/31-program-corpus.html): ordinary
// TypeScript projects in Programs/<name>/, each an `.rproj` with its files and the output it
// prints (expected.txt, the recorded Caldril expectation).
// Each is compiled as caldril-compile compiles a TypeScript project and run on the native VM; its module is
// kept with RILL_TS_KEEP_DIR, so the WASM VM is held to the same output (wasm-parity.sh).
//
// The suite measures, it does not fix: a program that does not compile, traps or prints something
// else is listed in Programs/known-failures.txt with its first cause, and each case holds the
// program to its line exactly. A program that now passes, or fails for another reason, fails its
// case until the list is re-recorded: run the suite with RILL_TEST_TIER=all RILL_TS_PROGRAMS_RECORD=1, which rewrites
// the list from what the programs do, and review the diff. RILL_TS_PROGRAMS_DUMP=<dir> also writes
// each program's every diagnostic and its full output, for ranking the causes.
//
// The programs run ahead of their cases (ProgramRuns): the cases of one class run one after
// another, and the corpus was the longest of the suite's classes.
public sealed class ProgramCorpusTests(ProgramCorpusTests.ProgramRuns runs) : IClassFixture<ProgramCorpusTests.ProgramRuns>
{
    private static readonly TypeScriptCorpus Corpus = new("Programs", "RILL_TS_PROGRAMS", "Program", KnownFailuresHeader, recordTraps: true);

    internal const int InstructionBudget = TypeScriptCorpus.InstructionBudget;

    // Between them the everyday programs link Std, cross files, and use generics, unions, closures and async code.
    public static TheoryData<string> Programs() => Corpus.Cases(null,
        ["async-pipeline", "library-emitter", "library-query", "mini-interpreter", "report-plugins", "state-machine", "std-statistics", "text-table"],
        except: ["reexport-type", "reexport-live-alias", "reexport-chain"]);

    // spec: CMP-SOURCE-005(8), 03-profile.html §4
    [Fact]
    public Task ForwardedTypeRetainsItsReadonlySlots() => ProgramPrintsItsExpectedOutput("reexport-type");

    // spec: CMP-SOURCE-005(8)
    [Fact]
    public Task RenamedExportReadsTheDeclaringFilesLiveBinding() => ProgramPrintsItsExpectedOutput("reexport-live-alias");

    // spec: CMP-SOURCE-005(8), 03-profile.html §8.2
    [Fact]
    public Task TwoReExportsPreserveClassIdentity() => ProgramPrintsItsExpectedOutput("reexport-chain");

    [Theory]
    [MemberData(nameof(Programs))]
    public Task ProgramPrintsItsExpectedOutput(string program) => Corpus.CheckAsync(runs, program);

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task SchemaKitAlsoRunsAtLowerLevels(int level) =>
        Assert.Null((await Corpus.RunProgramAsync((TestLevel)level, "schema-kit")).Cause);

    // Reuse the ordinary cases' tasks, including their fixture references.
    // Running this test alone also checks every program in the corpus.
    [Fact]
    [Trait("Tier", "Weekly")]
    public async Task DriftGuardObservesEveryProgram()
    {
        foreach (var program in Corpus.ProgramNames())
        {
            var outcome = await runs.OutcomeAsync(program);
            Assert.True(outcome.Observed, $"{program} did not complete a guarded compilation. {outcome.Cause}");
        }
    }

    [Fact]
    public void KnownFailuresNameProgramsOfTheCorpus() => Corpus.CheckFailureList(minimumCount: 25);

    internal static string? Compare(string expected, string actual, ToolRun run, int budget = InstructionBudget)
        => TypeScriptCorpus.Compare(expected, actual, run, budget);

    public sealed class ProgramRuns() : TypeScriptCorpusRuns(Corpus, static name => name switch
    {
        // These programs rely on runtime checks for operations such as indexed reads.
        "access-log" => TestLevel.Level3,
        "aho-corasick" => TestLevel.Level3,
        "approval-workflow" => TestLevel.Level3,
        "arith-parser" => TestLevel.Level3,
        "async-crawler" => TestLevel.Level3,
        "async-etl-batches" => TestLevel.Level3,
        "async-migrations" => TestLevel.Level3,
        "async-streams" => TestLevel.Level3,
        "async-task-graph" => TestLevel.Level3,
        "bank-queue" => TestLevel.Level3,
        "binary-search-tree" => TestLevel.Level3,
        "bit-fields" => TestLevel.Level3,
        "btree-index" => TestLevel.Level3,
        "cable-groups" => TestLevel.Level3,
        "cached-repository" => TestLevel.Level3,
        "calendar-cron" => TestLevel.Level3,
        "call-graph-scc" => TestLevel.Level3,
        "cart-promotions" => TestLevel.Level3,
        "chess-perft" => TestLevel.Level3,
        "clock-cache" => TestLevel.Level3,
        "collection-kit" => TestLevel.Level3,
        "colony-census" => TestLevel.Level3,
        "component-demand" => TestLevel.Level3,
        "concordance" => TestLevel.Level3,
        "config-loader" => TestLevel.Level3,
        "connect-four" => TestLevel.Level3,
        "consignment-import" => TestLevel.Level3,
        "csp-solver" => TestLevel.Level3,
        "csv-report" => TestLevel.Level3,
        "datalog-rules" => TestLevel.Level3,
        "di-container" => TestLevel.Level3,
        "dispatch-heap" => TestLevel.Level3,
        "doc-layout" => TestLevel.Level3,
        "ensemble-parts" => TestLevel.Level3,
        "event-ledger" => TestLevel.Level3,
        "exhibit-publisher" => TestLevel.Level3,
        "feed-aggregator" => TestLevel.Level3,
        "ferry-diversions" => TestLevel.Level3,
        "field-kit" => TestLevel.Level3,
        "formula-workbook" => TestLevel.Level3,
        "fp-toolkit" => TestLevel.Level3,
        "game-of-life" => TestLevel.Level3,
        "glossary-editor" => TestLevel.Level3,
        "graph-search" => TestLevel.Level3,
        "hindley-milner" => TestLevel.Level3,
        "interlibrary-holds" => TestLevel.Level3,
        "inventory" => TestLevel.Level3,
        "invoice-aging" => TestLevel.Level3,
        "ir-optimizer" => TestLevel.Level3,
        "island-survey" => TestLevel.Level3,
        "json-printer" => TestLevel.Level3,
        "kit-assembly" => TestLevel.Level3,
        "lazy-seq" => TestLevel.Level3,
        "library-cache" => TestLevel.Level3,
        "library-graph" => TestLevel.Level3,
        "library-http" => TestLevel.Level3,
        "library-money" => TestLevel.Level3,
        "library-parser" => TestLevel.Level3,
        "library-pipeline" => TestLevel.Level3,
        "library-result" => TestLevel.Level3,
        "library-retry" => TestLevel.Level3,
        "library-store" => TestLevel.Level3,
        "library-table" => TestLevel.Level3,
        "lift-dispatch" => TestLevel.Level3,
        "line-diff" => TestLevel.Level3,
        "linked-list" => TestLevel.Level3,
        "lisp-eval" => TestLevel.Level3,
        "lsm-store" => TestLevel.Level3,
        "lz-compress" => TestLevel.Level3,
        "map-set" => TestLevel.Level3,
        "max-flow" => TestLevel.Level3,
        "md-table-format" => TestLevel.Level3,
        "meadow-ecosystem" => TestLevel.Level3,
        "meter-contracts" => TestLevel.Level3,
        "number-formatting" => TestLevel.Level3,
        "observable-model" => TestLevel.Level3,
        "order-aggregate" => TestLevel.Level3,
        "order-book" => TestLevel.Level3,
        "parser-combinators" => TestLevel.Level3,
        "payment-errors" => TestLevel.Level3,
        "persistent-map" => TestLevel.Level3,
        "pivot-tables" => TestLevel.Level3,
        "png-chunks" => TestLevel.Level3,
        "poker-hands" => TestLevel.Level3,
        "pratt-calc" => TestLevel.Level3,
        "preference-count" => TestLevel.Level3,
        "press-deadlines" => TestLevel.Level3,
        "priority-queue" => TestLevel.Level3,
        "protocol-handshake" => TestLevel.Level3,
        "queens-orbits" => TestLevel.Level3,
        "query-engine" => TestLevel.Level3,
        "query-tokens" => TestLevel.Level3,
        "radio-lineup" => TestLevel.Level3,
        "rational-mixing" => TestLevel.Level3,
        "reactive-cells" => TestLevel.Level3,
        "regex-engine" => TestLevel.Level3,
        "request-schemas" => TestLevel.Level3,
        "rope-text" => TestLevel.Level3,
        "saga-orchestrator" => TestLevel.Level3,
        "scanline-codec" => TestLevel.Level3,
        "search-index" => TestLevel.Level3,
        "segment-monoids" => TestLevel.Level3,
        "semver-resolver" => TestLevel.Level3,
        "settings-patches" => TestLevel.Level3,
        "settlement-batches" => TestLevel.Level3,
        "signal-codebook" => TestLevel.Level3,
        "site-link-audit" => TestLevel.Level3,
        "skip-list" => TestLevel.Level3,
        "snapshot-diff" => TestLevel.Level3,
        "sorting" => TestLevel.Level3,
        "sparse-grid" => TestLevel.Level3,
        "spelling-edits" => TestLevel.Level3,
        "stack-vm" => TestLevel.Level3,
        "std-curve-fit" => TestLevel.Level3,
        "std-geometry" => TestLevel.Level3,
        "std-harbour-survey" => TestLevel.Level3,
        "std-kmeans-clusters" => TestLevel.Level3,
        "std-pendulum-lab" => TestLevel.Level3,
        "std-sky-angles" => TestLevel.Level3,
        "std-swatch-book" => TestLevel.Level3,
        "std-token-scan" => TestLevel.Level3,
        "std-tone-analysis" => TestLevel.Level3,
        "studio-reservations" => TestLevel.Level3,
        "sudoku" => TestLevel.Level3,
        "symbolic-diff" => TestLevel.Level3,
        "term-emulator" => TestLevel.Level3,
        "toy-typecheck" => TestLevel.Level3,
        "trie" => TestLevel.Level3,
        "two-pass-assembler" => TestLevel.Level3,
        "typed-emitter" => TestLevel.Level3,
        "typed-router" => TestLevel.Level3,
        "undo-buffer" => TestLevel.Level3,
        "unicode-wrap" => TestLevel.Level3,
        "unit-measures" => TestLevel.Level3,
        "vfs-shell" => TestLevel.Level3,
        "visitor-ast" => TestLevel.Level3,
        "wire-protocol" => TestLevel.Level3,
        "workcell-schedule" => TestLevel.Level3,
        "xml-outline" => TestLevel.Level3,
        _ => TestLevel.Level4,
    });


    private const string KnownFailuresHeader =
        """
        # The corpus's programs that do not yet compile, run or print their expected.txt, each with
        # its first cause (engineering/typescript-evolution/phase-3/31-program-corpus.html):
        #   <program>: compile: <file>:<line>:<column>: <the first error diagnostic>
        #   <program>: crash: <the compiler's exception>
        #   <program>: run: exit <status>: <the VM's first line on stderr>
        #   <program>: output: line <n>: expected "...", got "..."   (or a count of missing lines)
        #   <program>: budget: instruction budget <limit> exhausted
        #   <program>: timeout: ... (wall-clock hang backstop)
        # ProgramCorpusTests holds every program to its line, and a program not listed to its
        # expected output. Re-record with RILL_TEST_TIER=all RILL_TS_PROGRAMS_RECORD=1 and review
        # the diff: a line that goes is a program that now passes.
        """;
}
