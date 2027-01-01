using System.Buffers.Binary;
using System.Collections.Immutable;

namespace Caldril.Modules;

public readonly record struct ProvisionRow(uint TokenReference, uint WitnessRow);

// spec: RMOD-PROVISIONS-001
internal static class ProvisionSection
{
    private const ushort Schema = 1;
    private const int HeaderSize = 6;
    private const int RowSize = 8;
    private const int MaximumRows = 65536;

    public static ImmutableArray<ProvisionRow> Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < HeaderSize)
            throw Invalid("truncated header");
        if (BinaryPrimitives.ReadUInt16LittleEndian(bytes) != Schema)
            throw Invalid("unsupported schema");
        var count = BinaryPrimitives.ReadUInt32LittleEndian(bytes[2..]);
        if (count is 0 or > MaximumRows)
            throw Invalid("invalid row count");
        var expectedLength = HeaderSize + (int)count * RowSize;
        if (bytes.Length < expectedLength)
            throw Invalid("truncated rows");
        if (bytes.Length > expectedLength)
            throw Invalid("trailing payload bytes");
        var rows = ImmutableArray.CreateBuilder<ProvisionRow>((int)count);
        for (var offset = HeaderSize; offset < bytes.Length; offset += RowSize)
            rows.Add(new(BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]),
                BinaryPrimitives.ReadUInt32LittleEndian(bytes[(offset + 4)..])));
        return rows.MoveToImmutable();
    }

    public static byte[] Encode(ImmutableArray<ProvisionRow> rows)
    {
        var bytes = new byte[HeaderSize + rows.Length * RowSize];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, Schema);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(2), (uint)rows.Length);
        var offset = HeaderSize;
        foreach (var row in rows)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset), row.TokenReference);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset + 4), row.WitnessRow);
            offset += RowSize;
        }
        return bytes;
    }

    public static void Verify(ModuleImage image, Dictionary<string, ModuleOrigin> origins)
    {
        if (image.Provisions.IsDefault || image.Provisions.Length > MaximumRows)
            throw Invalid("row count");
        if (image.Provisions.IsEmpty)
            return;

        var imports = image.Imports.OfType<ModuleImport.Token>().ToArray();
        var pairs = new HashSet<(uint, ModuleTypeId)>();
        ProvisionRow? previous = null;
        foreach (var row in image.Provisions)
        {
            if (previous is { } earlier &&
                (earlier.TokenReference > row.TokenReference ||
                 earlier.TokenReference == row.TokenReference && earlier.WitnessRow >= row.WitnessRow))
                throw Invalid("row order or duplicate");
            previous = row;
            if (row.WitnessRow >= image.InterfaceConformances.Length)
                throw Invalid("witness index");

            (TokenKind Kind, ClosedModuleTypeUse Type) token;
            if (row.TokenReference < image.Tokens.Length)
            {
                var local = image.Tokens.Values[(int)row.TokenReference] ?? throw Invalid("missing token definition");
                token = (local.Kind, local.ServiceType);
            }
            else
            {
                var ordinal = row.TokenReference - (uint)image.Tokens.Length;
                if (ordinal >= imports.Length)
                    throw Invalid("token reference index");
                token = (imports[ordinal].Kind, imports[ordinal].ExpectedServiceType);
            }

            var witness = image.InterfaceConformances[(int)row.WitnessRow];
            if (token.Kind != TokenKind.Provision ||
                witness.Interface.Value <= 0 || witness.Interface.Value > image.Types.Count ||
                !ModuleTypeIdentityComparer.Instance.Equals(token.Type.Identity, image.Types[witness.Interface]))
                throw Invalid("token kind or witness interface");
            if (witness.Export >= image.Contract.Types.Length || witness.Constructor.Value >= image.Functions.Length ||
                witness.Class.Value <= 0 || witness.Class.Value > image.Types.Count ||
                image.Types[witness.Class] is not ModuleTypeIdentity.Nominal classType ||
                classType.Module != image.Identity)
                throw Invalid("witness must name a local class");
            // spec: RMOD-PROVISIONS-001
            var effect = classType.Namespace.Segments is [var file, ..] && origins.TryGetValue(file, out var origin)
                ? origin.Effect : image.Initialization?.Effect;
            if (effect == ModuleInitializationEffect.Effectful)
                throw Invalid("effectful module initialization");
            var export = image.Contract.Types[(int)witness.Export];
            if (export.Body is not ExportedTypeBody.Closed body || body.Type != witness.Class ||
                export.Descriptor.Kind != ExportedTypeKind.Class)
                throw Invalid("witness must name a local exported class");
            if (!image.TypeLayouts.TryGetValue(witness.Class, out var layout) || layout.IsCell)
                throw Invalid("witness must name a concrete class");
            if (image.Functions[(int)witness.Constructor.Value].Signature.Parameters.Length != 0)
                throw Invalid("witness constructor must be parameterless");
            if (!pairs.Add((row.TokenReference, witness.Class)))
                throw Invalid("class is provided more than once to the token");
        }
    }

    public static HashSet<ModuleTypeIdentity> NonInterfaceTypes(ModuleImage image)
    {
        var types = new HashSet<ModuleTypeIdentity>(ModuleTypeIdentityComparer.Instance);
        if (!image.Tokens.Values.Any(token => token?.Kind == TokenKind.Provision) &&
            !image.Imports.OfType<ModuleImport.Token>().Any(token => token.Kind == TokenKind.Provision))
            return types;
        foreach (var id in image.TypeLayouts.Keys)
            Add(id);
        foreach (var export in image.Contract.Types)
            if (export is { ClosedType: { } id } && export.Descriptor.Kind is not (ExportedTypeKind.Interface or ExportedTypeKind.Alias))
                Add(id);
        return types;

        void Add(ModuleTypeId id)
        {
            if (id.IsValid && id.Value <= image.Types.Count)
                types.Add(image.Types[id]);
        }
    }

    // The linked verifier checks the actual defining interface for imported nominal types.
    public static bool ValidTokenKind(HashSet<ModuleTypeIdentity> nonInterfaces, TokenKind kind, ClosedModuleTypeUse type) =>
        kind == TokenKind.SymbolDeclaration && type == new ClosedModuleTypeUse(
            new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Void), ModuleNullability.Oblivious) ||
        kind == TokenKind.Provision && type.Nullability != ModuleNullability.Nullable &&
            type.Identity is ModuleTypeIdentity.Nominal { GenericArity: 0 } && !nonInterfaces.Contains(type.Identity);

    private static InvalidDataException Invalid(string reason) => new("provision-invalid: " + reason);
}
