using Caldril.TypeScript.Frontend.Tests.Core;

namespace Caldril.TypeScript.Frontend.Tests.Wanted;

// Use the file and intent as the stable name of each example, independent of retired rule numbers.
// Entries in not-yet.txt must still fail. A working example must leave that list.
public sealed class WantedTests
{
    private static readonly string Directory = Path.Combine(AppContext.BaseDirectory, "Wanted");

    private static readonly Lazy<Dictionary<string, CoreCase>> Cases = new(static () => System.IO.Directory.EnumerateFiles(Directory, "*.ts").Order(StringComparer.Ordinal)
        .SelectMany(static path => CoreCase.Read(Path.GetFileNameWithoutExtension(path), File.ReadAllText(path))).ToDictionary(static @case => @case.Area + "/" + @case.Intent, StringComparer.Ordinal));

    private static readonly Lazy<HashSet<string>> NotYet = new(static () => File.ReadLines(Path.Combine(Directory, "not-yet.txt"))
        .Select(static line => line.Trim()).Where(static line => line.Length != 0 && !line.StartsWith('#')).ToHashSet(StringComparer.Ordinal));

    public static TheoryData<string> Examples => [.. Cases.Value.Keys];

    [Theory]
    [MemberData(nameof(Examples))]
    public async Task TheFormWorksOrIsListed(string example)
    {
        var @case = Cases.Value[example];
        var problem = (await new CoreRunner(@case.Area, [@case]).RunAsync())[@case];
        if (NotYet.Value.Contains(example))
            Assert.True(problem is not null, $"{example} is built: take it out of not-yet.txt");
        else
            Assert.True(problem is null, $"Wanted/{@case.Area}.ts:{@case.Line} {@case.Name}\n  {problem}");
    }

    [Fact]
    public void EveryListedExampleHasACase() =>
        Assert.DoesNotContain(NotYet.Value, static example => !Cases.Value.ContainsKey(example));
}
