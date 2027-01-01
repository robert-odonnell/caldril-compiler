using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

public sealed class RelocatingStoresFlagTests
{
    // spec: RMOD-ENVELOPE-001(2)
    [Theory]
    [InlineData(0x0003)]
    [InlineData(0x0007)]
    public void TheHeaderHasExactlyTheRequiredFlags(ushort flags)
    {
        var file = ModuleContentDigest.Serialize(FragmentModuleFactory.CreateHello());
        Assert.Equal(3, file[6] | (file[7] << 8));
        file[6] = (byte)flags;
        if (flags == 3)
            Assert.Equal(flags, RmodV6EnvelopeDecoder.Decode(file).Flags);
        else
            Assert.Throws<InvalidDataException>(() => ModuleReader.Read(file));
    }
}
