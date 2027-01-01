// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/parser/references.go:
// collectModuleReferences and tsc/internal/checker/checker.go: mergeModuleAugmentation,
// checkModuleAugmentationElement.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: collect from the bound files after the host supplies its resolver.
// Global augmentations are merged separately during checker initialization.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private readonly Dictionary<string, (Symbol Target, Symbol Augmented)> patternAugmentations = new(StringComparer.Ordinal);

    internal void MergeModuleAugmentations(IEnumerable<SourceFile>? sources = null)
    {
        RequireUnfrozen();
        foreach (var file in sources ?? files)
        {
            foreach (var statement in file.Statements())
            {
                ThrowIfCancellationRequested();
                if (!IsModuleWithStringLiteralName(statement) || (statement.Flags & NodeFlags.Ambient) == 0)
                    continue;
                if (IsExternalModule(file))
                    MergeModuleAugmentation(statement);
                else if (statement.Body() is { } body)
                {
                    // A script may reopen another top-level ambient module
                    // from immediately inside one of its own module blocks.
                    foreach (var child in body.Statements())
                        if (IsModuleWithStringLiteralName(child) && !IsExternalModuleNameRelative(child.Name()!.Text))
                            MergeModuleAugmentation(child);
                }
            }
        }
    }

    private void MergeModuleAugmentation(Node declaration)
    {
        // Reopened blocks in one scope already share a binder symbol.
        if (declaration.Symbol() is not { } augmentation || augmentation.Declarations?.FirstOrDefault() != declaration)
            return;
        var name = declaration.Name()!;
        // Augmentations use their own missing-module diagnostic, but the
        // ban on importing @types directly still applies before lookup.
        CheckTypeDeclarationImport(name);
        var module = ResolveImportModule(name, reportErrors: false);
        if (module is null)
        {
            if (ModuleResolver?.Invoke(name) is { } script)
                Error(name, Diagnostic.File_0_is_not_a_module, script.FileName);
            else if (UncheckedJavaScriptResolver?.Invoke(name) is { } path)
                Error(name, Diagnostic.UntypedModuleAugmentation, name.Text, path);
            else if ((declaration.Parent!.Flags & NodeFlags.Ambient) == 0)
                Error(name, Diagnostic.MissingModuleAugmentation, name.Text);
            return;
        }

        var target = ResolveExternalModuleSymbol(module, false);
        if (target is null || IsUnknownSymbol(target))
            return;
        if ((target.Flags & SymbolFlags.Namespace) == 0)
        {
            Error(name, Diagnostic.NonModuleAugmentation, name.Text);
            return;
        }
        if (GetModulePatterns().Any(pattern => GetMergedSymbol(pattern.Symbol) == target))
        {
            // Only this exact specifier receives the additional exports. Keep
            // the shared pattern untouched for other names and attribute sets.
            var merged = MergeSymbol(augmentation, target, unidirectional: true);
            patternAugmentations[name.Text] = (target, merged);
            return;
        }

        if (target.Exports?.Get(InternalSymbolName.ExportStar) is not null && augmentation.Exports is { Count: > 0 } exports)
        {
            // A declaration exported indirectly belongs to the original
            // module. A direct export shadows an export-star of the same name.
            var resolved = GetExportsOfModuleWorkerWithExportStars(target, null);
            foreach (var (key, value) in exports.All())
                if (target.Exports.Get(key) is null && GetMergedSymbol(resolved.Get(key)) is { } original)
                    MergeSymbol(original, value, unidirectional: false);
        }
        MergeSymbol(target, augmentation, unidirectional: false);
    }

    private void CheckModuleAugmentationElement(Node node)
    {
        switch (node.Kind)
        {
            case Kind.ExportAssignment or Kind.ExportDeclaration:
                GrammarErrorOnFirstToken(node, Diagnostic.ExportInModuleAugmentation);
                break;
            case Kind.ImportEqualsDeclaration when node.ModuleSpecifierSlot?.Kind == Kind.ExternalModuleReference:
            case Kind.ImportDeclaration:
                GrammarErrorOnFirstToken(node, Diagnostic.ImportInModuleAugmentation);
                break;
        }
    }
}
