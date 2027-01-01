using System.Collections.Immutable;
using System.Text;
using Caldril.Bytecode;

namespace Caldril.Modules;

// Program-wide shape identities (RMOD-IDENTITY-005), checked
// as the VM's reader and loader check them (module_format.cpp,
// shape_identity.cpp):
// - D1: a shape has members; names distinct and strictly ascending in UTF-8
//   byte order; no reserved flags; readonly only on a property; no member
//   type that holds no value; at most 65535 derived slots; the carriers'
//   built-ins in TYPES;
// - D3: a shape is never the type of an executable position, a layout, a
//   class, an interface's base, a native interface, a Type import's target,
//   an exported type's definition or an EXPORT_CONFORMANCE row;
// - D5: obligation rows name two shapes of distinct runtime forms, strictly
//   ascending by their runtime forms (in UTF-8 bytes).
public static partial class ModuleVerifier
{
    private const string ShapeStorageRefusal = "A shape is not a storage type.";

    // VM-LOAD-016(1), RMOD-IDENTITY-005. A self-consistent image can still
    // import a shape from a provider that uses a different key kind.
    public static string? VerifySymbolLinks(ModuleImage importer, IEnumerable<ModuleImage> references)
    {
        static bool UsesSymbols(ModuleImage image) => image.Tokens.Values.Any(t => t.Kind == TokenKind.SymbolDeclaration) ||
            image.Imports.OfType<ModuleImport.Token>().Any(t => t.Kind == TokenKind.SymbolDeclaration) ||
            image.Types.Values.OfType<ModuleTypeIdentity.Shape>().Any(shape => shape.Members.Any(m => m.KeyKind == MemberKeyKind.WellKnownSymbol)) ||
            image.Contract.Types.Any(t => !t.Descriptor.Fields.IsDefaultOrEmpty && t.Descriptor.Fields.Any(f => f.WellKnownKey is not null) ||
                !t.Descriptor.Methods.IsDefaultOrEmpty && t.Descriptor.Methods.Any(m => m.WellKnownKey is not null));
        var usesSymbols = UsesSymbols(importer);
        foreach (var provider in references)
        {
            if (!usesSymbols && !UsesSymbols(provider))
                continue;
            foreach (var import in importer.Imports)
            {
                if (import is ModuleImport.Native)
                    continue;
                var owner = import.Target.Owner switch
                {
                    SymbolOwnerIdentity.Namespace ns => ns.Module,
                    SymbolOwnerIdentity.Type type => type.Definition.Module,
                    _ => default,
                };
                if (owner != provider.Identity)
                    continue;
                var matches = import switch
                {
                    ModuleImport.Callable call => provider.Contract.Callables.Any(c => c.Identity == call.Target &&
                        c.Parameters.SequenceEqual(call.ExpectedParameters) && TypeContractFingerprintBuilder.Signature(provider, c.Signature) ==
                        TypeContractFingerprintBuilder.Signature(importer, call.ExpectedSignature)),
                    ModuleImport.Type type => provider.Contract.Types.Any(t => t.Identity == type.Target &&
                        t.ContractFingerprint == type.ExpectedContractFingerprint),
                    ModuleImport.Token token => provider.Contract.Tokens.Any(t => t.Identity == token.Target &&
                        t.Kind == token.Kind && TypeContractFingerprintBuilder.EncodeClosedUse(t.ServiceType) ==
                        TypeContractFingerprintBuilder.EncodeClosedUse(token.ExpectedServiceType)),
                    _ => true,
                };
                if (!matches)
                    return $"The symbol or member contract for '{provider.Identity.Value}.{import.Target.Name}' disagrees with its export (RMOD-IDENTITY-005).";
            }
        }
        return null;
    }

    private static void VerifyShapes(ModuleImage image, ImmutableArray<string>.Builder errors)
    {
        var types = image.Types.Values;
        if (!types.Any(static type => type is ModuleTypeIdentity.Shape) &&
            !image.Contract.Types.Any(type => type?.Descriptor is { } d &&
                (!d.Fields.IsDefaultOrEmpty && d.Fields.Any(field => field is { WellKnownKey: not null } or { SymbolKey: not null }) ||
                 !d.Methods.IsDefaultOrEmpty && d.Methods.Any(method => method is { WellKnownKey: not null } or { SymbolKey: not null }))))
        {
            if (!image.Contract.ShapeObligations.IsDefaultOrEmpty)
                errors.Add("EXPORTS shape obligations name no shape in the type table.");
            return;
        }
        // RMOD-IDENTITY-005(1). Resolve symbol keys against declarations, never the string pool alone.
        var symbols = new HashSet<string>(StringComparer.Ordinal);
        foreach (var definition in image.Tokens.Values)
            if (definition?.Kind == TokenKind.SymbolDeclaration)
                AddSymbol(definition.Identity);
        foreach (var import in image.Imports.OfType<ModuleImport.Token>())
            if (import.Kind == TokenKind.SymbolDeclaration)
                AddSymbol(import.TargetIdentity);

        void AddSymbol(SymbolIdentity identity)
        {
            if (identity.Owner is not SymbolOwnerIdentity.Namespace || identity.DeclaredGenericArity != 0 ||
                !symbols.Add(ShapeMember.SymbolName(identity)))
                errors.Add("Duplicate or invalid symbol declaration reference.");
        }

        foreach (var export in image.Contract.Types)
        {
            if (export?.Descriptor is not { } descriptor) continue;
            var tagged = (descriptor.Fields.IsDefault ? [] : descriptor.Fields).Select(f => (f?.WellKnownKey, f?.SymbolKey))
                .Concat((descriptor.Methods.IsDefault ? [] : descriptor.Methods).Select(m => (m?.WellKnownKey, m?.SymbolKey)));
            var known = new HashSet<string>(StringComparer.Ordinal);
            if (tagged.Any(pair => pair.Item1 is { } key &&
                (WellKnownSymbols.Id(key) is null || pair.Item2 is not null || !known.Add(key))))
                errors.Add("An exported member has a duplicate or ambiguous well-known symbol key.");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var key in (descriptor.Fields.IsDefault ? [] : descriptor.Fields).Select(field => field?.SymbolKey)
                         .Concat((descriptor.Methods.IsDefault ? [] : descriptor.Methods).Select(method => method?.SymbolKey)))
                if (key is not null && (!symbols.Contains(key) || !seen.Add(key)))
                    errors.Add("An exported member has an unresolved or duplicate symbol key.");
        }
        bool Lists(ModuleBuiltInType kind) => types.Any(type => type is ModuleTypeIdentity.BuiltIn builtIn && builtIn.Kind == kind);
        for (var index = 0; index < types.Length; index++)
        {
            ChargeWork();
            if (types[index] is not ModuleTypeIdentity.Shape shape)
                continue;
            foreach (var member in shape.Members.IsDefault ? [] : shape.Members)
                if (member?.KeyKind == MemberKeyKind.SymbolDeclaration && !symbols.Contains(member.Name))
                    errors.Add($"Module type {index} has an unresolved symbol member key.");
            VerifyShapeIdentity(shape, $"Module type {index}", Lists, errors);
        }
        VerifyShapePositions(image, errors);
        VerifyShapeObligations(image, errors);
    }

    private static void VerifyShapeIdentity(
        ModuleTypeIdentity.Shape shape,
        string context,
        Func<ModuleBuiltInType, bool> lists,
        ImmutableArray<string>.Builder errors)
    {
        if (shape.Members.IsDefaultOrEmpty)
        {
            errors.Add($"{context} is a shape with no members.");
            return;
        }
        long slots = 0;
        bool needsObject = false, needsVoid = false, needsBool = false;
        for (var index = 0; index < shape.Members.Length; index++)
        {
            var member = shape.Members[index];
            if (member is null || member.Parameters.IsDefault || string.IsNullOrEmpty(member.Name))
            {
                errors.Add($"{context} shape member {index} is missing or unnamed.");
                return;
            }
            if (member.KeyKind == MemberKeyKind.WellKnownSymbol && WellKnownSymbols.Id(member.Name) is null)
                errors.Add($"{context} shape member {index} has an unknown well-known symbol id.");
            if (!Enum.IsDefined(member.KeyKind) || !Enum.IsDefined(member.Kind))
                errors.Add($"{context} shape member {index} has an unknown kind.");
            if (index != 0 && ShapeMember.CompareKeys(shape.Members[index - 1], member) >= 0)
                errors.Add($"{context} shape members are not distinct and ordered.");
            if ((member.Flags & ~(ShapeMemberFlags.Optional | ShapeMemberFlags.Readonly)) != 0)
                errors.Add($"{context} shape member '{member.Name}' has reserved flags.");
            var isMethod = member.Kind == ShapeMemberKind.Method;
            var optional = member.Flags.HasFlag(ShapeMemberFlags.Optional);
            if (isMethod && member.Flags.HasFlag(ShapeMemberFlags.Readonly))
                errors.Add($"{context} shape method '{member.Name}' cannot be readonly.");
            if (!isMethod && !member.Parameters.IsEmpty)
                errors.Add($"{context} shape property '{member.Name}' has parameters.");
            if (!HoldsAValue(member.Type, isMethod) || member.Parameters.Any(parameter => !HoldsAValue(parameter, false)))
                errors.Add($"{context} shape member '{member.Name}' has a type that holds no value.");
            needsObject |= member.Parameters.Any(static parameter => ModuleTypeIdentity.Shape.CarrierText(parameter) == "object?");
            if (isMethod)
            {
                needsObject |= ModuleTypeIdentity.Shape.CarrierText(member.Type) == "object?";
                needsBool |= optional;
                slots += optional ? 2 : 1;
            }
            else
            {
                needsObject |= optional || ModuleTypeIdentity.Shape.CarrierText(member.Type) == "object?";
                needsVoid = true;
                slots += 2;
            }
        }
        if (slots > ushort.MaxValue)
            errors.Add($"{context} shape has more slots than an interface table holds.");
        if (needsObject && !lists(ModuleBuiltInType.Object) || needsVoid && !lists(ModuleBuiltInType.Void) ||
            needsBool && !lists(ModuleBuiltInType.Boolean))
            errors.Add($"{context} shape needs a carrier that the type table does not list.");
    }

    private static bool HoldsAValue(ClosedModuleTypeUse use, bool isResult) => use.Identity switch
    {
        null => false,
        ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Never or ModuleBuiltInType.Handle or ModuleBuiltInType.RuntimeTypeId } => false,
        ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Void } => isResult,
        _ => true,
    };

    private static bool IsShape(ModuleTypeReference? reference) =>
        reference is ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Shape };

    private static bool IsShape(ImmutableArray<ModuleTypeIdentity> types, ModuleTypeId? id) =>
        id is { IsValid: true } value && value.Value <= (uint)types.Length && types[checked((int)value.Value - 1)] is ModuleTypeIdentity.Shape;

    private static bool NamesShape(FunctionSignature? signature) =>
        signature is not null &&
        (IsShape(signature.ReturnType) || !signature.Parameters.IsDefault && signature.Parameters.Any(static parameter => IsShape(parameter?.Type)));

    private static void VerifyShapePositions(ModuleImage image, ImmutableArray<string>.Builder errors)
    {
        var types = image.Types.Values;
        void Refuse(string where) => errors.Add($"{where}: {ShapeStorageRefusal}");
        bool Slots(FunctionFrame frame) =>
            frame.Registers.Any(static slot => IsShape(slot.SemanticType)) || frame.Locals.Any(static slot => IsShape(slot.SemanticType));
        for (var index = 0; index < image.Functions.Length; index++)
        {
            ChargeWork();
            var function = image.Functions[index];
            if (NamesShape(function.Signature) || Slots(function.Body.Frame))
                Refuse($"Function {index}");
        }
        for (var index = 0; index < image.Templates.Length; index++)
        {
            ChargeWork();
            var template = image.Templates[index];
            if (template is not null && (NamesShape(template.Signature) || Slots(template.Body.Frame)))
                Refuse($"Template {index}");
        }
        foreach (var (type, layout) in image.TypeLayouts)
        {
            ChargeWork();
            if (IsShape(types, type) || layout is not null && layout.Fields.Any(field => IsShape(types, field.Type)))
                Refuse($"Type layout {type.Value}");
        }
        foreach (var (type, table) in image.DispatchTables)
        {
            ChargeWork();
            if (table is null)
                continue;
            if (IsShape(types, type) || IsShape(types, table.BaseType) ||
                table.VTableSignatures.Any(NamesShape) ||
                table.Interfaces.Any(static dispatch => dispatch is not null && dispatch.Signatures.Any(NamesShape)))
                Refuse($"Dispatch table {type.Value}");
        }
        for (var index = 0; index < image.TypeTemplates.Length; index++)
        {
            ChargeWork();
            var refused = image.TypeTemplates[index] switch
            {
                TypeTemplateDefinition.Class @class =>
                    IsShape(@class.BaseType) ||
                    @class.Layout.Fields.Any(static field => IsShape(field.Type)) ||
                    @class.Methods.Any(static method => NamesShape(method.Signature)) ||
                    @class.VTable.Any(static entry => NamesShape(entry.Signature)) ||
                    @class.InterfaceDispatch.Any(static entry => entry.Signatures.Any(NamesShape)),
                TypeTemplateDefinition.Interface @interface =>
                    @interface.BaseInterfaces.Any(IsShape) ||
                    @interface.Members.Any(static member => NamesShape(member.Signature)),
                _ => false,
            };
            if (refused)
                Refuse($"Type template {index}");
        }
        for (var index = 0; index < image.Instantiations.Values.Length; index++)
        {
            ChargeWork();
            if (image.Instantiations.Values[index]?.TypeArguments.Any(IsShape) == true)
                Refuse($"Instantiation request {index}");
        }
        for (var index = 0; index < image.Closures.Length; index++)
        {
            if (image.Closures[index] is { } closure && IsShape(types, closure.EnvironmentType))
                Refuse($"Closure {index}");
        }
        for (var index = 0; index < image.Imports.Length; index++)
        {
            var refused = image.Imports[index] switch
            {
                ModuleImport.Type type => type.ExpectedIdentity is ModuleTypeIdentity.Shape,
                ModuleImport.Native native => IsShape(native.InterfaceType),
                _ => false,
            };
            if (refused)
                Refuse($"Import {index}");
        }
        foreach (var bases in image.NativeInterfaceBases)
        {
            if (IsShape(types, bases.Interface) || bases.Bases.Any(@base => IsShape(types, @base)))
                Refuse("NATIVE_TYPES interface bases");
        }
        foreach (var native in image.NativeTypes)
        {
            if (IsShape(types, native.Type))
                Refuse("NATIVE_TYPES");
        }
        foreach (var exported in image.Contract.Types)
        {
            if (exported.Descriptor.Kind == ExportedTypeKind.Interface && exported.Descriptor.Interfaces.Any(IsShape))
                Refuse($"Exported interface '{exported.Type.Name}' base");
        }
        foreach (var conformance in image.InterfaceConformances)
        {
            if (IsShape(types, conformance.Class) || IsShape(types, conformance.Interface))
                Refuse("EXPORT_CONFORMANCE");
        }
    }

    private static void VerifyShapeObligations(ModuleImage image, ImmutableArray<string>.Builder errors)
    {
        var obligations = image.Contract.ShapeObligations;
        if (obligations.IsDefaultOrEmpty)
            return;
        (byte[] Source, byte[] Target)? previous = null;
        for (var index = 0; index < obligations.Length; index++)
        {
            ChargeWork();
            var row = obligations[index];
            if (row?.Source is null || row.Target is null)
            {
                errors.Add($"Shape obligation {index} is missing.");
                return;
            }
            var forms = (Source: Encoding.UTF8.GetBytes(row.Source.RuntimeForm()), Target: Encoding.UTF8.GetBytes(row.Target.RuntimeForm()));
            if (forms.Source.AsSpan().SequenceEqual(forms.Target))
                errors.Add($"Shape obligation {index} joins one runtime form.");
            if (previous is { } last)
            {
                var order = last.Source.AsSpan().SequenceCompareTo(forms.Source);
                if (order == 0)
                    order = last.Target.AsSpan().SequenceCompareTo(forms.Target);
                if (order >= 0)
                    errors.Add($"Shape obligations are not distinct and ordered at row {index}.");
            }
            previous = forms;
        }
    }
}
