using Caldril.TypeScript.Frontend.Findings;
using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;
using Caldril.Diagnostics;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Diagnostic = Caldril.Diagnostics.Diagnostic;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Projects;

// Native interfaces (03-profile.html section 8.9): an exported interface whose documentation
// comment has the tag `@library name` is implemented by the host. Its values are the host's
// handles, and a call of one of its methods is a direct host call. The tags state everything;
// nothing is inferred from the interface's shape, its name or its file.
//
//     /** @library sample.kernel
//      *  @version 1
//      *  @grants model
//      *  @namespace Sample */
//     export interface IBody { volume(): number; }
//
// `@namespace` in the file's own comment (MarkerTags.OfFile) is the namespace of each native
// interface, native map and record of the file that states none. No other tag has a file form.
//
// A library publishes the interface with its tags (ProjectDeclarations.cs), which are all another
// project needs for checking. Its HIL object carries the host ABI and each call target.
//
// An alias of ReadonlyMap with the same tags is the host's map: its values are the host's handles
// and the program's own maps of that type, and a native call copies one of the latter.
//
// Checker.KeepsNativeIdentity (Profile/Relater.Profile.cs) makes the type nominal,
// NativeTypes.cs describes it, and the linker lowers its host calls.
internal sealed record NativeInterface(string Library, uint Version, ImmutableArray<string> Grants, string? Namespace)
{
    internal const string LibraryTag = "library";
    private const string VersionTag = "version";
    private const string GrantsTag = "grants";
    private const string NamespaceTag = "namespace";

    // A binder's symbol never changes its declarations' text.
    private static readonly ConditionalWeakTable<Symbol, StrongBox<bool>> Known = [];

    // Whether the interface is native: a declaration of it has the tag, well formed or not.
    // Check refuses a malformed one, so it is never taken for an ordinary interface meanwhile.
    internal static bool Is(Symbol? symbol) => symbol is not null && (symbol.Flags & SymbolFlags.Interface) != 0 &&
        Known.GetValue(symbol, static s => new(s.Declarations?.Any(d => d.Kind == Kind.InterfaceDeclaration && HasLibrary(d)) == true)).Value;

    // A type alias that is the host's map: `export type BodyMap = ReadonlyMap<string, IBody>`.
    internal static bool IsAlias(Node declaration) => declaration.Kind == Kind.TypeAliasDeclaration && HasLibrary(declaration);

    internal static bool HasLibrary(Node declaration) => MarkerTags.Documented(declaration).Any(static tag => tag.Name == LibraryTag);

    // The tags of a tagged declaration that belong in a library's declarations.
    internal static bool IsTag(string name) => name is LibraryTag or VersionTag or GrantsTag or NamespaceTag;

    // The type the host and other modules know the interface by: in the namespace it states, or
    // in its file's.
    internal ModuleTypeIdentity.Nominal TypeOf(string module, ImmutableArray<string> file, string name) =>
        new(new ModuleIdentity(module), new ModuleNamespace(Namespace is { } stated ? [.. stated.Split('.')] : file), name, 0);

    // `export declare const IRun: { ... }` with the tag: static members (NativeStatics.cs).
    internal static bool IsStatics(Node statement) => statement.Kind == Kind.VariableStatement && HasLibrary(statement);

    internal static Node Declaration(Symbol symbol) =>
        symbol.Declarations!.FirstOrDefault(static d => d.Kind is Kind.InterfaceDeclaration or Kind.TypeAliasDeclaration && HasLibrary(d)) ?? NativeStatics.Statement(symbol)!;

    // The declaration a name reads on a handle: a method, a property (its getter when written as
    // accessors), or the index signature, which every name reads.
    internal static Node? Member(Symbol symbol, string name) =>
        Declaration(symbol).Members().FirstOrDefault(m => m.Kind is Kind.MethodSignature or Kind.PropertySignature or Kind.GetAccessor && m.Name()?.Text == name) ??
        Indexer(symbol);

    internal static Node? Indexer(Symbol symbol) =>
        Declaration(symbol).Members().FirstOrDefault(static m => m.Kind == Kind.IndexSignature);

    internal static bool HasNamespace(Node declaration) => MarkerTags.Documented(declaration).Any(static tag => tag.Name == NamespaceTag);

    // The namespace the file's own comment states for its declarations, null when it states none. The
    // comment of a native declaration is not the file's, whatever follows it.
    private static string? FileNamespace(Node declaration) => FileNamespace(GetSourceFileOfNode(declaration)!, out _);

    internal static string? FileNamespace(SourceFile file, out string? problem)
    {
        problem = null;
        var tags = MarkerTags.OfFile(file);
        var stated = tags.Where(static tag => tag.Name == NamespaceTag).ToList();
        if (stated.Count == 0 || file.Statements() is [var first, ..] && HasLibrary(first) && MarkerTags.Documented(first).SequenceEqual(tags))
            return null;
        if (tags.FirstOrDefault(static tag => tag.Name is LibraryTag or VersionTag or GrantsTag) is { } other)
            problem = $"'@{other.Name}' is written on each native interface, and only '@namespace' for a whole file";
        else if (stated.Count > 1)
            problem = "'@namespace' is written more than once";
        else if (!stated[0].Text.Split('.').All(IsNamespaceSegment))
            problem = $"'@namespace' takes one dotted name, not '{stated[0].Text}'";
        return problem is null ? stated[0].Text : null;
    }

    // Whether the declaration, or its file for it, states a namespace.
    internal static bool StatesNamespace(Node declaration) => HasNamespace(declaration) || FileNamespace(declaration) is not null;

    // The tags a library's declarations write for a declaration: each states the file's namespace itself.
    internal static ImmutableArray<MarkerTag> PublishedTags(Node declaration)
    {
        ImmutableArray<MarkerTag> kept = [.. MarkerTags.Documented(declaration).Where(tag => IsTag(tag.Name))];
        return !HasNamespace(declaration) && FileNamespace(declaration) is { } @namespace ? kept.Add(new(NamespaceTag, @namespace)) : kept;
    }

    // The namespace the host knows a record by, when the record's tag or its file states one.
    internal static string? RecordNamespace(Node declaration, out string? problem)
    {
        problem = null;
        var tags = MarkerTags.Documented(declaration).Where(static tag => tag.Name == NamespaceTag).ToList();
        if (tags.Count == 0)
            return FileNamespace(declaration);
        if (tags.Count == 1 && (tags[0].Text ?? "").Split('.').All(IsNamespaceSegment))
            return tags[0].Text;
        problem = tags.Count > 1 ? "'@namespace' is written more than once" : $"'@namespace' takes one dotted name, not '{tags[0].Text}'";
        return null;
    }

    internal static NativeInterface? Read(Node declaration, out string? problem)
    {
        problem = null;
        var tags = MarkerTags.Documented(declaration);
        foreach (var name in new[] { LibraryTag, VersionTag, GrantsTag, NamespaceTag })
            if (tags.Count(tag => tag.Name == name) > 1)
            {
                problem = $"'@{name}' is written more than once";
                return null;
            }
        string? Text(string name) => tags.FirstOrDefault(tag => tag.Name == name)?.Text;

        var library = Text(LibraryTag) ?? "";
        if (library.Length == 0 || library.Any(static c => char.IsWhiteSpace(c) || c == ','))
        {
            problem = $"'@library' takes one library name, not '{library}'";
            return null;
        }
        uint version = 1;
        if (Text(VersionTag) is { } written && !uint.TryParse(written, NumberStyles.None, CultureInfo.InvariantCulture, out version))
        {
            problem = $"'@version' takes one whole number, not '{written}'";
            return null;
        }
        var grants = ImmutableArray<string>.Empty;
        if (Text(GrantsTag) is { } rights)
        {
            grants = [.. rights.Split(' ', StringSplitOptions.RemoveEmptyEntries)];
            if (grants.IsEmpty || grants.Any(static g => g.Contains(',')) || grants.Distinct().Count() != grants.Length)
            {
                problem = $"'@grants' takes the names of the rights, each once and separated by spaces, not '{rights}'";
                return null;
            }
        }
        var @namespace = Text(NamespaceTag);
        if (@namespace is not null && !@namespace.Split('.').All(IsNamespaceSegment))
        {
            problem = $"'@namespace' takes one dotted name, not '{@namespace}'";
            return null;
        }
        return new(library, version, grants, @namespace ?? FileNamespace(declaration));
    }

    // Whether both state one contract, whatever the order of their grants.
    internal bool Matches(NativeInterface other) => (Library, Version, Namespace) == (other.Library, other.Version, other.Namespace) &&
        Grants.Order(StringComparer.Ordinal).SequenceEqual(other.Grants.Order(StringComparer.Ordinal));

    private static bool IsNamespaceSegment(string segment) => segment.Length != 0 &&
        (char.IsAsciiLetter(segment[0]) || segment[0] == '_') && segment.All(static c => char.IsAsciiLetterOrDigit(c) || c == '_');
}

internal static class NativeInterfaceChecks
{
    internal static void Check(ProjectLayout layout, NativeTypes types, SourceSpans spans, DiagnosticBag diagnostics)
    {
        var names = new HashSet<(string Namespace, string Name)>();
        var checkedFiles = new HashSet<SourceFile>();
        // A referenced library's native interfaces are the host's here too.
        var any = (layout.HilScopes?.Keys.AsEnumerable() ?? [])
            .Any(static file => file.Statements().Any(NativeInterface.HasLibrary));
        foreach (var file in layout.Files)
            CheckDeclarations(file.File);
        if (any)
        {
            CheckRecords();
            foreach (var file in layout.Files)
                CheckUses(file.File);
            CheckLibraryMaps();
            foreach (var (at, why) in types.RefusedAssignments()) Refuse(at, why, Refusals.NativeConversion);
        }

        void Refuse(Node at, string message, ProfileRule rule) => spans.Error(diagnostics, at, message, rule);
        // Once for each file with something the host knows by name.
        void CheckFileTags(Node declaration)
        {
            var file = GetSourceFileOfNode(declaration)!;
            if (checkedFiles.Add(file) && NativeInterface.FileNamespace(file, out var problem) is null && problem is not null)
                Refuse(file.Statements()[0], $"The tags of this file's own comment are malformed: {problem}.", Refusals.NativeInterfaceTags);
        }

        void NotBuilt(Node at, string what, ProfileRule rule) =>
            Refuse(at, $"Not supported yet: {what}.", rule);

        void CheckDeclarations(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            // 'create' and a re-export of it can be used before this
            // project declares a single native interface.
            CheckStaticsUse(node);
            switch (node.Kind)
            {
                case Kind.InterfaceDeclaration when NativeInterface.HasLibrary(node):
                    any = true;
                    CheckInterface(node);
                    return;
                case Kind.InterfaceDeclaration or Kind.ClassDeclaration or Kind.ClassExpression:
                    CheckHeritage(node);
                    break;
                case Kind.TypeAliasDeclaration when NativeInterface.HasLibrary(node):
                    any = true;
                    CheckAlias(node);
                    break;
                case Kind.VariableStatement when NativeInterface.HasLibrary(node):
                    any = true;
                    CheckStatics(node);
                    return;
            }
            foreach (var child in node.Children)
                CheckDeclarations(child);
        }

        void CheckHeritage(Node node)
        {
            foreach (var clause in node.HeritageClausesList ?? [])
            foreach (var type in clause.TypesList ?? [])
                if (types.NativeInterfaceAt(type) is { } native)
                    Refuse(type, $"Only the host implements the native interface '{native.Name}': " +
                        (node.Kind == Kind.InterfaceDeclaration ? "an ordinary interface cannot extend it." : "a class cannot implement it."), Refusals.NativeInterfaceSealed);
        }

        // What an interface and an alias of ReadonlyMap state alike.
        void CheckHead(Node node, string kind)
        {
            var name = node.Name()!;
            CheckFileTags(node);
            var contract = NativeInterface.Read(node, out var problem);
            if (contract is null)
                Refuse(name, $"The tags of the {kind} '{name.Text}' are malformed: {problem}.", Refusals.NativeInterfaceTags);
            else if (contract.Namespace is { } @namespace && !names.Add((@namespace, name.Text)))
                Refuse(name, $"Another native interface of this module is already named '{@namespace}.{name.Text}'.", Refusals.NativeInterfaceTags);
            if (node.Parent is not SourceFile || !HasSyntacticModifier(node, ModifierFlags.Export))
                Refuse(name, $"The {kind} '{name.Text}' must be declared with 'export' at the top level of its file.", Refusals.NativeInterfaceDeclaration);
        }

        // 'export type Name = ReadonlyMap<K, V>': the host's map, with ReadonlyMap's members.
        void CheckAlias(Node node)
        {
            var name = node.Name()!;
            CheckHead(node, "native map");
            if (node.TypeParameters().Count != 0)
                Refuse(name, $"The native map '{name.Text}' cannot have type parameters: the host has one type for it.", Refusals.NativeInterfaceDeclaration);
            else if (types.NativeMapAt(node) is not var (key, value, reason, shared))
                Refuse(node.Type() ?? name, $"A type alias with '@library' names a ReadonlyMap<K, V> the host implements, which '{name.Text}' does not. Declare anything else as an interface.", Refusals.NativeInterfaceDeclaration);
            else if (key is null || value is null)
                Refuse(node.Type()!, $"The native map '{name.Text}' does not cross to the host: {reason?.TrimEnd('.')}.", Refusals.NativeCrossingType);
            else if (shared is not null)
                Refuse(name, $"The native maps '{shared.Name}' and '{name.Text}' have one key type and one value type, so a value of one is a value of the other.", Refusals.NativeInterfaceDeclaration);
        }

        // Two libraries can each declare the one map of a key and a value type.
        void CheckLibraryMaps()
        {
            foreach (var (file, scope) in layout.HilScopes ?? [])
            foreach (var alias in file.Statements().Where(NativeInterface.IsAlias))
                if (types.NativeMapAt(alias) is { Shared: { } shared })
                {
                    var message = $"The native maps '{shared.Name}' and '{scope}'s '{alias.Name()!.Text}' have one key type and one value type, so a value of one is a value of the other.";
                    diagnostics.Report(Diagnostic.Error(DiagnosticCode.HirLoweringError, spans.Whole, message).Refused(Refusals.NativeInterfaceDeclaration));
                }
        }

        void CheckInterface(Node node)
        {
            var name = node.Name()!;
            var symbol = node.Symbol()!;
            CheckHead(node, "native interface");
            if (symbol.Declarations!.Count(static d => d.Kind is Kind.InterfaceDeclaration or Kind.ClassDeclaration) != 1)
                Refuse(name, $"The native interface '{name.Text}' must have one declaration.", Refusals.NativeInterfaceDeclaration);
            if (node.TypeParameters().Count != 0)
                Refuse(name, $"The native interface '{name.Text}' cannot have type parameters: the host has one type for it.", Refusals.NativeInterfaceDeclaration);
            var bases = new HashSet<Symbol>();
            foreach (var type in (node.HeritageClausesList ?? []).SelectMany(static clause => clause.TypesList ?? []))
                if (types.NativeInterfaceAt(type) is not { } @base)
                    Refuse(type, $"The native interface '{name.Text}' can extend only another native interface: the host implements every member it inherits.", Refusals.NativeInterfaceSealed);
                else if (!bases.Add(@base))
                    Refuse(type, $"The native interface '{name.Text}' extends '{@base.Name}' more than once.", Refusals.NativeInterfaceSealed);
            // The host binds a method to the interface that declares it, so a name has one declarer.
            var inherited = types.NativeInherited(symbol);
            foreach (var member in node.Members())
                if (member.Name() is { } own && inherited.FirstOrDefault(entry => entry.Name == own.Text).Declarer is { } declarer)
                    Refuse(own, $"The native interface '{name.Text}' inherits '{own.Text}' from '{declarer.Name}', whose method the host already implements.", Refusals.NativeInterfaceMemberForm);
            foreach (var shared in inherited.GroupBy(static entry => entry.Name).Where(static group => group.Count() > 1))
                Refuse(name, $"The native interface '{name.Text}' inherits '{shared.Key}' from both '{shared.First().Declarer.Name}' and '{shared.Last().Declarer.Name}', which are two methods of the host.", Refusals.NativeInterfaceMemberForm);
            var methods = new HashSet<string>(StringComparer.Ordinal);
            foreach (var member in node.Members())
                CheckMember(name.Text, member, methods);
            if (types.NativeIndexerOf(symbol) is var (_, indexer) && node.Members().Count + inherited.Count + (indexer.Parent == node ? 0 : 1) != 1)
                Refuse(indexer.Parent == node ? indexer : name, $"The native interface '{name.Text}' has an index signature, so it cannot have another member: a key could name either.", Refusals.NativeInterfaceMemberForm);
        }

        // A property is the host's accessor methods: 'Name.member' reads it and 'Name.set:member' writes it.
        void CheckProperty(string owner, Node member, HashSet<string> methods)
        {
            if (member.Name() is not { Kind: Kind.Identifier } name)
            {
                Refuse(member, $"A member of the native interface '{owner}' must have an ordinary name.", Refusals.NativeInterfaceMemberForm);
                return;
            }
            var display = $"{owner}.{name.Text}";
            // A 'get' and a 'set' of one name are one property.
            if (!methods.Add(member.Kind == Kind.SetAccessor ? "set:" + name.Text : name.Text))
                Refuse(name, $"The native interface '{owner}' declares '{name.Text}' more than once, but the host binds one member for each name.", Refusals.NativeInterfaceMemberForm);
            if ((member.Symbol()!.Flags & SymbolFlags.Optional) != 0)
                Refuse(name, $"The native property '{display}' cannot be optional: the host implements every property.", Refusals.NativeInterfaceMemberForm);
            if (member.Kind == Kind.SetAccessor && !member.Parent!.Members().Any(other => other.Kind == Kind.GetAccessor && other.Name()?.Text == name.Text))
                Refuse(name, $"The native property '{display}' has a setter and no getter.", Refusals.NativeInterfaceMemberForm);
            else if (types.NativePropertyCrossing(member, out var reason) is not { } crossing)
            {
                if (member.Kind != Kind.SetAccessor)   // its getter says it
                    Refuse(member.Type() ?? name, $"The native property '{display}' does not cross to the host: {reason?.TrimEnd('.')}.", Refusals.NativeCrossingType);
            }
            else if (member.Kind == Kind.SetAccessor && (member.Parameters() is not [var parameter] ||
                types.NativeSetterCrossing(parameter, out _)?.Matches(crossing) != true))
                Refuse(name, $"The setter of the native property '{display}' must take the type its getter returns.", Refusals.NativeInterfaceMemberForm);
        }

        // 'readonly [key: K]: V | undefined' is the host's method 'Name.get', and without 'readonly' a write is its 'Name.set'.
        void CheckIndexer(string owner, Node member)
        {
            if (types.NativeIndexCrossing(member, out var reason) is null)
                Refuse(member, $"An index signature of the native interface '{owner}' does not cross to the host: {reason?.TrimEnd('.')}.", Refusals.NativeCrossingType);
        }

        // `export declare const IRun: { ... }`, beside the interface IRun or alone.
        void CheckStatics(Node node)
        {
            if (node.DeclarationListSlot?.DeclarationsList is not [{ } declaration, ..] || declaration.Name() is not { } name ||
                NativeStatics.MembersOf(node) is not { } type)
            {
                Refuse(node, "The static members of a native interface are written 'export declare const IName: { method(): void; };': one constant with an object type and no value.", Refusals.NativeInterfaceDeclaration);
                return;
            }
            CheckFileTags(node);
            var contract = NativeInterface.Read(node, out var problem);
            if (contract is null)
                Refuse(name, $"The tags of the native interface '{name.Text}' are malformed: {problem}.", Refusals.NativeInterfaceTags);
            if (node.Parent is not SourceFile || !HasSyntacticModifier(node, ModifierFlags.Export))
                Refuse(name, $"The static members of the native interface '{name.Text}' must be declared with 'export' at the top level of their file.", Refusals.NativeInterfaceDeclaration);
            var beside = declaration.Symbol()!.Declarations!.FirstOrDefault(static d => d.Kind == Kind.InterfaceDeclaration);
            if (beside is null)
            {
                if (contract?.Namespace is { } @namespace && !names.Add((@namespace, name.Text)))
                    Refuse(name, $"Another native interface of this module is already named '{@namespace}.{name.Text}'.", Refusals.NativeInterfaceTags);
            }
            else if (contract is not null && (!NativeInterface.HasLibrary(beside) || NativeInterface.Read(beside, out _) is { } tags && !contract.Matches(tags)))
                Refuse(name, $"The interface '{name.Text}' and the constant that declares its static members must have the same '@library', '@version', '@grants' and '@namespace' tags.", Refusals.NativeInterfaceTags);
            if (type.Members().Count == 0)
                Refuse(name, $"The constant '{name.Text}' declares no static member.", Refusals.NativeInterfaceDeclaration);
            // The host binds one method for a name, static or not.
            var methods = new HashSet<string>(StringComparer.Ordinal);
            foreach (var member in beside?.Members() ?? [])
                if (member.Name() is { Kind: Kind.Identifier } instance)
                    methods.Add(instance.Text);
                else if (member.Kind == Kind.IndexSignature && !HasSyntacticModifier(member, ModifierFlags.Readonly))
                    methods.UnionWith(["get", "set"]);   // what a key reads and writes
            foreach (var member in type.Members())
                if (member.Kind == Kind.IndexSignature)
                    NotBuilt(member, $"an index signature of the constant '{name.Text}' of a native interface", Refusals.NativeInterfaceMember);
                else if (member.Kind == Kind.SetAccessor || member.Kind == Kind.PropertySignature && !HasSyntacticModifier(member, ModifierFlags.Readonly))
                    NotBuilt(member, $"a writable property of the constant '{name.Text}' of a native interface; declare it 'readonly'", Refusals.NativeInterfaceMember);
                else
                    CheckMember(name.Text, member, methods);
        }

        void CheckMember(string owner, Node member, HashSet<string> methods)
        {
            if (member.Kind == Kind.IndexSignature)
            {
                CheckIndexer(owner, member);
                return;
            }
            if (member.Kind is Kind.PropertySignature or Kind.GetAccessor or Kind.SetAccessor)
            {
                CheckProperty(owner, member, methods);
                return;
            }
            if (member.Kind != Kind.MethodSignature || member.Name() is not { Kind: Kind.Identifier } name)
            {
                Refuse(member, $"A member of the native interface '{owner}' must be a method or a property with an ordinary name.", Refusals.NativeInterfaceMemberForm);
                return;
            }
            var display = $"{owner}.{name.Text}";
            if (!methods.Add(name.Text))
                Refuse(name, $"The native method '{display}' has more than one signature, but the host binds one for each name.", Refusals.NativeInterfaceMemberForm);
            if ((member.Symbol()!.Flags & SymbolFlags.Optional) != 0)
                Refuse(name, $"The native method '{display}' cannot be optional: the host implements every method.", Refusals.NativeInterfaceMemberForm);
            if (member.TypeParameters().Count != 0)
                Refuse(name, $"The native method '{display}' cannot have type parameters: the host has one signature for it.", Refusals.NativeInterfaceMemberForm);
            foreach (var parameter in member.Parameters())
            {
                if (parameter.Initializer() is not null)
                    Refuse(parameter, $"A parameter of the native method '{display}' cannot state a default value: write it as optional, '{parameter.Name()?.Text}?: T', and the host decides what an omitted argument means.", Refusals.NativeInterfaceMemberForm);
                else if (types.NativeParameterCrossing(parameter, out var reason) is null)
                    Refuse(parameter, $"The parameter '{parameter.Name()?.Text}' of the native method '{display}' does not cross to the host: {reason?.TrimEnd('.')}.", Refusals.NativeCrossingType);
            }
            if (types.NativeResultCrossing(member, out var problem) is null && problem is not null)
                Refuse(member.Type() ?? name, $"The result of the native method '{display}' does not cross from the host: {problem.TrimEnd('.')}.", Refusals.NativeCrossingType);
        }

        // The host finds a record by its name, as it finds an interface.
        void CheckRecords()
        {
            foreach (var record in types.NativeRecords.Where(static record => record.Problem is null).DistinctBy(static record => (record.At, record.IsInstantiation ? record.Ordinal : -1)))
            {
                if (layout.FileOf(record.Declaration) is not { } file)
                    continue;   // a referenced library's, which its own compilation checked
                CheckFileTags(record.Declaration);
                var stated = NativeInterface.RecordNamespace(record.Declaration, out var problem);
                if (problem is not null)
                    Refuse(record.At, $"The tags of the record '{record.Name}', which crosses a native call, are malformed: {problem}.", Refusals.NativeInterfaceTags);
                else if (!names.Add((stated ?? string.Join(".", file.Namespace), record.Name)))
                    Refuse(record.At, $"The record '{record.Name}' crosses a native call, and another type of this module already has its name there" +
                        (record.At.Kind == Kind.TypeLiteral ? ": declare an interface for this object type." :
                        record.IsInstantiation ? $": declare an interface that extends '{types.TypeToString(record.Shape)}'." : "."), Refusals.NativeInterfaceTags);
            }
        }

        // Whether a pattern reads only properties of the handle, or keys of its index signature, each by its name.
        bool ReadsProperties(Symbol native, IEnumerable<Node> elements) => elements.All(element =>
            element.Kind is not Kind.SpreadAssignment && element.DotDotDotTokenSlot is null &&
            (element.Kind == Kind.BindingElement ? element.PropertyName() ?? element.Name() : element.Name()) is { Kind: Kind.Identifier or Kind.StringLiteral } key &&
            types.NativeMemberOf(native, key.Text) is ({ }, { Kind: not Kind.MethodSignature }));

        // A handle has its methods, its properties and its identity, nothing else.
        void CheckUses(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (types.UnsafeNativeUse(node) is { } problem)
                Refuse(node, problem, Refusals.NativeConversion);
            switch (node.Kind)
            {
                case Kind.PropertyAccessExpression when NativeAt(node.Expression()!) is { } native:
                    if (types.NativeMemberOf(native, node.Name()!.Text) is not ({ } declarer, { Kind: Kind.MethodSignature }))
                        break;
                    if (!(node.Parent is { IsCall: true } call && call.Expression() == node))
                        Refuse(node, $"The native method '{declarer.Name}.{node.Name()?.Text}' can only be called: wrap the call in an arrow to pass it.", Refusals.NativeMethodValue);
                    break;
                case Kind.CallExpression or Kind.TaggedTemplateExpression when NativeCallee(node) is { } method:
                    CheckObjects(node, method);
                    break;
                case Kind.ElementAccessExpression when NativeAt(node.Expression()!) is { } native && types.NativeIndexerOf(native) is null:
                    Refuse(node, $"A member of the native interface '{native.Name}' is read by its name.", Refusals.NativeMethodValue);
                    break;
                case Kind.ElementAccessExpression when types.Beside(node.Expression()!) is { } beside:
                    Refuse(node, $"A member of a value that may be the native interface '{beside.Name}' is read by its name, or by key once it is narrowed.", Refusals.NativeMethodValue);
                    break;
                case Kind.ObjectBindingPattern when types.NativeTypeAt(node) is { } native && !ReadsProperties(native, node.ElementsList ?? []):
                    Refuse(node, $"Destructuring the native interface '{native.Name}' reads its properties by name: its methods can only be called, and it has no rest.", Refusals.NativeMethodValue);
                    break;
                case Kind.BinaryExpression when node.OperatorTokenSlot!.Kind == Kind.EqualsToken && SkipParentheses(node.LeftSlot!) is { Kind: Kind.ObjectLiteralExpression } pattern &&
                    NativeAt(node.RightSlot!) is { } native && !ReadsProperties(native, pattern.PropertiesList ?? []):
                    Refuse(node, $"Destructuring the native interface '{native.Name}' reads its properties by name: its methods can only be called, and it has no rest.", Refusals.NativeMethodValue);
                    break;
                case Kind.SpreadAssignment when NativeAt(node.Expression()!) is { } native:
                    Refuse(node, $"The native interface '{native.Name}' has no fields to spread.", Refusals.NativeMethodValue);
                    break;
                case Kind.AsExpression or Kind.TypeAssertionExpression or Kind.SatisfiesExpression:
                    CheckAssertion(node);
                    break;
                case Kind.TypePredicate when node.Type() is { } narrowed && types.NativeTypeAt(narrowed) is { } native:
                    NotBuilt(node, $"a type predicate that names the native interface '{native.Name}'", Refusals.NativeConversion);
                    break;
                case Kind.BinaryExpression when node.OperatorTokenSlot!.Kind == Kind.InKeyword &&
                    NativeAt(node.RightSlot!) is { } native:
                    Refuse(node, $"The native interface '{native.Name}' has no fields to test for.", Refusals.NativeMethodValue);
                    break;
                case Kind.BinaryExpression when node.OperatorTokenSlot!.Kind == Kind.InstanceOfKeyword && NativeAt(node.LeftSlot!) is { } native:
                    Refuse(node, $"A handle of the native interface '{native.Name}' is an instance of no class.", Refusals.NativeConversion);
                    break;
                case Kind.BinaryExpression when node.OperatorTokenSlot!.Kind is Kind.EqualsEqualsEqualsToken or Kind.ExclamationEqualsEqualsToken:
                    CheckEquality(node);
                    break;
            }
            if (node.Kind is Kind.CallExpression or Kind.NewExpression or Kind.TaggedTemplateExpression)
                foreach (var (at, why) in types.RefusedAssignments(node)) Refuse(at, why, Refusals.NativeConversion);
            if ((node.IsCall || node.Kind == Kind.NewExpression) && types.NativeMapAsTable(node) is { } map)
                NotBuilt(map, $"passing a value of type '{types.TypeToString(types.GetTypeOfExpression(map))}', which may be the host's map and not a copy made with 'new Map(...)', to a parameter whose key or value is a type parameter, or to a project that does not know its alias", Refusals.NativeConversion);
            foreach (var child in node.Children)
                CheckUses(child);
        }

        // The constant has no value: only a call of one of its methods or a read of one of its properties names it.
        void CheckStaticsUse(Node node)
        {
            Symbol? named;
            if (node.Kind == Kind.ShorthandPropertyAssignment)
                named = types.GetShorthandValueSymbol(node.Name()!);
            else if (node.Kind is Kind.Identifier or Kind.PropertyAccessExpression &&
                !(node.Parent is { Kind: Kind.PropertyAccessExpression } access && access.Name() == node) && IsExpressionNode(node) && !IsPartOfTypeQuery(node))
                named = types.GetSymbolAtLocation(node.Kind == Kind.PropertyAccessExpression ? node.Name()! : node);
            else return;
            if (named == null) return;
            if (NativeStatics.IsFactory(named))
            {
                if (node.Parent is { Kind: Kind.ExportAssignment, IsExportEquals: false }) return;
                if (node.Kind == Kind.PropertyAccessExpression && types.GetSymbolAtLocation(node.Expression()!) == types.GlobalThis)
                    Refuse(node, "The host factory is not read through 'globalThis'. Write 'create' to call it.", Refusals.NativeCreate);
                else if (node.Parent is not { Kind: Kind.CallExpression } creation || creation.Expression() != node ||
                    ((creation.Flags | node.Flags) & NodeFlags.OptionalChain) != 0)
                    Refuse(node, "'create' can only be called, as 'create<T>()' with a native interface as T.", Refusals.NativeCreate);
                else if (creation.TypeArgumentsList is not [_] || types.NativeOf(types.GetTypeOfExpression(creation)) == null)
                    Refuse(creation, "'create<T>()' makes the host's handle of one native interface, an exported interface with the tag '@library'.", Refusals.NativeCreate);
                return;
            }
            if (named.ValueDeclaration is SourceFile && node.Parent is not { Kind: Kind.PropertyAccessExpression })
                foreach (var (name, exported) in types.ModuleProperties(named))
                {
                    if (NativeStatics.Statement(exported) != null)
                        Refuse(node, $"This module is used as a value, but '{exported!.Name}' has none: it names the static methods of a native interface.", Refusals.NativeMethodValue);
                    else if (NativeStatics.IsFactory(exported))
                        Refuse(node, $"This module is used as a value, but '{name}' has none: 'create' can only be called, as 'create<T>()' with a native interface as T.", Refusals.NativeCreate);
                }
            if (NativeStatics.Statement(named) == null || node.Parent is { Kind: Kind.PropertyAccessExpression, Parent: { IsCall: true } call } member &&
                    member.Expression() == node && call.Expression() == member && ((member.Flags | call.Flags) & NodeFlags.OptionalChain) == 0)
                return;
            if (node.Parent is { Kind: Kind.PropertyAccessExpression } read && read.Expression() == node && (read.Flags & NodeFlags.OptionalChain) == 0 &&
                NativeStatics.Called(read, types.GetSymbolAtLocation) is (_, { Kind: not Kind.MethodSignature }))
                return;
            Refuse(node, $"'{named.Name}' names the static methods of a native interface, not a value: call one by name, as in '{named.Name}.method()'.", Refusals.NativeMethodValue);
        }

        // The declaration of the native method a call names, a static or a handle's.
        Node? NativeCallee(Node call) => call.Expression() is { Kind: Kind.PropertyAccessExpression } callee
            ? NativeStatics.Called(callee, types.GetSymbolAtLocation)?.Method ??
                (NativeAt(callee.Expression()!) is not null ? types.GetSymbolAtLocation(callee.Name()!)?.Declarations?.FirstOrDefault(static d => d.Kind == Kind.MethodSignature) : null)
            : null;

        // The arguments of parameters of type 'object' (NativeObjects.cs).
        void CheckObjects(Node call, Node method)
        {
            List<Node> arguments = call.Kind == Kind.TaggedTemplateExpression ? [call.TemplateSlotNode!, .. call.TagSubstitutions()] : call.ArgumentsList ?? [];
            var parameters = method.Parameters();
            for (var i = 0; i < parameters.Count; i++)
            {
                if (types.NativeParameterCrossing(parameters[i], out _) is not ({ Kind: NativeKind.Object } or { Absent: true, Element.Kind: NativeKind.Object }))
                    continue;
                if (arguments.Take(i + 1).FirstOrDefault(static argument => argument.Kind == Kind.SpreadElement) is { } spread)
                {
                    Refuse(spread, $"The native method '{method.Name()!.Text}' reads the fields of its argument '{parameters[i].Name()!.Text}': pass it by itself, not in a spread.", Refusals.NativeObjectArgument);
                    return;
                }
                if (i < arguments.Count && types.GetTypeOfExpression(arguments[i]) is var given && types.Present(given) is { } present &&
                        types.ObjectRefusal(present) is { } problem)
                    Refuse(arguments[i], problem, Refusals.NativeObjectArgument);
            }
        }

        Symbol? NativeAt(Node expression) => types.NativeTypeAt(expression);

        void CheckAssertion(Node node)
        {
            var from = types.Present(types.GetTypeOfExpression(node.Expression()!));
            var to = types.Present(types.GetTypeOfExpression(node));
            // A union's handle is narrowed by a checked assertion, and a handle widens into its union and to a base.
            if (from is null || to is null || from == to || types.NativeOf(from) == null && types.NativeOf(to) == null ||
                from.Distributed().Contains(to) || to.Distributed().Contains(from) ||
                types.NativeOf(from) is { } handle && types.NativeOf(to) is { } wider && types.NativeExtends(handle, wider))
                return;
            Refuse(node, $"A native handle is not converted to or from another type: '{types.TypeToString(from)}' cannot be asserted as '{types.TypeToString(to)}'.", Refusals.NativeConversion);
        }

        void CheckEquality(Node node)
        {
            var left = types.GetTypeOfExpression(node.LeftSlot!);
            var right = types.GetTypeOfExpression(node.RightSlot!);
            var (a, b) = (types.Present(left), types.Present(right));
            if (a is null || b is null || a == b || types.NativeOf(a) == null && types.NativeOf(b) == null ||
                a.Distributed().Contains(b) || b.Distributed().Contains(a) ||
                types.ObjectDomain(a) || types.ObjectDomain(b) ||
                types.NativeOf(a) is { } first && types.NativeOf(b) is { } second && (types.NativeExtends(first, second) || types.NativeExtends(second, first)))
                return;
            Refuse(node, $"'===' compares the identities of two handles of one native interface, not '{types.TypeToString(left)}' with '{types.TypeToString(right)}'.", Refusals.NativeConversion);
        }
    }
}
