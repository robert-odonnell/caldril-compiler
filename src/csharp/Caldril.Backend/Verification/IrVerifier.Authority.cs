using Caldril.Backend.Ir;
using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.Backend.Verification;

internal static class AuthorityTypes
{
    // The module that exports the type declares its role (VM-LOAD-009(6)). A nominal of a matching
    // name without the role has no authority.
    internal static ModuleTypeReference? Argument(ExecutableProgram program, IrType type)
    {
        if ((uint)type.Index >= (uint)program.AuthorityTypes.Length)
            return null;
        var (definition, argument) = program.AuthorityTypes[type.Index] switch
        {
            ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Constructed
                { Definition: ModuleTypeIdentity.Nominal nominal, Arguments: [var single] } } =>
                (nominal, new ModuleTypeReference.Closed(single)),
            ModuleTypeReference.Constructed { Definition: ModuleTypeIdentity.Nominal nominal, Arguments: [var single] } =>
                (nominal, single),
            _ => ((ModuleTypeIdentity.Nominal?)null, (ModuleTypeReference?)null),
        };
        return definition is not null && HasCapabilityRole(program, definition) ? argument : null;
    }

    private static bool HasCapabilityRole(ExecutableProgram program, ModuleTypeIdentity.Nominal definition)
    {
        if (definition.Module == program.Identity)
            return program.Exports?.RoleInterfaces.Any(exported => exported.Interface == definition &&
                exported.Role == ExportedIntrinsicTypeRole.Capability) == true &&
                program.InterfaceTemplates.Any(template => template.Identity == definition);
        return program.References.FirstOrDefault(link => link.Identity == definition.Module)?.Image.Contract.Types
            .FirstOrDefault(exported => exported.Type == definition)?.IntrinsicRole == ExportedIntrinsicTypeRole.Capability;
    }
}

internal sealed partial class ProgramVerifier
{
    // spec: CMP-IR-035(1)
    private void CheckAuthorityType(IrType type, string? functionName, string what)
    {
        if (type != IrType.Settlement && AuthorityTypes.Argument(program, type) is null)
            errors.Add(IrRules.Authority, 1, functionName, $"{what} must name a one-argument application of a linked type of the {type.Kind} role.");
    }

    // spec: CMP-IR-035(3), CMP-IR-035(4)
    private void CheckAuthorityDeclarations()
    {
        var tokens = new HashSet<SymbolIdentity>();
        foreach (var token in program.Tokens)
            if (token.Identity is not { Kind: SymbolDeclarationKind.Token, DeclaredGenericArity: 0,
                    Owner: SymbolOwnerIdentity.Namespace owner } || owner.Module != program.Identity || !tokens.Add(token.Identity))
                errors.Add(IrRules.Authority, 3, null, $"Token '{token.Identity.Name}' requires a unique token identity in this module.");

        var published = new HashSet<SymbolIdentity>();
        var exports = program.Exports?.Tokens ?? [];
        foreach (var export in exports)
            if (!tokens.Contains(export) || !published.Add(export))
                errors.Add(IrRules.Authority, 3, null, $"Exported token '{export.Name}' must name a distinct local token definition.");

        var witnesses = new HashSet<int>();
        foreach (var index in program.NativeWitnessClasses)
            if ((uint)index >= (uint)program.Classes.Length || program.Classes[index] is not
                { TypeParameterCount: 0, ImportedDefinition: null, ClosureBody: null, IsCell: false } || !witnesses.Add(index))
                errors.Add(IrRules.Authority, 4, null, $"Native type witness {index} must name a unique closed local aggregate.");

        var interfaces = new HashSet<ModuleTypeIdentity.Nominal>();
        foreach (var entry in program.NativeInterfaceBases)
            if (entry.Interface.Module != program.Identity || entry.Interface.GenericArity != 0 || !interfaces.Add(entry.Interface) ||
                entry.Bases.IsDefault || entry.Bases.Any(@base => @base == entry.Interface || @base.GenericArity != 0) ||
                entry.Bases.Distinct().Count() != entry.Bases.Length)
                errors.Add(IrRules.Authority, 4, null, $"Native interface '{entry.Interface.Name}' requires a unique local definition and distinct closed bases.");
    }
}

internal sealed partial class BodyVerifier
{
    // spec: CMP-IR-035(1), CMP-IR-035(2)
    private void CheckAuthorityExpression(IrExpression expression)
    {
        var source = expression switch
        {
            IrExpression.Reinterpret view => view.Value,
            IrExpression.Inject view => view.Value,
            IrExpression.Narrow view => view.Value,
            IrExpression.AbsentAs view => view.Value,
            IrExpression.MakeInterface view => view.Value,
            _ => null,
        };
        if (source is not null && (source.Type.IsCapability || expression.Type.IsCapability) && source.Type != expression.Type)
            Error(IrRules.Authority, 1, "A capability has no conversion to or from another type.");
        if (expression.Type.IsCapability && expression is IrExpression.Null)
            Error(IrRules.Authority, 1, "A capability cannot be constructed from null.");
        if (expression is IrExpression.Intrinsic { Id: IntrinsicId.IsolateSpawnGranted } spawn)
        {
            var bytes = IrType.ArrayOf(IrType.U8);
            if (spawn.Arguments is not [var entry, var args, var grants] ||
                entry.Type.Kind != IrTypeKind.Function || (uint)entry.Type.Index >= (uint)program.FunctionTypes.Length ||
                program.FunctionTypes[entry.Type.Index] is not { Parameters: [var parameter], Result: var result } ||
                parameter != bytes || result != bytes || args.Type != bytes || grants.Type != IrType.ArrayOf(IrType.I32) ||
                !spawn.Type.IsCapability || AuthorityTypes.Argument(program, spawn.Type) is not ModuleTypeReference.Closed
                    { Type.Identity: ModuleTypeIdentity.Nominal { GenericArity: 0 } })
                Error(IrRules.Authority, 2, "ISOLATE_SPAWN requires a byte-array entry, its argument bytes, an i32 grant array and a capability result.");
        }
    }

    // spec: CMP-IR-035(3)
    private void CheckProviderToken(TokenDefinition token)
    {
        var owner = token.Identity.Owner as SymbolOwnerIdentity.Namespace;
        var declared = owner?.Module == program.Identity ? program.Tokens.FirstOrDefault(entry => entry.Identity == token.Identity)
            : program.References.FirstOrDefault(link => link.Identity == owner?.Module)?.Image.Contract.Tokens
                .FirstOrDefault(entry => entry.Identity == token.Identity) is { } exported ? new(exported.Identity, exported.ServiceType, exported.Kind) : null;
        if (declared?.Kind != token.Kind ||
            TypeContractFingerprintBuilder.EncodeClosedUse(declared.ServiceType) != TypeContractFingerprintBuilder.EncodeClosedUse(token.ServiceType))
            Error(IrRules.Authority, 3, $"Token '{token.Identity.Name}' must name a local or exported token with its declared interface.");
    }
}
