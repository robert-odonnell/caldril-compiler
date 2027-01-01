using Caldril.Modules;
using Caldril.Bytecode;

namespace Caldril.Compiler.Tests.Vm;

public sealed class ImportHashTests
{
    // spec: RMOD-DEPENDENCY-001(2), RMOD-DEPENDENCY-001(4), VM-LOAD-012(1)
    // spec: CMP-IR-020(1), CMP-IR-020(2)
    [Fact]
    public async Task MatchingDirectAndTransitiveImportsRun()
    {
        using var modules = new ModuleChain();
        // app is given Std, middle and leaf in that order and names nothing of Std or leaf, yet it
        // lists each once, in the order given, and pins each of them.
        var app = ModuleReader.Read(await File.ReadAllBytesAsync(modules.ModulePath("app")));
        Assert.Equal(["Prelude", "Std", "middle", "leaf"], app.References.Select(reference => reference.Identity.Value));
        Assert.Equal([0U, 1U, 2U, 3U], app.References.Select(reference => reference.Ordinal.Value));
        Assert.Equal([1U, 2U, 3U], app.DependencyDigests.Select(pin => pin.Ordinal.Value).Where(ordinal => ordinal != 0));
        var run = await modules.RunAsync("app");
        Assert.Equal(42, run.ExitCode);
        Assert.Empty(run.StandardError);
    }

    // spec: VM-LOAD-012(2), RMOD-DEPENDENCY-001(4), CMP-DRIVER-001(2), CMP-DRIVER-001(3)
    [Theory]
    [InlineData("Prelude", "app")]
    [InlineData("Prelude", "Std")]
    [InlineData("Std", "app")]
    [InlineData("Std", "middle")]
    [InlineData("leaf", "app")]
    [InlineData("leaf", "middle")]
    [InlineData("middle", "app")]
    public async Task ChangedProviderRefusesUnchangedImporter(string provider, string importer)
    {
        using var modules = new ModuleChain();
        var path = modules.ModulePath(provider);
        var before = await File.ReadAllBytesAsync(path);
        // RMOD-DEPENDENCY-001(3): even a metadata-only change gives the provider a new pin.
        var image = ModuleReader.Read(before);
        Assert.Null(image.Declarations);
        var after = ModuleContentDigest.Serialize(image with { Declarations = new(DeclarationsLanguage.TypeScript, [new("test", "test")]) });
        await File.WriteAllBytesAsync(path, after);
        if (importer != "app")
        {
            // Let the root match this provider so the next module checks its own stale pin.
            var appPath = modules.ModulePath("app");
            var app = ModuleReader.Read(await File.ReadAllBytesAsync(appPath));
            var ordinal = app.References.Single(reference => reference.Identity.Value == provider).Ordinal;
            app = app with { DependencyDigests = [.. app.DependencyDigests.Select(pin => pin.Ordinal == ordinal
                ? pin with { Sha256 = [.. ModuleContentDigest.Compute(after)] } : pin)] };
            await File.WriteAllBytesAsync(appPath, ModuleContentDigest.Serialize(app));
        }
        var run = await modules.RunAsync("app");
        Assert.NotEqual(42, run.ExitCode);
        Assert.Contains("ImportDigestMismatch", run.StandardError);
        Assert.Contains("importing module " + importer, run.StandardError);
        Assert.Contains("imported module " + provider, run.StandardError);
        Assert.Contains(Convert.ToHexStringLower(ModuleContentDigest.Compute(before)), run.StandardError);
        Assert.Contains(Convert.ToHexStringLower(ModuleContentDigest.Compute(after)), run.StandardError);
    }

    // spec: VM-LOAD-012(3), RMOD-DEPENDENCY-001(5)
    [Fact]
    public async Task MissingDigestsRefuseImporter()
    {
        using var modules = new ModuleChain();
        var path = modules.ModulePath("middle");
        var image = ModuleReader.Read(await File.ReadAllBytesAsync(path));
        // Re-pin app to this exact old middle so rejection reaches the missing table.
        var bytes = ModuleContentDigest.Serialize(image with { DependencyDigests = [] });
        await File.WriteAllBytesAsync(path, bytes);
        var appPath = modules.ModulePath("app");
        var app = ModuleReader.Read(await File.ReadAllBytesAsync(appPath));
        var ordinal = app.References.Single(reference => reference.Identity.Value == "middle").Ordinal;
        app = app with { DependencyDigests = [.. app.DependencyDigests.Select(pin => pin.Ordinal == ordinal
            ? pin with { Sha256 = [.. ModuleContentDigest.Compute(bytes)] } : pin)] };
        await File.WriteAllBytesAsync(appPath, ModuleContentDigest.Serialize(app));
        var run = await modules.RunAsync("app");
        Assert.Contains("ImportDigestMissing", run.StandardError);
        Assert.Contains("importing module middle", run.StandardError);
    }

    // spec: VM-LOAD-012(2), RMOD-DEPENDENCY-001(4)
    [Fact]
    public async Task RecompiledTransitiveBodyRefusesStaleImporter()
    {
        using var modules = new ModuleChain();
        // leaf again with another body, and app compiled against that leaf; middle still pins the first.
        VmProgram.PublishModule("import-chain/changed-leaf", modules.Directory, "leaf");
        VmProgram.PublishModule("import-chain/changed-app", modules.Directory, "app");
        var run = await modules.RunAsync("app");
        Assert.Contains("ImportDigestMismatch: importing module middle imported module leaf", run.StandardError);
    }

    // spec: VM-LOAD-012(2), RMOD-DEPENDENCY-001(4)
    [Fact]
    public async Task ChangedStdBodyWithTheSameExportContractIsRefused()
    {
        using var modules = new ModuleChain();
        var path = modules.ModulePath("Std");
        var image = ModuleReader.Read(await File.ReadAllBytesAsync(path));
        var function = image.Functions.First(item => item.Body.Code.Length >= 7 &&
            item.Body.Code[0] == (byte)OpCode.I32Const);
        var code = function.Body.Code.ToArray();
        code[3] ^= 1; // Change only the first integer constant's immediate.
        image = image with { Functions = [.. image.Functions.Select(item => item == function
            ? item with { Body = item.Body with { Code = [.. code] } } : item)] };
        await File.WriteAllBytesAsync(path, ModuleContentDigest.Serialize(image));
        var run = await modules.RunAsync("app");
        Assert.Contains("ImportDigestMismatch: importing module app imported module Std", run.StandardError);
    }

    // app imports middle, which imports leaf; leaf's one function returns 42.
    private sealed class ModuleChain : IDisposable
    {
        private readonly VmProgram.TemporaryDirectory directory = new();

        internal ModuleChain()
        {
            VmProgram.Publish("import-chain/leaf", directory.Path);
            VmProgram.PublishModule("import-chain/middle", directory.Path);
            VmProgram.PublishModule("import-chain/app", directory.Path);
        }

        internal string Directory => directory.Path;

        internal string ModulePath(string module) => Path.Combine(directory.Path, module + ".rmod");

        internal Task<VmProgram.ToolRun> RunAsync(string module) =>
            VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-run.exe"), ModulePath(module), true);

        public void Dispose() => directory.Dispose();
    }
}
