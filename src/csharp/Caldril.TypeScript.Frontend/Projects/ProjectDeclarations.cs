using Caldril.TypeScript.Frontend.Findings;
using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Caldril.Diagnostics;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Syntax;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Diagnostic = Caldril.Diagnostics.Diagnostic;

namespace Caldril.TypeScript.Frontend.Projects;

// What a TypeScript library exports to other TypeScript projects (27-modules.md section 16;
// profile section 8.7): per file, the file's declarations as
// TypeScript text, which the module carries in its DECLARATIONS section and an importing project
// checks against; and the declarations whose contract entries the module's EXPORTS holds.
internal sealed class ProjectExports
{
    // Each file's declarations, by its path, in path order.
    public List<ModuleDeclarationScope> Scopes { get; } = [];

    // Runtime token identities and source diagnostics need the original declarations.
    public HashSet<Symbol> Bindings { get; } = [];
    public List<Node> Written { get; } = [];

    // Anonymous default declarations have an export name but no local name.
    internal static string? DeclarationName(Node declaration) =>
        declaration.Name() is { Kind: Kind.Identifier } name ? name.Text :
        HasSyntacticModifier(declaration, ModifierFlags.Default) ? InternalSymbolName.Default : null;

    // spec: TS-MODULE-014(30)
    // The name of a declaration in its file's contract: its own name after those of the namespaces around
    // it, as in `N.Gear`. A block of `N` can keep a name to itself, and another block can have the same one:
    // `N:2.Gear` is what the second keeps. The number of a block is the same in the file and in the declarations.
    internal static string? PublishedName(Node declaration, string? name = null)
    {
        if ((name ?? DeclarationName(declaration)) is not { } path)
            return null;
        var isKept = false;
        var member = declaration;
        for (var around = declaration.Parent; around is not null; member = around, around = around.Parent)
        {
            isKept |= around.Kind == Kind.ModuleBlock && !HasSyntacticModifier(member, ModifierFlags.Export);
            if (around.Kind == Kind.ModuleDeclaration)
                path = $"{around.Name()!.Text}{(isKept ? ":" + BlockNumber(around).ToString(CultureInfo.InvariantCulture) : "")}.{path}";
        }
        return path;
    }

    private static int BlockNumber(Node block)
    {
        var number = 1;
        foreach (var other in block.Parent is SourceFile file ? file.Statements() : block.Parent?.Kind == Kind.ModuleBlock ? block.Parent.Statements() : [])
        {
            if (other == block)
                break;
            if (other.Kind == Kind.ModuleDeclaration && other.Name()!.Text == block.Name()!.Text)
                number++;
        }
        return number;
    }

    // An expression's default export is a binding. Use the same collision-free
    // local name in declarations and its exported getter.
    internal static string DefaultBindingName(SourceFile file)
    {
        var name = "__rillDefault";
        while (file.Locals()?.Get(name) is not null)
            name += "_";
        return name;
    }

    // Parameter properties are ordinary field declarations in the published class, before the others: an object gets them first.
    // spec: TS-LINK-001(6)
    public static IEnumerable<Node> ClassMembers(Node cls, bool includeParameterProperties = true)
    {
        if (includeParameterProperties)
            foreach (var parameter in cls.Members().Where(static member => member.Kind == Kind.Constructor).SelectMany(static member => member.Parameters()).Where(static parameter => IsParameterPropertyDeclaration(parameter, parameter.Parent!)))
                yield return parameter;
        foreach (var member in cls.Members())
            yield return member;
    }

}

// The declarations of a library's files, written from their source (profile section 8.7). A
// file's declarations are its source without code: every top-level declaration an export reaches
// (an exported one, and one an exported declaration's types name), with its types exactly as the
// source writes them or as inferred by the checker, bodies and initializers dropped.
// Relative specifiers become bare specifiers of the same project. The printer's inferred
// types must resolve to the same checked types before entering the object.
internal static class ProjectDeclarations
{
    public static ProjectExports Write(ProjectLayout layout, CheckedView checker, SourceSpans spans, DiagnosticBag diagnostics,
        Func<Node, string?>? bindingType = null)
    {
        var exports = new ProjectExports();
        // A scope whose name begins with `<` is a compiler record, never a file
        // (RMOD-SECTIONS-009(1); CMP-OWNERSHIP-002(1)).
        foreach (var file in layout.Files.Where(static file => file.Path.StartsWith('<')))
            diagnostics.Report(Diagnostic.Error(DiagnosticCode.HirLoweringError, spans.WholeOf(file.File),
                $"A library's file path cannot begin with '<': '{file.Path}'. Declarations scopes whose names begin with '<' are reserved for the compiler's records (RMOD-SECTIONS-009). Rename the file.").Refused(Refusals.ReservedFilePath));
        foreach (var file in layout.Files)
            Exported(layout, file, checker, exports);
        var writers = new Dictionary<SourceFile, FileWriter>(ReferenceEqualityComparer.Instance);
        var ordered = layout.Files.OrderBy(static file => file.Path, StringComparer.Ordinal).ToList();
        foreach (var file in ordered)
            writers.Add(file.File, new FileWriter(layout, file, checker, spans, diagnostics, exports, writers, bindingType));
        // An inferred type of one file can name a declaration of another, which that file then writes too.
        for (var any = true; any;)
        {
            any = false;
            foreach (var writer in writers.Values)
                any |= writer.Collect();
        }
        foreach (var file in ordered)
            exports.Scopes.Add(new ModuleDeclarationScope(file.Path, writers[file.File].Text()));
        if (!diagnostics.HasErrors)
        {
            foreach (var scope in exports.Scopes)
                CheckParses(layout, scope, spans, diagnostics);
        }
        // spec: CMP-SOURCE-009(6), CMP-HIL-001(6). Inspection sees the same positions.
        if (!diagnostics.HasErrors)
            WarnUnbackedFields(exports.Written, checker, spans, diagnostics);
        return exports;
    }

    // spec: CMP-SOURCE-009(6). Linked code shares the actual value, including
    // promises, mapped types and native handles. A declaration-only member
    // has no value to read unless it refines an inherited field.
    private static void WarnUnbackedFields(IEnumerable<Node> written, CheckedView checker, SourceSpans spans, DiagnosticBag diagnostics)
    {
        foreach (var owner in written)
        {
            if (owner.Kind != Kind.ClassDeclaration || owner.Symbol() is not { } symbol) continue;
            foreach (var member in owner.Members())
            {
                if (member.Kind != Kind.PropertyDeclaration || member.Name() is not { Kind: Kind.Identifier } name ||
                    !HasSyntacticModifier(member, ModifierFlags.Ambient) ||
                    HasSyntacticModifier(member, ModifierFlags.Private | ModifierFlags.Static) ||
                    checker.GetBaseTypesOf(checker.GetDeclaredTypeOfSymbol(symbol)).Any(parent => checker.GetPropertiesOf(parent).Any(property => property.Name == name.Text)))
                    continue;
                diagnostics.Report(new Diagnostic(DiagnosticCode.NamedTypeExportWarning, DiagnosticSeverity.Warning, spans.Of(name),
                    $"The library's export '{owner.Name()?.Text ?? "default"}.{name.Text}' declares a field without storage. No inherited field supplies its value.", []));
            }
        }
    }

    // spec: TS-MODULE-014(30)
    // What a module exports, each past its aliases, and what each namespace among them exports in turn.
    internal static IEnumerable<Symbol> Targets(Symbol module, CheckedView checker)
    {
        var seen = new HashSet<Symbol>();
        var pending = new Queue<Symbol>(checker.GetExportsOfModuleOf(module).All().Select(static export => export.Value));
        while (pending.TryDequeue(out var exported))
        {
            if (((exported.Flags & SymbolFlags.Alias) != 0 ? checker.ResolveAliasOf(exported) : exported) is not { } target || !seen.Add(target))
                continue;
            yield return target;
            if (target.Declarations?.Any(static declaration => declaration.Kind == Kind.ModuleDeclaration) == true)
                foreach (var (_, member) in target.Exports?.All() ?? [])
                    pending.Enqueue(member);
        }
    }

    // The declarations a file's exports resolve to, through `export { … }`, `export default name`
    // and re-exports, that are declared in a file of this project.
    private static void Exported(ProjectLayout layout, ProjectFile file, CheckedView checker, ProjectExports exports)
    {
        if (file.File.Symbol() is not { } module)
            return;
        foreach (var target in Targets(module, checker))
        {
            foreach (var declaration in target.Declarations ?? [])
            {
                if (layout.FileOf(declaration) is null)
                    continue;
                switch (declaration.Kind)
                {
                    case Kind.ExportAssignment when checker.DefaultExportOf(declaration) is { } binding:
                        exports.Bindings.Add(binding);
                        break;
                    case Kind.VariableDeclaration or Kind.BindingElement
                        when declaration.Symbol() is { } binding:
                        exports.Bindings.Add(binding);
                        break;
                }
            }
        }
    }

    // A defect of this writer, never the program's: the text must parse, build and bind.
    private static void CheckParses(ProjectLayout layout, ModuleDeclarationScope scope, SourceSpans spans, DiagnosticBag diagnostics)
    {
        var parsing = new DiagnosticBag();
        var tree = SyntaxParser.Parse(new Caldril.Core.SourceId(0), scope.Text, parsing);
        string? problem = tree is null || parsing.HasErrors ? "they do not parse: " + parsing.Freeze().Items.FirstOrDefault()?.Message : null;
        if (problem is null)
        {
            try
            {
                var built = AstBuilder.Build(layout.ModuleName + "/" + scope.Name + ".d.ts", scope.Text, tree!);
                problem = DeclarationSyntax.DeclarationProblem(tree!, built);
                if (problem is null)
                {
                    built.ExternalModuleIndicator ??= built;
                    Binder.BindSourceFile(built);
                    if (built.BindDiagnostics.Count != 0)
                        problem = "they do not bind: " + built.BindDiagnostics[0].Message;
                }
            }
            catch (UnsupportedSyntaxException refused)
            {
                problem = "the AST adapter refuses them: " + refused.Message;
            }
        }
        if (problem is not null && layout.Files.FirstOrDefault(file => file.Path == scope.Name) is { } owner)
            diagnostics.Report(Diagnostic.Error(DiagnosticCode.InternalCompilerError, spans.WholeOf(owner.File),
                $"Internal error in the new TypeScript compiler: the declarations written for '{scope.Name}' are broken: {problem}\n{scope.Text}"));
    }

    private sealed class FileWriter(ProjectLayout layout, ProjectFile file, CheckedView checker, SourceSpans spans, DiagnosticBag diagnostics, ProjectExports exports,
        IReadOnlyDictionary<SourceFile, FileWriter> writers, Func<Node, string?>? bindingType)
    {
        private readonly HashSet<Node> emitted = new(ReferenceEqualityComparer.Instance);
        private readonly Queue<Node> pending = new();
        private readonly HashSet<Node> usedImports = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<Node, string> texts = new(ReferenceEqualityComparer.Instance);

        // The types of other files that this file's inferred types name and it does not import: each has a name here and its import.
        private readonly Dictionary<Symbol, ForeignType> foreign = [];
        private readonly HashSet<ForeignType> usedForeign = [];

        // The declarations that this file does not export and another file's inferred type names.
        private readonly SortedSet<string> hidden = new(StringComparer.Ordinal);

        private sealed record ForeignType(string Alias, string ExportedAs, string Specifier, Symbol Symbol, SourceFile Source, bool IsHidden);

        // Writes the declarations that the exports reach, and says whether it wrote any.
        public bool Collect()
        {
            foreach (var statement in file.File.Statements())
            {
                if (IsExportStatement(statement))
                    Emit(statement);
            }
            var any = pending.Count != 0;
            while (pending.TryDequeue(out var statement))
                texts[statement] = Write(statement) is { Length: > 0 } written ? Tagged(statement, written) : "";
            return any;
        }

        public string Text()
        {
            var text = new StringBuilder();
            foreach (var type in usedForeign.OrderBy(static type => type.Alias, StringComparer.Ordinal))
                text.Append(CultureInfo.InvariantCulture, $"import type {{ {type.ExportedAs} as {type.Alias} }} from {StringLiteral(type.Specifier)};\n");
            foreach (var statement in file.File.Statements())
            {
                if (statement.Kind == Kind.ImportDeclaration && Import(statement) is { } import)
                    text.Append(import).Append('\n');
            }
            foreach (var statement in file.File.Statements())
            {
                if (texts.TryGetValue(statement, out var written) && written.Length != 0)
                {
                    text.Append(written).Append('\n');
                    if (!NativeInterface.IsStatics(statement))   // no value, and its type is the interface's
                        exports.Written.Add(statement);
                }
            }
            foreach (var name in hidden)
                text.Append(CultureInfo.InvariantCulture, $"export type {{ {name} as {HiddenName(layout, file, name)} }};\n");
            return text.ToString();
        }

        private static string HiddenName(ProjectLayout layout, ProjectFile file, string name) =>
            StringLiteral($"{CompilerTags.HiddenExport}{layout.ModuleName}/{file.Path}/{name}");

        // The name of a type that is not in scope where an inferred type is written: a top-level declaration of another file of
        // this project, or an export of another module's. The declarations import it, so what crosses is named in the module.
        // spec: CMP-OWNERSHIP-002(2), TS-LINK-003(6)
        private string? ForeignName(Symbol symbol, SymbolFlags meaning)
        {
            if (foreign.TryGetValue(symbol, out var known))
                return known.Alias;
            if ((meaning & SymbolFlags.Type) == 0 || (symbol.Flags & SymbolFlags.TypeParameter) != 0 || symbol.Declarations is not [var first, ..] declarations ||
                GetSourceFileOfNode(first) is not { } source || source == file.File || declarations.Any(declaration => declaration.Parent != source) ||
                source.Symbol() is not { } module)
                return null;
            var name = first.Name()?.Text;
            var owner = layout.FileOf(first);
            if ((owner is null ? layout.HilScopes?.GetValueOrDefault(source) : $"{layout.ModuleName}/{owner.Path}") is not { } specifier)
                return null;
            string? exported = null;
            foreach (var (key, export) in checker.GetExportsOfModuleOf(module).All())
            {
                var target = (export.Flags & SymbolFlags.Alias) != 0 ? checker.ResolveAliasOf(export) : export;
                if (target == symbol && (exported is null || key == name))
                    exported = key;
            }
            if (exported is null && (owner is null || name is null))
                return null;
            var isHidden = exported is null;
            exported = isHidden ? HiddenName(layout, owner!, name!) : IsIdentifierText(exported!) ? exported! : StringLiteral(exported!);
            var alias = (name ?? "Type") + "_";
            while (file.File.SourceText.Contains(alias, StringComparison.Ordinal) || foreign.Values.Any(other => other.Alias == alias))
                alias += "_";
            foreign.Add(symbol, new(alias, exported, specifier, symbol, source, isHidden));
            return alias;
        }

        private static bool IsIdentifierText(string name) => name.All(static ch => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '$') && !char.IsAsciiDigit(name[0]);

        // The scope that holds the other files' types, for reading a printed type back.
        private SymbolTable? ForeignNames()
        {
            if (foreign.Count == 0)
                return null;
            var names = new SymbolTable();
            foreach (var type in foreign.Values)
                names.Set(type.Alias, type.Symbol);
            return names;
        }

        // The types of other files that a written type names: this file imports each, and a file of this project declares it.
        private void UseForeign(Node annotation)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (annotation.Kind == Kind.Identifier && foreign.Values.FirstOrDefault(type => type.Alias == annotation.Text) is { } used && usedForeign.Add(used))
            {
                if (writers.TryGetValue(used.Source, out var writer))
                    writer.Referenced(used.Symbol);
                if (used.IsHidden)
                    writer!.hidden.Add(used.Symbol.Name);
            }
            foreach (var child in annotation.Children)
                UseForeign(child);
        }

        private string Tagged(Node statement, string written)
        {
            if (statement.Kind is Kind.ExportDeclaration or Kind.ExportAssignment)
                return written;
            // A native interface keeps the tags that make it one (section 8.9).
            if (NativeInterface.HasLibrary(statement))
                return MarkerTags.Comment(NativeInterface.PublishedTags(statement)) + written;
            // The namespace the host knows a record by belongs to the type of a referenced library's.
            if (statement.Kind is Kind.InterfaceDeclaration or Kind.TypeAliasDeclaration && NativeInterface.StatesNamespace(statement))
                return MarkerTags.Comment(NativeInterface.PublishedTags(statement)) + written;
            if (statement.Kind == Kind.VariableStatement)
                return written;   // a variable statement's are written with its first declaration (Variables)
            // `@composes` belongs to a function's first declaration, written once.
            if (statement.Kind == Kind.FunctionDeclaration && statement.Symbol()?.Declarations?
                    .Where(static d => d.Kind == Kind.FunctionDeclaration).MinBy(static d => d.Pos) is { } first && first != statement)
                return MarkerTags.Comment(BodyTags(statement)) + written;
            var kept = BodyTags(statement);
            // An importer needs to know which parameter a function composes (section 8.6).
            if (statement.Kind == Kind.FunctionDeclaration && ComposedInterfaces.TagOf(statement) is { } composes)
                kept = kept.Add(new(ComposedInterfaces.Tag, composes));
            return MarkerTags.Comment(kept) + written;
        }

        // What an importer needs to know of a declaration's body.
        private ImmutableArray<MarkerTag> BodyTags(Node declaration)
        {
            var tags = ProofTags(declaration);
            // spec: CMP-HIL-004(4). A single published signature can still
            // have a wider implementation. The importer cannot count it.
            if (declaration.Kind == Kind.FunctionDeclaration && AstQueries.IsOverload(declaration) &&
                declaration.Symbol()?.Declarations?.Count(d => d.Kind == Kind.FunctionDeclaration && d.BodySlot == null) == 1)
                tags = tags.Add(CompilerTags.Overload);
            // spec: CMP-HIL-004(5), TS-PATTERN-019(33,42). The importer
            // sees a writable constraint but cannot inspect the body to
            // establish that every use preserves the caller's tuple.
            var definition = CompilerTags.GenericInitializer(declaration) ?? declaration;
            var kept = definition.TypeParameters().Where(static p => p.ConstraintSlot != null)
                .Select(static p => p.Symbol()).OfType<Symbol>().Where(checker.KeepsArrays)
                .Select(static p => p.Name).ToArray();
            if (kept.Length != 0) tags = tags.Add(new(CompilerTags.KeptArrays, string.Join(' ', kept)));
            return tags;
        }

        // spec: CMP-HIL-004(4), RMOD-SECTIONS-009. Only the defining body can supply proof.
        private ImmutableArray<MarkerTag> ProofTags(Node declaration)
        {
            if (declaration.Kind is not (Kind.FunctionDeclaration or Kind.MethodDeclaration)) return [];
            // spec: TS-LINK-009. An array slot alone cannot prove the implementation consumes a rest.
            if (declaration.Kind == Kind.FunctionDeclaration && AstQueries.IsOverload(declaration) &&
                declaration.Parameters() is [.., { DotDotDotTokenSlot: not null }] &&
                declaration.Symbol()?.Declarations?.FirstOrDefault(d => d.BodySlot != null) is { } body &&
                body.Parameters() is [.., { DotDotDotTokenSlot: not null }] && body.Parameters().Count == declaration.Parameters().Count)
                return checker.GivesAsMuch(declaration) ? [CompilerTags.ResultProved, CompilerTags.RestImplementation] : [CompilerTags.RestImplementation];
            if (AstQueries.IsOverload(declaration) && checker.GivesAsMuch(declaration)) return [CompilerTags.ResultProved];
            if (declaration.TypeSlot?.Kind == Kind.TypePredicate && checker.ShowsPredicate(declaration)) return [CompilerTags.PredicateProved];
            return [];
        }

        private static string MemberComment(ImmutableArray<MarkerTag> tags) => tags.IsEmpty ? "" :
            $"/** {string.Join("\n     * ", tags.Select(static tag => $"@{tag.Name} {tag.Text}".TrimEnd()))} */ ";

        private static bool IsExportStatement(Node statement) => statement.Kind switch
        {
            Kind.ExportDeclaration or Kind.ExportAssignment => true,
            Kind.FunctionDeclaration or Kind.ClassDeclaration or Kind.InterfaceDeclaration or Kind.TypeAliasDeclaration or
                Kind.EnumDeclaration or Kind.VariableStatement or Kind.ModuleDeclaration => HasSyntacticModifier(statement, ModifierFlags.Export),
            _ => false,
        };

        private void Emit(Node statement)
        {
            if (emitted.Add(statement))
                pending.Enqueue(statement);
        }

        // ---- what a declaration names ---------------------------------------------------------

        // Every top-level declaration of this file, and every import of it, that a name in the
        // node refers to: each is written too.
        private void Reference(Node? node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (node is null)
                return;
            if (node.Kind == Kind.Identifier && checker.GetSymbolAtLocationOf(node) is { } symbol)
                Referenced(symbol);
            foreach (var child in node.Children)
                Reference(child);
        }

        private void Reference(IEnumerable<Node> nodes)
        {
            foreach (var node in nodes)
                Reference(node);
        }

        private void Referenced(Symbol symbol)
        {
            foreach (var declaration in symbol.Declarations ?? [])
            {
                if (GetSourceFileOfNode(declaration) != file.File)
                    continue;
                if (declaration.Kind is Kind.ImportSpecifier or Kind.ImportClause or Kind.NamespaceImport)
                {
                    usedImports.Add(declaration);
                    continue;
                }
                if (TopLevel(declaration) is { } statement)
                {
                    for (var member = declaration; member != statement; member = member.Parent!)
                        if (member.Parent!.Kind == Kind.ModuleBlock && !HasSyntacticModifier(member, ModifierFlags.Export))
                            kept.Add(member);
                    Emit(statement);
                }
            }
        }

        private Node? TopLevel(Node declaration)
        {
            for (Node? current = declaration; current is not null; current = current.Parent)
            {
                if (current.Parent == file.File)
                    return current;
            }
            return null;
        }

        // ---- statements -----------------------------------------------------------------------

        private string Write(Node statement)
        {
            switch (statement.Kind)
            {
                case Kind.FunctionDeclaration:
                    return Function(statement);
                case Kind.ClassDeclaration:
                    return Class(statement);
                case Kind.InterfaceDeclaration or Kind.TypeAliasDeclaration:
                    Reference(statement);
                    return SourceText(statement);
                case Kind.ModuleDeclaration:
                    return Namespace(statement);
                case Kind.EnumDeclaration:
                    return Enum(statement);
                case Kind.VariableStatement:
                    return Variables(statement);
                case Kind.ExportDeclaration:
                    return ExportList(statement);
                case Kind.ExportAssignment:
                    return DefaultExport(statement);
                default:
                    Refuse(statement, "this declaration cannot be described to another project yet", Refusals.UndescribedDeclaration);
                    return "";
            }
        }

        // spec: TS-MODULE-014(30)
        // A namespace with what it exports. Only the outermost says `declare`: the rest is ambient with it.
        private string Namespace(Node declaration)
        {
            var names = declaration.Name()!.Text;
            var body = declaration.Body();
            for (; body is { Kind: Kind.ModuleDeclaration }; body = body.Body())
                names += "." + body.Name()!.Text;
            var text = new StringBuilder(ExportKeywords(declaration)).Append(Declare).Append("namespace ").Append(names).Append(" {\n");
            namespaces++;
            var members = body?.Statements() ?? [];
            var written = new Dictionary<Node, string>(ReferenceEqualityComparer.Instance);
            // What one member names can be another that the namespace keeps to itself.
            while (members.FirstOrDefault(member => !written.ContainsKey(member) && (HasSyntacticModifier(member, ModifierFlags.Export) || kept.Contains(member))) is { } next)
                written[next] = NamespaceMember(next);
            foreach (var member in members)
                if (written.GetValueOrDefault(member) is { Length: > 0 } declared)
                    text.Append(declared).Append('\n');
            // With this, an ambient namespace exports only what says `export`.
            if (members.Any(kept.Contains))
                text.Append("export {};\n");
            namespaces--;
            return text.Append('}').ToString();
        }

        private string NamespaceMember(Node member)
        {
            if (Write(member) is not { Length: > 0 } text)
                return "";
            if (member.Kind != Kind.ModuleDeclaration)
                exports.Written.Add(member);
            return Tagged(member, text);
        }

        private int namespaces;

        // The members that a namespace does not export and that a written declaration names.
        private readonly HashSet<Node> kept = new(ReferenceEqualityComparer.Instance);

        private string Declare => namespaces == 0 ? "declare " : "";

        private static string ExportKeywords(Node declaration) =>
            HasSyntacticModifier(declaration, ModifierFlags.Export) && !HasSyntacticModifier(declaration, ModifierFlags.Default) ? "export " : "";

        // `export default function f` and `export default class C`: declared by name, then
        // exported as the default.
        private static string DefaultSuffix(Node declaration, string? name) =>
            name is not null && HasSyntacticModifier(declaration, ModifierFlags.Default) ? $"\nexport default {name};" : "";

        private string Function(Node function)
        {
            var name = function.Name()?.Text;
            if (ProjectExports.DeclarationName(function) is null)
            {
                Refuse(function, "this function declaration cannot be described to another project", Refusals.UndescribedDeclaration);
                return "";
            }
            // An implementation of overloads: only its overloads are declared.
            if (function.Body() is not null && function.Symbol()?.Declarations is { Count: > 1 } overloads &&
                overloads.Any(static declaration => declaration.Kind == Kind.FunctionDeclaration && declaration.Body() is null))
                return "";
            Reference(function.TypeParameters());
            var signature = $"{TypeParameters(function)}({Parameters(function)}): {ReturnType(function)}";
            return name is null ? $"export default function {signature};" :
                $"{ExportKeywords(function)}{Declare}function {name}{signature};" +
                // The overloads are one export, so the last states it.
                (function.Symbol()?.Declarations?.LastOrDefault(static declaration => declaration.Kind == Kind.FunctionDeclaration && declaration.Body() is null) is { } last &&
                    last != function ? "" : DefaultSuffix(function, name));
        }

        private string Class(Node @class)
        {
            var name = @class.Name()?.Text;
            if (ProjectExports.DeclarationName(@class) is null)
            {
                Refuse(@class, "this class declaration cannot be described to another project", Refusals.UndescribedDeclaration);
                return "";
            }
            var text = new StringBuilder();
            if (name is null)
                text.Append("export default ");
            else
                text.Append(ExportKeywords(@class)).Append(Declare);
            if (HasSyntacticModifier(@class, ModifierFlags.Abstract))
                text.Append("abstract ");
            text.Append("class ").Append(name);
            Reference(@class.TypeParameters());
            text.Append(TypeParameters(@class));
            foreach (var clause in @class.HeritageClausesList ?? [])
            {
                Reference(clause);
                text.Append(' ').Append(SourceText(clause));
            }
            text.Append(" {\n");
            var privateNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var member in ProjectExports.ClassMembers(@class, includeParameterProperties: layout.ModuleName != Runtime.RuntimeModule.Identity))
            {
                // The contract names both `static "a.b"` of a class N and `b` of a namespace N.a `N.a.b`.
                if (HasSyntacticModifier(member, ModifierFlags.Static) && member.Name() is { Kind: Kind.StringLiteral } dotted && dotted.Text.Contains('.') &&
                    @class.Symbol()?.Declarations?.Any(static declaration => declaration.Kind == Kind.ModuleDeclaration) == true)
                    Refuse(member, "has a static member with a dot in its name, which a namespace of the class's name could also declare", Refusals.UndescribedDeclaration);
                if (Member(member, privateNames) is { Length: > 0 } written)
                    text.Append("    ").Append(written).Append('\n');
            }
            text.Append('}').Append(DefaultSuffix(@class, name));
            return text.ToString();
        }

        private string WrittenMemberName(Node name)
        {
            if (name.Kind != Kind.ComputedPropertyName)
                return SourceText(name);
            // Section 10, computed member names. Keep numeric keys numeric in
            // declarations so keyof has the same literal type in the importer.
            var type = checker.GetTypeAtLocation(name.Expression()!);
            if ((type.Flags & TypeFlags.UniqueESSymbol) != 0)
            {
                Reference(name.Expression()!);
                return SourceText(name);
            }
            if ((type.Flags & TypeFlags.NumberLiteral) == 0)
                return StringLiteral(type is LiteralType { Value: string key } ? key : name.Text);
            // spec: TS-CLASS-030(12)
            // No literal that is a name says a negative number, and none at all an infinite one.
            var number = Checker.GetNumberLiteralValue(type);
            if (!double.IsFinite(number))
                Refuse(name, "cannot name a member by this computed number, which is not finite. Write a text", Refusals.PublishedNumericMemberKey);
            return number < 0 ? $"[{NumberLiteral(number)}]" : NumberLiteral(number);
        }

        private string? Member(Node member, HashSet<string> privateNames)
        {
            if (member.Kind is Kind.SemicolonClassElement or Kind.ClassStaticBlockDeclaration)
                return null;
            // An implementation of overloads: only its overloads are declared.
            // spec: CMP-HIL-004(4). A single optional signature without
            // an implementation does not hide a wider implementation type.
            var overloads = member.Kind is Kind.MethodDeclaration or Kind.Constructor &&
                AstQueries.Implementation(member.Symbol(), member) is not null
                ? member.Symbol()?.Declarations?.Count(declaration => declaration.Kind == member.Kind && declaration.Body() is null) ?? 0 : 0;
            if (overloads != 0 && member.Body() is not null)
                return null;
            if (member.Kind == Kind.IndexSignature)
            {
                Reference(member);
                return SourceText(member);
            }
            // Private names (`#x`) are declared as TypeScript's own declarations write them: one
            // `#private;`, which keeps the class nominal and reveals neither names nor types.
            if (member.Name() is { Kind: Kind.PrivateIdentifier })
                return privateNames.Add("#private") ? "#private;" : null;
            var flags = member.ModifierFlags();
            // A private member is declared by name only, as TypeScript's own declarations write
            // it: importers cannot reach it, and its name keeps the class nominal.
            var visiblePair = member.Kind is Kind.GetAccessor or Kind.SetAccessor &&
                member.Symbol()?.Declarations?.Any(other => !HasSyntacticModifier(other, ModifierFlags.Private)) == true;
            if ((flags & ModifierFlags.Private) != 0 && member.Kind != Kind.Constructor && !visiblePair)
            {
                var text = member.Name() is { } privateName ? WrittenMemberName(privateName) : null;
                // It says that instances hold no value of the type parameter.
                if (text is not null && UnheldParameters.IsMark(member))
                    return privateNames.Add(text) ? $"private {text}?: {DeclaredType(member)};" : null;
                return text is not null && privateNames.Add(text) ? $"{((flags & ModifierFlags.Static) != 0 ? "private static" : "private")} {text};" : null;
            }
            var modifiers = new StringBuilder(
                MemberComment([.. overloads == 1 ? [CompilerTags.Overload] : ImmutableArray<MarkerTag>.Empty,
                    .. CompilerTags.IgnoresReceiver(member) ? [CompilerTags.ReceiverNone, .. BodyTags(member)] : BodyTags(member)]));
            foreach (var modifier in member.Modifiers() ?? [])
            {
                if (modifier.Kind is Kind.StaticKeyword or Kind.PublicKeyword or Kind.PrivateKeyword or Kind.ProtectedKeyword or Kind.ReadonlyKeyword or Kind.AbstractKeyword)
                    modifiers.Append(AstQueries.ModifierText(modifier.Kind)).Append(' ');
            }
            switch (member.Kind)
            {
                case Kind.Constructor:
                    return $"{(overloads == 1 ? MemberComment([CompilerTags.Overload]) : "")}{((flags & ModifierFlags.Private) != 0 ? "private " : (flags & ModifierFlags.Protected) != 0 ? "protected " : "")}constructor({Parameters(member)});";
                case Kind.PropertyDeclaration when IsAutoAccessorPropertyDeclaration(member):
                {
                    // An auto-accessor is a getter and a setter to an importer (03-profile.md section 10).
                    var name = WrittenMemberName(member.Name()!);
                    var type = DeclaredType(member);
                    return $"{modifiers}get {name}(): {type};\n    {modifiers}set {name}(value: {type});";
                }
                case Kind.Parameter or Kind.PropertyDeclaration:
                {
                    var name = WrittenMemberName(member.Name()!);
                    var optional = (member.QuestionTokenSlot ?? member.PostfixToken()) is { Kind: Kind.QuestionToken } ? "?" : "";
                    return $"{modifiers}{name}{optional}{(member.Kind == Kind.PropertyDeclaration ? DeclaredValue(member) : ": " + DeclaredType(member))};";
                }
                case Kind.MethodDeclaration:
                {
                    var name = WrittenMemberName(member.Name()!);
                    var optional = member.PostfixToken() is { Kind: Kind.QuestionToken } ? "?" : "";
                    Reference(member.TypeParameters());
                    return $"{modifiers}{name}{optional}{TypeParameters(member)}({Parameters(member)}): {ReturnType(member)};";
                }
                case Kind.GetAccessor or Kind.SetAccessor:
                    return Accessor(member, modifiers.ToString());
                default:
                    Refuse(member, "this class member cannot be described to another project yet", Refusals.UndescribedDeclaration);
                    return null;
            }
        }

        // `get x(): T;` and `set x(value: T);`, each with the type one of the pair states.
        private string? Accessor(Node member, string modifiers)
        {
            var name = WrittenMemberName(member.Name()!);
            var type = AccessorType(member) is { } annotation ? WrittenType(annotation) :
                InferredType(member, member.Symbol() is { } accessor ? checker.GetTypeOfSymbol(accessor) : null);
            if (member.Kind == Kind.GetAccessor)
                return $"{modifiers}get {name}(): {type};";
            var parameter = member.Parameters() is [var first, ..] && first.Name() is { } parameterName ? SourceText(parameterName) : "value";
            return $"{modifiers}set {name}({parameter}: {type});";
        }

        private Node? AccessorType(Node member)
        {
            static Node? Own(Node accessor) => accessor.Kind == Kind.GetAccessor ? accessor.Type() : accessor.Parameters() is [var value, ..] ? value.Type() : null;
            if (Own(member) is { } own)
                return own;
            var isStatic = (member.ModifierFlags() & ModifierFlags.Static) != 0;
            var pair = member.Parent?.Members().FirstOrDefault(other => other != member && other.Kind is Kind.GetAccessor or Kind.SetAccessor &&
                other.Name() is { } left && member.Name() is { } right && WrittenMemberName(left) == WrittenMemberName(right) && ((other.ModifierFlags() & ModifierFlags.Static) != 0) == isStatic);
            return pair is null ? null : Own(pair);
        }

        private string Enum(Node declaration)
        {
            var text = new StringBuilder();
            text.Append(ExportKeywords(declaration)).Append(Declare);
            if (HasSyntacticModifier(declaration, ModifierFlags.Const))
                text.Append("const ");
            text.Append("enum ").Append(declaration.Name()!.Text).Append(" {");
            var first = true;
            foreach (var member in declaration.Members())
            {
                var value = checker.GetEnumMemberValueOf(member) switch
                {
                    double number when double.IsFinite(number) => NumberLiteral(number),
                    string literal => StringLiteral(literal),
                    _ => null,
                };
                if (value is null)
                {
                    Refuse(member, "cannot give an enum member that is no finite number. Write a finite number or a text", Refusals.PublishedEnumMemberValue);
                    continue;
                }
                text.Append(first ? " " : ", ").Append(SourceText(member.Name()!)).Append(" = ").Append(value);
                first = false;
            }
            return text.Append(first ? "}" : " }").ToString();
        }

        private string Variables(Node statement)
        {
            var list = statement.DeclarationListSlot!;
            var keyword = (list.Flags & NodeFlags.Const) != 0 ? "const" : "let";
            var text = new StringBuilder();
            foreach (var declaration in list.DeclarationsList ?? [])
            {
                if (declaration.Name() is not { Kind: Kind.Identifier } name)
                {
                    foreach (var (element, _) in AstQueries.BindingNames(declaration.Name()))
                    {
                        if (text.Length != 0)
                            text.Append('\n');
                        text.Append(ExportKeywords(statement)).Append(Declare).Append(keyword).Append(' ')
                            .Append(element.Text).Append(DeclaredValue(element.Parent!)).Append(';');
                    }
                    continue;
                }
                if (text.Length != 0)
                    text.Append('\n');
                // Keep the checked name path of a class alias. It resolves to the
                // original class (and its constructor getter) in the importer's scope; the
                // tag says it is an alias (CompilerTags.cs).
                if (declaration.Initializer() is { } initializer && (declaration.Parent!.Flags & NodeFlags.Const) != 0 &&
                    SkipParentheses(initializer) is { Kind: Kind.Identifier or Kind.PropertyAccessExpression } alias &&
                    checker.GetSymbolAtLocationOf(alias) is { } named &&
                    (((named.Flags & SymbolFlags.Alias) == 0 ? named : checker.ResolveAliasOf(named))?.Flags & SymbolFlags.Class) == SymbolFlags.Class)
                {
                    var target = SkipParentheses(initializer);
                    Reference(target);
                    text.Append(MarkerTags.Comment([CompilerTags.ClassAlias])).Append(ExportKeywords(statement)).Append(Declare).Append("const ").Append(name.Text)
                        .Append(": typeof ").Append(AliasPath(target)).Append(';');
                    continue;
                }
                text.Append(MarkerTags.Comment(BodyTags(declaration).AddRange(ValueTags(declaration)))).Append(ExportKeywords(statement)).Append(Declare).Append(keyword).Append(' ').Append(name.Text).Append(DeclaredValue(declaration)).Append(';');
            }
            return text.ToString();
        }

        private string AliasPath(Node expression)
        {
            var node = SkipParentheses(expression);
            var names = new Stack<string>();
            while (node.Kind == Kind.PropertyAccessExpression)
            {
                names.Push(SourceText(node.Name()!));
                node = SkipParentheses(node.Expression()!);
            }
            names.Push(SourceText(node));
            return string.Join('.', names);
        }

        private string ExportList(Node statement)
        {
            var text = SourceText(statement);
            if (statement.ModuleSpecifierSlot is { Kind: Kind.StringLiteral } specifier)
            {
                var start = spans.Start(specifier) - spans.Start(statement);
                var length = SourceText(specifier).Length;
                return text[..start] + Specifier(specifier) + text[(start + length)..];
            }
            // A local list: each name is a declaration of this file, or an import, written too.
            foreach (var element in statement.ExportClauseSlot?.ElementsList ?? [])
            {
                if ((element.PropertyName() ?? element.Name()) is { } localName && file.File.Locals()?.Get(localName.Text) is { } local)
                    Referenced(local);
            }
            return text;
        }

        private string DefaultExport(Node statement)
        {
            // A property read or undefined is a stored value to the profile alone (section 8.3).
            if (checker.DefaultExportOf(statement) is not { } symbol || statement.Expression() is not { } expression)
                return "";
            if ((symbol.Flags & SymbolFlags.Alias) != 0)
            {
                Reference(expression);
                return $"export default {SourceText(expression)};";
            }
            var name = ProjectExports.DefaultBindingName(file.File);
            var type = expression.Kind == Kind.Identifier ? TypeOfDefault(expression, name) : "";
            return $"declare const {name}{Value(statement, checker.GetTypeOfSymbol(symbol), expression)};\n{type}export default {name};";
        }

        // `interface Size {} let Size: Size; export default Size;` exports the type of that name too, which the
        // stored value (TS-MODULE-010(2)) is declared beside.
        private string TypeOfDefault(Node expression, string name)
        {
            if (checker.GetSymbolAtLocationOf(expression) is not { } named || ((named.Flags & SymbolFlags.Alias) != 0 ? checker.ResolveAliasOf(named, SymbolFlags.Type) : named) is not { } type || (type.Flags & SymbolFlags.Type) == 0 ||
                type.Declarations?.FirstOrDefault(static declaration => declaration.Kind is Kind.InterfaceDeclaration or Kind.TypeAliasDeclaration or Kind.ClassDeclaration) is not { } declared)
                return "";
            Reference(expression);
            Reference(declared.TypeParameters());
            var arguments = declared.TypeParameters() is { Count: > 0 } parameters ? "<" + string.Join(", ", parameters.Select(static parameter => parameter.Name()!.Text)) + ">" : "";
            return $"type {name}{TypeParameters(declared)} = {SourceText(expression)}{arguments};\n";
        }

        // ---- imports --------------------------------------------------------------------------

        // An import, with only the bindings the written declarations name, or null for none.
        private string? Import(Node statement)
        {
            if (statement.ImportClauseSlot is not { } clause || statement.ModuleSpecifierSlot is not { Kind: Kind.StringLiteral } specifier)
                return null;
            var parts = new List<string>();
            if (clause.Name() is { } defaultName && usedImports.Contains(clause))
                parts.Add(defaultName.Text);
            switch (clause.NamedBindingsSlot)
            {
                case { Kind: Kind.NamespaceImport } namespaceImport when usedImports.Contains(namespaceImport):
                    parts.Add("* as " + namespaceImport.Name()!.Text);
                    break;
                case { Kind: Kind.NamedImports } named:
                    var elements = (named.ElementsList ?? []).Where(usedImports.Contains).Select(element =>
                        (element.IsTypeOnly ? "type " : "") + (element.PropertyName() is { } property ? SourceText(property) + " as " : "") + element.Name()!.Text).ToList();
                    if (elements.Count != 0)
                        parts.Add("{ " + string.Join(", ", elements) + " }");
                    break;
            }
            return parts.Count == 0 ? null : $"import {(clause.IsTypeOnly ? "type " : "")}{string.Join(", ", parts)} from {Specifier(specifier)};";
        }

        // A relative specifier as the bare specifier of the same file of this project; one of another
        // TypeScript project with its file's full name; any other bare one as it is written.
        private string Specifier(Node specifier)
        {
            if (layout.Resolved.TryGetValue(specifier, out var target))
                return StringLiteral(layout.ModuleName + "/" + target.Path);
            return spans.Text(specifier);
        }

        // The source of a node, with each import type's specifier as Specifier writes it.
        private string SourceText(Node node)
        {
            var text = spans.Text(node);
            var start = spans.Start(node);
            foreach (var type in file.File.ImportTypes.Where(type => type.Pos >= node.Pos && type.End <= node.End)
                         .OrderByDescending(static type => type.Pos))
                if (type.Type()?.ExpressionSlot is { } specifier)
                    text = string.Concat(text.AsSpan(0, spans.Start(specifier) - start), Specifier(specifier), text.AsSpan(specifier.End - start));
            return text;
        }

        // ---- signatures and types -------------------------------------------------------------

        private string TypeParameters(Node declaration) =>
            declaration.TypeParameters() is { Count: > 0 } parameters ? "<" + string.Join(", ", parameters.Select(SourceText)) + ">" : "";

        private string Parameters(Node function) => string.Join(", ", function.Parameters().Select(Parameter));

        private string Parameter(Node parameter)
        {
            var name = parameter.Name() is { Kind: Kind.Identifier } identifier ? identifier.Text : null;
            if (name is null)
            {
                // Parameter names are local to the declaration. Hide the binding pattern
                // and its default expressions behind one ordinary typed parameter.
                name = "__arg" + parameter.Pos.ToString(System.Globalization.CultureInfo.InvariantCulture);
                while (parameter.Parent!.Parameters().Any(other => other.Name()?.Text == name))
                    name += "_";
            }
            var rest = parameter.DotDotDotTokenSlot is not null ? "..." : "";
            var optional = parameter.QuestionTokenSlot is not null || parameter.Initializer() is not null ? "?" : "";
            return $"{rest}{name}{optional}: {DeclaredType(parameter)}";
        }

        private string ReturnType(Node function) =>
            function.Type() is { } annotation ? WrittenType(annotation) :
                InferredType(function, checker.GetReturnTypeOfSignature(checker.GetSignatureFromDeclarationOf(function)));

        private string DeclaredType(Node declaration) =>
            declaration.Type() is { } annotation ? WrittenType(annotation) :
                InferredType(declaration, declaration.Symbol() is { } symbol ? checker.GetNonMissingTypeOfSymbol(symbol) : null);

        private string DeclaredValue(Node declaration) =>
            Value(declaration, declaration.Symbol() is { } symbol ? checker.GetNonMissingTypeOfSymbol(symbol) : null, declaration.Initializer());

        // Profile §8.7: the type of a constant, or the literal it holds where its type is that
        // literal's widening type, as TypeScript's own declarations write it. A declaration takes
        // no other initializer; ValueTags states what else the checker reads of the value.
        private string Value(Node declaration, Checking.Type? type, Node? initializer)
        {
            var text = declaration.Type() is { } annotation ? WrittenType(annotation) : InferredType(declaration, type);
            if (type is null || initializer is null || declaration.Type() is not null || diagnostics.HasErrors ||
                !Checker.IsFreshLiteralType(type) || !checker.WidensAsLiteral(type))
                return ": " + text;
            initializer = SkipParentheses(initializer);
            if (!IsWrittenLiteral(initializer))
                return " = " + text;
            Reference(initializer);
            return " = " + SourceText(initializer);
        }

        // What the checker reads of a constant's value where the constant is used, and TypeScript's
        // declarations cannot say (CompilerTags.cs).
        private ImmutableArray<MarkerTag> ValueTags(Node declaration)
        {
            if ((declaration.Parent!.Flags & NodeFlags.Const) == 0 || declaration.Initializer() is not { } value ||
                declaration.Name() is not { Kind: Kind.Identifier } name)
                return [];
            var initializer = SkipParentheses(value);
            if (initializer.Kind is Kind.RegularExpressionLiteral or Kind.NewExpression)
                return checker.TryKnownRegex(initializer, out var flags) && flags.Length != 0 ? [new(CompilerTags.RegexFlags, flags)] : [];
            if (declaration.Symbol() is { } symbol && checker.GetNonMissingTypeOfSymbol(symbol) is { } type && Checker.IsUnitType(type))
                return (declaration.Type() is not null || !checker.WidensAsLiteral(type)) &&
                    IsWrittenLiteral(IsConstAssertion(initializer) ? SkipParentheses(initializer.Expression()!) : initializer)
                    ? [CompilerTags.Literal] : [];
            return [];
        }

        // The forms a computed member key accepts through a constant (section 10), and the other literals.
        private bool IsWrittenLiteral(Node node) =>
            node.Kind is Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral or Kind.NumericLiteral or Kind.BigIntLiteral or
                Kind.TrueKeyword or Kind.FalseKeyword ||
            node.Kind == Kind.PrefixUnaryExpression && node.OperatorKind == Kind.MinusToken && node.Expression() is { Kind: Kind.NumericLiteral or Kind.BigIntLiteral } ||
            node.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression && node.Expression() is { } owner &&
                checker.GetSymbolAtLocationOf(owner) is { Flags: var flags } && (flags & SymbolFlags.Enum) != 0;

        private string WrittenType(Node annotation)
        {
            Reference(annotation);
            return SourceText(annotation);
        }

        // Profile §8.7. Parse the printed type, bind its local names (for example an
        // inner function's type parameters), and resolve it at the original declaration.
        private string InferredType(Node declaration, Checking.Type? type)
        {
            if (bindingType?.Invoke(declaration) is { } linked) return linked;
            if (declaration.Initializer() is { } initializer &&
                TokenSyntax.IsOrdinarySymbol(SkipParentheses(initializer), checker.GetSymbolAtLocationOf))
                return "unique symbol";
            var (text, reason) = type is null ? ("", "the checker has no type for this declaration") :
                checker.AnnotationText(type, declaration, ForeignName);
            if (reason is null && PrintedType.Resolve(text, declaration, ForeignNames()) is { } annotation &&
                checker.GetTypeFromTypeNode(annotation) is { } resolved && !checker.IsErrorType(resolved) &&
                checker.IsTypeIdenticalTo(type!, resolved))
            {
                if (!checker.IsDeclarationTypeIdenticalTo(type!, resolved))
                    reason = "a member would become a property from a method, or the other way";
                else
                {
                    Reference(annotation);
                    UseForeign(annotation);
                    return text;
                }
            }
            Refuse(declaration.Name() ?? declaration,
                $"cannot say the type that this has without one written ({reason ?? "another file would read it as another type"}). Write its type", Refusals.PublishedInferredType);
            return "never";
        }

        private void Refuse(Node at, string why, ProfileRule rule) =>
            spans.Error(diagnostics, at, $"The library's declaration here {why}.", rule);
    }

    // A number as a TypeScript numeric literal that reads back as the same binary64.
    internal static string NumberLiteral(double value) =>
        value == 0 && double.IsNegative(value) ? "-0" : value.ToString("R", CultureInfo.InvariantCulture).Replace("E+", "e+", StringComparison.Ordinal).Replace("E-", "e-", StringComparison.Ordinal);

    internal static string StringLiteral(string value)
    {
        var text = new StringBuilder("\"");
        foreach (var rune in value.EnumerateRunes())
        {
            switch (rune.Value)
            {
                case '"': text.Append("\\\""); break;
                case '\\': text.Append("\\\\"); break;
                case '\n': text.Append("\\n"); break;
                case '\r': text.Append("\\r"); break;
                case '\t': text.Append("\\t"); break;
                case < 0x20 or 0x2028 or 0x2029 or 0x85:
                    text.Append(CultureInfo.InvariantCulture, $"\\u{{{rune.Value:x}}}");
                    break;
                default:
                    text.Append(rune.ToString());
                    break;
            }
        }
        return text.Append('"').ToString();
    }
}
