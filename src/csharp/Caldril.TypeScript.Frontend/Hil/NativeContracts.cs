using System.Collections.Immutable;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Projects;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilProject
{
    internal Dictionary<NativeName, NativeDeclaration> LocalNatives { get; } = [];
    internal Dictionary<NativeName, NativeDeclaration> LinkedNatives { get; } = [];
    // A library can take a host map declared in another object. The map
    // shape in its own HIL distinguishes this from a plain ReadonlyMap
    // compiled without the alias, even if both depend on the same package.
    internal HashSet<NativeName> ImportedMaps { get; } = [];
    private bool KnowsMap(SourceFile source, NativeName id) =>
        !Contracts.TryGetValue(source, out var target) ||
        target.Unit.Project.LocalNatives.ContainsKey(id) || target.Unit.Project.ImportedMaps.Contains(id);
    internal Dictionary<Target.Package, NativeOperation> NativeCalls { get; } = new(ReferenceEqualityComparer.Instance);
    internal Dictionary<Op, NativeOperation> NativeProperties { get; } = new(ReferenceEqualityComparer.Instance);
    private NativeTypes? nativeTypes;
    internal NativeName? NativeMap(Checking.Type type) => nativeTypes?.NativeMap(type) is { } map ? NativeName(map) : null;
    internal NativeDeclaration? NativeDeclaration(NativeName id) =>
        LocalNatives.GetValueOrDefault(id) ?? LinkedNatives.GetValueOrDefault(id);

    internal NativeName NativeName(Symbol owner)
    {
        var declaration = NativeInterface.Declaration(owner);
        var file = GetSourceFileOfNode(declaration)!;
        return new(ContractModule(file)?.File ?? file.FileName, owner.Name);
    }

    // spec: CMP-NATIVE-004
    private void DeclareNatives(NativeTypes types)
    {
        nativeTypes = types;
        foreach (var file in layout.Files.Select(f => f.File).Concat(Contracts.Keys))
        {
            var seen = new HashSet<Symbol>();
            foreach (var declaration in file.Statements().Where(NativeInterface.HasLibrary))
            {
                var owner = declaration.Kind == Kind.VariableStatement
                    ? declaration.DeclarationListSlot!.DeclarationsList![0].Symbol()!
                    : declaration.Symbol()!;
                if (!seen.Add(owner)) continue;
                var id = NativeName(owner);
                var contract = NativeInterface.Read(declaration, out var issue)
                    ?? throw new SourceRefusal(declaration, $"The tags of '{id.Name}' are malformed: {issue}.");
                if (NativeStatics.Statement(owner) is { } statics &&
                    (NativeStatics.MembersOf(statics) == null || NativeInterface.Read(statics, out _) is not { } stated || !contract.Matches(stated)))
                    throw Invalid(declaration, id);
                var bases = (NativeInterface.Declaration(owner).HeritageClausesList ?? [])
                    .SelectMany(clause => clause.TypesList ?? [])
                    .Select(type => NativeName(types.NativeInterfaceAt(type)
                        ?? throw new SourceRefusal(type, "A native interface needs a declared native base."))).ToImmutableArray();
                var described = new NativeDeclaration(id, contract, bases);
                DeclareMembers(types, owner, described);
                if (Contracts.TryGetValue(file, out var linked))
                {
                    if (!linked.Unit.Project.LocalNatives.TryGetValue(id, out var published) ||
                        !published.Contract.Matches(contract) || !published.Bases.SequenceEqual(bases) ||
                        published.Members.Count != described.Members.Count ||
                        described.Members.Any(p => published.Members.GetValueOrDefault(p.Key)?.Matches(p.Value) != true))
                        throw Invalid(declaration, id);
                    LinkedNatives.Add(id, published);
                }
                else LocalNatives.Add(id, described);
            }
        }
        foreach (var record in types.NativeRecords)
        {
            var id = record.Value.Id;
            var space = NativeInterface.RecordNamespace(record.Declaration, out var issue);
            if (issue != null) throw new SourceRefusal(record.At, issue);
            if (Contracts.TryGetValue(GetSourceFileOfNode(record.Declaration)!, out var linked))
            {
                if (!linked.Unit.Project.NativeRecords.TryGetValue(id, out var published))
                    throw new SourceRefusal(record.Declaration,
                        $"The record '{record.Name}' has no host layout in '{id.File}': no native interface of that project passes it.");
                if (published.Namespace != space || !NativeParameter.Match(record.Fields, published.Fields))
                    throw Invalid(record.Declaration, id);
            }
            else if (!NativeRecords.TryAdd(id, new(id, space, record.Fields)) &&
                !NativeParameter.Match(record.Fields, NativeRecords[id].Fields)) throw Invalid(record.Declaration, id);
        }

        static SourceRefusal Invalid(Node at, NativeName id) =>
            new(at, $"The native contract of '{id.File}/{id.Name}' disagrees with its declarations. Rebuild the library.");
    }

    // Destructuring and compound writes use the same access operations
    // as explicit source reads and writes. Preserve the declaring owner
    // for an inherited property or index signature in each case.
    private void BindNativeProperties(Program program)
    {
        if (nativeTypes == null) return;
        foreach (var (_, op) in program.Ops)
        {
            if (op.Kind is not (OpKind.Read or OpKind.ReadAt or OpKind.Write or OpKind.WriteAt) ||
                op.Operands.Count == 0 || NativeProperties.ContainsKey(op) || op.Detail == "method" ||
                op.Operands[0].TypeOf.Shape?.Value.Arms.Where(a => a != Caldril.Shapes.Ty.Null && a != Caldril.Shapes.Ty.Undefined)
                    .ToArray() is not [HilShapes.Handle { Owner: { } owner }]) continue;
            var write = op.Kind is OpKind.Write or OpKind.WriteAt;
            if (nativeTypes.NativeIndexerOf(owner) is { } index)
                NativeProperties.Add(op, NativeMember(index.Declarer, write ? "set" : "get", index.Member, false));
            else if (op.Name is { } name && nativeTypes.NativeMemberOf(owner, name) is { Member.Kind: not Kind.MethodSignature } property)
                NativeProperties.Add(op, NativeMember(property.Declarer, write ? "set:" + name : name, property.Member, false));
        }
    }

    private void MergeNatives(HilProject other)
    {
        // Only the imported declaration scopes are bound by the checker.
        // Every linked call (including a stripped one) still needs its ABI.
        foreach (var (id, declaration) in other.LocalNatives)
            if (LinkedNatives.TryAdd(id, declaration) && Contracts.Values.Any(scope => scope.Module.File == id.File))
                throw new NotSupportedException($"No declaration for the native interface '{id.File}/{id.Name}'. Rebuild the library.");
        foreach (var (key, call) in other.NativeProperties) NativeProperties.Add(key, call);
        foreach (var (key, call) in other.NativeCalls) NativeCalls.Add(key, call);
    }

    private NativeOperation NativeMember(Symbol owner, string name, Node site, bool isStatic)
    {
        if (NativeDeclaration(NativeName(owner))?.Members.GetValueOrDefault(name) is not { } member ||
            member.IsStatic != isStatic)
            throw new SourceRefusal(site, $"The native interface '{owner.Name}' does not declare '{name}'. Rebuild the library.");
        return member;
    }

    internal Target.Package NativeCall(Symbol owner, string name, Node site, bool isStatic)
    {
        var call = NativeMember(owner, name, site, isStatic);
        var target = new Target.Package(NativeDeclaration(call.Owner)!.Contract.Library, call.Symbol);
        NativeCalls.Add(target, call);
        return target;
    }
}
