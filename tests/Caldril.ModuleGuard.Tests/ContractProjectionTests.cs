using Caldril.Modules;

namespace Caldril.ModuleGuard.Tests;

// Emitted modules with different table indices project identically. Changes to exported
// signatures, dispatch slots, layouts and errors remain visible.
//
// Probe.rmod exports a struct, a class with two virtual methods, an error and a function with two
// parameters; ProbeRenumbered.rmod is the same module with one more private function before them.
// They were compiled from Caldril, whose compiler is no longer in this repository.
public sealed class ContractProjectionTests
{
    [Fact]
    public async Task RenumberedTablesProjectTheSameContract()
    {
        var plain = await ReadAsync("Probe");
        var renumbered = await ReadAsync("ProbeRenumbered");
        Assert.False(plain.AsSpan().SequenceEqual(renumbered), "The helper must change the module's bytes.");
        var before = ModuleReader.Read(plain);
        var after = ModuleReader.Read(renumbered);
        Assert.NotEqual(Exported(before, "bump"), Exported(after, "bump"));
        var projection = ContractProjection.Project(before);
        Assert.Null(JsonDifference.First(projection, ContractProjection.Project(after)));
        Assert.Equal(
            ["projection", "module", "references", "moduleInit", "declarations", "exports", "layouts", "dispatch",
             "genericDispatch", "typeTemplates", "errorCodes", "tokens", "natives", "nativeTypes", "nativeInterfaceBases", "conformance",
             "sources"],
            projection.Select(p => p.Key));
        Assert.Empty(projection["references"]!.AsArray());
        Assert.Single(projection["sources"]!.AsArray());
    }

    [Fact]
    public async Task EachSeededMutationIsTheFirstDifference()
    {
        var image = ModuleReader.Read(await ReadAsync("Probe"));

        var pair = TypeId(image, "Pair");
        var layout = image.TypeLayouts[pair];
        Assert.Equal(2, layout.Fields.Length);
        var swapped = layout with { Fields = [layout.Fields[0] with { Offset = layout.Fields[1].Offset }, layout.Fields[1] with { Offset = layout.Fields[0].Offset }] };
        var swappedImage = image with { TypeLayouts = image.TypeLayouts.SetItem(pair, swapped) };
        var fields = $"$.layouts[\"{ContractProjection.TypeText(image.Types[pair])}\"].fields";
        Detected(image, swappedImage, $"{fields}[0].offset");
        Assert.Equal([$"{fields}[0].offset", $"{fields}[1].offset"],
            JsonDifference.All(ContractProjection.Project(image), ContractProjection.Project(swappedImage)).Select(difference => difference.Path));

        var shape = TypeId(image, "Shape");
        var table = image.DispatchTables[shape];
        var first = table.VTable.IndexOf(table.VTable.First(t => t is ModuleDispatchTarget.Local));
        Assert.True(table.VTable[first + 1] is ModuleDispatchTarget.Local && table.VTable[first] != table.VTable[first + 1]);
        var reordered = table with { VTable = table.VTable.SetItem(first, table.VTable[first + 1]).SetItem(first + 1, table.VTable[first]) };
        Detected(image, image with { DispatchTables = image.DispatchTables.SetItem(shape, reordered) },
            $"$.dispatch[\"{ContractProjection.TypeText(image.Types[shape])}\"].vtable[{first}].target");

        var bump = image.Contract.Callables.Single(c => c.Identity.Name == "bump");
        Assert.Equal(ModulePassStyle.Value, bump.Signature.Parameters[0].Passing);
        var byReference = bump with { Signature = bump.Signature with { Parameters = bump.Signature.Parameters.SetItem(0, bump.Signature.Parameters[0] with { Passing = ModulePassStyle.RefMut }) } };
        Detected(image, image with { Contract = image.Contract with { Callables = image.Contract.Callables.Replace(bump, byReference) } },
            $"$.exports.callables[\"{ContractProjection.Symbol(bump.Identity)}\"].signature.parameters[0].passing");

        var broken = image.ErrorCodes.IndexOf(image.ErrorCodes.OfType<ErrorCodeEntry.Definition>().Single(d => d.Identity.Name == "Broken"));
        var code = (ErrorCodeEntry.Definition)image.ErrorCodes[broken];
        Assert.True(code.IsExported);
        Detected(image, image with { ErrorCodes = image.ErrorCodes.SetItem(broken, code with { IsExported = false }) },
            $"$.errorCodes[{broken}].exported");
    }

    private static void Detected(ModuleImage image, ModuleImage mutated, string path)
    {
        var difference = JsonDifference.First(ContractProjection.Project(image), ContractProjection.Project(mutated));
        Assert.NotNull(difference);
        Assert.Equal(path, difference.Path);
    }

    private static ModuleTypeId TypeId(ModuleImage image, string name) => ModuleTypeId.FromValue(1 + image.Types.Values
        .Select((type, index) => (type, index)).Single(t => t.type is ModuleTypeIdentity.Nominal nominal && nominal.Name == name).index);

    private static uint Exported(ModuleImage image, string name) =>
        ((ExportedCallableBody.Function)image.Contract.Callables.Single(c => c.Identity.Name == name).Body).Index.Value;

    private static Task<byte[]> ReadAsync(string module) =>
        File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", module + ".rmod"), TestContext.Current.CancellationToken);
}
