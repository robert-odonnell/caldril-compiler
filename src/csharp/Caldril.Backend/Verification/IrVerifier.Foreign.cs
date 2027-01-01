using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Backend.Verification;

internal sealed partial class BodyVerifier
{
    private (ModuleImage Image, ExportedType Export)? ForeignExport(IrType type)
    {
        if (!type.IsForeign || (uint)type.Index >= (uint)program.ForeignTypes.Length)
            return null;
        var definition = program.ForeignTypes[type.Index].Definition;
        return ForeignExport(definition);
    }

    private (ModuleImage Image, ExportedType Export)? ForeignExport(ModuleTypeIdentity.Nominal definition)
    {
        var provider = program.References.FirstOrDefault(link => link.Identity == definition.Module);
        var export = provider?.Image.Contract.Types.FirstOrDefault(entry => entry.Type == definition);
        return provider is not null && export is not null ? (provider.Image, export) : null;
    }

    private void ForeignRecordWrite(IrType type)
    {
        if (ForeignExport(type) is { Export.Descriptor.Kind: ExportedTypeKind.Record })
            Error(IrRules.Records, 2, "A foreign record's fields can be written only during its construction.");
    }

    // An initialization consumes the values before allocating. Each value has a distinct
    // destination in the layout of the defining module, at the declared storage width.
    private bool[]? InitializeForeign(IrExpression.InitializeForeign initialize, bool[]? state)
    {
        var pinned = ForeignExport(initialize.Instance);
        if (initialize.Instance.IsNullable || pinned is not { Export: { Descriptor.Kind: ExportedTypeKind.Class or ExportedTypeKind.Record } export } ||
            program.ForeignTypes[initialize.Instance.Index].Arguments.Length != export.Type.GenericArity)
            Error(IrRules.Records, 5, "A foreign initialization requires a pinned, closed class or record.");
        var slots = new HashSet<ushort>();
        foreach (var field in initialize.Values)
        {
            state = Expression(field.Value, state);
            if (!slots.Add(field.Slot))
                Error(IrRules.Records, 5, $"A foreign initialization supplies field slot {field.Slot} twice.");
            CheckForeignField(initialize.Instance, field.Slot, field.Wide, field.Value.Type);
        }
        return state;
    }

    // Resolve inherited fields through the defining module as the flattened layout includes
    // the base prefix but each export describes only its own fields.
    private void CheckForeignField(IrType receiver, ushort slot, bool wide, IrType value)
    {
        if (receiver.IsNullable || ForeignExport(receiver) is not { } owner)
        {
            Error(IrRules.Records, 5, "A foreign field requires a pinned, non-null instance.");
            return;
        }
        foreach (var placed in ForeignLayout(owner))
        {
            if (placed.Slot != slot) continue;
            var field = placed.Field;
            var fits = field.Type is ModuleTypeReference.GenericParameter parameter
                ? FitsGenericField(placed.Owner, receiver, parameter.Ordinal, value)
                : FitsStorage(field, value);
            if (placed.Wide != wide || !fits)
                Error(IrRules.Records, 5, $"The value at '{placed.Owner.Name}.{field.Name}' does not fit the field's pinned storage.");
            return;
        }
        Error(IrRules.Records, 5, $"Foreign field slot {slot} must name a field of the pinned instance.");
    }

    private readonly record struct PinnedField(ModuleTypeIdentity.Nominal Owner, ExportedField Field, uint Slot, bool Wide);

    private IEnumerable<PinnedField> ForeignLayout((ModuleImage Image, ExportedType Export) owner)
    {
        var layers = new Stack<(ModuleImage Image, ExportedType Export)>();
        var seen = new HashSet<ModuleTypeIdentity.Nominal>();
        while (seen.Add(owner.Export.Type))
        {
            layers.Push(owner);
            var parent = owner.Export.Descriptor.BaseType switch
            {
                ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Nominal nominal } => nominal,
                ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Constructed { Definition: ModuleTypeIdentity.Nominal nominal } } => nominal,
                ModuleTypeReference.Constructed { Definition: ModuleTypeIdentity.Nominal nominal } => nominal,
                _ => null,
            };
            if (parent is null) break;
            if (ForeignExport(parent) is not { } next) yield break;
            owner = next;
        }

        uint slot = 0;
        foreach (var (image, export) in layers)
        {
            if (export.Body is ExportedTypeBody.Closed closed && image.TypeLayouts.TryGetValue(closed.Type, out var layout))
            {
                var fields = export.Descriptor.Fields;
                var prefix = layout.Fields.Length - fields.Length;
                if (prefix < 0) yield break;
                for (var index = 0; index < fields.Length; index++)
                {
                    var placed = layout.Fields[prefix + index];
                    yield return new(export.Type, fields[index], (placed.Offset - layout.HeaderSize) / 4, placed.Size == 8);
                }
                slot = (layout.Size - layout.HeaderSize) / 4;
            }
            else if (export.Body is ExportedTypeBody.Template template &&
                image.TypeTemplates[(int)template.Index.Value] is TypeTemplateDefinition.Class @class)
            {
                foreach (var field in @class.Layout.Fields)
                {
                    var wide = field.Storage is CompilerValueKind.I64 or CompilerValueKind.F64 || field.Type is ModuleTypeReference.GenericParameter;
                    yield return new(export.Type, new ExportedField(field.Name, field.Type, field.Storage, field.IsMutable), slot, wide);
                    slot += wide ? 2u : 1u;
                }
            }
            else yield break;
        }
    }

    private bool FitsGenericField(ModuleTypeIdentity.Nominal declared, IrType receiver, uint ordinal, IrType physical)
    {
        var instance = program.ForeignTypes[receiver.Index];
        if (!physical.IsTypeParameter)
            return false;
        return instance.Definition != declared ||
            ordinal < (uint)instance.Arguments.Length && instance.Arguments[(int)ordinal] == physical;
    }

    private bool FitsStorage(ExportedField field, IrType type) => field.Storage switch
    {
        CompilerValueKind.F64 => type == IrType.Number,
        CompilerValueKind.I64 => type == IrType.I64,
        CompilerValueKind.I32 => type.Kind is IrTypeKind.I32 or IrTypeKind.ExitCode,
        CompilerValueKind.U8 => type.Kind is IrTypeKind.U8 or IrTypeKind.ExitCode,
        CompilerValueKind.Bool => type == IrType.Boolean,
        CompilerValueKind.Capability =>
            type.Kind == IrTypeKind.Capability &&
            (uint)type.Index < (uint)program.AuthorityTypes.Length &&
            TypeContractFingerprintBuilder.EncodeReference(field.Type) == TypeContractFingerprintBuilder.EncodeReference(program.AuthorityTypes[type.Index]),
        CompilerValueKind.Reference or CompilerValueKind.Handle => type.IsReference || type.Kind == IrTypeKind.Function,
        CompilerValueKind.TypeWitness => type.Kind == IrTypeKind.TypeId,
        _ => false,
    };
}
