using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

public sealed class ReaderMemoizationTests
{
    [Fact]
    public void ForwardSharedDagPreservesUseNullabilityAndObjectSharing()
    {
        var leaf = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.String);
        var array = new ModuleTypeIdentity.Array(new(leaf, ModuleNullability.NonNullable));
        var tuple = new ModuleTypeIdentity.Tuple([
            new(array, ModuleNullability.Nullable), new(array, ModuleNullability.NonNullable)]);
        var builder = new ModuleBuilder(new ModuleIdentity("forward"));
        builder.InternType(tuple);
        builder.InternType(array);
        builder.InternType(leaf);
        var decoded = ModuleReader.Read(ModuleContentDigest.Serialize(builder.Build()));
        var root = Assert.IsType<ModuleTypeIdentity.Tuple>(decoded.Types.Values[0]);
        Assert.Same(root.Elements[0].Identity, root.Elements[1].Identity);
        Assert.Equal(ModuleNullability.Nullable, root.Elements[0].Nullability);
        Assert.Equal(ModuleNullability.NonNullable, root.Elements[1].Nullability);
        Assert.Same(decoded.Types.Values[2], Assert.IsType<ModuleTypeIdentity.Array>(root.Elements[0].Identity).Element.Identity);
    }

    [Fact]
    public void MemoKeysDistinguishFunctionModesAndLengthDelimitedNames()
    {
        var builder = new ModuleBuilder(new ModuleIdentity("memo.keys"));
        var leaf = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32);
        var use = new ClosedModuleTypeUse(leaf, ModuleNullability.Oblivious);
        builder.InternType(leaf);
        foreach (var passing in Enum.GetValues<ModulePassStyle>())
            foreach (var mutability in Enum.GetValues<ModuleMutability>())
                builder.InternType(new ModuleTypeIdentity.Function(use, [new(use, passing, mutability)]));
        builder.InternType(new ModuleTypeIdentity.Nominal(new("module"), new(["a:b", "c"]), "name", 0));
        builder.InternType(new ModuleTypeIdentity.Nominal(new("module"), new(["a", "b:c"]), "name", 0));
        builder.InternType(new ModuleTypeIdentity.Nominal(new("module"), new(["a", "b:c"]), "name", 1));
        var expected = builder.Build();
        var decoded = ModuleReader.Read(ModuleContentDigest.Serialize(expected));
        Assert.Equal(expected.Types.Values.Length, decoded.Types.Values.Length);
        Assert.Equal(expected.Types.Values.Select(t => TypeContractFingerprintBuilder.EncodeClosedUse(new(t, ModuleNullability.Oblivious))),
            decoded.Types.Values.Select(t => TypeContractFingerprintBuilder.EncodeClosedUse(new(t, ModuleNullability.Oblivious))));
    }

    [Fact]
    public void ReaderCacheIsLocalToOneModule()
    {
        byte[] Encode(ModuleBuiltInType kind)
        {
            var builder = new ModuleBuilder(new ModuleIdentity("module"));
            var leaf = new ModuleTypeIdentity.BuiltIn(kind);
            builder.InternType(new ModuleTypeIdentity.Array(new(leaf, ModuleNullability.Oblivious)));
            builder.InternType(leaf);
            return ModuleContentDigest.Serialize(builder.Build());
        }
        var first = ModuleReader.Read(Encode(ModuleBuiltInType.Int32));
        var second = ModuleReader.Read(Encode(ModuleBuiltInType.String));
        Assert.Equal(ModuleBuiltInType.Int32, Assert.IsType<ModuleTypeIdentity.BuiltIn>(
            Assert.IsType<ModuleTypeIdentity.Array>(first.Types.Values[0]).Element.Identity).Kind);
        Assert.Equal(ModuleBuiltInType.String, Assert.IsType<ModuleTypeIdentity.BuiltIn>(
            Assert.IsType<ModuleTypeIdentity.Array>(second.Types.Values[0]).Element.Identity).Kind);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RepeatedAndCyclicWireIdentitiesCannotBypassMemoValidation(bool cycle)
    {
        var builder = new ModuleBuilder(new ModuleIdentity("memo.invalid"));
        var leaf = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.String);
        builder.InternType(leaf);
        builder.InternType(new ModuleTypeIdentity.Array(new(leaf, ModuleNullability.NonNullable)));
        builder.InternType(new ModuleTypeIdentity.Array(new(leaf, ModuleNullability.Nullable)));
        var bytes = ModuleContentDigest.Serialize(builder.Build());
        var envelope = RmodV6EnvelopeDecoder.Decode(bytes);
        Assert.True(envelope.TryGetSection(RmodSectionKind.Types, out var section));
        var offset = checked((int)section.Offset);
        if (cycle) bytes[offset + 6] = 1; // Array type 1 now refers to itself.
        else bytes[checked((int)section.EndOffset) - 1] = (byte)ModuleNullability.NonNullable;
        var error = Assert.Throws<InvalidDataException>(() => ModuleReader.Read(bytes));
        Assert.Contains(cycle ? "cyclic" : "duplicate structural", error.Message, StringComparison.Ordinal);
    }
}
