// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/
// symbolaccessibility.go (trySymbolTable, getContainersOfSymbol, getAlternativeContainingModules,
// buildExternalModuleContainerIndex, getAliasForSymbolInContainer) and
// nodebuilderimpl.go (getSymbolChain, sortByBestName, getSpecifierForModuleSymbol)
// and nodecopy.go (getExistingNodeTreeVisitor, getModuleSpecifierOverride).
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: index type and namespace exports in the virtual program, using the
// existing module specifier formatter. Never load files while printing.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private List<Symbol>? globalNamespaceAliases;
    private Dictionary<Symbol, List<(Symbol Container, Symbol Exported)>>? typeExportContainers;

    // Keep one spelling per module, preferring the original name, then
    // declaration order. Resolving an alias can itself request a diagnostic
    // display, so publish the dictionary before walking the exports.
    private void BuildTypeExportContainers()
    {
        typeExportContainers = [];
        foreach (var file in files)
        {
            ThrowIfCancellationRequested();
            if (!IsExternalModule(file) || GetSymbolOfDeclaration(file) is not { } module)
                continue;
            foreach (var (_, exported) in GetExportsOfSymbol(module).All())
            {
                if ((exported.Flags & (SymbolFlags.Alias | SymbolFlags.Type | SymbolFlags.Namespace)) == 0 ||
                    exported.Name == InternalSymbolName.ExportEquals ||
                    GetResolvedTarget(exported) is not { } target || target == unknownSymbol ||
                    (target.Flags & (SymbolFlags.Type | SymbolFlags.Namespace)) == 0 || GetParentOfSymbol(target) == module)
                    continue;
                if (!typeExportContainers.TryGetValue(target, out var names))
                    typeExportContainers.Add(target, names = []);
                if (names.Count == 0 || names[^1].Container != module)
                    names.Add((module, exported));
                else if (names[^1].Exported.Name != target.Name &&
                    (exported.Name == target.Name || CompareSymbols(exported, names[^1].Exported) < 0))
                    names[^1] = (module, exported);
            }
        }
    }

    private sealed partial class NodeBuilder
    {
        // A copied annotation can refer to a sibling of the declaration
        // inside a namespace. Its short name may be unavailable at the use.
        private bool IsExportedNamespaceMember(Symbol owner, Symbol member) =>
            (owner.Flags & SymbolFlags.Namespace) != 0 &&
            c.GetExportsOfSymbol(owner).Get(member.Name) is { } exported &&
            c.GetSymbolIfSameReference(exported, member) is not null;

        // An export import in a global augmentation or an export as namespace
        // can provide a shorter name. trySymbolTable skips UMD names when
        // generating a reference in a module, even with allowUmdGlobalAccess.
        private Symbol? GlobalNamespaceAlias(Symbol symbol, SymbolFlags meaning)
        {
            if (enclosingDeclaration is null ||
                (symbol.Flags & SymbolFlags.Namespace) == 0)
                return null;
            c.globalNamespaceAliases ??= [.. c.globals.All().Select(pair => pair.Value)
                .Where(static candidate => (candidate.Flags & SymbolFlags.Alias) != 0 &&
                    candidate.Declarations?.Any(static d => d.Kind is Kind.ImportEqualsDeclaration or Kind.NamespaceExportDeclaration) == true)];
            Symbol? best = null;
            foreach (var candidate in c.globalNamespaceAliases)
                if (!(candidate.Declarations![0].Kind == Kind.NamespaceExportDeclaration &&
                        IsExternalModule(GetSourceFileOfNode(enclosingDeclaration))) &&
                    IsVisibleAliasOf(candidate.Name, candidate, symbol, meaning) &&
                    (best is null || c.CompareSymbols(candidate, best) < 0))
                    best = candidate;
            return best;
        }

        // A declaration followed by export { T as Public } has no parent
        // symbol. Its file qualifies only if one of the exports names T.
        private Symbol? ExportedLocalContainer(Symbol symbol)
        {
            if (forAnnotation ||
                (symbol.Flags & (SymbolFlags.Type | SymbolFlags.Namespace)) == 0 ||
                symbol.Declarations is not { } declarations)
                return null;
            foreach (var declaration in declarations)
            {
                if (declaration.Parent is not SourceFile owner || !IsExternalModule(owner) ||
                    c.GetSymbolOfDeclaration(owner) is not { } container)
                    continue;
                if (c.typeExportContainers is null)
                    c.BuildTypeExportContainers();
                if (c.typeExportContainers!.GetValueOrDefault(symbol)?.Any(pair => pair.Container == container) == true)
                    return container;
            }
            return null;
        }

        // A foreign annotation spelling a private module alias cannot be
        // copied. Fall back to serializing its resolved type in this scope.
        private bool CanReuseModuleAlias(Symbol alias, Node node) =>
            forAnnotation || enclosingDeclaration is null ||
            GetSourceFileOfNode(node) == GetSourceFileOfNode(enclosingDeclaration) ||
            alias.Declarations?.Any(static d => d.Parent is SourceFile file && IsExternalModule(file)) != true ||
            IsSymbolAccessible(alias, SymbolFlags.Type);

        // Literal import types retain aliases that may have been erased by
        // instantiation, e.g. import("./id").Id<{}> when Id<T> is just T.
        private bool CanReuseImportType(Node node) =>
            !forAnnotation && enclosingDeclaration is not null &&
            node.Type() is { Kind: Kind.LiteralType, ExpressionSlot.Kind: Kind.StringLiteral } &&
            (node.ModuleAttributesSlot is not { } attributes ||
                !ExpressionText(attributes).StartsWith("assert", StringComparison.Ordinal) &&
                attributes.Children.All(static e => e.Name() is not null && e.Expression()?.Kind == Kind.StringLiteral)) &&
            !c.IsErrorType(c.GetTypeFromTypeNode(node));

        private TypeText CopiedImportTypeText(Node node)
        {
            var literal = node.Type()!.Expression()!;
            var specifier = ExpressionText(literal);
            if (FindAncestor(enclosingDeclaration, static n => n is SourceFile) is SourceFile destination &&
                destination != GetSourceFileOfNode(literal) &&
                c.ResolveImportModule(literal, reportErrors: false) is { } module && IsModuleRoot(module))
            {
                // When the display site is an import or reexport, its
                // resolution mode can differ from the source file default.
                var enclosing = enclosingDeclaration!;
                var usage = GetModuleSpecifierForImportOrExport(enclosing) ?? GetModuleSpecifierFromNode(enclosing);
                var mode = node.ModuleAttributesSlot?.Children.FirstOrDefault(
                    static entry => entry.Name()?.Text == "resolution-mode")?.Expression()?.Text;
                var forceImport = mode == "import" || mode is null && usage is not null && c.UsesEsmSyntax(usage);
                var path = ModuleSpecifier(module, forceImport);
                if (path != literal.Text)
                    specifier = QuoteString(path);
            }
            ChargeText(specifier.Length);
            if (node.ModuleAttributesSlot is { } attributes)
            {
                var entries = attributes.Children.Select(static item =>
                    ExpressionText(item.Name()!) + ": " + ExpressionText(item.Expression()!));
                specifier += ", { with: { " + string.Join(", ", entries) + " } }";
            }
            var text = "import(" + specifier + ")";
            if (node.Name() is { } qualifier)
                text += "." + EntityNameText(qualifier);
            if (node.TypeArguments() is { Count: > 0 } arguments)
                text += "<" + string.Join(", ", arguments.Select(TypeNodeToText)) + ">";
            return node.IsTypeOf ? new TypeText("typeof " + text, TypeTextKind.TypeQuery) : TypeText.Of(text);
        }

        private List<Symbol>? TypeReexportChain(Symbol symbol, Symbol parent, SymbolFlags meaning)
        {
            if ((symbol.Flags & (SymbolFlags.Namespace | SymbolFlags.Type)) == 0 ||
                !IsModuleRoot(parent) || FindAncestor(enclosingDeclaration, static n => n is SourceFile) is not SourceFile file)
                return null;
            if (c.typeExportContainers is null)
                c.BuildTypeExportContainers();
            if (!c.typeExportContainers!.TryGetValue(symbol, out var alternatives))
                return null;

            // Imported containers are considered before expanding the search
            // to the rest of the program. A lexical name beats an import type.
            var declared = alternatives.FirstOrDefault(pair => pair.Container == parent).Exported ?? symbol;
            if (ImportName(parent, meaning) is { } local)
                return [local, declared];
            var imported = new HashSet<Symbol>();
            foreach (var statement in file.Statements())
                if (statement.ModuleSpecifierSlot is { Kind: Kind.StringLiteral } specifier &&
                    c.ResolveImportModule(specifier, reportErrors: false) is { } module)
                    imported.Add(module);
            var restrict = imported.Contains(parent) || alternatives.Any(pair => imported.Contains(pair.Container));
            var best = (Container: parent, Exported: declared);
            var rank = Rank(ModuleSpecifier(parent));
            foreach (var pair in alternatives)
            {
                if (restrict && !imported.Contains(pair.Container))
                    continue;
                if (ImportName(pair.Container, meaning) is { } alias)
                    return [alias, pair.Exported];
                var candidate = Rank(ModuleSpecifier(pair.Container));
                if (candidate.CompareTo(rank) < 0)
                {
                    best = pair;
                    rank = candidate;
                }
            }
            return best.Container == parent && best.Exported == symbol ? null : [best.Container, best.Exported];

            // modulespecifiers.CountPathComponents ignores an initial "./".
            static (bool Relative, int Components) Rank(string path) =>
                (IsExternalModuleNameRelative(path), path.Count(ch => ch == '/') - (path.StartsWith("./", StringComparison.Ordinal) ? 1 : 0));
        }
    }
}
