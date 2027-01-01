// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/binder/binder.go:
// declareSymbolEx, checkContextualIdentifier, checkPrivateIdentifier, checkStrictMode*,
// getStrictMode*Message, errorOnNode, errorOnFirstToken and createDiagnosticForNode.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Report on UTF-16 ranges and retain the diagnostic's
// identity and related declarations when it passes from binding to checking.

using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Binding;

internal sealed partial class Binder
{
    // The pinned binder checks each source in strict mode, including scripts.
    // Ambient declarations and IdentifierName positions have their own rules.
    private void CheckStrictMode(Node node)
    {
        switch (node.Kind)
        {
            case Kind.Identifier:
                CheckContextualIdentifier(node);
                break;
            case Kind.PrivateIdentifier when node.Text == "#constructor":
                ErrorOnNode(node, Diagnostic.X_constructor_is_a_reserved_word, DeclarationNameText(node));
                break;
            case Kind.BinaryExpression when IsLeftHandSideExpression(node.LeftSlot!) &&
                IsAssignmentOperator(node.OperatorTokenSlot!.Kind):
                CheckStrictModeEvalOrArguments(node, node.LeftSlot);
                break;
            case Kind.CatchClause:
                CheckStrictModeEvalOrArguments(node, node.VariableDeclarationSlot?.Name());
                break;
            case Kind.DeleteExpression when node.Expression() is { Kind: Kind.Identifier } identifier:
                ErrorOnNode(identifier, Diagnostic.X_delete_cannot_be_called_on_an_identifier_in_strict_mode);
                break;
            case Kind.PostfixUnaryExpression:
            case Kind.PrefixUnaryExpression when node.OperatorKind is Kind.PlusPlusToken or Kind.MinusMinusToken:
                CheckStrictModeEvalOrArguments(node, node.Expression());
                break;
            case Kind.WithStatement:
                ErrorOnFirstToken(node, Diagnostic.X_with_statements_are_not_allowed_in_strict_mode);
                break;
            case Kind.LabeledStatement when node.StatementSlot is { } statement &&
                (statement.Kind == Kind.VariableStatement || IsDeclarationStatementKind(statement.Kind)):
                ErrorOnFirstToken(node.LabelSlot!, Diagnostic.A_label_is_not_allowed_here);
                break;
            case Kind.VariableDeclaration or Kind.BindingElement:
            case Kind.FunctionExpression or Kind.FunctionDeclaration or Kind.ClassDeclaration or Kind.ClassExpression or
                Kind.Parameter when (node.Flags & NodeFlags.Ambient) == 0:
                CheckStrictModeEvalOrArguments(node, node.Name());
                break;
        }
    }

    private void CheckContextualIdentifier(Node node)
    {
        if ((node.Flags & (NodeFlags.Ambient | NodeFlags.JSDoc)) != 0 || IsIdentifierName(node))
            return;
        // Kind.FirstFutureReservedWord through Kind.LastFutureReservedWord.
        if (node.Text is "implements" or "interface" or "let" or "package" or "private" or
            "protected" or "public" or "static" or "yield")
        {
            var message = GetContainingClass(node) is not null
                ? Diagnostic.Identifier_expected_0_is_a_reserved_word_in_strict_mode_Class_definitions_are_automatically_in_strict_mode
                : IsExternalModule(file)
                    ? Diagnostic.Identifier_expected_0_is_a_reserved_word_in_strict_mode_Modules_are_automatically_in_strict_mode
                    : Diagnostic.Identifier_expected_0_is_a_reserved_word_in_strict_mode;
            ErrorOnNode(node, message, DeclarationNameText(node));
        }
        else if (node.Text == "await")
        {
            if (IsExternalModule(file) && IsInTopLevelContext(node))
                ErrorOnNode(node, Diagnostic.Identifier_expected_0_is_a_reserved_word_at_the_top_level_of_a_module, DeclarationNameText(node));
            else if ((node.Flags & NodeFlags.AwaitContext) != 0)
                ErrorOnNode(node, Diagnostic.Identifier_expected_0_is_a_reserved_word_that_cannot_be_used_here, DeclarationNameText(node));
        }
    }

    private void CheckStrictModeEvalOrArguments(Node context, Node? name)
    {
        if (name is not { Kind: Kind.Identifier, Text: "eval" or "arguments" })
            return;
        var message = IsClassLike(context) || GetContainingClass(context) is not null
            ? Diagnostic.Invalid_use_of_0_in_class_strict_mode
            : IsExternalModule(file) ? Diagnostic.Invalid_use_of_0_Modules_are_automatically_in_strict_mode
            : Diagnostic.Invalid_use_of_0_in_strict_mode;
        ErrorOnNode(name, message, name.Text);
    }

    private string DeclarationNameText(Node name) => name.Pos == name.End
        ? "(Missing)" : file.SourceText[ErrorRanges.SkipTrivia(file.SourceText, name.Pos)..name.End];

    private void ReportDeclarationConflict(Node node, Symbol symbol, SymbolFlags includes, bool isDefaultExport)
    {
        var multipleDefaults = symbol.Declarations is { Count: > 0 } &&
            (isDefaultExport || IsExportAssignment(node) && !node.IsExportEquals);
        var isEnum = ((symbol.Flags | includes) & SymbolFlags.Enum) != 0;
        var message = multipleDefaults ? Diagnostic.A_module_cannot_have_multiple_default_exports :
            isEnum ? Diagnostic.Enum_declarations_can_only_merge_with_namespace_or_other_enum_declarations :
            (symbol.Flags & SymbolFlags.BlockScopedVariable) != 0 ? Diagnostic.Cannot_redeclare_block_scoped_variable_0 :
            Diagnostic.Duplicate_identifier_0;

        CheckerDiagnostic Conflict(Node declaration, Node name) => multipleDefaults || isEnum
            ? CreateDiagnosticForNode(name, message)
            : CreateDiagnosticForNode(name, message, GetDisplayName(declaration));

        var declarationName = GetNameOfDeclaration(node) ?? node;
        var diagnostic = Conflict(node, declarationName);
        if (IsTypeAliasDeclaration(node) && NodeIsMissing(node.Type()) && HasSyntacticModifier(node, ModifierFlags.Export) &&
            (symbol.Flags & (SymbolFlags.Alias | SymbolFlags.Type | SymbolFlags.Namespace)) != 0)
            diagnostic.AddRelatedInfo(CreateDiagnosticForNode(node, Diagnostic.Did_you_mean_0, "export type { " + node.Name()!.Text + " }"));
        var index = 0;
        foreach (var declaration in symbol.Declarations ?? [])
        {
            var previousName = GetNameOfDeclaration(declaration) ?? declaration;
            var previous = Conflict(declaration, previousName);
            if (multipleDefaults)
            {
                previous.AddRelatedInfo(CreateDiagnosticForNode(declarationName,
                    index == 0 ? Diagnostic.Another_export_default_is_here : Diagnostic.X_and_here));
                diagnostic.AddRelatedInfo(CreateDiagnosticForNode(previousName, Diagnostic.The_first_export_default_is_here));
            }
            file.BindDiagnostics.Add(previous);
            index++;
        }
        file.BindDiagnostics.Add(diagnostic);
    }

    private void ErrorOnNode(Node node, Diagnostic message, params object?[] args) =>
        file.BindDiagnostics.Add(CreateDiagnosticForNode(node, message, args));

    private void ErrorOnFirstToken(Node node, Diagnostic message, params object?[] args)
    {
        var (pos, end) = ErrorRanges.GetRangeOfTokenAtPosition(file, node.Pos);
        file.BindDiagnostics.Add(CheckerDiagnostic.Create(file, pos, end, message, args));
    }

    private CheckerDiagnostic CreateDiagnosticForNode(Node node, Diagnostic message, params object?[] args)
    {
        var (pos, end) = ErrorRanges.GetErrorRangeForNode(file, node);
        return CheckerDiagnostic.Create(file, pos, end, message, args);
    }
}
