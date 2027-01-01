using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Backend.Emission;

internal sealed partial class ModuleEmitterContext
{
    private readonly Dictionary<SymbolIdentity, ModuleTokenId> localTokens = [];
    private readonly HashSet<SymbolIdentity> importedTokens = [];

    // spec: CMP-IR-035(3)
    public void AddTokens()
    {
        foreach (var token in program.Tokens)
        {
            TypeTable.Intern(Builder, token.ServiceType.Identity, ImportType);
            localTokens.Add(token.Identity, Builder.AddToken(token));
        }
    }

    public ModuleTokenId? ResolveToken(TokenDefinition token)
    {
        if (localTokens.TryGetValue(token.Identity, out var id))
            return id;
        if (importedTokens.Add(token.Identity))
        {
            TypeTable.Intern(Builder, token.ServiceType.Identity, ImportType);
            Builder.AddImport(new ModuleImport.Token(token.Identity, token.ServiceType, token.Kind));
        }
        return null;
    }

    private Dictionary<ModuleTypeIdentity.Nominal, IReadOnlyList<ModuleTypeIdentity.Nominal>>? nativeBases;

    private Dictionary<ModuleTypeIdentity.Nominal, IReadOnlyList<ModuleTypeIdentity.Nominal>> NativeBases()
    {
        if (nativeBases is not null)
            return nativeBases;
        var bases = new Dictionary<ModuleTypeIdentity.Nominal, IReadOnlyList<ModuleTypeIdentity.Nominal>>();
        foreach (var entry in program.NativeInterfaceBases)
            bases.Add(entry.Interface, entry.Bases);
        foreach (var link in program.References)
            foreach (var entry in link.Image.NativeInterfaceBases)
                bases.Add((ModuleTypeIdentity.Nominal)link.Image.Types[entry.Interface],
                    entry.Bases.Select(id => (ModuleTypeIdentity.Nominal)link.Image.Types[id]).ToArray());
        foreach (var inherited in bases.Values.SelectMany(entries => entries).Distinct().ToArray())
            bases.TryAdd(inherited, []);
        foreach (var foreign in program.ForeignTypes.Where(type => type.IsNativeInterface))
            bases.TryAdd(foreign.Definition, []);
        return nativeBases = bases;
    }

    private ModuleTypeIdentity.Nominal? CarrierDefinition(IrType type) => type.Kind switch
    {
        IrTypeKind.Foreign when ForeignType(type).IsNativeInterface => ForeignType(type).Definition,
        _ => null,
    };

    public bool IsNativeCarrier(IrType type) =>
        CarrierDefinition(type) is { } definition && NativeBases().ContainsKey(definition);

    public bool NativeCarrierAccepts(IrType source, IrType target)
    {
        if (!IsNativeCarrier(target))
            return true;
        if (CarrierDefinition(source) is not { } from)
            return false;
        var to = CarrierDefinition(target);
        var pending = new Stack<ModuleTypeIdentity.Nominal>();
        var seen = new HashSet<ModuleTypeIdentity.Nominal>();
        pending.Push(from);
        while (pending.TryPop(out var definition))
        {
            if (definition == to)
                return true;
            if (seen.Add(definition) && NativeBases().TryGetValue(definition, out var direct))
                foreach (var parent in direct)
                    pending.Push(parent);
        }
        return false;
    }

    // spec: CMP-IR-035(4)
    public void AddNativeWitnesses()
    {
        foreach (var entry in program.NativeInterfaceBases.Where(entry => !entry.Bases.IsEmpty))
        {
            var definition = TypeTable.Intern(Builder, entry.Interface);
            Builder.AddNativeInterfaceBases(new NativeInterfaceBases(definition,
                [.. entry.Bases.Select(@base => TypeTable.Intern(Builder, @base))]));
        }
        foreach (var index in program.NativeWitnessClasses)
        {
            var fields = program.Classes[index].Fields.Select(field =>
            {
                var reference = field.NativeContractType ?? Reference(field.Type);
                TypeTable.Intern(Builder, reference);
                return new NativeWitnessField(field.Name, reference);
            }).ToImmutableArray();
            Builder.AddNativeType(new NativeTypeWitness(classTypes[index], fields));
        }
    }
}

internal sealed partial class FunctionEmitter
{
    private readonly List<(InstructionId Instruction, SymbolIdentity Token)> tokenRelocations = [];

    private Register EmitProviders(TokenDefinition token, IrType type)
    {
        var dest = Acquire(type);
        var local = context.ResolveToken(token);
        var operand = local is { } id ? checked((uint)(id.Value - 1)) : 0;
        var instruction = code.EmitProviders(dest, operand);
        if (local is null)
            tokenRelocations.Add((instruction, token.Identity));
        return dest;
    }
}
