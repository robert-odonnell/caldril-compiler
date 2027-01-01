using System.Collections.Immutable;
using System.Text;
using Caldril.Bytecode;

namespace Caldril.Modules;

public sealed record InterfaceConformance(uint Export, ModuleTypeId Class, ModuleTypeId Interface,
    FunctionIndex Constructor, ImmutableArray<ModuleDispatchTarget> Members);

/// <summary>Nominal interface evidence with no consumer or contract-specific semantics.</summary>
public static class InterfaceConformanceWitness
{
    public static ModuleImage Derive(ModuleImage image)
    {
        var rows = ImmutableArray.CreateBuilder<InterfaceConformance>();
        for (var exportIndex = 0; exportIndex < image.Contract.Types.Length; exportIndex++)
        {
            var export = image.Contract.Types[exportIndex];
            if (export.Body is not ExportedTypeBody.Closed body) continue;
            var classId = body.Type;
            if (export.Descriptor.Kind == ExportedTypeKind.Alias && export.Descriptor.AliasTarget is ModuleTypeReference.Closed alias)
            {
                var target = Enumerable.Range(1, image.Types.Count).FirstOrDefault(index => ModuleTypeIdentityComparer.Instance.Equals(image.Types[ModuleTypeId.FromValue(index)], alias.Type.Identity));
                if (target == 0) continue;
                classId = ModuleTypeId.FromValue(target);
            }
            else if (export.Descriptor.Kind != ExportedTypeKind.Class) continue;
            if (!image.DispatchTables.TryGetValue(classId, out var table) || !image.TypeLayouts.TryGetValue(classId, out var layout) ||
                layout.Kind != ModuleLayoutKind.HeapObject || layout.IsRecord || image.Types[classId] is not ModuleTypeIdentity.Nominal { GenericArity: 0 }) continue;
            foreach (var dispatch in table.Interfaces.OrderBy(item => item.InterfaceType.Value))
            {
                if (image.Types[dispatch.InterfaceType] is not ModuleTypeIdentity.Nominal { GenericArity: 0 }) continue;
                for (var index = 0; index < image.Functions.Length; index++)
                {
                    var function = image.Functions[index];
                    if (function.Identity.Kind == SymbolDeclarationKind.Constructor && Owned(image, function, classId))
                        rows.Add(new((uint)exportIndex, classId, dispatch.InterfaceType, new((uint)index), dispatch.Methods));
                }
            }
        }
        return image with { InterfaceConformances = rows.ToImmutable() };
    }

    public static void Verify(ModuleImage image)
    {
        if (image.InterfaceConformances.IsDefault || image.InterfaceConformances.Length > 65536) Fail("row count");
        InterfaceConformance? previous = null;
        foreach (var row in image.InterfaceConformances)
        {
            if (row.Export >= image.Contract.Types.Length || !Type(image, row.Class) || !Type(image, row.Interface) ||
                row.Constructor.Value >= image.Functions.Length || row.Members.IsDefault || row.Members.Length > 65536 ||
                previous is not null && Compare(previous, row) >= 0) Fail("references or canonical order");
            previous = row;
            if (image.TypeLayouts.ContainsKey(row.Interface) || image.DispatchTables.ContainsKey(row.Interface) ||
                image.Contract.Types.Any(type => type.ClosedType == row.Interface && type.Descriptor.Kind != ExportedTypeKind.Interface)) Fail("interface kind");
            var export = image.Contract.Types[(int)row.Export];
            if (export.Body is not ExportedTypeBody.Closed body ||
                image.Types[row.Class] is not ModuleTypeIdentity.Nominal { GenericArity: 0 } ||
                image.Types[row.Interface] is not ModuleTypeIdentity.Nominal { GenericArity: 0 }) Fail("nominal class or interface");
            if (export.Descriptor.Kind == ExportedTypeKind.Alias)
            {
                if (export.Descriptor.AliasTarget is not ModuleTypeReference.Closed alias ||
                    !ModuleTypeIdentityComparer.Instance.Equals(alias.Type.Identity, image.Types[row.Class])) Fail("class export alias");
            }
            else if (export.Descriptor.Kind != ExportedTypeKind.Class || ((ExportedTypeBody.Closed)export.Body).Type != row.Class) Fail("class export");
            if (!image.TypeLayouts.TryGetValue(row.Class, out var layout) || layout.Kind != ModuleLayoutKind.HeapObject || layout.IsRecord ||
                !image.DispatchTables.TryGetValue(row.Class, out var table)) Fail("class layout or dispatch");
            var dispatch = image.DispatchTables[row.Class].Interfaces.Where(item => item.InterfaceType == row.Interface).Take(2).ToArray();
            if (dispatch.Length != 1 || !row.Members.AsSpan().SequenceEqual(dispatch[0].Methods.AsSpan())) Fail("nominal implementation or members");
            var constructor = image.Functions[(int)row.Constructor.Value];
            if (constructor.Identity.Kind != SymbolDeclarationKind.Constructor || !Owned(image, constructor, row.Class) ||
                constructor.Signature.ReturnType is not ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Void } }) Fail("constructor");
            // The ordinary dispatch verifier independently compares each member
            // reference and signature with its interface slot, including bases.
        }
    }

    public static byte[] Encode(ModuleImage image)
    {
        Verify(image); if (image.InterfaceConformances.IsEmpty) Fail("row count");
        using var stream = new MemoryStream(); using var writer = new BinaryWriter(stream, Encoding.UTF8);
        writer.Write((ushort)2); writer.Write((uint)image.InterfaceConformances.Length);
        foreach (var row in image.InterfaceConformances)
        {
            writer.Write(row.Export); writer.Write((uint)row.Class.Value - 1); writer.Write((uint)row.Interface.Value - 1);
            writer.Write(row.Constructor.Value); writer.Write((uint)row.Members.Length);
            foreach (var member in row.Members)
                switch (member)
                {
                    case ModuleDispatchTarget.Local local: writer.Write((byte)0); writer.Write(local.Function.Value); break;
                    case ModuleDispatchTarget.Imported imported: writer.Write((byte)1); writer.Write(imported.Import.Value); break;
                    default: Fail("member reference kind"); break;
                }
        }
        return stream.ToArray();
    }

    public static ImmutableArray<InterfaceConformance> Decode(ModuleImage image, ReadOnlySpan<byte> bytes)
    {
        try
        {
            using var stream = new MemoryStream(bytes.ToArray(), writable: false); using var reader = new BinaryReader(stream, Encoding.UTF8);
            if (reader.ReadUInt16() != 2) Fail("schema");
            var count = reader.ReadUInt32(); if (count is 0 or > 65536 || count * 20UL > (ulong)(stream.Length - stream.Position)) Fail("row count");
            var rows = ImmutableArray.CreateBuilder<InterfaceConformance>();
            for (var i = 0; i < count; i++)
            {
                var export = reader.ReadUInt32(); var classIndex = reader.ReadUInt32(); var interfaceIndex = reader.ReadUInt32();
                if (classIndex >= image.Types.Count || interfaceIndex >= image.Types.Count) Fail("type reference");
                var constructor = new FunctionIndex(reader.ReadUInt32()); var memberCount = reader.ReadUInt32();
                if (memberCount > 65536 || memberCount * 5UL > (ulong)(stream.Length - stream.Position)) Fail("member count");
                var members = ImmutableArray.CreateBuilder<ModuleDispatchTarget>();
                for (var m = 0; m < memberCount; m++)
                {
                    var kind = reader.ReadByte(); var index = reader.ReadUInt32();
                    if (kind > 1) Fail("member kind");
                    members.Add(kind == 0 ? new ModuleDispatchTarget.Local(new(index)) : new ModuleDispatchTarget.Imported(new(index)));
                }
                rows.Add(new(export, ModuleTypeId.FromValue((int)classIndex + 1), ModuleTypeId.FromValue((int)interfaceIndex + 1), constructor, members.ToImmutable()));
            }
            if (stream.Position != stream.Length) Fail("leftover bytes");
            var result = rows.ToImmutable(); Verify(image with { InterfaceConformances = result }); return result;
        }
        catch (EndOfStreamException error) { throw new InvalidDataException("interface-conformance-invalid: truncated", error); }
    }
    private static bool Type(ModuleImage image, ModuleTypeId id) => id.Value > 0 && id.Value <= image.Types.Count;
    private static bool Owned(ModuleImage image, CompiledFunction function, ModuleTypeId owner) => function.Identity.Owner is SymbolOwnerIdentity.Type type && ModuleTypeIdentityComparer.Instance.Equals(type.Definition, image.Types[owner]);
    private static int Compare(InterfaceConformance a, InterfaceConformance b)
    {
        var order = a.Export.CompareTo(b.Export); if (order != 0) return order;
        order = a.Interface.Value.CompareTo(b.Interface.Value); return order != 0 ? order : a.Constructor.Value.CompareTo(b.Constructor.Value);
    }
    private static void Fail(string message) => throw new InvalidDataException("interface-conformance-invalid: " + message);
}
