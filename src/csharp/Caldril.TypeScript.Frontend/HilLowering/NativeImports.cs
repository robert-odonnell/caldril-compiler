using System.Collections.Immutable;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Frontend.Projects;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed record HostCall(IrCallee.Native Target, ImmutableArray<IrType> Parameters, IrType Result)
    {
        internal IrType? Receiver { get; init; }
        internal int Required { get; init; }
    }

    private readonly Dictionary<NativeOperation, HostCall> nativeCalls = new(ReferenceEqualityComparer.Instance);
    private readonly List<ModuleImport.Native> nativeImports = [];
    private readonly Dictionary<ModuleTypeIdentity.Nominal, IrNativeInterfaceBases> nativeBases = [];
    private readonly Dictionary<NativeName, NativeRecordType> nativeRecords = [];
    private readonly SortedSet<int> nativeWitnesses = [];
    private bool nativeObjects;

    // spec: VM-NATIVE-001(1,5), CMP-NATIVE-001(2,5), CMP-NATIVE-004(1)
    // Collect calls from every object before selecting any executable roots.
    // Link and load have the same obligation even if the caller is stripped.
    private void PrepareNatives()
    {
        if (project?.Link == null) return;
        var declarations = project.LocalNatives.Values.Concat(project.LinkedNatives.Values);
        var owners = new Dictionary<ModuleTypeIdentity.Nominal, NativeDeclaration>();
        foreach (var declaration in declarations)
        {
            var type = project.NativeType(declaration.Id).Type;
            var bases = declaration.Bases.Select(name => project.NativeType(name).Type).ToImmutableArray();
            if (!owners.TryAdd(type, declaration))
            {
                var prior = owners[type];
                if ((prior.Contract.Library, prior.Contract.Version) != (declaration.Contract.Library, declaration.Contract.Version) ||
                    !prior.Bases.Select(name => project.NativeType(name).Type).SequenceEqual(bases))
                    throw new ImportedClassContractException($"Conflicting native interface '{type.Name}' in '{prior.Id.File}' and '{declaration.Id.File}'.");
            }
            else if (!bases.IsEmpty)
                nativeBases.Add(type, new(type, bases));
        }
        foreach (var source in project.Link.Libraries.Select(unit => unit.Project).Append(project))
            foreach (var pair in source.NativeRecords)
                nativeRecords.Add(pair.Key, pair.Value);

        foreach (var operation in project.NativeCalls.Values.Concat(project.NativeProperties.Values))
            RegisterNative(operation);
        if (owners.Count > 0) PrepareNativeEntries();
    }

    private readonly Dictionary<string, uint> nativeVersions = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Library, string Interface, string Symbol, bool Factory), ModuleImport.Native> registeredNatives = [];

    private HostCall RegisterNative(NativeOperation operation)
    {
        if (nativeCalls.TryGetValue(operation, out var known)) return known;
        var declaration = project!.NativeDeclaration(operation.Owner)!;
        var contract = declaration.Contract;
        var type = project.NativeType(operation.Owner).Type;
        var expected = new FunctionSignature([.. operation.Parameters.Select(p =>
            new ModuleParameterType(NativeReference(p.Value), ModulePassStyle.Value, ModuleMutability.Immutable))],
            NativeReference(operation.Result));
        var imported = new ModuleImport.Native(contract.Library, contract.Version, type.Name, operation.Symbol,
            operation.IsFactory, contract.Grants, expected, operation.IsStatic,
            new ModuleTypeReference.Closed(new(type, ModuleNullability.Oblivious)));
        // One registration serves all symbols of a library at one
        // version. Method lookup uses the symbol alone, including for
        // statics. Receiver requirements are part of its signature.
        if (!nativeVersions.TryAdd(contract.Library, contract.Version) && nativeVersions[contract.Library] != contract.Version)
            throw new ImportedClassContractException($"NativeSignatureMismatch: '{contract.Library}' is required at both version {nativeVersions[contract.Library]} and version {contract.Version}.");
        var key = (contract.Library, type.Name, operation.Symbol, operation.IsFactory);
        if (registeredNatives.TryGetValue(key, out var prior))
        {
            if (prior.IsStatic != imported.IsStatic || !prior.Rights.Order(StringComparer.Ordinal).SequenceEqual(imported.Rights.Order(StringComparer.Ordinal)) ||
                operation.HasReceiver && !SameType(prior.InterfaceType, imported.InterfaceType) ||
                !SameType(prior.ExpectedSignature.ReturnType, expected.ReturnType) ||
                prior.ExpectedSignature.Parameters.Length != expected.Parameters.Length ||
                !prior.ExpectedSignature.Parameters.Zip(expected.Parameters).All(pair => SameType(pair.First.Type, pair.Second.Type)))
                throw new ImportedClassContractException($"NativeSignatureMismatch: conflicting native contracts for '{contract.Library}:{(operation.IsFactory ? "create<" + type.Name + ">" : operation.Symbol)}'.");
            imported = prior;
        }
        else
        {
            registeredNatives.Add(key, imported);
            nativeImports.Add(imported);
        }
        var call = new HostCall(new(imported), [.. operation.Parameters.Select(p => NativeSlot(p.Value))], NativeSlot(operation.Result))
        {
            Receiver = operation.HasReceiver ? project.Handle(operation.Owner) : null,
            Required = operation.Required,
        };
        nativeCalls.Add(operation, call);
        nativeObjects |= operation.Parameters.Any(p => p.Value.Kind == NativeKind.Object || p.Value.Absent && p.Value.Element.Kind == NativeKind.Object);
        return call;

        static bool SameType(ModuleTypeReference first, ModuleTypeReference second) =>
            TypeContractFingerprintBuilder.EncodeReference(first) == TypeContractFingerprintBuilder.EncodeReference(second);
    }

    private bool NativeWidens(IrType from, IrType to)
    {
        if (project == null || nativeBases.Count == 0 || !from.IsForeign || !to.IsForeign ||
            from.Index == to.Index || from.IsNullable && !to.IsNullable) return false;
        var wanted = project.Foreign[to.Index].Definition;
        var current = new Stack<ModuleTypeIdentity.Nominal>();
        var seen = new HashSet<ModuleTypeIdentity.Nominal>();
        current.Push(project.Foreign[from.Index].Definition);
        while (current.TryPop(out var type))
        {
            if (type == wanted) return true;
            if (seen.Add(type) && nativeBases.TryGetValue(type, out var entry))
                foreach (var parent in entry.Bases) current.Push(parent);
        }
        return false;
    }
}
