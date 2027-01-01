// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/binder/referenceresolver.go:
// ReferenceResolver, ReferenceResolverHooks, NewReferenceResolver, getResolvedSymbol,
// getMergedSymbol, getParentOfSymbol, getSymbolOfDeclaration, getReferencedValueSymbol,
// isTypeOnlyAliasDeclaration, getDeclarationOfAliasSymbol,
// getExportSymbolOfValueSymbolIfExported, GetReferencedExportContainer,
// GetReferencedImportDeclaration, GetReferencedValueDeclaration,
// GetReferencedValueDeclarations, GetElementAccessExpressionName,
// GetReferencedMemberValueDeclaration; and from tsc/internal/ast/utilities.go and ast.go:
// GetDeclarationContainer, IsAliasSymbolDeclaration, IsNonLocalAlias, Node.IsTypeOnly.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The Go interface is a class with optional hooks; without a
// ResolveName hook the binder's NameResolver is used, as upstream. NameResolver has no
// nameNotFoundMessage parameter, so none is passed. The JavaScript alias declaration kinds
// (require initializers, CommonJS export assignments) never occur and are not translated.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Binding;

internal sealed class ReferenceResolverHooks
{
    public Func<Node, string, SymbolFlags, bool, bool, Symbol?>? ResolveName { get; init; }   // location, name, meaning, isUse, excludeGlobals
    public Func<Node, Symbol?>? GetResolvedSymbol { get; init; }
    public Func<Symbol, Symbol?>? GetMergedSymbol { get; init; }
    public Func<Symbol, Symbol?>? GetParentOfSymbol { get; init; }
    public Func<Node, Symbol?>? GetSymbolOfDeclaration { get; init; }
    public Func<Symbol, SymbolFlags, Node?>? GetTypeOnlyAliasDeclaration { get; init; }
    public Func<Symbol, Symbol?>? GetExportSymbolOfValueSymbolIfExported { get; init; }
    public Func<Node, (string Name, bool Ok)>? GetElementAccessExpressionName { get; init; }
}

internal sealed class ReferenceResolver(ReferenceResolverHooks hooks, SymbolTable? globals = null)
{
    private NameResolver? resolver;

    private Symbol? GetResolvedSymbol(Node? node) =>
        node is not null && hooks.GetResolvedSymbol is not null ? hooks.GetResolvedSymbol(node) : null;

    private Symbol? GetMergedSymbol(Symbol? symbol) =>
        symbol is null ? null : hooks.GetMergedSymbol is not null ? hooks.GetMergedSymbol(symbol) : symbol;

    private Symbol? GetParentOfSymbol(Symbol? symbol) =>
        symbol is null ? null : hooks.GetParentOfSymbol is not null ? hooks.GetParentOfSymbol(symbol) : symbol.Parent;

    private Symbol? GetSymbolOfDeclaration(Node? declaration) =>
        declaration is null ? null : hooks.GetSymbolOfDeclaration is not null ? hooks.GetSymbolOfDeclaration(declaration) : declaration.Symbol();

    private Symbol? GetReferencedValueSymbol(Node reference, bool startInDeclarationContainer)
    {
        var resolvedSymbol = GetResolvedSymbol(reference);
        if (resolvedSymbol is not null)
            return resolvedSymbol;
        var location = reference;
        if (startInDeclarationContainer && reference.Parent is not null && IsDeclaration(reference.Parent) && reference.Parent.Name() == reference)
            location = GetDeclarationContainer(reference.Parent);
        const SymbolFlags meaning = SymbolFlags.ExportValue | SymbolFlags.Value | SymbolFlags.Alias;
        if (hooks.ResolveName is not null)
            return hooks.ResolveName(location, reference.Text, meaning, false /*isUse*/, false /*excludeGlobals*/);
        resolver ??= new NameResolver { Globals = globals ?? new SymbolTable() };
        return resolver.Resolve(location, reference.Text, meaning, isUse: false, excludeGlobals: false);
    }

    private bool IsTypeOnlyAliasDeclaration(Symbol? symbol)
    {
        if (symbol is null)
            return false;
        if (hooks.GetTypeOnlyAliasDeclaration is not null)
            return hooks.GetTypeOnlyAliasDeclaration(symbol, SymbolFlags.Value) is not null;
        var node = GetDeclarationOfAliasSymbol(symbol);
        while (node is not null)
        {
            switch (node.Kind)
            {
                case Kind.ImportEqualsDeclaration:
                case Kind.ExportDeclaration:
                    return IsTypeOnly(node);
                case Kind.ImportClause:
                case Kind.ImportSpecifier:
                case Kind.ExportSpecifier:
                    if (IsTypeOnly(node))
                        return true;
                    node = node.Parent;
                    continue;
                case Kind.NamedImports:
                case Kind.NamedExports:
                    node = node.Parent;
                    continue;
            }
            break;
        }
        return false;
    }

    private static Node? GetDeclarationOfAliasSymbol(Symbol symbol) => symbol.Declarations?.LastOrDefault(IsAliasSymbolDeclaration);

    private Symbol? GetExportSymbolOfValueSymbolIfExported(Symbol? symbol)
    {
        if (symbol is null)
            return null;
        if (hooks.GetExportSymbolOfValueSymbolIfExported is not null)
            return hooks.GetExportSymbolOfValueSymbolIfExported(symbol);
        if ((symbol.Flags & SymbolFlags.ExportValue) != 0 && symbol.ExportSymbol is not null)
            symbol = symbol.ExportSymbol;
        return GetMergedSymbol(symbol);
    }

    // The SourceFile, ModuleDeclaration or EnumDeclaration whose export the identifier refers to.
    public Node? GetReferencedExportContainer(Node node, bool prefixLocals)
    {
        // When resolving the export for the name of a module or enum
        // declaration, we need to start resolution at the declaration's container.
        // Otherwise, we could incorrectly resolve the export as the
        // declaration if it contains an exported member with the same name.
        var startInDeclarationContainer = node.Parent is not null && node.Parent.Kind is Kind.ModuleDeclaration or Kind.EnumDeclaration && node == node.Parent.Name();
        if (GetReferencedValueSymbol(node, startInDeclarationContainer) is { } symbol)
        {
            if ((symbol.Flags & SymbolFlags.ExportValue) != 0)
            {
                // If we reference an exported entity within the same module declaration, then whether
                // we prefix depends on the kind of entity. SymbolFlags.ExportHasLocal encompasses all the
                // kinds that we do NOT prefix.
                var exportSymbol = GetMergedSymbol(symbol.ExportSymbol)!;
                if (!prefixLocals && (exportSymbol.Flags & SymbolFlags.ExportHasLocal) != 0 && (exportSymbol.Flags & SymbolFlags.Variable) == 0)
                    return null;
                symbol = exportSymbol;
            }
            var parentSymbol = GetParentOfSymbol(symbol);
            if (parentSymbol is not null)
            {
                if ((parentSymbol.Flags & SymbolFlags.ValueModule) != 0 && parentSymbol.ValueDeclaration is SourceFile symbolFile)
                {
                    var referenceFile = GetSourceFileOfNode(node);
                    // If `node` accesses an export and that export isn't in the same file, then symbol is a namespace export, so return nil.
                    var symbolIsUmdExport = symbolFile != referenceFile;
                    if (symbolIsUmdExport)
                        return null;
                    return symbolFile;
                }
                return FindAncestor(node.Parent, n => n.Kind is Kind.ModuleDeclaration or Kind.EnumDeclaration && GetSymbolOfDeclaration(n) == parentSymbol);
            }
        }
        return null;
    }

    public Node? GetReferencedImportDeclaration(Node node)
    {
        if (GetReferencedValueSymbol(node, startInDeclarationContainer: false) is { } symbol)
        {
            // We should only get the declaration of an alias if there isn't a local value
            // declaration for the symbol
            if (IsNonLocalAlias(symbol, SymbolFlags.Value /*excludes*/) && !IsTypeOnlyAliasDeclaration(symbol))
                return GetDeclarationOfAliasSymbol(symbol);
        }
        return null;
    }

    public Node? GetReferencedValueDeclaration(Node node) =>
        GetReferencedValueSymbol(node, startInDeclarationContainer: false) is { } symbol
            ? GetExportSymbolOfValueSymbolIfExported(symbol)?.ValueDeclaration
            : null;

    public List<Node> GetReferencedValueDeclarations(Node node)
    {
        var declarations = new List<Node>();
        if (GetReferencedValueSymbol(node, startInDeclarationContainer: false) is { } symbol)
        {
            symbol = GetExportSymbolOfValueSymbolIfExported(symbol)!;
            foreach (var declaration in symbol.Declarations ?? [])
            {
                switch (declaration.Kind)
                {
                    case Kind.VariableDeclaration:
                    case Kind.Parameter:
                    case Kind.BindingElement:
                    case Kind.PropertyDeclaration:
                    case Kind.PropertyAssignment:
                    case Kind.ShorthandPropertyAssignment:
                    case Kind.EnumMember:
                    case Kind.ObjectLiteralExpression:
                    case Kind.FunctionDeclaration:
                    case Kind.FunctionExpression:
                    case Kind.ArrowFunction:
                    case Kind.ClassDeclaration:
                    case Kind.ClassExpression:
                    case Kind.EnumDeclaration:
                    case Kind.MethodDeclaration:
                    case Kind.GetAccessor:
                    case Kind.SetAccessor:
                    case Kind.ModuleDeclaration:
                        declarations.Add(declaration);
                        break;
                }
            }
        }
        return declarations;
    }

    public string GetElementAccessExpressionName(Node? expression)
    {
        if (expression is not null && hooks.GetElementAccessExpressionName is not null && hooks.GetElementAccessExpressionName(expression) is { Ok: true } result)
            return result.Name;
        return "";
    }

    public Node? GetReferencedMemberValueDeclaration(Node node)
    {
        // member references are `this.something` or `this[something]`, so should always simply have a resolved symbol
        var s = GetResolvedSymbol(node);
        if (s is null && node.Symbol() is not null)
        {
            // might be a declaration instead of a ref, get the merged declaration symbol
            s = GetMergedSymbol(node.Symbol());
        }
        if (s is null)
            return null;
        return GetExportSymbolOfValueSymbolIfExported(s)?.ValueDeclaration;
    }

    // ---- ast helpers ---------------------------------------------------------------------

    public static Node GetDeclarationContainer(Node node) =>
        FindAncestor(GetRootDeclaration(node), static n => n.Kind is not (Kind.VariableDeclaration or Kind.VariableDeclarationList or
            Kind.ImportSpecifier or Kind.NamedImports or Kind.NamespaceImport or Kind.ImportClause))!.Parent!;

    public static bool IsAliasSymbolDeclaration(Node node) => node.Kind switch
    {
        Kind.ImportEqualsDeclaration or Kind.NamespaceExportDeclaration or Kind.NamespaceImport or Kind.NamespaceExport or
            Kind.ImportSpecifier or Kind.ExportSpecifier => true,
        Kind.ImportClause => node.Name() is not null,
        Kind.ExportAssignment => ExpressionIsAlias(node.Expression()!),
        // JS: require initializers and CommonJS export assignments are not in the profile.
        _ => false,
    };

    public static bool IsNonLocalAlias(Symbol? symbol, SymbolFlags excludes) =>
        symbol is not null &&
        ((symbol.Flags & (SymbolFlags.Alias | excludes)) == SymbolFlags.Alias ||
         (symbol.Flags & SymbolFlags.Alias) != 0 && (symbol.Flags & SymbolFlags.Assignment) != 0);

    // Node.IsTypeOnly. An import clause is type-only when written `import type`; the adapter
    // records that in IsTypeOnly (upstream: PhaseModifier == TypeKeyword).
    public static bool IsTypeOnly(Node node) => node.Kind is
        Kind.ImportEqualsDeclaration or Kind.ImportSpecifier or Kind.ImportClause or Kind.ExportDeclaration or Kind.ExportSpecifier &&
        node.IsTypeOnly;
}
