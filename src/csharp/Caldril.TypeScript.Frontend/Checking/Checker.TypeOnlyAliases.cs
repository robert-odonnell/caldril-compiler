// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// onSuccessfullyResolvedSymbol, getTypeOnlyAliasDeclaration, getTypeOnlyAliasDeclarationEx,
// markSymbolOfAliasDeclarationIfTypeOnly,
// checkAndReportErrorForResolvingImportAliasToTypeOnlySymbol and tsc/internal/ast/utilities.go:
// IsValidTypeOnlyAliasUseSite. Copyright (c) Microsoft Corporation. Apache License, Version 2.0.
// Modified: inspect the supplied program's import/export chains, without emit or JS host options.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private static bool IsValidTypeOnlyAliasUseSite(Node site)
    {
        if ((site.Flags & (NodeFlags.Ambient | NodeFlags.JSDoc)) != 0 || IsPartOfTypeQuery(site) ||
            !IsExpressionNode(site) && site.Parent?.Kind != Kind.ShorthandPropertyAssignment)
            return true;
        var parent = site.Parent;
        while (parent?.Kind is Kind.PropertyAccessExpression or Kind.ExpressionWithTypeArguments)
            parent = parent.Parent;
        if (parent?.Kind == Kind.HeritageClause &&
            (parent.OperatorKind == Kind.ImplementsKeyword || parent.Parent?.Kind == Kind.InterfaceDeclaration))
            return true;
        return parent?.Kind == Kind.ComputedPropertyName && (parent.Parent?.Parent?.Kind is Kind.InterfaceDeclaration or Kind.TypeLiteral ||
            HasSyntacticModifier(parent.Parent!, ModifierFlags.Abstract));
    }

    private void CheckTypeOnlyAliasUse(Node site, Symbol symbol)
    {
        if (!IsValidTypeOnlyAliasUseSite(site) && GetTypeOnlyAliasDeclarationEx(symbol, SymbolFlags.Value) is { } declaration)
            ReportTypeOnlyAlias(site, declaration, importEquals: false);
    }

    // In import A = b.c.d the declaration of d can be a normal value,
    // while b or b.c came from a type-only import. Report the full RHS once.
    private void CheckImportAliasForTypeOnlyReference(Node reference)
    {
        for (var name = reference; name is not null; name = name.LeftSlot)
        {
            var symbol = ResolveEntityName(name, SymbolFlags.Value | SymbolFlags.Type | SymbolFlags.Namespace,
                true, true, null);
            if (symbol is not null && GetTypeOnlyAliasDeclaration(symbol) is { } declaration)
            {
                ReportTypeOnlyAlias(reference, declaration, importEquals: true);
                return;
            }
            if (IsIdentifier(name))
                break;
        }
    }

    private void ReportTypeOnlyAlias(Node site, Node declaration, bool importEquals)
    {
        var exported = declaration.Kind is Kind.ExportSpecifier or Kind.ExportDeclaration or Kind.NamespaceExport;
        var diagnostic = importEquals
            ? Error(site, exported ? Diagnostic.Import_alias_from_export_type : Diagnostic.Import_alias_from_import_type)
            : Error(site, exported ? Diagnostic.Value_from_export_type : Diagnostic.Value_from_import_type, site.Text);
        var name = importEquals ? declaration.Name()?.Text ?? "*" : site.Text;
        diagnostic.AddRelatedInfo(NewDiagnosticForNode(declaration, exported
            ? Diagnostic.Type_only_export_here : Diagnostic.Type_only_import_here, name));
    }

    private void MarkSymbolOfAliasDeclarationIfTypeOnly(Node declaration, Node? exportStar = null)
    {
        var typeOnly = IsTypeOnlyImportOrExportDeclaration(declaration) ? declaration : exportStar;
        if (typeOnly is not null && GetSymbolOfDeclaration(declaration) is { } symbol)
            AliasSymbolLinksOf(symbol).TypeOnlyDeclaration ??= typeOnly;
    }

    private Node? GetTypeOnlyAliasDeclaration(Symbol symbol)
    {
        if ((symbol.Flags & SymbolFlags.Alias) == 0)
            return null;
        ResolveAlias(symbol);
        return AliasSymbolLinksOf(symbol).TypeOnlyDeclaration;
    }

    // ResolveAlias stops at a merged declaration with any local meaning.
    // Continue until the requested meaning is supplied locally.
    internal Node? GetTypeOnlyAliasDeclarationEx(Symbol symbol, SymbolFlags meaning)
    {
        HashSet<Symbol>? seen = null;
        while (IsNonLocalAlias(symbol, meaning))
        {
            var resolved = ResolveAlias(symbol);
            if (AliasSymbolLinksOf(symbol).TypeOnlyDeclaration is { } declaration)
                return declaration;
            if (!IsNonLocalAlias(resolved, meaning) || !(seen ??= []).Add(symbol))
                break;
            symbol = resolved;
        }
        return null;
    }
}
