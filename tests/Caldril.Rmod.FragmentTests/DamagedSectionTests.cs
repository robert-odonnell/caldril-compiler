using System.Collections.Concurrent;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

// Every section of a module file, damaged in the ways that need no knowledge of what it holds:
// another schema, a byte too long, and cut after each of its bytes, as the file is in its header and
// directory. The assembler's reader and the VM must both refuse each one. A new section kind needs a module here that has it.
public sealed class DamagedSectionTests
{
    // Written only for generic virtual methods and for provisions, which take a compiler to make:
    // GenericsCompletenessTests and ProvisionWireTests damage them.
    private static readonly RmodSectionKind[] Elsewhere = [RmodSectionKind.GenericDispatch, RmodSectionKind.Provisions];

    private static readonly RmodSectionKind[] Retired =
    [
        RmodSectionKind.Constants, RmodSectionKind.Debug, RmodSectionKind.Interfaces, RmodSectionKind.Globals, RmodSectionKind.Signatures,
        RmodSectionKind.ModuleInterface, RmodSectionKind.CustomSections, RmodSectionKind.Extensions, RmodSectionKind.SourceEntries,
    ];

    // spec: RMOD-SECTIONS-001(1), VM-LOAD-001(1)
    [Fact]
    public async Task EverySectionIsRefusedWhenItsSchemaOrLengthIsWrong()
    {
        var home = new ModuleIdentity("fragment.init");
        var initialized = ModuleInitializationTests.Build(more: builder => builder.AddErrorCode(new ErrorCodeEntry.Definition(
            new SymbolIdentity(new SymbolOwnerIdentity.Namespace(home, new ModuleNamespace([])), "Failure", SymbolDeclarationKind.ErrorCode, 0), true, null)));
        Assert.Equal(home, initialized.Identity);
        initialized = initialized with
        {
            Declarations = new ModuleDeclarations(DeclarationsLanguage.TypeScript, [new ModuleDeclarationScope("log.ts", "export {};")])
        };
        // The last can be read but not loaded alone: it imports from a module that is not here.
        (string Name, byte[] Bytes, bool Loads)[] modules =
        [
            ("rich", ModuleContentDigest.Serialize(RmodV6CodecTests.BuildExecutableRichModule()), true),
            ("initialized", ModuleContentDigest.Serialize(initialized), true),
            ("sites", ModuleContentDigest.Serialize(CheckSiteTests.WithSite()), true),
            ("origins", ModuleContentDigest.Serialize(OriginSectionTests.WithOrigins()), true),
            ("seventeen", File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", "seventeen.rmod")), false),
        ];
        var wrong = new ConcurrentBag<string>();
        var seen = new HashSet<RmodSectionKind>();
        var damaged = new List<(string Name, byte[] Bytes)>();
        foreach (var (moduleName, bytes, loads) in modules)
        {
            ModuleReader.Read(bytes);
            foreach (var section in RmodV6EnvelopeDecoder.Decode(bytes).Sections)
            {
                if (!seen.Add(section.Kind) && !loads)
                    continue;
                var payload = bytes.AsSpan((int)section.Offset, (int)section.Size).ToArray();
                // Not 0, which NATIVE_TYPES reads as an empty list of the interfaces that may follow.
                Damage($"{section.Kind} with a byte more", ModuleTestSections.Replace(bytes, section, [.. payload, 1]));
                if (section.Kind != RmodSectionKind.Code)
                    Damage($"{section.Kind} of an unknown schema", ModuleTestSections.Replace(bytes, section, [0xff, 0xff, .. payload[2..]]));
                for (var length = 0; length < payload.Length; length++)
                    Damage($"{section.Kind} cut after {length} of {payload.Length} bytes", ModuleTestSections.Replace(bytes, section, payload.AsSpan(0, length)));
            }
            for (var length = 0; length < (int)RmodV6EnvelopeDecoder.Decode(bytes).Sections.Min(static section => section.Offset); length++)
                Damage($"the file cut after {length} bytes", bytes[..length]);

            void Damage(string form, byte[] file)
            {
                var name = $"{moduleName}: {form}";
                try
                {
                    ModuleReader.Read(file);
                    wrong.Add($"{name}: the assembler reads it");
                }
                catch (InvalidDataException)
                {
                }
                if (loads)
                    damaged.Add((name, file));
            }
        }
        await VmRefusals.CheckAsync([.. modules.Where(static module => module.Loads).Select(static module => (module.Name, module.Bytes, true)),
            .. damaged.Select(static module => (module.Name, module.Bytes, false))], wrong);
        Assert.True(wrong.IsEmpty, string.Join('\n', wrong.Order(StringComparer.Ordinal)));
        Assert.Equal(Enum.GetValues<RmodSectionKind>().Except(Retired).Except(Elsewhere).Except(seen), []);
    }
}
