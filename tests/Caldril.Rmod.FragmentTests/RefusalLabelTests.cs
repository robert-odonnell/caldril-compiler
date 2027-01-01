using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

// A valid module is decoded without naming its fields, so a refusal must still say which one it is.
public sealed class RefusalLabelTests
{
    [Fact]
    public void ARefusedModuleNamesTheFunctionAndTheFieldAtFault()
    {
        var bytes = ModuleContentDigest.Serialize(FragmentModuleFactory.CreateDirectCall());
        var messages = OverwriteEveryIndex(bytes, RmodSectionKind.Functions);
        Assert.Contains("FUNCTIONS function 1 name string index 4294967295 is out of range.", messages);
        Assert.Contains("FUNCTIONS function 0 register 0 semantic type type index 4294967295 is out of range.", messages);
        Assert.Contains("FUNCTIONS function 1 signature return type type index 4294967295 is out of range.", messages);

        // The names a refusal needed are not kept for the next module, and nothing is left disabled.
        Assert.Equal(2, ModuleReader.Read(bytes).Functions.Length);
        Assert.Equal(messages, OverwriteEveryIndex(bytes, RmodSectionKind.Functions));
    }

    [Fact]
    public void AShortenedSectionNamesWhatWasBeingRead()
    {
        var bytes = ModuleContentDigest.Serialize(FragmentModuleFactory.CreateDirectCall());
        Assert.True(RmodV6EnvelopeDecoder.Decode(bytes).TryGetSection(RmodSectionKind.Functions, out var section));
        for (var size = 0u; size < section.Size; size++)
        {
            var message = Assert.Throws<InvalidDataException>(() => ModuleReader.Read(ModuleTestSections.Shorten(bytes, section, size))).Message;
            Assert.StartsWith("FUNCTIONS ", message, StringComparison.Ordinal);
            Assert.DoesNotContain("  ", message, StringComparison.Ordinal);
            Assert.DoesNotContain("reading .", message, StringComparison.Ordinal);
        }
    }

    private static List<string> OverwriteEveryIndex(byte[] bytes, RmodSectionKind kind)
    {
        Assert.True(RmodV6EnvelopeDecoder.Decode(bytes).TryGetSection(kind, out var section));
        var messages = new List<string>();
        // RMOD v10 FUNCTIONS stores indices as unsigned LEB128. Encode
        // uint.MaxValue in full so the reader reaches the index check.
        ReadOnlySpan<byte> index = [0xff, 0xff, 0xff, 0xff, 0x0f];
        for (var at = (int)section.Offset; at + index.Length <= section.EndOffset; at++)
        {
            var changed = bytes.ToArray();
            index.CopyTo(changed.AsSpan(at));
            // Some fields may hold any value, such as the ends of a debug span.
            if (Record.Exception(() => ModuleReader.Read(changed)) is { } refused)
                messages.Add(refused.Message);
        }
        return messages;
    }
}
