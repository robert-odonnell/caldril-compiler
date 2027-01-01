namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ExercismCorpusTests(ExercismCorpusTests.ExercismRuns runs) : IClassFixture<ExercismCorpusTests.ExercismRuns>
{
    private static readonly TypeScriptCorpus Corpus = new("Exercism", "RILL_TS_EXERCISM", "Exercism",
        """
        # Exercism TypeScript projects that fail to compile or print expected.txt on the native VM.
        # Each line records the first cause as <exercise>: <cause>. Re-record with RILL_TEST_TIER=all RILL_TS_EXERCISM_RECORD=1.
        """, recordTraps: true);

    // A class, an array program and a text program stand for the corpus in the everyday tier.
    public static TheoryData<string> Exercises() => Corpus.Cases(null, ["bank-account", "matrix", "say"]);

    [Theory]
    [MemberData(nameof(Exercises))]
    public Task ExercisePrintsItsExpectedOutput(string exercise) => Corpus.CheckAsync(runs, exercise);

    public static TheoryData<string> Originals() => Corpus.Cases(TypeScriptCorpus.Original, ["allergies"]);

    [Theory]
    [MemberData(nameof(Originals))]
    public Task VerbatimSolutionBehavesAsRecorded(string exercise) => Corpus.CheckOriginalAsync(OriginalLevel(exercise), exercise);

    // spec: CMP-HIL-005(6). Exercise runtime checks on the original indexed reads and writes.
    private static TestLevel OriginalLevel(string exercise) => exercise switch
    {
        "bowling" or "connect" or "crypto-square" or "sieve" => TestLevel.Level3,
        "kindergarten-garden" or "robot-name" => TestLevel.Level3,
        _ => TestLevel.Level4,
    };

    [Fact]
    public void KnownFailuresNameExercisesOfTheCorpus()
    {
        Corpus.CheckFailureList(minimumCount: 113);
        Assert.Equal(50, Corpus.ProgramNames(TypeScriptCorpus.Original).Length);
    }

    public sealed class ExercismRuns() : TypeScriptCorpusRuns(Corpus, static name => name switch
    {
        // These programs rely on runtime checks for operations such as indexed reads.
        "alphametics" => TestLevel.Level3,
        "bowling" => TestLevel.Level3,
        "crypto-square" => TestLevel.Level3,
        "diffie-hellman" => TestLevel.Level3,
        "kindergarten-garden" => TestLevel.Level3,
        "list-ops" => TestLevel.Level3,
        "poker" => TestLevel.Level3,
        "react" => TestLevel.Level3,
        "rectangles" => TestLevel.Level3,
        "robot-name" => TestLevel.Level3,
        "run-length-encoding" => TestLevel.Level3,
        "saddle-points" => TestLevel.Level3,
        "spiral-matrix" => TestLevel.Level3,
        "state-of-tic-tac-toe" => TestLevel.Level3,
        "word-search" => TestLevel.Level3,
        _ => TestLevel.Level4,
    });
}
