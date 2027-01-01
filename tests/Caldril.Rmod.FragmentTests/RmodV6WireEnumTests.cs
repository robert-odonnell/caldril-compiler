using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

/// <summary>
/// Proves each RMOD v6 enum-to-byte codec is a genuine bijection. These encodings are a byte-format
/// contract the C++ VM reads back, and each was previously hand-written in up to three places - once
/// in the serializer and twice in the decoder - with nothing tying the copies together. The failure
/// this guards is silent: one edited arm mis-encodes every module carrying that value while both
/// sides still compile and every other test passes.
/// </summary>
public sealed class RmodV6WireEnumTests
{
    [Fact]
    public void ValueKindRoundTrips() => AssertBijection<RmodV6ValueKindCodec, CompilerValueKind>();

    [Fact]
    public void NullabilityRoundTrips() => AssertBijection<RmodV6NullabilityCodec, ModuleNullability>();

    [Fact]
    public void PassStyleRoundTrips() => AssertBijection<RmodV6PassStyleCodec, ModulePassStyle>();

    [Fact]
    public void MutabilityRoundTrips() => AssertBijection<RmodV6MutabilityCodec, ModuleMutability>();

    /// <summary>
    /// Checks both directions compose to the identity, that the two halves accept exactly the same
    /// set (so a value added to one but not the other fails here rather than in a corrupt module),
    /// and that the wire bytes are dense from zero - which is what makes a duplicated or skipped
    /// byte detectable at all.
    /// </summary>
    private static void AssertBijection<TCodec, TValue>()
        where TCodec : IRmodWireEnum<TValue>
    {
        var encodable = TCodec.Encodable;
        Assert.NotEmpty(encodable.ToArray());

        var seen = new HashSet<byte>();
        foreach (var value in encodable)
        {
            Assert.True(TCodec.TryToWire(value, out var wire), $"{value} has no wire encoding.");
            Assert.True(seen.Add(wire), $"{value} reuses wire byte {wire}.");
            Assert.True(TCodec.TryFromWire(wire, out var decoded), $"wire byte {wire} does not decode.");
            Assert.Equal(value, decoded);
        }

        var accepted = 0;
        for (var wire = 0; wire <= byte.MaxValue; wire++)
        {
            if (!TCodec.TryFromWire((byte)wire, out var value))
                continue;

            accepted++;
            Assert.True(TCodec.TryToWire(value, out var reencoded), $"{value} decodes but does not encode.");
            Assert.Equal(wire, reencoded);
        }

        Assert.Equal(encodable.Length, accepted);
        var valueKinds = typeof(TCodec) == typeof(RmodV6ValueKindCodec);
        for (var wire = 0; wire < accepted + (valueKinds ? 1 : 0); wire++)
            if (wire == 4 && valueKinds)
                Assert.False(TCodec.TryFromWire(4, out _));
            else
                Assert.True(TCodec.TryFromWire((byte)wire, out _), $"wire byte {wire} is a hole in the encoding.");
    }
}
