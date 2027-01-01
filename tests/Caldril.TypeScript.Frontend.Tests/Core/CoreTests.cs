using System.Globalization;

namespace Caldril.TypeScript.Frontend.Tests.Core;

// The core set: one small program for each rule and for each kind of fault found so far, in Core/*.ts (CoreCase says
// how they are written). The cases of an area share their compiles and runs (CoreRunner).
public sealed class CoreTests(ITestOutputHelper output)
{
    private static readonly string Directory = Path.Combine(AppContext.BaseDirectory, "Core");

    private static readonly string[] Areas = [.. System.IO.Directory.EnumerateFiles(Directory, "*.ts")
        .Select(static path => Path.GetFileNameWithoutExtension(path)).Order(StringComparer.Ordinal)];

    public static TheoryData<string> AreaNames => [.. Areas];

    private static IReadOnlyList<CoreCase> Cases(string area) => [.. CoreCase.Read(area, File.ReadAllText(Path.Combine(Directory, area + ".ts")))];

    // Each independent graph publishes its own libraries before linking.
    private static readonly Dictionary<(string Area, int Line), CoreCase> Modules = Areas.SelectMany(Cases)
        .Where(static c => c.MultiModule).ToDictionary(static c => (c.Area, c.Line));

    public static TheoryData<string, int> ModuleCases => new(Modules.Keys);

    [Theory]
    [MemberData(nameof(ModuleCases))]
    public async Task MultiModuleCaseHolds(string area, int line)
    {
        var item = Modules[(area, line)];
        var results = await new CoreRunner(area, [item]).RunAsync();
        Assert.True(results[item] == null, $"Core/{area}.ts:{line} {item.Name}\n  {results[item]}");
    }

    [Theory]
    [MemberData(nameof(AreaNames))]
    public async Task EveryCaseOfTheAreaHolds(string area)
    {
        var cases = Cases(area).Where(static c => !c.MultiModule).ToList();
        Assert.NotEmpty(cases);
        var runner = new CoreRunner(area, cases);
        var results = await runner.RunAsync();
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{area}: {cases.Count} cases, {runner.Compilations} compiles, {runner.Runs} runs, {runner.Time.TotalSeconds:0.0} s"));
        var failed = cases.Where(@case => results[@case] is not null).ToList();
        Assert.True(failed.Count == 0, $"{failed.Count} of {cases.Count} cases fail.\n" + string.Join("\n", failed.Select(@case => $"Core/{area}.ts:{@case.Line} {@case.Name}\n  {results[@case]}")));
    }
}
