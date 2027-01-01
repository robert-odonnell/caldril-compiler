using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.Hil;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using Caldril.TypeScript.Frontend.Projects;
using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Runtime;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;

namespace Caldril.TypeScript.Frontend.Hil;

// One link per invocation. Every compilation has its own checker. Only declarations
// and the HIL objects they denote cross the boundary.
internal sealed partial class HilLink
{
    internal HilUnit? Runtime => Libraries.FirstOrDefault(unit => unit.Code.Name == RuntimeModule.Identity);
    internal List<HilUnit> Libraries { get; } = [];
    internal Dictionary<string, string> Pins { get; } = [];
    internal Dictionary<string, List<object?>> Rows { get; } = [];
    internal Dictionary<object, (string Name, int Id)> Foreign { get; } = new(ReferenceEqualityComparer.Instance);
}

internal sealed record HilUnit(Program Code, List<ModuleDeclarationScope> Scopes,
    Dictionary<(string File, string Name), Operand> Definitions, HilProject Project, string[] Dependencies)
{
    // spec: CMP-SOURCE-005(6). An inferred type may name a transitive
    // dependency. Declarations see the same pinned graph as the HIL.
    internal IReadOnlyCollection<string> ReferencedModules { get; init; } = Dependencies;

    // spec: CMP-HIL-022(4). The shared object owns its identity indexes.
    // Only functions in the runtime object may use its private intrinsics.
    internal IReadOnlyDictionary<string, Module> Files { get; } =
        Code.Modules.ToDictionary(module => module.File, StringComparer.Ordinal);
    internal IReadOnlySet<Function>? RuntimeFunctions { get; } =
        Code.Name == RuntimeModule.Identity ? Code.Functions.ToHashSet() : null;
}

internal sealed partial class HilProject
{
    internal HilLink? Link => project.Link;
    internal bool IsRuntimeLibrary => project.ModuleName == RuntimeModule.Identity;
    internal HilUnit? RuntimeUnit => Link?.Runtime;
    internal bool IsHost => project.Host != null;
    internal bool CheckingBodies => project.MainFile == null && !IsHost && !IsRuntimeLibrary;
    internal bool Effectful { get; set; }

    // spec: RMOD-ORIGINS-001. Scope strings are exact file identities.
    // Keep the runtime subset small, including files used only for types.
    internal ImmutableArray<ModuleOrigin> Origins(IEnumerable<string> runtimeFiles)
    {
        var runtime = runtimeFiles.ToHashSet(StringComparer.Ordinal);
        var origins = ImmutableArray.CreateBuilder<ModuleOrigin>();
        foreach (var unit in Link!.Libraries)
        {
            var name = unit.Code.Name;
            var files = unit.Scopes.Select(scope => scope.Name)
                .Where(file => name != RuntimeModule.Identity || runtime.Contains(name + "/" + file))
                .ToImmutableArray();
            if (files.IsEmpty) continue;
            origins.Add(new(new(name), [.. Convert.FromHexString(Link.Pins[name])],
                unit.Project.Effectful ? ModuleInitializationEffect.Effectful : ModuleInitializationEffect.Inert, files));
        }
        return origins.ToImmutable();
    }

    internal int OwnFileCount => project.Files.Length;
    internal bool CalledOnly => project.CalledOnly;
    internal string? Prefix => Link != null && project.MainFile == null ? project.ModuleName + "/" : null;
    internal IEnumerable<string> SourceNames => sources.Keys;
    private readonly Dictionary<int, (HilProject Owner, int Offset)> origins = [];
    // spec: CMP-HIL-001(1), CMP-HIL-005(6). The level belongs to the
    // function's defining project, even when a client lowers its body.
    internal bool Level4For(string file) =>
        sources.TryGetValue(file, out var index) && origins.TryGetValue(index, out var origin) ? origin.Owner.Level4 : Level4;

    internal Dictionary<SourceFile, (HilUnit Unit, Module Module)> Contracts { get; } = [];
    private readonly Dictionary<Node, SourceFile> resolvedContracts = [];
    internal SourceFile? ContractOf(Node specifier) => resolvedContracts.GetValueOrDefault(specifier);
    internal Module? ContractModule(SourceFile file) => Contracts.GetValueOrDefault(file).Module;
    // A signature synthesized by the checker (for example a decorator's
    // getter) has no containing source file and cannot come from a contract.
    internal bool FromContract(Node node) =>
        FindAncestor(node, static n => n is SourceFile) is SourceFile file && Contracts.ContainsKey(file);
    internal Dictionary<(string File, string Name), Operand> Definitions { get; } = [];

    internal Operand? Definition(Symbol symbol)
    {
        if (Link == null || (symbol.ValueDeclaration ?? symbol.Declarations?.FirstOrDefault()) is not { } node ||
            GetSourceFileOfNode(node) is not { } file || !Contracts.TryGetValue(file, out var owner)) return null;
        if (node == file) return new Operand.Whole(owner.Module.Space);
        if (node.Kind is not (Kind.FunctionDeclaration or Kind.ClassDeclaration or Kind.VariableDeclaration or
            Kind.EnumDeclaration or Kind.ModuleDeclaration)) return null;
        var name = ProjectExports.PublishedName(node, node.NameSlot?.Text ?? symbol.Name)!;
        return owner.Unit.Definitions.GetValueOrDefault((owner.Module.File, name));
    }

    internal void PrepareLink(TypeScriptAnalysis analysis, DiagnosticBag errors)
    {
        // A published null is null to its readers.
        analysis.Language.SettledNulls = false;
        Publish(analysis, errors);
        analysis.Language.SettledNulls = true;
    }

    private void ResolveContracts()
    {
        var published = new Dictionary<string, (HilUnit Unit, Module Module, ModuleDeclarationScope Scope)>(StringComparer.Ordinal);
        foreach (var unit in Link!.Libraries)
        {
            foreach (var scope in unit.Scopes)
            {
                var key = unit.Code.Name + "/" + scope.Name;
                // spec: RMOD-ORIGINS-001(2). An image has one owner for
                // each full file scope, even when library names overlap.
                if (!published.TryAdd(key, (unit, unit.Files[key], scope)))
                    throw new InvalidDataException($"The libraries '{published[key].Unit.Code.Name}' and '{unit.Code.Name}' " +
                        $"publish the same file scope '{key}'. Rename one of the files or libraries.");
            }
        }

        // Bind just the requested declarations and their signature edges.
        // Private runtime declarations are not ambient declarations of the client.
        Dictionary<string, SourceFile> files = new(StringComparer.Ordinal);
        var pending = new Queue<Node>(layout.Unresolved.Keys);
        while (pending.TryDequeue(out var specifier))
        {
            var text = RuntimeModule.FileSpecifier(specifier.Text);
            if (text == null) continue;
            if (text.StartsWith(RuntimeModule.Identity + "/", StringComparison.Ordinal) && !FromContract(specifier) &&
                !ModuleResolution.FileCandidates(text[(RuntimeModule.Identity.Length + 1)..]).Any(RuntimeModule.ProgramFiles.Contains))
                continue;
            // spec: CMP-SOURCE-005(6). Choose the project before looking
            // for its files. An extra project supplied by the client cannot
            // change the meaning of an import in a published declaration.
            var requester = GetSourceFileOfNode(specifier) is { } source &&
                Contracts.TryGetValue(source, out var contract) ? contract.Unit : null;
            var owner = Link.Libraries
                .Where(unit => text == unit.Code.Name || text.StartsWith(unit.Code.Name + "/", StringComparison.Ordinal))
                .Where(unit => requester == null || ReferenceEquals(requester, unit) ||
                    requester.ReferencedModules.Contains(unit.Code.Name))
                .MaxBy(unit => unit.Code.Name.Length);
            List<string> matches = owner != null && text.Length > owner.Code.Name.Length
                ? [.. ModuleResolution.FileCandidates(text[(owner.Code.Name.Length + 1)..])
                    .Select(path => owner.Code.Name + "/" + path).Where(owner.Files.ContainsKey)]
                : [];
            if (matches.Count > 1)
            {
                if (requester != null) throw new InvalidDataException($"Ambiguous HIL declaration dependency '{text}'.");
                layout.Unresolved[specifier] = ModuleResolution.Ambiguous(text, matches.Select(path => (path, path)));
                continue;
            }
            if (matches.Count == 0)
            {
                if (requester != null) throw new InvalidDataException($"Missing HIL declaration dependency '{text}'.");
                if (owner != null && !owner.Project.IsRuntimeLibrary && text != layout.ModuleName &&
                    !text.StartsWith(layout.ModuleName + "/", StringComparison.Ordinal))
                {
                    var name = owner.Code.Name;
                    var path = text.Length > name.Length ? text[(name.Length + 1)..] : "";
                    var offered = owner.Scopes.Select(scope => scope.Name).Order(StringComparer.Ordinal);
                    layout.Unresolved[specifier] = path.Length == 0
                        ? new($"'{name}' is a TypeScript project; name one of its files: {string.Join(", ", offered.Select(file => $"'{name}/{file}'"))}.")
                        : new($"The TypeScript project '{name}' has no file '{path}'. It has: {string.Join(", ", offered)}.");
                }
                continue;
            }
            var key = matches[0];
            if (!files.TryGetValue(key, out var file))
            {
                var (unit, module, scope) = published[key];
                var errors = new DiagnosticBag();
                var tree = SyntaxParser.Parse(new SourceId(0), scope.Text, errors);
                if (tree == null || errors.HasErrors)
                {
                    var origin = ContractSite(specifier);
                    layout.Unresolved[origin] = new(Rebuild(unit, key, "do not parse. " + errors.Freeze().Items.FirstOrDefault()?.Message), IsLink: true);
                    continue;
                }
                file = AstBuilder.Build(key + ".d.ts", scope.Text, tree);
                file.ExternalModuleIndicator ??= file;
                Binder.BindSourceFile(file);
                if (file.BindDiagnostics.Count != 0)
                {
                    layout.Unresolved[ContractSite(specifier)] = new(Rebuild(unit, key, "have conflicting declarations."), IsLink: true);
                    continue;
                }
                contractSites.Add(file, ContractSite(specifier));
                files.Add(key, file);
                Contracts.Add(file, (unit, module));
                foreach (var nested in ModuleResolution.Specifiers(file)) pending.Enqueue(nested);
            }
            resolvedContracts[specifier] = file;
            layout.Unresolved.Remove(specifier);
        }
        layout.HilScopes = files.ToDictionary(pair => pair.Value, pair => pair.Key);
    }

    // A type-only edge orders two already needed modules, without itself
    // starting a file. Keep the DFS order within each project.
    internal IEnumerable<Module> Ordered(List<Module> reached)
    {
        Dictionary<string, int> rank = [];
        foreach (var unit in Link!.Libraries.OrderBy(u => u.Code.Name, StringComparer.Ordinal)) Visit(unit);
        return reached.OrderBy(module => rank.GetValueOrDefault(module.File, int.MaxValue));

        void Visit(HilUnit unit)
        {
            if (rank.ContainsKey(unit.Code.Modules[0].File)) return;
            foreach (var name in unit.Dependencies)
                Visit(Link.Libraries.Single(u => u.Code.Name == name));
            var group = rank.Count;
            foreach (var m in unit.Code.Modules) rank.Add(m.File, group);
        }
    }

    internal Program Combine(Program own)
    {
        BindNativeProperties(own);
        foreach (var unit in Link!.Libraries)
        {
            var other = unit.Project;
            MergeNatives(other);
            MergeServices(other);
            foreach (var (function, role) in other.Composers) Composers.Add(function, role);
            foreach (var (key, reason) in other.Eligibility) Eligibility.Add(key, reason);
            var offset = sources.Count;
            foreach (var module in unit.Code.Modules)
            {
                if (!sources.TryAdd(module.File, sources.Count))
                    throw new NotSupportedException($"Duplicate HIL file '{module.File}'.");
                origins.Add(sources[module.File], (other, offset));
            }
            if (IsRuntimeLibrary) continue;
            foreach (var (key, place) in other.ImportSites) ImportSites.Add(key, place);
            foreach (var (key, span) in other.Reads) Reads.Add(key, span with { Source = span.Source + offset });
            foreach (var (key, span) in other.Scopes) Scopes.Add(key, Move(span));
            foreach (var (key, span) in other.Declarations) Declarations.Add(key, Move(span));
            foreach (var (key, name) in other.Names) Names.Add(key, name);
            foreach (var (key, type) in other.DebugTypes) DebugTypes.Add(key, type);
            foreach (var (key, type) in other.FieldTypes) FieldTypes.Add(key, type);
            HiddenModuleBindings.UnionWith(other.HiddenModuleBindings);
            foreach (var (key, row) in other.Intrinsics) Intrinsics.Add(key, row);
            IrSpan? Move(IrSpan? span) => span is { } at ? at with { Source = at.Source + offset } : null;
        }
        return own with { Modules = [.. Link.Libraries.SelectMany(unit => unit.Code.Modules), .. own.Modules] };
    }

    internal void FinishLibrary(Program combined)
    {
        var own = combined with { Modules = combined.Modules.TakeLast(project.Files.Length).ToList() };
        var dependencies = resolvedContracts.Where(pair => !FromContract(pair.Key))
            .Select(pair => Contracts[pair.Value].Unit.Code.Name)
            .Where(name => name != RuntimeModule.Identity && name != project.ModuleName).Distinct().Order(StringComparer.Ordinal);
        Link!.Libraries.Add(new(own, Exports!.Scopes, Definitions, this, [.. dependencies]));
    }

    internal Function? ImportedMember(Node member, string? name)
    {
        if (Link == null || name == null || member.BodySlot != null || member.Parent is not { } parent ||
            !IsClassLike(parent) || parent.Symbol() is not { } symbol ||
            Definition(symbol) is not Operand.Made(var type)) return null;
        var kind = member.Kind switch
        {
            Kind.GetAccessor => FunctionKind.Getter,
            Kind.SetAccessor => FunctionKind.Setter,
            _ => FunctionKind.Method,
        };
        return type.Functions.Find(f => f.Member == name && f.Kind == kind &&
            f.IsStatic == HasSyntacticModifier(member, ModifierFlags.Static));
    }
}

internal sealed partial class HilBuilder
{
    private Function? ImportedMember(Node member) => member.NameSlot != null && member.BodySlot == null
        ? Project?.ImportedMember(member, MemberName(member.NameSlot)) : null;

    // Use the declaration writer's namespace path, including the block number of a
    // private namespace member. Re-exports resolve to the original declaration.
    private void RecordDefinitions(HilProject project)
    {
        if (project.Exports == null) return;
        foreach (var (node, code) in functions)
            if (node.Kind == Kind.FunctionDeclaration) Add(node, new Operand.Code(code));
        foreach (var (node, code) in classes)
            if (node.Kind == Kind.ClassDeclaration) Add(node, new Operand.Made(code));
        // spec: TS-MODULE-014(30). A declaration pattern publishes a
        // variable per binding. A block-local with the same name has no
        // entry in the declaration writer's surface.
        var published = project.Exports.Written.Where(static n => n.Kind == Kind.VariableStatement).ToHashSet();
        foreach (var (symbol, variable) in variables)
            if (symbol.ValueDeclaration is { } binding && GetRootDeclaration(binding) is
                { Kind: Kind.VariableDeclaration, Parent.Parent: { } statement } declaration && published.Contains(statement))
                Add(declaration, new Operand.Named(variable), symbol.Name);
        foreach (var (symbol, space) in spaces)
            if (symbol.ValueDeclaration is { } node && node is not SourceFile) Add(node, new Operand.Whole(space));
        foreach (var (node, variable) in givens)
            Add(node, new Operand.Named(variable), ProjectExports.DefaultBindingName(GetSourceFileOfNode(node)!));

        void Add(Node node, Operand value, string? name = null)
        {
            if (FindAncestor(node.Parent, IsFunctionLikeDeclaration) != null ||
                ProjectExports.PublishedName(node, name) is not { } key) return;
            project.Definitions.TryAdd((GetSourceFileOfNode(node)!.FileName, key), value);
        }
    }
}
