// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// reportMergeSymbolError, addDuplicateDeclarationErrorsForSymbols, addDuplicateDeclarationError,
// getAdjustedNodeForError, lookupOrIssueError.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. JS files (isPlainJSFile) are not translated: every file reports.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private void ReportMergeSymbolError(Symbol target, Symbol source)
    {
        var isEitherEnum = (target.Flags & SymbolFlags.Enum) != 0 || (source.Flags & SymbolFlags.Enum) != 0;
        var isEitherBlockScoped = (target.Flags & SymbolFlags.BlockScopedVariable) != 0 || (source.Flags & SymbolFlags.BlockScopedVariable) != 0;
        Diagnostic message;
        if (isEitherEnum)
            message = Diagnostic.Enum_declarations_can_only_merge_with_namespace_or_other_enum_declarations;
        else if (isEitherBlockScoped)
            message = Diagnostic.Cannot_redeclare_block_scoped_variable_0;
        else
            message = Diagnostic.Duplicate_identifier_0;
        var symbolName = SymbolToString(source);
        AddDuplicateDeclarationErrorsForSymbols(source, message, symbolName, target);
        AddDuplicateDeclarationErrorsForSymbols(target, message, symbolName, source);
    }

    private void AddDuplicateDeclarationErrorsForSymbols(Symbol target, Diagnostic message, string symbolName, Symbol source)
    {
        foreach (var node in target.Declarations ?? [])
            AddDuplicateDeclarationError(node, message, symbolName, source.Declarations ?? []);
    }

    private void AddDuplicateDeclarationError(Node node, Diagnostic message, string symbolName, IReadOnlyList<Node> relatedNodes)
    {
        var errorNode = GetAdjustedNodeForError(node);
        var err = AddDiagnostic(NewDiagnosticForNode(errorNode, message, symbolName));
        foreach (var relatedNode in relatedNodes)
        {
            var adjustedNode = GetAdjustedNodeForError(relatedNode);
            if (adjustedNode == errorNode)
                continue;
            var leadingMessage = CreateDiagnosticForNode(adjustedNode, Diagnostic.X_0_was_also_declared_here, symbolName);
            var followOnMessage = CreateDiagnosticForNode(adjustedNode, Diagnostic.X_and_here);
            var related = err.RelatedInformation ?? [];
            if (related.Count >= 5 || related.Any(d => CheckerDiagnostic.CompareDiagnostics(d, followOnMessage) == 0 || CheckerDiagnostic.CompareDiagnostics(d, leadingMessage) == 0))
                continue;
            err.AddRelatedInfo(related.Count == 0 ? leadingMessage : followOnMessage);
        }
    }

    private static Node GetAdjustedNodeForError(Node node) => GetNameOfDeclaration(node) ?? node;
}
