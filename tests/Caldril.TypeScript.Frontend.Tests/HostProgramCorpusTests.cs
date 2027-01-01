namespace Caldril.TypeScript.Frontend.Tests;

public sealed class HostProgramCorpusTests
{
    private static readonly TypeScriptCorpus Corpus = new("HostPrograms", "RILL_TS_HOST", "HostProgram", "");

    public static TheoryData<string> Originals() => Corpus.Cases(TypeScriptCorpus.Original, Corpus.ProgramNames(TypeScriptCorpus.Original)[..2]);

    public static TheoryData<string> Profiles() => Corpus.Cases(TypeScriptCorpus.Profile, Corpus.ProgramNames(TypeScriptCorpus.Profile)[..2]);

    [Theory]
    [MemberData(nameof(Originals))]
    public Task NodeProgramIsRefusedAsRecorded(string program) => Corpus.CheckOriginalAsync(TestLevel.Level4, program);

    [Theory]
    [MemberData(nameof(Profiles))]
    public Task ProfileProgramPrintsItsExpectedOutput(string program) => Corpus.CheckProfileAsync(TestLevel.Level4, program);
}
