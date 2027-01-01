// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// checkAliasSymbol, onSuccessfullyResolvedSymbol and addTypeOnlyDeclarationRelatedInfo,
// tsc/internal/ast/utilities.go: IsTypeOnlyImportOrExportDeclaration.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C# for TypeScript source files.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    internal static bool IsTypeOnlyImportOrExportDeclaration(Node node) => node.Kind switch
    {
        Kind.ImportSpecifier or Kind.ExportSpecifier => node.IsTypeOnly || node.Parent?.Parent?.IsTypeOnly == true,
        Kind.NamespaceImport or Kind.NamespaceExport => node.Parent?.IsTypeOnly == true,
        Kind.ImportClause or Kind.ImportEqualsDeclaration => node.IsTypeOnly,
        Kind.ExportDeclaration => node.IsTypeOnly && node.ModuleSpecifierSlot is not null && node.ExportClauseSlot is null,
        _ => false,
    };

    private void CheckImportShadowingGlobalValue(Symbol result, SymbolFlags meaning, Node? lastLocation)
    {
        // Only an actual use of the global value makes this import ambiguous.
        // Like TS2865, this depends on the explicit isolatedModules option.
        if (compilerOptions.IsolatedModules != true || lastLocation is not SourceFile file ||
            !IsExternalOrCommonJSModule(file) || (meaning & SymbolFlags.Value) != SymbolFlags.Value ||
            GetSymbol(globals, result.Name, meaning) != result || file.Locals() is not { } locals)
            return;
        var local = GetSymbol(locals, result.Name, ~SymbolFlags.Value);
        var import = local?.Declarations?.FirstOrDefault(static d => d.Kind is Kind.ImportSpecifier or
            Kind.ImportClause or Kind.NamespaceImport or Kind.ImportEqualsDeclaration);
        if (import is not null && !IsTypeOnlyImportOrExportDeclaration(import))
            Error(import, Diagnostic.GlobalValueImportConflict, result.Name);
    }

    private void CheckIsolatedAlias(Node node, Symbol symbol, SymbolFlags targetFlags)
    {
        var file = GetSourceFileOfNode(node);
        var verbatim = compilerOptions.VerbatimModuleSyntax == true;
        var typeOnlyAlias = GetTypeOnlyAliasDeclaration(symbol);
        var isType = (targetFlags & SymbolFlags.Value) == 0;
        if (isType || typeOnlyAlias is not null)
        {
            var name = (node.PropertyName() ?? node.Name())?.Text ?? symbol.Name;
            CheckerDiagnostic? diagnostic = null;
            switch (node.Kind)
            {
                case Kind.ImportClause or Kind.ImportSpecifier or Kind.ImportEqualsDeclaration:
                    if (verbatim)
                        diagnostic = node.Kind == Kind.ImportEqualsDeclaration && node.ModuleSpecifierSlot?.Kind != Kind.ExternalModuleReference
                            ? Error(node, Diagnostic.VerbatimInternalAlias)
                            : Error(node, isType ? Diagnostic.VerbatimTypeImport : Diagnostic.VerbatimTypeOnlyImport, name);
                    if (isType && node.Kind == Kind.ImportEqualsDeclaration && HasSyntacticModifier(node, ModifierFlags.Export))
                        Error(node, Diagnostic.IsolatedExportImport, GetIsolatedModulesLikeFlagName());
                    break;
                case Kind.ExportSpecifier:
                    // A single-file transpiler can elide a re-export of a same-file 'import type'.
                    if (verbatim || typeOnlyAlias is null || GetSourceFileOfNode(typeOnlyAlias) != file)
                        diagnostic = isType
                            ? Error(node, Diagnostic.IsolatedTypeExport, GetIsolatedModulesLikeFlagName())
                            : Error(node, Diagnostic.IsolatedTypeOnlyExport, name, GetIsolatedModulesLikeFlagName());
                    break;
            }
            if (diagnostic is not null && !isType && typeOnlyAlias is not null)
                diagnostic.AddRelatedInfo(NewDiagnosticForNode(typeOnlyAlias,
                    typeOnlyAlias.Kind is Kind.ExportSpecifier or Kind.ExportDeclaration or Kind.NamespaceExport
                        ? Diagnostic.Type_only_export_here : Diagnostic.Type_only_import_here, name));
        }
        if (node.Kind == Kind.ImportEqualsDeclaration || GetEmitModuleFormatOfFile(file) != ModuleKind.CommonJS)
            return;
        if (verbatim && (node.Flags & NodeFlags.JavaScriptFile) == 0 &&
            Path.GetExtension(file.FileName) is not (".js" or ".jsx" or ".cjs" or ".mjs"))
            Error(node, GetVerbatimModuleSyntaxErrorMessage(node));
        else if (compilerOptions.GetEmitModuleKind() == ModuleKind.Preserve &&
            node.Kind is not (Kind.VariableDeclaration or Kind.BindingElement))
            Error(node, Diagnostic.PreserveCommonJsSyntax);
    }
}
