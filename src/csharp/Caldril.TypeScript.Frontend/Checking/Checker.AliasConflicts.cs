// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// checkImportEqualsDeclaration, checkAliasSymbol, checkExternalModuleExports, isNotOverload.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C# for TypeScript sources. JavaScript exports assignments
// and JavaScript-only import diagnostics are omitted.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private void CheckInternalImportEquals(Node node)
    {
        if (node.ModuleSpecifierSlot is { } reference && IsEntityName(reference) &&
            GetSymbolOfDeclaration(node) is { } alias && (alias.Flags & SymbolFlags.Alias) != 0 &&
            ResolveAlias(alias) is { } target && target != unknownSymbol)
        {
            CheckImportAliasForTypeOnlyReference(reference);
            var flags = GetSymbolFlags(target);
            if ((flags & SymbolFlags.Value) != 0)
            {
                // Namespace lookup can see past a local value. The emitted
                // expression for a value alias would instead see that value.
                var name = GetFirstIdentifier(reference);
                var visible = ResolveEntityName(name, SymbolFlags.Value | SymbolFlags.Namespace, false, false, null);
                if (visible is not null && (visible.Flags & SymbolFlags.Namespace) == 0)
                    Error(name, Diagnostic.Module_0_is_hidden_by_a_local_declaration_with_the_same_name, name.Text);
            }
            if ((flags & SymbolFlags.Type) != 0 && node.Name() is { } importName)
                CheckTypeNameIsReserved(importName, Diagnostic.Import_name_cannot_be_0);
        }
        if (node.IsTypeOnly)
            GrammarErrorOnNode(node, Diagnostic.An_import_alias_cannot_use_import_type);
    }

    private void CheckAliasSymbol(Node node)
    {
        if (GetSymbolOfDeclaration(node) is not { } alias || (alias.Flags & SymbolFlags.Alias) == 0)
            return;
        var target = ResolveAlias(alias);
        if (target == unknownSymbol)
            return;

        // The local alias may share its name with a declaration in another
        // meaning space. Exported declarations contribute via the export symbol.
        // Even for 'import type', compare the target's full set of meanings.
        var symbol = GetExportSymbolOfSymbol(alias);
        var excluded = SymbolFlags.None;
        if ((symbol.Flags & (SymbolFlags.Value | SymbolFlags.ExportValue)) != 0)
            excluded |= SymbolFlags.Value;
        if ((symbol.Flags & SymbolFlags.Type) != 0)
            excluded |= SymbolFlags.Type;
        if ((symbol.Flags & SymbolFlags.Namespace) != 0)
            excluded |= SymbolFlags.Namespace;
        var targetFlags = GetSymbolFlags(target);
        if ((targetFlags & excluded) != 0)
            Error(node, IsExportSpecifier(node)
                ? Diagnostic.Export_declaration_conflicts_with_exported_declaration_of_0
                : Diagnostic.Import_declaration_conflicts_with_local_declaration_of_0, SymbolToString(symbol));
        else if (!IsExportSpecifier(node) && compilerOptions.IsolatedModules == true &&
            (symbol.Flags & (SymbolFlags.Value | SymbolFlags.ExportValue)) != 0 &&
            FindAncestor(node, IsTypeOnlyImportOrExportDeclaration) is null)
            Error(node, Diagnostic.LocalValueImportConflict, SymbolToString(symbol));

        if (!compilerOptions.GetIsolatedModules() || IsTypeOnlyImportOrExportDeclaration(node) ||
            (node.Flags & NodeFlags.Ambient) != 0)
            return;
        CheckIsolatedAlias(node, symbol, targetFlags);
        if (compilerOptions.VerbatimModuleSyntax == true &&
            (targetFlags & SymbolFlags.ConstEnum) != 0 && target.ValueDeclaration is { } declaration &&
            (declaration.Flags & NodeFlags.Ambient) != 0)
            Error(node, Diagnostic.Cannot_access_ambient_const_enums_when_0_is_enabled, GetIsolatedModulesLikeFlagName());
    }

    private void CheckDuplicateExports(Symbol module)
    {
        static bool IsNotOverload(Node declaration) =>
            declaration.Kind is not (Kind.FunctionDeclaration or Kind.MethodDeclaration) || declaration.Body() is not null;

        foreach (var (id, symbol) in GetExportsOfModule(module).All())
        {
            if (id == InternalSymbolName.ExportStar || (symbol.Flags & (SymbolFlags.Namespace | SymbolFlags.Enum)) != 0 ||
                symbol.Declarations is not { Count: > 1 } declarations)
                continue;

            // A type alias may merge with a value. Interfaces, overloads and
            // accessors do not count towards the duplicate declaration limit.
            var count = declarations.Count(d => IsNotOverload(d) &&
                d.Kind is not (Kind.GetAccessor or Kind.SetAccessor or Kind.InterfaceDeclaration));
            if (count <= 1 || (symbol.Flags & SymbolFlags.TypeAlias) != 0 && count <= 2)
                continue;
            foreach (var declaration in declarations)
                if (IsNotOverload(declaration))
                    Error(declaration, Diagnostic.Cannot_redeclare_exported_variable_0, id);
        }
    }
}
