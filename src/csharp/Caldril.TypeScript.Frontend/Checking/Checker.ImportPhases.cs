// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker:
// grammarchecks.go checkGrammarImportClause and checker.go getTargetOfImportClause.
// tsc/internal/core/compileroptions.go SupportsSourcePhaseImports and SupportsDeferredImports.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Compilation refuses both in GrammarExclusions.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private static bool SupportsSourcePhaseImports(ModuleKind module) =>
        module is ModuleKind.ESNext or ModuleKind.NodeNext or ModuleKind.Preserve;

    private static bool SupportsDeferredImports(ModuleKind module) =>
        module is ModuleKind.ESNext or ModuleKind.Preserve;

    // A well-formed namespace binding still resolves even when the selected
    // module format does not support deferred imports.
    private static bool IsInvalidDeferredImport(Node clause) =>
        clause.OperatorKind == Kind.DeferKeyword && GetImportBindingError(clause) is not null;

    private Diagnostic? GetImportPhaseError(Node clause) => GetImportBindingError(clause) ?? (clause.OperatorKind switch
    {
        Kind.DeferKeyword when !SupportsDeferredImports(compilerOptions.GetEmitModuleKind()) =>
            Diagnostic.DeferredImportModule,
        Kind.SourceKeyword when !SupportsSourcePhaseImports(compilerOptions.GetEmitModuleKind()) =>
            Diagnostic.SourcePhaseImportModule,
        Kind.SourceKeyword when GetEmitModuleFormatOfFile(GetSourceFileOfNode(clause)) == ModuleKind.CommonJS =>
            Diagnostic.SourcePhaseImportRequire,
        _ => null,
    });

    private static Diagnostic? GetImportBindingError(Node clause) => clause.OperatorKind switch
    {
        Kind.DeferKeyword when clause.Name() is not null =>
            Diagnostic.Default_imports_are_not_allowed_in_a_deferred_import,
        Kind.DeferKeyword when clause.NamedBindingsSlot is null =>
            Diagnostic.A_deferred_import_must_specify_a_namespace_binding,
        Kind.DeferKeyword when clause.NamedBindingsSlot?.Kind == Kind.NamedImports =>
            Diagnostic.Named_imports_are_not_allowed_in_a_deferred_import,
        Kind.SourceKeyword when clause.NamedBindingsSlot is not null =>
            Diagnostic.Named_and_namespace_imports_are_not_allowed_in_a_source_phase_import,
        Kind.SourceKeyword when clause.Name() is null =>
            Diagnostic.A_source_phase_import_must_specify_a_local_binding,
        _ => null,
    };

    // Source imports bind the module source itself. Keep one target for both
    // the declaration and all subsequent uses, even without a resolvable file.
    private Symbol GetSourceImportTarget(Node clause)
    {
        var alias = GetSymbolOfDeclaration(clause)!;
        var links = AliasSymbolLinksOf(alias);
        if (links.ImmediateTarget is null)
        {
            var target = NewSymbol(SymbolFlags.FunctionScopedVariable, clause.Name()!.Text);
            target.Declarations = alias.Declarations;
            ValueSymbolLinksOf(target).ResolvedType = GetGlobalType("AbstractModuleSource", 0, true);
            links.ImmediateTarget = target;
        }
        return links.ImmediateTarget;
    }
}
