// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// getTargetOfImportClause, getTargetOfModuleDefault, reportNonDefaultExport,
// resolveExportByName, getTargetOfNamespaceImport, getTargetOfNamespaceExport,
// getTargetOfImportSpecifier, getExternalModuleMember, combineValueAndTypeSymbols, getExportOfModule,
// errorNoModuleMemberSymbol, reportNonExportedMember, getTargetOfExportSpecifier (the module
// specifier and `default` cases), getModuleSpecifierForImportOrExport,
// resolveExternalModuleName, resolveExternalModuleSymbol, resolveESModuleSymbol,
// getExportsOfModuleWorker and extendExportSymbols.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The module host resolves specifiers against
// the supplied program. The checker never searches for packages. The suggestion in
// errorNoModuleMemberSymbol (getSuggestedSymbolForNonexistentModule) is not translated.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    // The host's module resolution: the source file a module specifier (a string literal of an
    // import or export declaration) names, or null when it names none of the program's files.
    public Func<Node, SourceFile?>? ModuleResolver { get; }

    private Symbol? GetTargetOfImportClause(Node node)
    {
        if (node.OperatorKind == Kind.SourceKeyword)
            return node.Name() is not null && node.NamedBindingsSlot is null ? GetSourceImportTarget(node) : null;
        var moduleSymbol = ResolveExternalModuleName(node, GetModuleSpecifierFromNode(node.Parent!));
        return moduleSymbol is not null ? GetTargetOfModuleDefault(moduleSymbol, node, true) : null;
    }

    // Compilation requires an actual default export in a manifest module.
    private Symbol? GetTargetOfModuleDefault(Symbol moduleSymbol, Node node, bool dontResolveAlias)
    {
        var exportDefaultSymbol = ResolveExportByName(moduleSymbol, InternalSymbolName.Default, dontResolveAlias);
        if (GetModuleSpecifierForImportOrExport(node) is not { } specifier)
            return exportDefaultSymbol;
        if ((IsOnlyImportableAsDefault(specifier, moduleSymbol) ||
            CanHaveSyntheticDefault(moduleSymbol, specifier, dontResolveAlias)))
            return ResolveExternalModuleSymbol(moduleSymbol, dontResolveAlias);
        if (exportDefaultSymbol is null)
        {
            if (node.Kind == Kind.ImportClause)
                ReportNonDefaultExport(moduleSymbol, node);
            else
                ErrorNoModuleMemberSymbol(moduleSymbol, moduleSymbol, node, IsImportOrExportSpecifier(node) ? (node.PropertyName() ?? node.Name()!) : node.Name()!);
        }
        return exportDefaultSymbol;
    }

    private void ReportNonDefaultExport(Symbol moduleSymbol, Node node)
    {
        if (moduleSymbol.Exports?.Get(node.Symbol()!.Name) is not null)
            Error(node, Diagnostic.Module_0_has_no_default_export_Did_you_mean_to_use_import_1_from_0_instead, SymbolToString(moduleSymbol), SymbolToString(node.Symbol()!));
        else
            Error(node.Name(), Diagnostic.Module_0_has_no_default_export, SymbolToString(moduleSymbol));
    }

    private Symbol? ResolveExportByName(Symbol moduleSymbol, string name, bool dontResolveAlias)
    {
        // For export =, both an explicit default and an __esModule marker can
        // belong to the assigned value, including a function merged with a namespace.
        var exports = moduleSymbol.Exports;
        var member = exports?.Get(InternalSymbolName.ExportEquals) is { } assignment
            ? GetPropertyOfTypeEx(GetTypeOfSymbol(assignment), name,
                skipObjectFunctionPropertyAugment: true, includeTypeOnlyMembers: false)
            : exports?.Get(name);
        return ResolveSymbolEx(member, dontResolveAlias);
    }

    private Symbol? GetTargetOfNamespaceImport(Node node, bool dontRecursivelyResolve)
    {
        var moduleSpecifier = GetModuleSpecifierForImportOrExport(node)!;
        var immediate = ResolveExternalModuleName(node, moduleSpecifier);
        var symbol = ResolveExternalModuleSymbol(immediate, dontResolveAlias: true);
        if (dontRecursivelyResolve)
            return symbol;
        if (IsNonLocalAlias(symbol, SymbolFlags.Value | SymbolFlags.Type | SymbolFlags.Namespace))
            symbol = ResolveIndirectionAlias(GetSymbolOfDeclaration(node)!, symbol!);
        if (symbol is not null && immediate is not null)
            return ResolveNamespaceImport(symbol, immediate, moduleSpecifier);
        return symbol;
    }

    private Symbol? GetTargetOfNamespaceExport(Node node, bool dontRecursivelyResolve)
    {
        if (GetModuleSpecifierForImportOrExport(node) is not { } moduleSpecifier)
            return null;
        var immediate = ResolveExternalModuleName(node, moduleSpecifier);
        return ResolveExternalModuleSymbol(immediate, dontRecursivelyResolve);
    }

    private Symbol? GetTargetOfImportSpecifier(Node node)
    {
        var name = (node.PropertyName() ?? node.Name()!);
        if (IsImportSpecifier(node) && ModuleExportNameIsDefault(name) && GetModuleSpecifierForImportOrExport(node) is { } specifier &&
            ResolveExternalModuleName(node, specifier) is { } moduleSymbol)
            return GetTargetOfModuleDefault(moduleSymbol, node, true);
        var root = node.Parent!.Parent!.Parent!; // ImportDeclaration
        return GetExternalModuleMember(root, node, true);
    }

    // node is an ImportDeclaration or ExportDeclaration; specifier an ImportSpecifier or
    // ExportSpecifier.
    private Symbol? GetExternalModuleMember(Node node, Node specifier, bool dontResolveAlias)
    {
        var moduleSpecifier = node.ModuleSpecifierSlot;
        var moduleSymbol = moduleSpecifier is null ? null : ResolveExternalModuleName(node, moduleSpecifier);
        var name = (specifier.PropertyName() ?? specifier.Name()!);
        if (!IsIdentifier(name) && !IsStringLiteral(name))
            return null;
        var nameText = name.Text;
        var targetSymbol = ResolveExternalModuleSymbol(moduleSymbol, false);
        if (targetSymbol is null || nameText.Length == 0 && name.Kind != Kind.StringLiteral)
            return null;
        if (IsShorthandAmbientModuleSymbol(moduleSymbol))
            return moduleSymbol;
        Symbol? symbol;
        if (moduleSymbol?.Exports?.Get(InternalSymbolName.ExportEquals) is not null)
        {
            // With export =, named values come from the assigned object. Supplemental
            // type exports live on the original module, or on a merged namespace.
            var property = GetPropertyOfTypeEx(GetTypeOfSymbol(targetSymbol), nameText,
                skipObjectFunctionPropertyAugment: true, includeTypeOnlyMembers: false);
            var value = ResolveSymbolEx(property, dontResolveAlias);
            var exported = GetExportOfModule(moduleSymbol, nameText, specifier, dontResolveAlias)
                ?? GetExportOfModule(targetSymbol, nameText, specifier, dontResolveAlias);
            symbol = value is not null && exported is not null
                ? CombineValueAndTypeSymbols(value, exported) : exported ?? value;
        }
        else
            symbol = GetExportOfModule(targetSymbol, nameText, specifier, dontResolveAlias);
        if (nameText != InternalSymbolName.Default && moduleSpecifier is not null &&
            IsOnlyImportableAsDefault(moduleSpecifier, moduleSymbol))
            Error(name, Diagnostic.NamedJsonImport, compilerOptions.GetEmitModuleKind().ToString());
        else if (symbol is null)
            ErrorNoModuleMemberSymbol(moduleSymbol!, targetSymbol, node, name);
        return symbol;
    }

    // A combined symbol is local to an import. Keep its two declaration symbols
    // so references in different consumers can share the same index entries.
    private readonly Dictionary<Symbol, (Symbol Value, Symbol Type)> combinedMemberSources = [];

    internal Symbol GetModuleMemberSource(Symbol symbol, Node? site)
    {
        if (!combinedMemberSources.TryGetValue(symbol, out var pair))
            return symbol;
        var useType = site is not null && (IsPartOfTypeNode(site) ||
            IsTypeOnlySpecifier(site.Parent));
        return useType ? pair.Type : pair.Value;
    }

    // A single imported name may denote both a constructor property and its instance interface.
    private Symbol CombineValueAndTypeSymbols(Symbol valueSymbol, Symbol typeSymbol)
    {
        if (valueSymbol == unknownSymbol && typeSymbol == unknownSymbol)
            return unknownSymbol;
        if ((typeSymbol.Flags & SymbolFlags.Value) != 0)
            return typeSymbol;
        if ((valueSymbol.Flags & (SymbolFlags.Type | SymbolFlags.Namespace)) != 0)
            return valueSymbol;
        var result = NewSymbol(valueSymbol.Flags | typeSymbol.Flags, valueSymbol.Name);
        result.Declarations = [.. (valueSymbol.Declarations ?? []).Union(typeSymbol.Declarations ?? [])];
        result.Parent = valueSymbol.Parent ?? typeSymbol.Parent;
        result.ValueDeclaration = valueSymbol.ValueDeclaration;
        result.Members = Clone(typeSymbol.Members);
        result.Exports = Clone(valueSymbol.Exports);
        combinedMemberSources.Add(result, (valueSymbol, typeSymbol));
        return result;
    }

    private Symbol? GetExportOfModule(Symbol symbol, string nameText, Node specifier, bool dontResolveAlias)
    {
        if ((symbol.Flags & SymbolFlags.Module) == 0)
            return null;
        var resolved = ResolveSymbolEx(GetExportsOfSymbol(symbol).Get(nameText), dontResolveAlias);
        // A star copies the original symbol. Only the alias looking through
        // this module is restricted, leaving a direct import of the value intact.
        if (ModuleSymbolLinksOf(symbol).TypeOnlyExportStarMap?.GetValueOrDefault(nameText) is { } star)
            MarkSymbolOfAliasDeclarationIfTypeOnly(specifier, star);
        return resolved;
    }

    private void ErrorNoModuleMemberSymbol(Symbol moduleSymbol, Symbol targetSymbol, Node node, Node name)
    {
        var moduleName = SymbolToString(moduleSymbol);
        var declarationName = name.Text;
        if (moduleSymbol.Exports?.Get(InternalSymbolName.Default) is not null)
            Error(name, Diagnostic.Module_0_has_no_exported_member_1_Did_you_mean_to_use_import_1_from_0_instead, moduleName, declarationName);
        else
            ReportNonExportedMember(name, declarationName, moduleSymbol, moduleName);
    }

    private void ReportNonExportedMember(Node name, string declarationName, Symbol moduleSymbol, string moduleName)
    {
        var localSymbol = moduleSymbol.ValueDeclaration?.Locals()?.Get(name.Text);
        if (localSymbol is null)
        {
            Error(name, Diagnostic.Module_0_has_no_exported_member_1, moduleName, declarationName);
            return;
        }
        var exportedSymbol = (moduleSymbol.Exports?.All() ?? []).Select(static entry => entry.Value)
            .FirstOrDefault(symbol => GetSymbolIfSameReference(symbol, localSymbol) is not null);
        var diagnostic = exportedSymbol is not null
            ? Error(name, Diagnostic.Module_0_declares_1_locally_but_it_is_exported_as_2, moduleName, declarationName, SymbolToString(exportedSymbol))
            : Error(name, Diagnostic.Module_0_declares_1_locally_but_it_is_not_exported, moduleName, declarationName);
        var declarations = localSymbol.Declarations ?? [];
        for (var i = 0; i < declarations.Count; i++)
            diagnostic.AddRelatedInfo(NewDiagnosticForNode(declarations[i], i == 0 ? Diagnostic.X_0_is_declared_here : Diagnostic.X_and_here, declarationName));
    }

    private static bool ModuleExportNameIsDefault(Node name) => name.Text == InternalSymbolName.Default;

    private static Node? GetModuleSpecifierFromNode(Node node) =>
        node.Kind is Kind.ImportDeclaration or Kind.ExportDeclaration ? node.ModuleSpecifierSlot : null;

    private static Node? GetModuleSpecifierForImportOrExport(Node node) => node.Kind switch
    {
        Kind.ImportClause => GetModuleSpecifierFromNode(node.Parent!),
        Kind.NamespaceImport => GetModuleSpecifierFromNode(node.Parent!.Parent!),
        Kind.ImportSpecifier => GetModuleSpecifierFromNode(node.Parent!.Parent!.Parent!),
        Kind.NamespaceExport => GetModuleSpecifierFromNode(node.Parent!),
        Kind.ExportSpecifier => GetModuleSpecifierFromNode(node.Parent!.Parent!),
        _ => null,
    };

    // resolveExternalModuleName and resolveExternalModule: the host resolves, and reports.
    private Symbol? ResolveExternalModuleName(Node location, Node? moduleReferenceExpression)
    {
        _ = location;
        return moduleReferenceExpression is null ? null : ResolveImportModule(moduleReferenceExpression, reportErrors: false);
    }

    // Keep the immediate alias until ResolveAlias can guard recursion, including
    // cycles through export assignments in separate files.
    private Symbol? ResolveExternalModuleSymbol(Symbol? moduleSymbol, bool dontResolveAlias)
    {
        if (moduleSymbol?.Exports?.Get(InternalSymbolName.ExportEquals) is { } assignment)
            return GetMergedSymbol(ResolveSymbolEx(assignment, dontResolveAlias));
        return moduleSymbol;
    }

    private Symbol? GetTargetOfImportEqualsDeclaration(Node node)
    {
        if (node.ModuleSpecifierSlot is not { } reference)
            return null;
        if (reference.Kind == Kind.ExternalModuleReference)
            return reference.Expression() is { } specifier
                ? ResolveExternalModuleSymbol(ResolveImportModule(specifier), true) : null;
        return GetImportEqualsEntity(reference, ignoreErrors: false);
    }

    // In import a = b.c.d, b and b.c must be namespaces. Only the final
    // qualified name may also denote a type or a value.
    private Symbol? GetImportEqualsEntity(Node name, bool ignoreErrors)
    {
        if (IsIdentifier(name) && name.Parent?.Kind == Kind.QualifiedName && name.Parent.RightSlot == name)
            name = name.Parent;
        var meaning = IsIdentifier(name) || name.Parent?.Kind == Kind.QualifiedName
            ? SymbolFlags.Namespace : SymbolFlags.Value | SymbolFlags.Type | SymbolFlags.Namespace;
        return ResolveEntityName(name, meaning, ignoreErrors, true, null);
    }

    // getExportsOfModuleWorker: the module's own exports, then those of each `export *`, the
    // first source of each name winning, with TS2308 at each later `export *` that would give
    // a name a second meaning the module does not decide itself. `export *` never re-exports
    // `default`.
    private SymbolTable GetExportsOfModuleWorkerWithExportStars(Symbol moduleSymbol, Dictionary<string, Node>? typeOnlyExportStarMap)
    {
        var visitedSymbols = new List<Symbol>();
        var nonTypeOnlyNames = new HashSet<string>(StringComparer.Ordinal);

        SymbolTable? Visit(Symbol? symbol, Node? exportStar, bool isTypeOnly)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            // Even a previously visited module may now be reachable through
            // a plain star. Its own exports then override the type-only path.
            if (!isTypeOnly && symbol?.Exports is { } own)
            {
                foreach (var (name, _) in own.All())
                    nonTypeOnlyNames.Add(name);
            }
            if (symbol?.Exports is null || visitedSymbols.Contains(symbol))
                return null;
            visitedSymbols.Add(symbol);
            var symbols = new SymbolTable();
            foreach (var (name, exported) in symbol.Exports.All())
                symbols.Set(name, exported);
            if (symbol.Exports.Get(InternalSymbolName.ExportStar) is { } exportStars)
            {
                var nestedSymbols = new SymbolTable();
                var lookupTable = new Dictionary<string, (string SpecifierText, List<Node> ExportsWithDuplicate)>(StringComparer.Ordinal);
                foreach (var node in exportStars.Declarations ?? [])
                {
                    var resolvedModule = ResolveExternalModuleName(node, node.ModuleSpecifierSlot);
                    var exportedSymbols = Visit(resolvedModule, node, isTypeOnly || node.IsTypeOnly);
                    ExtendExportSymbols(nestedSymbols, exportedSymbols, lookupTable, node);
                }
                foreach (var (id, collision) in lookupTable)
                {
                    // It's not an error if the file with multiple `export *`s with duplicate names
                    // exports a member with that name itself.
                    if (collision.ExportsWithDuplicate.Count == 0 || symbols.Get(id) is not null)
                        continue;
                    foreach (var node in collision.ExportsWithDuplicate)
                        Error(node, Diagnostic.Module_0_has_already_exported_a_member_named_1_Consider_explicitly_re_exporting_to_resolve_the_ambiguity, collision.SpecifierText, id);
                }
                ExtendExportSymbols(symbols, nestedSymbols, null, null);
            }
            if (exportStar is { IsTypeOnly: true } && typeOnlyExportStarMap is not null)
            {
                foreach (var (name, _) in symbols.All())
                    typeOnlyExportStarMap[name] = exportStar;
            }
            return symbols;
        }

        var exports = Visit(moduleSymbol, null, false) ?? new SymbolTable();
        if (typeOnlyExportStarMap is not null)
        {
            foreach (var name in nonTypeOnlyNames)
                typeOnlyExportStarMap.Remove(name);
        }
        return exports;
    }

    private void ExtendExportSymbols(SymbolTable target, SymbolTable? source, Dictionary<string, (string SpecifierText, List<Node> ExportsWithDuplicate)>? lookupTable, Node? exportNode)
    {
        foreach (var (id, sourceSymbol) in source?.All() ?? [])
        {
            if (id == InternalSymbolName.Default)
                continue;
            var targetSymbol = target.Get(id);
            if (targetSymbol is null)
            {
                target.Set(id, sourceSymbol);
                if (lookupTable is not null && exportNode is not null)
                    lookupTable[id] = (exportNode.ModuleSpecifierSlot is { } specifier ? $"\"{specifier.Text}\"" : "", []);
            }
            else if (lookupTable is not null && exportNode is not null && ResolveSymbol(targetSymbol) != ResolveSymbol(sourceSymbol))
            {
                lookupTable[id].ExportsWithDuplicate.Add(exportNode);
            }
        }
    }

    // ---- public API for the profile's module checks ------------------------------------

    // The symbol an alias resolves to (resolveAlias), or null when it resolves to none.
    // A module can re-export a value and declare a type of the same name, or the reverse. Its
    // one export is then an alias and a declaration at once: follow the alias part until a
    // symbol declares the meaning asked for. None takes the alias's own target.
    public Symbol? ResolveAliasOf(Symbol alias, SymbolFlags meaning = SymbolFlags.Value)
    {
        if ((alias.Flags & meaning) != 0)
            return alias;
        var target = ResolveAlias(alias);
        if (target == unknownSymbol)
            return null;
        HashSet<Symbol> visited = [];
        for (var next = target; meaning != SymbolFlags.None && visited.Add(next); next = ResolveAlias(next))
        {
            if ((next.Flags & meaning) != 0)
                return next;
            if ((next.Flags & SymbolFlags.Alias) == 0 || next == unknownSymbol)
                break;
        }
        return target;
    }

    // The meaning in which a name uses its symbol. An import or export specifier that is not
    // type-only names every meaning; this answers with its value.
    internal static SymbolFlags MeaningAt(Node site) =>
        site.Parent is { Kind: Kind.QualifiedName } qualified && qualified.LeftSlot == site ? SymbolFlags.Namespace
        : IsPartOfTypeNode(site) || IsDeclarationName(site) && site.Parent!.Kind is Kind.TypeAliasDeclaration or Kind.InterfaceDeclaration ||
            IsTypeOnlySpecifier(site.Parent) ? SymbolFlags.Type
        : SymbolFlags.Value;

    private static bool IsTypeOnlySpecifier(Node? node) =>
        node is { Kind: Kind.ImportSpecifier or Kind.ExportSpecifier } specifier &&
            (specifier.IsTypeOnly || specifier.Parent?.Parent?.IsTypeOnly == true);

    // The next alias or declaration an alias names (getImmediateAliasedSymbol).
    public Symbol? GetImmediateAliasedSymbolOf(Symbol alias) => GetImmediateAliasedSymbol(alias);

    // The module's exports, `export *` included (getExportsOfModule).
    public SymbolTable GetExportsOfModuleOf(Symbol moduleSymbol) => GetExportsOfModule(moduleSymbol);
}
