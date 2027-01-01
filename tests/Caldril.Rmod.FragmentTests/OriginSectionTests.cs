using System.Buffers.Binary;
using System.Collections.Concurrent;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

public sealed class OriginSectionTests
{
    internal static ModuleImage WithOrigins() => FragmentModuleFactory.CreateHello() with
    {
        Origins =
        [
            new(new("alpha"), [.. Enumerable.Repeat((byte)1, 32)], ModuleInitializationEffect.Inert,
                ["model.ts", "path/extra.ts"]),
            new(new("@scope/beta"), [.. Enumerable.Repeat((byte)2, 32)], ModuleInitializationEffect.Effectful,
                ["model.ts"]),
        ],
    };

    // spec: RMOD-ORIGINS-001
    [Fact]
    public void LibraryScopesAndDigestsSurviveRoundTripAndContributeToImageDigest()
    {
        var image = WithOrigins();
        var bytes = ModuleContentDigest.Serialize(image);
        var read = ModuleReader.Read(bytes);
        Assert.Equal(image.Origins.Length, read.Origins.Length);
        foreach (var (expected, actual) in image.Origins.Zip(read.Origins))
        {
            Assert.Equal(expected.Identity, actual.Identity);
            Assert.Equal(expected.Effect, actual.Effect);
            Assert.Equal(expected.Files, actual.Files);
            Assert.Equal(expected.Digest, actual.Digest);
        }
        Assert.Equal(bytes, ModuleContentDigest.Serialize(read));
        var changed = image with
        {
            Origins = [image.Origins[0] with { Digest = image.Origins[1].Digest }, image.Origins[1]],
        };
        Assert.NotEqual(ModuleContentDigest.Compute(bytes), ModuleContentDigest.Compute(ModuleContentDigest.Serialize(changed)));
        Assert.Empty(read.References);
    }

    // spec: RMOD-ORIGINS-001
    [Fact]
    public void DuplicateOrdinaryFunctionsAreRefusedEvenWhenTheirScopesWereBuiltSeparately()
    {
        var image = WithOrigins();
        var function = image.Functions[0];
        var owner = new SymbolOwnerIdentity.Namespace(image.Identity, new(["alpha/model.ts"]));
        var first = function with { Identity = function.Identity with { Owner = owner } };
        var other = first with
        {
            Identity = first.Identity with { Owner = owner with { Path = new(["alpha/model.ts"]) } },
        };
        var duplicate = image with { Functions = [first, other] };
        Assert.Contains(ModuleVerifier.Verify(duplicate).Errors,
            error => error.Contains("duplicates ordinary function identity", StringComparison.Ordinal));
        Assert.Throws<InvalidOperationException>(() => ModuleContentDigest.Serialize(duplicate));

        var distinct = other with
        {
            Identity = other.Identity with { Owner = owner with { Path = new(["@scope/beta/model.ts"]) } },
        };
        Assert.True(ModuleVerifier.Verify(image with { Functions = [first, distinct] }).IsValid);
    }

    // spec: RMOD-ORIGINS-001
    [Fact]
    public void WriterRefusesUnusableIdentitiesAndAmbiguousScopes()
    {
        var image = WithOrigins();
        var first = image.Origins[0];
        foreach (var invalid in new[]
        {
            first with { Identity = default },
            first with { Identity = image.Origins[1].Identity }, first with { Digest = [1, 2] },
            first with { Files = [] }, first with { Files = [""] }, first with { Files = ["a.ts", "a.ts"] },
            first with { Identity = new("@scope"), Files = ["beta/model.ts"] },
            first with { Effect = (ModuleInitializationEffect)2 },
        })
        {
            var bad = image with { Origins = [invalid, image.Origins[1]] };
            Assert.Contains(ModuleVerifier.Verify(bad).Errors, error => error.Contains("ORIGINS", StringComparison.Ordinal));
            Assert.Throws<InvalidOperationException>(() => ModuleContentDigest.Serialize(bad));
        }
    }

    // spec: RMOD-ORIGINS-001
    [Fact]
    public async Task ReaderAndLoaderRejectDamagedLibrariesEvenWithoutReachableCode()
    {
        var image = WithOrigins();
        var bytes = ModuleContentDigest.Serialize(image);
        var read = ModuleReader.Read(bytes);
        Assert.True(RmodV6EnvelopeDecoder.Decode(bytes).TryGetSection(RmodSectionKind.Origins, out var section));
        var wrong = new ConcurrentBag<string>();
        var host = image with { Origins = [image.Origins[0] with { Identity = image.Identity }] };
        var sameName = ModuleContentDigest.Serialize(host);
        Assert.Equal(image.Identity, Assert.Single(ModuleReader.Read(sameName).Origins).Identity);
        var cases = new List<(string Name, byte[] Module, bool Loads)>
        {
            ("valid", bytes, true), ("host named after its library", sameName, true),
        };
        uint Id(string name) => checked((uint)read.Strings.Values.IndexOf(name));
        foreach (var (offset, value) in new[]
        {
            (0, 2u), (4, 0u), (4, 1u), (4, uint.MaxValue),
            (8, uint.MaxValue), (8, Id(read.Identity.Value)), (12, 2u), (12, 256u),
            (48, 0u), (48, uint.MaxValue), (52, uint.MaxValue),
            (52, Id("@scope/beta/model.ts")), (56, Id("alpha/model.ts")), (60, Id("alpha")),
            (104, Id("hello")),
        })
        {
            var broken = bytes.ToArray();
            BinaryPrimitives.WriteUInt32LittleEndian(broken.AsSpan((int)section.Offset + offset), value);
            Assert.Throws<InvalidDataException>(() => ModuleReader.Read(broken));
            cases.Add(($"invalid origin at offset {offset} with value {value}", broken, false));
        }
        await VmRefusals.CheckAsync(cases, wrong);
        Assert.True(wrong.IsEmpty, string.Join('\n', wrong));
    }
}
