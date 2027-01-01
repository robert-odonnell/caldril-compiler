using System.Buffers;
using System.Buffers.Binary;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

public sealed class RmodV6WriterTests
{
    private static readonly RmodSectionKind[] ReservedSections =
    [
        RmodSectionKind.Constants,
        RmodSectionKind.Debug,
        RmodSectionKind.Interfaces,
        RmodSectionKind.Globals,
        RmodSectionKind.Signatures,
        RmodSectionKind.ModuleInterface
    ];

    // spec: RMOD-ENVELOPE-001(1), RMOD-SECTIONS-001(1)
    [Fact]
    public void WriterEmitsOnlyTheSupportedProfileAndSectionSet()
    {
        var output = new ArrayBufferWriter<byte>();

        RmodV6Writer.Write(FragmentModuleFactory.CreateArithmetic(), output);

        Assert.Equal(
            RmodV6Catalog.RequiredFlags,
            BinaryPrimitives.ReadUInt16LittleEndian(output.WrittenSpan[6..]));
        var envelope = RmodV6EnvelopeDecoder.Decode(output.WrittenSpan);
        foreach (var reserved in ReservedSections)
            Assert.DoesNotContain(envelope.Sections, section => section.Kind == reserved);
        Assert.Equal("fragment.arithmetic", ModuleReader.Read(output.WrittenMemory).Identity.Value);
    }

    [Fact]
    public void WriterUsesStrictUtf8()
    {
        var builder = new ModuleBuilder(new ModuleIdentity("strict.utf8"));
        builder.InternString("\ud800");

        var error = Assert.Throws<InvalidOperationException>(
            () => RmodV6Writer.Write(builder.Build(), new ArrayBufferWriter<byte>()));

        Assert.Contains("valid UTF-8", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriterPublishesACompleteFileWithoutLeavingATemporaryFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"caldril-writer-{Guid.NewGuid():N}");
        var path = Path.Combine(directory, "module.rmod");

        try
        {
            await RmodV6Writer.WriteFileAsync(
                path,
                FragmentModuleFactory.CreateArithmetic(),
                CancellationToken.None);

            var bytes = await File.ReadAllBytesAsync(path, CancellationToken.None);
            Assert.Equal(RmodV6Catalog.Magic, BinaryPrimitives.ReadUInt32LittleEndian(bytes));
            Assert.Equal(RmodV6Catalog.RequiredFlags, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(6)));
            Assert.Empty(Directory.EnumerateFiles(directory, "*.tmp"));
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }
}
