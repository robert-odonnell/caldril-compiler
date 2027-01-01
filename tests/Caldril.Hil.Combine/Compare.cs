using System.Collections.Immutable;
using System.Globalization;
using Caldril.Backend.Emission;
using Caldril.Hil.Run;
using Caldril.Hosting;
using Caldril.Modules;
using Caldril.TypeScript.Frontend;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Frontend.HilLowering;

namespace Caldril.Hil.Combine;

internal sealed record Observation(string Kind, string Reason = "", string Printed = "")
{
    internal bool Differs => Kind is "different" or "trap" or "compiler";
}

internal sealed record Comparison(string Expected, Observation Two, Observation Four)
{
    internal Comparison(Observation both) : this("", both, both) { }
    internal Observation At(int level) => level == 2 ? Two : Four;
}

internal sealed partial class Compare(string runtime)
{
    private readonly ImmutableArray<TypeScriptSourceFile> library =
        TypeScriptDeclarations.Read(TypeScriptDeclarations.Directory, "lib.esnext.full.d.ts", required: true);
    private readonly TypeScriptLibrary linked = TypeScriptLibrary.Load(runtime);

    // Share the standard declarations and the checker. A pair of files
    // only refers to its own names and never runs another seed's code.
    // spec: CMP-HIL-028(2)
    internal IEnumerable<(Sample Sample, Comparison Result)> Batch(Sample[] samples)
    {
        var sources = samples.SelectMany(s => s.Sources()).ToImmutableArray();
        var whole = HilCompiler.Compile("Combine", sources, library);
        if (whole.Differences.Count > 0) throw new InvalidOperationException(whole.Differences[0]);
        var modules = whole.Modules.ToDictionary(m => m.File, StringComparer.Ordinal);
        foreach (var sample in samples)
        {
            var program = new Program("Combine", [.. sample.Sources().Select(f => modules[f.Path])]);
            foreach (var issue in whole.Refused)
                if (program.Modules.Any(m => m.File == issue.At.File)) program.Refused.Add(issue);
            yield return (sample, Check(program, sample));
        }
    }

    // spec: CMP-HIL-028(3)
    private Comparison Check(Program program, Sample sample)
    {
        var entry = sample.Entry;
        if (program.Modules.SelectMany(m => m.Errors).FirstOrDefault() is { } error)
            return new(new("invalid", error.Code + " " + error.Message));
        if (program.Refused.Count > 0) return new(new("not built", program.Refused[0].Message));
        if (Verifier.Check(program) is [var failure, ..]) return new(new("invalid HIL", failure));

        using var output = new StringWriter(CultureInfo.InvariantCulture);
        var run = Runner.RunOnCurrentThread(program, output, new(Steps: 1_000_000, Seconds: 2), [entry], new() { Seed = 1 });
        var expected = output.ToString();
        if (run.Error != null) return new(new("interpreter", run.Error, expected));

        // The level selects bans. Once these pass, both levels use
        // exactly the same lowering and emitted module.
        var bans = program.Ops.SelectMany(pair => Bans.Refusals(pair.Op, 4)).DistinctBy(b => b.Name).ToArray();
        Observation Level(int level, Observation accepted)
        {
            var names = bans.Where(b => b.IsRefusedAt(level)).Select(b => b.Name).Order(StringComparer.Ordinal).ToArray();
            return names.Length == 0 ? accepted : new("ban", string.Join(",", names));
        }

        Observation Compile(Func<Observation> build)
        {
            try { return build(); }
            catch (Caldril.Core.CompilerInvariantException error) { return new("compiler", error.Message); }
        }

        if (sample.Plan?.Link == Link.Published)
        {
            Observation Build(int level) => bans.Any(b => b.IsRefusedAt(level))
                ? Level(level, new("ban")) : Compile(() => Project(sample, expected, level));
            return new(expected, Build(2), Build(4));
        }
        var result = bans.Any(b => b.IsRefusedAt(2)) ? new Observation("ban") : Compile(() => Execute(program, entry, expected, sample.SmallHeap));
        return new(expected, Level(2, result), Level(4, result));
    }

    private Observation Execute(Program program, string entry, string expected, bool smallHeap)
    {
        var (typed, missing) = ProgramLowering.Lower(program, entry, linked);
        if (typed == null) return new("not built", missing.Keys.First());
        var image = ModuleEmitter.Emit(typed with
        {
            SourceNames = [.. program.Modules.Select(m => m.File)],
            DeferDebugDocuments = true,
        });
        return Run(image, expected, smallHeap);
    }

    // spec: CMP-HIL-028(6)
    private static Observation Run(ModuleImage image, string expected, bool smallHeap)
    {
        Observation observed;
        try
        {
            observed = new Machine().Run(ModuleContentDigest.Serialize(image), smallHeap);
        }
        catch (RillException error)
        {
            return new("trap", "VM load or entry", error.Message);
        }
        if (observed.Kind != "returned") return observed;
        return observed with { Kind = expected == observed.Printed ? "match" : "different" };
    }
}
