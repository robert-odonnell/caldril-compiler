// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// checkConstEnumAccess, getIsolatedModulesLikeFlagName.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The host provides declarations directly, without
// redirects to TypeScript project-reference outputs.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private string GetIsolatedModulesLikeFlagName() =>
        compilerOptions.VerbatimModuleSyntax == true ? "verbatimModuleSyntax" : "isolatedModules";

    private void CheckConstEnumAccess(Node node, Type type)
    {
        var parent = node.Parent;
        var allowed = parent?.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression && parent.Expression() == node ||
            IsEntityName(node) && IsInRightSideOfImportOrExportAssignment(node) ||
            parent?.Kind == Kind.TypeQuery && parent.Expression() == node || parent?.Kind == Kind.ExportSpecifier;
        if (!allowed)
            Error(node, Diagnostic.X_const_enums_can_only_be_used_in_property_or_index_access_expressions_or_the_right_hand_side_of_an_import_declaration_or_export_assignment_or_type_query);

        // With verbatimModuleSyntax an imported ambient const enum is
        // diagnosed on the alias declaration, even for an unused import.
        if (compilerOptions.IsolatedModules != true)
        {
            if (compilerOptions.VerbatimModuleSyntax != true || !allowed)
                return;
            if ((IsEntityName(node) || IsEntityNameExpression(node)) &&
                ResolveName(node, GetFirstIdentifier(node).Text, SymbolFlags.Alias, null, false, true) is not null)
                return;
        }
        if (type.Symbol?.ValueDeclaration is { } declaration && (declaration.Flags & NodeFlags.Ambient) != 0 &&
            !IsValidTypeOnlyAliasUseSite(node))
            Error(node, Diagnostic.Cannot_access_ambient_const_enums_when_0_is_enabled, GetIsolatedModulesLikeFlagName());
    }
}
