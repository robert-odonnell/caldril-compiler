using Caldril.Compiler.Driver;
using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.Compiler.Tests.Driver;

public sealed class RmodV6ArtifactWriterTests
{
    // spec: CMP-DRIVER-001(1), CMP-DRIVER-001(3)
    [Fact]
    public async Task DriverRuleAtomicPublicationReplacesTheDestinationOnlyAfterSerializationSucceeds()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"caldril-driver-writer-{Guid.NewGuid():N}");
        var outputPath = Path.Combine(directory, "app.rmod");
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(outputPath, "original");
        var invalid = new ModuleImage(
            Identity: new Caldril.Modules.ModuleIdentity("invalid"),
            References: default,
            Strings: null!,
            Types: null!,
            Functions: default,
            Templates: default,
            TypeTemplates: default,
            Instantiations: null!,
            InstantiationRoots: default,
            Imports: default,
            Tokens: null!,
            Closures: default,
            TypeLayouts: null!,
            DispatchTables: null!,
            Contract: new ModuleContract([], [], []));
        var writer = new RmodV6ArtifactWriter();

        try
        {
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => writer.WriteAsync(outputPath, invalid, CancellationToken.None).AsTask());

            Assert.Equal("original", await File.ReadAllTextAsync(outputPath));
            Assert.Equal(outputPath, Assert.Single(Directory.EnumerateFiles(directory)));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    // spec: CMP-DRIVER-001(2)
    [Fact]
    public async Task DriverRuleAtomicPublicationPublishesACompleteRmodAndCleansItsTemporaryFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"caldril-driver-writer-{Guid.NewGuid():N}");
        var outputPath = Path.Combine(directory, "app.rmod");
        var image = new ModuleBuilder(new Caldril.Modules.ModuleIdentity("app")).Build();
        var writer = new RmodV6ArtifactWriter();

        try
        {
            await writer.WriteAsync(outputPath, image, CancellationToken.None);

            var bytes = await File.ReadAllBytesAsync(outputPath);
            Assert.Equal("RMOD", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
            Assert.Equal(
                RmodV6Catalog.RequiredFlags,
                RmodV6EnvelopeDecoder.Decode(bytes).Flags);
            Assert.Equal(image.Identity, ModuleReader.Read(bytes).Identity);
            Assert.Equal(outputPath, Assert.Single(Directory.EnumerateFiles(directory)));
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }
}
