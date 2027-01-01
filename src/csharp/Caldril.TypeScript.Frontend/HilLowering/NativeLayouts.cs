using System.Collections.Immutable;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Modules;
using Caldril.Shapes;
using Caldril.TypeScript.Frontend.Projects;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly Dictionary<ModuleTypeIdentity.Nominal, (NativeName Id, int Index)> nativeClasses = [];
    private readonly Dictionary<string, (string Contract, int Index)> nativeTuples = new(StringComparer.Ordinal);

    private ModuleTypeReference.Closed NativeReference(NativeValue value) => new(NativeUse(value));

    // spec: CMP-NATIVE-003(1). Literal fields passed through 'object' keep
    // their public scalar and array types. An erased scalar is boxed, as a
    // nullable one is. The VM excludes the compiler's presence fields.
    private static ModuleTypeReference.Closed? NativeObjectField(Ty type, IrType carrier)
    {
        return Field(type, carrier) is { } value ? new(value) : null;

        static ClosedModuleTypeUse? Field(Ty type, IrType slot)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            var arms = type.Arms.Where(t => t != Ty.Null && t != Ty.Undefined && t != Ty.Never).ToArray();
            ModuleTypeIdentity? identity = arms switch
            {
                [Sequence sequence] when slot.IsArray && Field(sequence.Item, slot.ElementType()) is { } item =>
                    new ModuleTypeIdentity.Array(item),
                [_, ..] when arms.All(t => t is Atom { Tag: Kind.Number }) => new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Float64),
                [_, ..] when arms.All(t => t is Atom { Tag: Kind.Boolean }) => new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Boolean),
                [_, ..] when arms.All(t => t is Atom { Tag: Kind.String }) => new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.String),
                _ => null,
            };
            return identity == null ? null : new(identity, slot.IsNullable ? ModuleNullability.Nullable : ModuleNullability.Oblivious);
        }
    }
    private ClosedModuleTypeUse NativeUse(NativeValue value) =>
        new(NativeIdentity(value), value.Absent ? ModuleNullability.Nullable : ModuleNullability.Oblivious);

    // spec: CMP-NATIVE-003(2). The host sees the declaration, not its carrier.
    private ModuleTypeIdentity NativeIdentity(NativeValue value) => value.Kind switch
    {
        NativeKind.Optional or NativeKind.Nullable => NativeIdentity(value.Element),
        NativeKind.Handle or NativeKind.Map => project!.NativeType(value.Id).Type,
        NativeKind.Record => RecordIdentity(nativeRecords[value.Id]),
        NativeKind.String when !value.Literals.IsEmpty => ModuleTypeIdentity.StringChoice.Create(value.Literals.Cast<string>()),
        NativeKind.Void => new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Void),
        NativeKind.String => new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.String),
        NativeKind.Boolean => new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Boolean),
        NativeKind.Number => new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Float64),
        NativeKind.Object => new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Object),
        NativeKind.Array or NativeKind.Dictionary => new ModuleTypeIdentity.Array(NativeUse(value.Element)),
        NativeKind.Tuple => new ModuleTypeIdentity.Tuple([.. value.Parts.Select(NativeUse)]),
        NativeKind.Union => ModuleTypeIdentity.Union.Create(value.Parts.Select(NativeIdentity)),
        _ => throw new NotYetException($"a native contract of kind {value.Kind}"),
    };

    private ModuleTypeIdentity.Nominal RecordIdentity(NativeRecordType record) =>
        new(OutputIdentity, new ModuleNamespace(record.Namespace == null ? [record.Id.File] : [.. record.Namespace.Split('.')]), record.Id.Name, 0);

    private ModuleTypeIdentity NativeFieldIdentity(NativeValue value) =>
        value.Absent && value.Element.Kind is NativeKind.Number or NativeKind.Boolean
            ? new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Handle) : NativeStored(value);

    private ModuleTypeIdentity NativeStored(NativeValue value) => value.Kind switch
    {
        NativeKind.Optional or NativeKind.Nullable => NativeStored(value.Element),
        NativeKind.Tuple => new ModuleTypeIdentity.Tuple([.. value.Parts.Select(part =>
            new ClosedModuleTypeUse(NativeStored(part), part.Absent ? ModuleNullability.Nullable : ModuleNullability.Oblivious))]),
        NativeKind.String => new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.String),
        NativeKind.Union => new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Object),
        NativeKind.Array or NativeKind.Dictionary => new ModuleTypeIdentity.Array(new(NativeFieldIdentity(value.Element),
            value.Element.Absent ? ModuleNullability.Nullable : ModuleNullability.Oblivious)),
        _ => NativeIdentity(value),
    };

    private IrType NativeSlot(NativeValue value)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (value.Kind)
        {
            case NativeKind.Void: return IrType.Void;
            case NativeKind.Optional or NativeKind.Nullable:
                var inner = NativeSlot(value.Element);
                return inner.IsReference ? inner.OrNull() : IrType.Handle.OrNull();
            case NativeKind.Handle or NativeKind.Map: return project!.Handle(value.Id);
            case NativeKind.Record: return IrType.Of(NativeClass(nativeRecords[value.Id]));
            case NativeKind.Tuple: return IrType.Of(NativeTuple(value));
            case NativeKind.Object: return IrType.Object;
            case NativeKind.Union:
                foreach (var member in value.Parts) NativeSlot(member);
                return IrType.Object;
            case NativeKind.Number: return IrType.Number;
            case NativeKind.String: return IrType.String;
            case NativeKind.Boolean: return IrType.Boolean;
            case NativeKind.Array or NativeKind.Dictionary:
                var item = value.Element.Absent ? value.Element.Element : value.Element;
                return item.Kind is NativeKind.Array or NativeKind.Dictionary
                    ? NativeArraySlot(value) : IrType.ArrayOf(NativeSlot(value.Element));
            default: throw new NotYetException($"native storage of kind {value.Kind}");
        }
    }

    private IrType NativeArraySlot(NativeValue value) => value.Kind switch
    {
        NativeKind.Optional or NativeKind.Nullable when value.Element.Kind is NativeKind.Array or NativeKind.Dictionary =>
            NativeArraySlot(value.Element).OrNull(),
        NativeKind.Array or NativeKind.Dictionary => IrType.ContractArrayOf(NativeArraySlot(value.Element)),
        _ => NativeSlot(value),
    };

    // spec: CMP-NATIVE-003(1). Reserve the class before following fields, as
    // a child can name its parent. A different field layout cannot claim it.
    private int NativeClass(NativeRecordType record)
    {
        var type = RecordIdentity(record);
        if (nativeClasses.TryGetValue(type, out var known))
        {
            if (known.Id != record.Id)
            {
                var other = nativeRecords[known.Id];
                if (other.Fields.Length != record.Fields.Length || !other.Fields.Zip(record.Fields).All(pair =>
                    pair.First.Name == pair.Second.Name && ContractKey(NativeUse(pair.First.Value)) == ContractKey(NativeUse(pair.Second.Value))))
                    throw new ImportedClassContractException($"NativeSignatureMismatch: record '{record.Id.Name}' has conflicting declarations.");
            }
            return known.Index;
        }
        var index = classes.Count;
        nativeClasses.Add(type, (record.Id, index));
        nativeWitnesses.Add(index);
        classes.Add(null!);
        classes[index] = new IrClass(type.Name, null, [.. record.Fields.Select(field =>
            new IrField(field.Name, NativeSlot(field.Value)) { IsMutable = false, NativeContractType = NativeReference(field.Value) })], [])
        {
            Namespace = type.Namespace.Segments, IsRecord = true,
            FieldTypes = [.. record.Fields.Select(field => NativeFieldIdentity(field.Value))],
        };
        return index;
    }

    private static string ContractKey(ClosedModuleTypeUse type) => TypeContractFingerprintBuilder.EncodeClosedUse(type);

    private int NativeTuple(NativeValue value)
    {
        var identity = (ModuleTypeIdentity.Tuple)NativeStored(value);
        var storageKey = ContractKey(new(identity, ModuleNullability.Oblivious));
        var contract = ContractKey(NativeUse(value));
        if (nativeTuples.TryGetValue(storageKey, out var known))
        {
            if (known.Contract != contract)
                classes[known.Index] = Layout(identity.Elements);
            return known.Index;
        }
        var index = classes.Count;
        nativeTuples.Add(storageKey, (contract, index));
        nativeWitnesses.Add(index);
        classes.Add(null!);
        classes[index] = Layout([.. value.Parts.Select(NativeUse)]);
        return index;

        IrClass Layout(ImmutableArray<ClosedModuleTypeUse> fields) =>
            new("<>tuple", null, [.. value.Parts.Select((item, i) =>
                new IrField($"item{i}", NativeSlot(item)) { IsMutable = false, NativeContractType = new ModuleTypeReference.Closed(fields[i]) })], [])
            {
                StructuralIdentity = identity, FieldTypes = [.. value.Parts.Select(NativeFieldIdentity)],
            };
    }
}
