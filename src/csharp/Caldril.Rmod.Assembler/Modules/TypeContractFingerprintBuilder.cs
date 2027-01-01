using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Caldril.Bytecode;

namespace Caldril.Modules;

/// <summary>
/// Rebuilds the portable type-contract fingerprint from the complete decoded
/// contract and its authoritative layout/dispatch or type-template evidence.
/// Table positions are resolved to structural identities before hashing.
/// </summary>
public static class TypeContractFingerprintBuilder
{
    public static ModuleImage Stamp(ModuleImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var budget = new AllocationBudget();
        var types = image.Contract.Types.Select(exported => exported with
        {
            ContractFingerprint = RebuildCore(image, exported, budget)
        }).ToImmutableArray();
        return image with { Contract = image.Contract with { Types = types } };
    }

    public static TypeContractFingerprint Rebuild(ModuleImage image, ExportedType exported) =>
        RebuildCore(image, exported, new AllocationBudget());

    private static TypeContractFingerprint RebuildCore(ModuleImage image, ExportedType exported, AllocationBudget budget)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(exported);
        if (exported.Body is ExportedTypeBody.ReExport forwarded)
        {
            if (forwarded.Provider is null || (uint)forwarded.ExportIndex >= forwarded.Provider.Image.Contract.Types.Length ||
                forwarded.Provider.Image.Contract.Types[forwarded.ExportIndex] is not { Body: not ExportedTypeBody.ReExport } definition)
                throw new InvalidDataException("A re-export must name a defining export.");
            // VerifiedModuleFile checked the defining descriptor and physical evidence when it read the bytes.
            return definition.ContractFingerprint;
        }
        var writer = new FingerprintWriter(image, budget);
        writer.AppendExport(exported);
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(writer.Value));
        return new TypeContractFingerprint(
            BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(0, 8)),
            BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(8, 8)),
            BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(16, 8)),
            BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(24, 8)));
    }

    // Source contracts use exactly the same descriptor encoding as RMOD, before
    // physical layout/dispatch evidence exists.
    public static TypeContractFingerprint Descriptor(ModuleTypeIdentity.Nominal identity,
        ExportedTypeDescriptor descriptor, ExportedTypeBody body, ExportedIntrinsicTypeRole intrinsicRole)
    {
        var writer = new FingerprintWriter(null);
        writer.AppendDescriptor(identity, descriptor, body, intrinsicRole);
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(writer.Value));
        return new(BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(0, 8)),
            BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(8, 8)),
            BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(16, 8)),
            BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(24, 8)));
    }

    public static TypeContractFingerprint Signature(ModuleImage image, FunctionSignature signature)
    {
        var writer = new FingerprintWriter(image); writer.AppendSignature(signature);
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(writer.Value));
        return new(BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(0, 8)), BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(8, 8)),
            BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(16, 8)), BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(24, 8)));
    }

    // A closed use's canonical encoding, the order a union's members take;
    // the VM compares the same encoding.
    public static string EncodeClosedUse(ClosedModuleTypeUse use)
    {
        var writer = new FingerprintWriter(image: null);
        writer.AppendClosedUseOnly(use);
        return writer.Value;
    }

    // A contract reference's canonical encoding, as a descriptor's field, parameter or result
    // is encoded, so that two references compare byte for byte.
    public static string EncodeReference(ModuleTypeReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        var writer = new FingerprintWriter(image: null);
        writer.AppendReferenceOnly(reference);
        return writer.Value;
    }

    // Every append is checked before StringBuilder grows, including cached text,
    // atoms, separators and descriptor names. Node counts alone do not bound text.
    private sealed class AllocationBudget
    {
        private long characters;
        internal void Charge(int count)
        {
            characters += count;
            if (characters > 64_000_000)
                throw new Caldril.Core.ResourceLimitException("Aggregate fingerprint allocation budget exceeded.");
        }
    }

    private sealed class BoundedText(AllocationBudget budget)
    {
        private readonly StringBuilder builder = new();
        internal int Length => builder.Length;
        internal BoundedText Append(string? text)
        {
            if (text is not null && text.Length > 16_000_000 - builder.Length)
                throw new Caldril.Core.ResourceLimitException("Type fingerprint text budget exceeds 16000000 characters.");
            budget.Charge(text?.Length ?? 0);
            builder.Append(text);
            return this;
        }
        internal BoundedText Append(char value)
        {
            if (builder.Length == 16_000_000)
                throw new Caldril.Core.ResourceLimitException("Type fingerprint text budget exceeds 16000000 characters.");
            budget.Charge(1);
            builder.Append(value);
            return this;
        }
        internal BoundedText Append(int value) => Append(value.ToString(CultureInfo.InvariantCulture));
        internal BoundedText Append(uint value) => Append(value.ToString(CultureInfo.InvariantCulture));
        public override string ToString() => builder.ToString();
        internal string ToString(int start, int length) => builder.ToString(start, length);
    }

    private sealed class FingerprintWriter
    {
        private readonly ModuleImage image;
        private readonly BoundedText value;
        private readonly AllocationBudget budget;

        // Only an export's layout evidence reads the image; a type encoding
        // alone does not need one.
        internal FingerprintWriter(ModuleImage? image, AllocationBudget? budget = null)
        {
            this.image = image!;
            this.budget = budget ?? new AllocationBudget();
            value = new BoundedText(this.budget);
        }

        internal void AppendClosedUseOnly(ClosedModuleTypeUse use) => AppendClosedUse(use);

        internal void AppendReferenceOnly(ModuleTypeReference reference) => AppendReference(reference);

        internal string Value => value.ToString();

        internal void AppendExport(ExportedType exported)
        {
            AppendDescriptor(exported.Type, exported.Descriptor, exported.Body, exported.IntrinsicRole);

            // E1 versions the evidence suffix independently of the descriptor
            // normalization retained above for compatibility.
            value.Append("|E1");
            switch (exported.Body)
            {
                case ExportedTypeBody.Closed closed:
                    AppendClosedEvidence(closed.Type);
                    break;
                case ExportedTypeBody.Template template:
                    AppendTemplateEvidence(template.Index);
                    break;
                default:
                    throw Invalid("exported type body kind");
            }
        }

        internal void AppendDescriptor(ModuleTypeIdentity.Nominal identity, ExportedTypeDescriptor descriptor,
            ExportedTypeBody body, ExportedIntrinsicTypeRole intrinsicRole)
        {
            AppendIdentity(identity);
            value.Append('|').Append((byte)descriptor.Kind)
                .Append('|').Append((byte)intrinsicRole)
                .Append('|').Append(body is ExportedTypeBody.Template ? '1' : '0')
                .Append('|');
            AppendOptionalReference(descriptor.BaseType);
            foreach (var item in descriptor.Interfaces)
                AppendReference(item, '|');
            foreach (var field in descriptor.Fields)
            {
                value.Append('|');
                if (field.SymbolKey is { } symbol)
                {
                    value.Append('S');
                    AppendAtom(symbol);
                }
                if (field.WellKnownKey is { } wellKnown)
                {
                    value.Append('W');
                    AppendAtom(wellKnown);
                }
                AppendAtom(field.Name);
                value.Append(':').Append((byte)field.Storage)
                    .Append(':').Append(field.IsMutable ? '1' : '0').Append(':');
                AppendReference(field.Type);
                if (field.DefaultRecord is not null)
                {
                    value.Append(":D1:");
                    AppendReference(field.DefaultRecord);
                }
            }
            foreach (var method in descriptor.Methods)
            {
                value.Append('|');
                if (method.SymbolKey is { } symbol)
                {
                    value.Append('S');
                    AppendAtom(symbol);
                }
                if (method.WellKnownKey is { } wellKnown)
                {
                    value.Append('W');
                    AppendAtom(wellKnown);
                }
                AppendAtom(method.Name);
                value.Append(':').Append((byte)method.Identity.Kind)
                    .Append(':').Append(method.Identity.DeclaredGenericArity)
                    .Append(':').Append(method.VirtualSlot?.ToString(CultureInfo.InvariantCulture) ?? "-")
                    .Append(':').Append(method.InterfaceSlot?.ToString(CultureInfo.InvariantCulture) ?? "-");
                foreach (var generic in method.Parameters)
                    value.Append(':').Append((byte)generic.OwnerKind).Append('#').Append(generic.Ordinal);
                foreach (var parameter in method.Signature.Parameters)
                {
                    value.Append(':').Append((byte)parameter.Passing)
                        .Append(':').Append((byte)parameter.Mutability).Append(':');
                    AppendReference(parameter.Type);
                }
                value.Append("->");
                AppendReference(method.Signature.ReturnType);
            }
            AppendOptionalReference(descriptor.AliasTarget, '|');

        }

        private void AppendClosedEvidence(ModuleTypeId bodyType)
        {
            value.Append("|C:");
            AppendIdentity(GetType(bodyType));
            if (!image.TypeLayouts.TryGetValue(bodyType, out var layout))
            {
                value.Append("|L0");
            }
            else
            {
                value.Append("|L1:").Append((byte)layout.Kind)
                    .Append(':').Append(layout.HeaderSize)
                    .Append(':').Append(layout.Size)
                    .Append(':').Append(layout.Alignment)
                    .Append(':').Append(layout.Fields.Length);
                foreach (var field in layout.Fields)
                {
                    value.Append(':').Append(field.Offset)
                        .Append(':').Append(field.Size)
                        .Append(':').Append(field.Alignment)
                        .Append(':').Append(field.IsCapability ? '2' : field.IsReference ? '1' : '0');
                }
                value.Append(':').Append(layout.ReferenceOffsets.Length);
                foreach (var offset in layout.ReferenceOffsets)
                    value.Append(':').Append(offset);
            }

            if (!image.DispatchTables.TryGetValue(bodyType, out var dispatch))
            {
                value.Append("|D0");
                return;
            }
            value.Append("|D1:");
            if (dispatch.BaseType is { } baseType)
                AppendIdentity(GetType(baseType));
            else
                value.Append('-');
            value.Append(':').Append(dispatch.VTableSignatures.Length);
            foreach (var signature in dispatch.VTableSignatures)
                AppendSignature(signature);
            value.Append(':').Append(dispatch.VTable.Length);
            foreach (var target in dispatch.VTable)
                AppendDispatchTarget(target, ':');
            value.Append(':').Append(dispatch.Interfaces.Length);
            foreach (var implementation in dispatch.Interfaces)
            {
                value.Append(':');
                AppendIdentity(GetType(implementation.InterfaceType));
                value.Append(':').Append(implementation.Signatures.Length);
                foreach (var signature in implementation.Signatures)
                    AppendSignature(signature);
                value.Append(':').Append(implementation.Methods.Length);
                foreach (var target in implementation.Methods)
                    AppendDispatchTarget(target, ':');
            }
        }

        private void AppendTemplateEvidence(TypeTemplateIndex index)
        {
            if (index.Value >= (uint)image.TypeTemplates.Length)
                throw Invalid("type-template body index");
            var template = image.TypeTemplates[checked((int)index.Value)]
                ?? throw Invalid("type-template body");
            value.Append("|T:").Append(template is TypeTemplateDefinition.Class ? '0' : '1').Append(':');
            AppendIdentity(template.Identity);
            AppendGenerics(template.Parameters);
            switch (template)
            {
                case TypeTemplateDefinition.Class @class:
                    AppendOptionalReference(@class.BaseType, ':');
                    AppendReferences(@class.Interfaces);
                    value.Append(':').Append(@class.Layout.HeaderSize)
                        .Append(':').Append(@class.Layout.MinimumAlignment)
                        .Append(':').Append(@class.Layout.Fields.Length);
                    foreach (var field in @class.Layout.Fields)
                    {
                        value.Append(':').Append(field.Ordinal).Append(':');
                        AppendAtom(field.Name);
                        value.Append(':');
                        AppendReference(field.Type);
                        value.Append(':').Append((byte)field.Storage)
                            .Append(':').Append(field.IsMutable ? '1' : '0');
                    }
                    value.Append(':').Append(@class.Methods.Length);
                    foreach (var method in @class.Methods)
                    {
                        value.Append(':');
                        AppendSymbol(method.Identity);
                        AppendGenerics(method.Parameters);
                        AppendSignature(method.Signature);
                        value.Append(':');
                        if (method.Body is not TypeTemplateMethodBody.Template body)
                            throw Invalid("type-template method body");
                        AppendSymbol(body.Definition);
                    }
                    value.Append(':').Append(@class.VTable.Length);
                    foreach (var entry in @class.VTable)
                    {
                        value.Append(':').Append(entry.Slot).Append(':');
                        AppendCallableRecipe(entry.Implementation);
                    }
                    value.Append(':').Append(@class.InterfaceDispatch.Length);
                    foreach (var dispatch in @class.InterfaceDispatch)
                    {
                        value.Append(':');
                        AppendReference(dispatch.Interface);
                        value.Append(':').Append(dispatch.MethodsBySlot.Length);
                        foreach (var recipe in dispatch.MethodsBySlot)
                        {
                            value.Append(':');
                            AppendCallableRecipe(recipe);
                        }
                    }
                    value.Append(':');
                    if (@class.ClosureBody is null)
                        value.Append('0');
                    else
                    {
                        value.Append("1:");
                        AppendCallableRecipe(@class.ClosureBody);
                    }
                    break;
                case TypeTemplateDefinition.Interface @interface:
                    AppendReferences(@interface.BaseInterfaces);
                    value.Append(':').Append(@interface.Members.Length);
                    foreach (var member in @interface.Members)
                    {
                        value.Append(':');
                        AppendSymbol(member.Identity);
                        AppendGenerics(member.Parameters);
                        AppendSignature(member.Signature);
                        value.Append(':').Append(member.Slot);
                    }
                    break;
                default:
                    throw Invalid("type-template kind");
            }
        }

        private void AppendDispatchTarget(ModuleDispatchTarget target, char prefix)
        {
            value.Append(prefix);
            switch (target)
            {
                case ModuleDispatchTarget.Local local when local.Function.Value < (uint)image.Functions.Length:
                    value.Append('0');
                    AppendSymbol(image.Functions[checked((int)local.Function.Value)].Identity);
                    break;
                case ModuleDispatchTarget.Imported imported when imported.Import.Value < (uint)image.Imports.Length &&
                    image.Imports[checked((int)imported.Import.Value)] is ModuleImport.Callable callable:
                    value.Append('1');
                    AppendSymbol(callable.TargetIdentity);
                    break;
                case ModuleDispatchTarget.Inherited:
                    value.Append('I');   // as an Inherited recipe
                    break;
                default:
                    throw Invalid("dispatch target");
            }
        }

        private void AppendCallableRecipe(CallableBindingRecipe recipe)
        {
            switch (recipe)
            {
                case CallableBindingRecipe.Closed closed:
                    value.Append('0');
                    AppendSymbol(closed.Function);
                    break;
                case CallableBindingRecipe.Template template:
                    value.Append('1');
                    AppendInstantiation(GetInstantiation(template.Request));
                    break;
                case CallableBindingRecipe.Inherited:
                    // As appendFingerprintCallableRecipe in
                    // components/caldril-vm/src/runtime/vm/module_image.cpp spells it.
                    value.Append('I');
                    break;
                default:
                    throw Invalid("callable binding recipe");
            }
        }

        private void AppendInstantiation(InstantiationRequest request)
        {
            value.Append('R');
            switch (request.Template)
            {
                case TemplateTargetIdentity.Callable callable:
                    value.Append('0');
                    AppendSymbol(callable.Identity);
                    break;
                case TemplateTargetIdentity.Type type:
                    value.Append('1');
                    AppendIdentity(type.Identity);
                    break;
                default:
                    throw Invalid("instantiation target");
            }
            AppendReferences(request.TypeArguments);
        }

        private void AppendGenerics(ImmutableArray<GenericParameterDeclaration> parameters)
        {
            value.Append(":G").Append(parameters.Length);
            foreach (var parameter in parameters)
                value.Append(':').Append((byte)parameter.OwnerKind).Append('#').Append(parameter.Ordinal);
        }

        internal void AppendSignature(FunctionSignature signature)
        {
            value.Append(":Q").Append(signature.Parameters.Length);
            foreach (var parameter in signature.Parameters)
            {
                value.Append(':').Append((byte)parameter.Passing)
                    .Append(':').Append((byte)parameter.Mutability).Append(':');
                AppendReference(parameter.Type);
            }
            value.Append(':');
            AppendReference(signature.ReturnType);
        }

        private void AppendReferences(ImmutableArray<ModuleTypeReference> references)
        {
            value.Append(':').Append(references.Length);
            foreach (var reference in references)
                AppendReference(reference, ':');
        }

        private void AppendOptionalReference(ModuleTypeReference? reference, char? prefix = null)
        {
            if (prefix is { } character)
                value.Append(character);
            if (reference is null)
                value.Append('-');
            else
                AppendReference(reference);
        }

        private void AppendReference(ModuleTypeReference type, char? prefix = null)
        {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            if (prefix is { } character)
                value.Append(character);
            switch (type)
            {
                case ModuleTypeReference.Closed closed:
                    AppendClosedUse(closed.Type);
                    break;
                case ModuleTypeReference.GenericParameter parameter:
                    value.Append('G').Append((byte)parameter.OwnerKind).Append(':')
                        .Append(parameter.Ordinal).Append('?').Append((byte)parameter.Nullability);
                    break;
                case ModuleTypeReference.Array array:
                    value.Append("A[");
                    AppendReference(array.Element);
                    value.Append("]?").Append((byte)array.Nullability);
                    break;
                case ModuleTypeReference.Constructed constructed:
                    value.Append("C[");
                    AppendIdentity(constructed.Definition);
                    foreach (var argument in constructed.Arguments)
                        AppendReference(argument, ',');
                    value.Append("]?").Append((byte)constructed.Nullability);
                    break;
                case ModuleTypeReference.Function function:
                    value.Append("F(");
                    foreach (var parameter in function.Parameters)
                    {
                        value.Append(',').Append((byte)parameter.Passing)
                            .Append(':').Append((byte)parameter.Mutability).Append(':');
                        AppendReference(parameter.Type);
                    }
                    value.Append(")->");
                    AppendReference(function.ReturnType);
                    value.Append('?').Append((byte)function.Nullability);
                    break;
                default:
                    throw Invalid("portable type reference");
            }
        }

        private void AppendClosedUse(ClosedModuleTypeUse use)
        {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            AppendIdentity(use.Identity);
            value.Append('?').Append((byte)use.Nullability);
        }

        private readonly Dictionary<ModuleTypeIdentity, string> identityEncodings = new(ReferenceEqualityComparer.Instance);
        private int identityWork;
        private long cachedCharacters;
        private readonly HashSet<ModuleTypeIdentity> active = new(ReferenceEqualityComparer.Instance);
        private void AppendIdentity(ModuleTypeIdentity type)
        {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            if (++identityWork > 1_000_000 || active.Count >= 128)
                throw new Caldril.Core.ResourceLimitException("Type fingerprint work budget exceeded.");
            if (identityEncodings.TryGetValue(type, out var encoded))
            {
                value.Append(encoded);
                return;
            }
            if (!active.Add(type)) throw new InvalidDataException("Cyclic type fingerprint identity.");
            var start = value.Length;
            AppendIdentityCore(type);
            active.Remove(type);
            var length = value.Length - start;
            cachedCharacters += length;
            if (cachedCharacters > 32_000_000)
                throw new Caldril.Core.ResourceLimitException("Type fingerprint allocation budget exceeded.");
            budget.Charge(length);
            identityEncodings.Add(type, value.ToString(start, length));
        }

        private void AppendIdentityCore(ModuleTypeIdentity type)
        {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            switch (type)
            {
                case ModuleTypeIdentity.BuiltIn builtIn:
                    value.Append('B').Append((byte)builtIn.Kind);
                    break;
                case ModuleTypeIdentity.Nominal nominal:
                    value.Append('N');
                    AppendAtom(nominal.Module.Value);
                    value.Append(':');
                    for (var index = 0; index < nominal.Namespace.Segments.Length; index++)
                    {
                        if (index != 0)
                            value.Append('.');
                        AppendAtom(nominal.Namespace.Segments[index]);
                    }
                    value.Append(':');
                    AppendAtom(nominal.Name);
                    value.Append('`').Append(nominal.GenericArity);
                    break;
                case ModuleTypeIdentity.Array array:
                    value.Append("AI[");
                    AppendClosedUse(array.Element);
                    value.Append(']');
                    break;
                case ModuleTypeIdentity.Constructed constructed:
                    value.Append("CI[");
                    AppendIdentity(constructed.Definition);
                    foreach (var argument in constructed.Arguments)
                    {
                        value.Append(',');
                        AppendClosedUse(argument);
                    }
                    value.Append(']');
                    break;
                case ModuleTypeIdentity.Function function:
                    value.Append("FI(");
                    foreach (var parameter in function.Parameters)
                    {
                        value.Append(',').Append((byte)parameter.Passing)
                            .Append(':').Append((byte)parameter.Mutability).Append(':');
                        AppendClosedUse(parameter.Type);
                    }
                    value.Append(")->");
                    AppendClosedUse(function.ReturnType);
                    break;
                case ModuleTypeIdentity.Union union:
                    value.Append("UI[");
                    for (var index = 0; index < union.Members.Length; index++)
                    {
                        if (index != 0)
                            value.Append(',');
                        AppendClosedUse(union.Members[index]);
                    }
                    value.Append(']');
                    break;
                case ModuleTypeIdentity.Tuple tuple:
                    value.Append("TI[");
                    for (var index = 0; index < tuple.Elements.Length; index++)
                    {
                        if (index != 0)
                            value.Append(',');
                        AppendClosedUse(tuple.Elements[index]);
                    }
                    value.Append(']');
                    break;
                case ModuleTypeIdentity.StringChoice choice:
                    value.Append("QI[");
                    for (var index = 0; index < choice.Values.Length; index++)
                    {
                        if (index != 0)
                            value.Append(',');
                        AppendAtom(choice.Values[index]);
                    }
                    value.Append(']');
                    break;
                case ModuleTypeIdentity.Shape shape:
                    // The loader's appendFingerprintTypeIdentity
                    // spells it byte for byte.
                    value.Append("HI[");
                    for (var index = 0; index < shape.Members.Length; index++)
                    {
                        var member = shape.Members[index];
                        if (index != 0)
                            value.Append(',');
                        if (member.KeyKind == MemberKeyKind.SymbolDeclaration)
                            value.Append('S');
                        else if (member.KeyKind == MemberKeyKind.WellKnownSymbol)
                            value.Append('W');
                        AppendAtom(member.Name);
                        value.Append(':').Append((byte)member.Kind).Append(':').Append((byte)member.Flags).Append(':');
                        if (member.Kind == ShapeMemberKind.Method)
                        {
                            value.Append('(');
                            for (var parameter = 0; parameter < member.Parameters.Length; parameter++)
                            {
                                if (parameter != 0)
                                    value.Append(',');
                                AppendClosedUse(member.Parameters[parameter]);
                            }
                            value.Append(")->");
                        }
                        AppendClosedUse(member.Type);
                    }
                    value.Append(']');
                    break;
                case ModuleTypeIdentity.ShapeRecursion recursion:
                    // A shape recursion: `HR(depth)`, as the loader spells it.
                    value.Append("HR(").Append(recursion.Depth).Append(')');
                    break;
                default:
                    throw Invalid("portable type identity");
            }
        }

        private void AppendSymbol(SymbolIdentity symbol)
        {
            value.Append('S');
            switch (symbol.Owner)
            {
                case SymbolOwnerIdentity.Namespace owner:
                    value.Append('0');
                    AppendAtom(owner.Module.Value);
                    value.Append(':').Append(owner.Path.Segments.Length);
                    foreach (var segment in owner.Path.Segments)
                    {
                        value.Append(':');
                        AppendAtom(segment);
                    }
                    break;
                case SymbolOwnerIdentity.Type owner:
                    value.Append('1');
                    AppendIdentity(owner.Definition);
                    break;
                default:
                    throw Invalid("symbol owner");
            }
            value.Append(':');
            AppendAtom(symbol.Name);
            value.Append(':').Append((byte)symbol.Kind).Append(':').Append(symbol.DeclaredGenericArity);
        }

        private void AppendAtom(string atom) => value
            .Append(Encoding.UTF8.GetByteCount(atom).ToString(CultureInfo.InvariantCulture))
            .Append(':').Append(atom);

        private ModuleTypeIdentity GetType(ModuleTypeId id) =>
            id.IsValid && id.Value <= image.Types.Count
                ? image.Types[id]
                : throw Invalid("module type index");

        private InstantiationRequest GetInstantiation(InstantiationRequestId id) =>
            id.IsValid && id.Value <= image.Instantiations.Count
                ? image.Instantiations[id]
                : throw Invalid("instantiation request index");

        private static InvalidOperationException Invalid(string subject) =>
            new($"Cannot rebuild a type-contract fingerprint from an invalid {subject}.");
    }
}
