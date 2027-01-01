using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

public sealed class InstantiationBudgetTests(ITestOutputHelper output)
{
    [Fact]
    public void RequestsVerifyInLinearWork() => CheckLinear(3_000);

    // Building an image this large takes most of a minute.
    [Fact]
    [Trait("Tier", "Weekly")]
    public void ThirtyThousandRequestsVerifyInLinearWork() => CheckLinear(15_000);

    private void CheckLinear(int count)
    {
        var small = WorkFor(count);
        var large = WorkFor(2 * count);
        Assert.InRange(large.Verify, 1, small.Verify * 5 / 2);
        Assert.InRange(large.Read, 1, small.Read * 5 / 2);
    }

    [Fact]
    [Trait("Tier", "Weekly")]
    public void VerifierBudgetGrowsWithTheModule()
    {
        // The base allowance grows by 16 steps for each code byte and table entry.
        var small = Image(1_000);
        var large = Image(30_000);
        Assert.True(ModuleVerifier.WorkLimitFor(small) > ModuleVerifier.BaseWork);
        Assert.True(ModuleVerifier.WorkLimitFor(large) - ModuleVerifier.BaseWork >=
            29 * (ModuleVerifier.WorkLimitFor(small) - ModuleVerifier.BaseWork));
        Assert.True(ModuleVerifier.Verify(large).IsValid);
    }

    private static ModuleImage Image(int count)
    {
        var library = new ModuleIdentity("Library");
        var builder = new ModuleBuilder(new ModuleIdentity("Consumer"));
        builder.AddReference(new ModuleReference(new ModuleOrdinal(0), new ModuleIdentity("Prelude")));
        builder.AddReference(new ModuleReference(new ModuleOrdinal(1), library));
        var definition = new ModuleTypeIdentity.Nominal(library, new ModuleNamespace(["Contracts"]), "Value", 1);
        builder.InternType(definition);
        builder.AddImport(new ModuleImport.Type(new SymbolIdentity(
            new SymbolOwnerIdentity.Namespace(library, new ModuleNamespace(["Contracts"])),
            "Value", SymbolDeclarationKind.Type, 1), definition, new TypeContractFingerprint(1, 2, 3, 4)));
        for (var i = 0; i < count; i++)
        {
            var argument = new ModuleTypeIdentity.StringChoice([i.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
            builder.InternType(argument);
            builder.AddInstantiationRoot(builder.AddInstantiationRequest(new InstantiationRequest(
                new TemplateTargetIdentity.Type(definition),
                [new ModuleTypeReference.Closed(new ClosedModuleTypeUse(argument, ModuleNullability.Oblivious))])));
        }
        return builder.Build();
    }

    private (long Verify, long Read) WorkFor(int count)
    {
        var library = new ModuleIdentity("Library");
        var builder = new ModuleBuilder(new ModuleIdentity("Consumer"));
        builder.AddReference(new ModuleReference(new ModuleOrdinal(0), new ModuleIdentity("Prelude")));
        builder.AddReference(new ModuleReference(new ModuleOrdinal(1), library));
        var definition = new ModuleTypeIdentity.Nominal(library, new ModuleNamespace(["Contracts"]), "Value", 1);
        builder.InternType(definition);
        builder.AddImport(new ModuleImport.Type(new SymbolIdentity(
            new SymbolOwnerIdentity.Namespace(library, new ModuleNamespace(["Contracts"])),
            "Value", SymbolDeclarationKind.Type, 1), definition, new TypeContractFingerprint(1, 2, 3, 4)));
        for (var i = 0; i < count; i++)
        {
            var argument = new ModuleTypeIdentity.StringChoice([i.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
            builder.InternType(argument);
            builder.AddInstantiationRoot(builder.AddInstantiationRequest(new InstantiationRequest(
                new TemplateTargetIdentity.Type(definition),
                [new ModuleTypeReference.Closed(new ClosedModuleTypeUse(argument, ModuleNullability.Oblivious))])));
        }
        var image = builder.Build();
        var before = GC.GetAllocatedBytesForCurrentThread();
        var result = ModuleVerifier.Verify(image);
        var verify = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(result.IsValid, string.Join("\n", result.Errors.Take(5)));
        var overworked = ModuleVerifier.Verify(image with { Imports = [.. Enumerable.Repeat(image.Imports[0], 3_000_000 / count)] });
        Assert.Contains(overworked.Errors, error => error.Contains("verifier work budget", StringComparison.Ordinal));
        var bytes = ModuleContentDigest.Serialize(image);
        before = GC.GetAllocatedBytesForCurrentThread();
        Assert.NotNull(ModuleReader.Read(bytes));
        var read = GC.GetAllocatedBytesForCurrentThread() - before;
        output.WriteLine($"{count} requests allocated {verify:N0} bytes in verification and {read:N0} in reading.");
        return (verify, read);
    }
}
