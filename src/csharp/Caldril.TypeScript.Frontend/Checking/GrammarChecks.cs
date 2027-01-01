// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/grammarchecks.go:
// grammarErrorOnFirstToken, grammarErrorAtPos, grammarErrorOnNode, checkGrammarMappedType,
// checkGrammarExportDeclaration, checkGrammarModuleElementContext,
// checkGrammarModifiers, reportObviousModifierErrors, findFirstModifierExcept,
// findFirstIllegalModifier, checkGrammarAsyncModifier, checkGrammarTypeParameterList, checkGrammarParameterList,
// checkGrammarForUseStrictSimpleParameterList (with binder/binder.go's FindUseStrictPrologue),
// checkGrammarFunctionLikeDeclaration, checkGrammarClassLikeDeclaration, checkGrammarArrowFunction,
// checkGrammarIndexSignatureParameters, checkGrammarIndexSignature, checkGrammarTypeArguments,
// checkGrammarHeritageClause, checkGrammarExpressionWithTypeArguments,
// checkGrammarClassDeclarationHeritageClauses, checkGrammarInterfaceDeclaration,
// checkGrammarComputedPropertyName, checkGrammarObjectLiteralExpression (with checker.go's
// getEffectivePropertyNameForPropertyNameNode), checkGrammarForGenerator, checkGrammarForInvalidQuestionMark,
// checkGrammarForInvalidExclamationToken, checkGrammarForInOrForOfStatement, checkGrammarAccessor,
// doesAccessorHaveCorrectParameterCount, checkGrammarTypeOperatorNode,
// checkGrammarForInvalidDynamicName, checkGrammarMethod, checkGrammarBreakOrContinueStatement,
// checkGrammarBindingElement, checkGrammarVariableDeclaration,
// checkGrammarNameInLetOrConstDeclarations, checkGrammarVariableDeclarationList,
// checkGrammarForDisallowedBlockScopedVariableStatement, containerAllowsBlockScopedVariable,
// checkGrammarConstructorTypeParameters, checkGrammarConstructorTypeAnnotation,
// checkGrammarProperty, checkAmbientInitializer, isInitializerStringOrNumberLiteralExpression,
// isInitializerBigIntLiteralExpression, isInitializerSimpleLiteralEnumReference,
// checkGrammarTopLevelElementForRequiredDeclareModifier,
// checkGrammarTopLevelElementsForRequiredDeclareModifier, checkGrammarSourceFile,
// checkGrammarStatementInAmbientContext, checkGrammarDecorator, reportObviousDecoratorErrors.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Additional grammar checks live with the relevant
// checker routines and in Checker.GrammarTargets.cs. The adapter preserves source
// punctuation on type parameter and argument lists for the corresponding grammar diagnostics.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private readonly HashSet<Node> hasReportedStatementInAmbientContext = [];

    internal bool GrammarErrorOnFirstToken(Node node, Diagnostic message, params object?[] args)
    {
        var sourceFile = GetSourceFileOfNode(node);
        if (!HasParseDiagnostics(sourceFile))
        {
            var (pos, end) = ErrorRanges.GetRangeOfTokenAtPosition(sourceFile, node.Pos);
            AddDiagnostic(CheckerDiagnostic.Create(sourceFile, pos, end, message, args));
            return true;
        }
        return false;
    }

    internal bool GrammarErrorAtPos(Node nodeForSourceFile, int start, int length, Diagnostic message, params object?[] args)
    {
        var sourceFile = GetSourceFileOfNode(nodeForSourceFile);
        if (!HasParseDiagnostics(sourceFile))
        {
            AddDiagnostic(CheckerDiagnostic.Create(sourceFile, start, start + length, message, args));
            return true;
        }
        return false;
    }

    internal bool GrammarErrorOnNode(Node node, Diagnostic message, params object?[] args)
    {
        var sourceFile = GetSourceFileOfNode(node);
        if (!HasParseDiagnostics(sourceFile))
        {
            Error(node, message, args);
            return true;
        }
        return false;
    }

    private bool CheckGrammarMappedType(Node node)
    {
        if (node.MembersList is { Count: > 0 } members)
            return GrammarErrorOnNode(members[0], Diagnostic.A_mapped_type_may_not_declare_properties_or_methods);
        return false;
    }

    private bool CheckGrammarModuleElementContext(Node node, Diagnostic errorMessage)
    {
        var isInAppropriateContext = node.Parent!.Kind is Kind.SourceFile or Kind.ModuleBlock or Kind.ModuleDeclaration;
        if (!isInAppropriateContext)
            GrammarErrorOnFirstToken(node, errorMessage);
        return !isInAppropriateContext;
    }

    // ---- modifiers ---------------------------------------------------------------------------------

    private static ModifierFlags ModifierToFlag(Kind token) => token switch
    {
        Kind.StaticKeyword => ModifierFlags.Static,
        Kind.PublicKeyword => ModifierFlags.Public,
        Kind.ProtectedKeyword => ModifierFlags.Protected,
        Kind.PrivateKeyword => ModifierFlags.Private,
        Kind.AbstractKeyword => ModifierFlags.Abstract,
        Kind.AccessorKeyword => ModifierFlags.Accessor,
        Kind.ExportKeyword => ModifierFlags.Export,
        Kind.DeclareKeyword => ModifierFlags.Ambient,
        Kind.ConstKeyword => ModifierFlags.Const,
        Kind.DefaultKeyword => ModifierFlags.Default,
        Kind.AsyncKeyword => ModifierFlags.Async,
        Kind.ReadonlyKeyword => ModifierFlags.Readonly,
        Kind.OverrideKeyword => ModifierFlags.Override,
        Kind.InKeyword => ModifierFlags.In,
        Kind.OutKeyword => ModifierFlags.Out,
        Kind.Decorator => ModifierFlags.Decorator,
        _ => ModifierFlags.None,
    };

    private static bool IsModifierNode(Node node) => ModifierToFlag(node.Kind) != ModifierFlags.None && node.Kind != Kind.Decorator;

    // The modifiers the adapter keeps as nodes (implicit ones, such as the `export` of an inner
    // namespace of `namespace A.B`, have no width and are not modifiers the author wrote).
    private static List<Node> WrittenModifiers(Node node) => [.. (node.Modifiers() ?? []).Where(static m => m.Pos != m.End)];

    private void CheckGrammarDecorator(Node decorator)
    {
        var expression = decorator.Expression()!;
        if (expression.Kind == Kind.ParenthesizedExpression || HasParseDiagnostics(GetSourceFileOfNode(decorator)))
            return;
        var current = expression;
        var canCall = true;
        Node? invalid = null;
        while (true)
        {
            if (current.Kind is Kind.ExpressionWithTypeArguments or Kind.NonNullExpression)
            {
                current = current.Expression()!;
                continue;
            }
            if (current.Kind is Kind.CallExpression or Kind.PropertyAccessExpression)
            {
                if (current.Kind == Kind.CallExpression && !canCall)
                    invalid = current;
                invalid = current.QuestionDotToken() ?? invalid;
                current = current.Expression()!;
                canCall = false;
                continue;
            }
            if (current.Kind != Kind.Identifier)
                invalid = current;
            break;
        }
        if (invalid is not null)
            Error(expression, Diagnostic.DecoratorNeedsParentheses)
                .AddRelatedInfo(CreateDiagnosticForNode(invalid, Diagnostic.InvalidDecoratorSyntax));
    }

    private bool CheckGrammarModifiers(Node node)
    {
        var modifiers = WrittenModifiers(node);
        if (modifiers.Count == 0)
            return false;
        if (!CanHaveDecorators(node) && modifiers.Find(static m => m.Kind == Kind.Decorator) is { } illegal)
            return GrammarErrorOnFirstToken(illegal, Diagnostic.InvalidDecoratorTarget);
        if (ReportObviousModifierErrors(node))
            return true;
        if (IsThisParameter(node))
            return GrammarErrorOnFirstToken(node, Diagnostic.Neither_decorators_nor_modifiers_may_be_applied_to_this_parameters);
        var blockScopeKind = NodeFlags.None;
        if (IsVariableStatement(node))
            blockScopeKind = node.DeclarationListSlot!.Flags & NodeFlags.BlockScoped;
        Node? lastStatic = null;
        Node? lastDeclare = null;
        Node? lastAsync = null;
        Node? lastOverride = null;
        Node? firstDecorator = null;
        var sawExportBeforeDecorators = false;
        var hasLeadingDecorators = false;
        var flags = ModifierFlags.None;
        foreach (var modifier in modifiers)
        {
            if (modifier.Kind == Kind.Decorator)
            {
                if (!NodeCanBeDecorated(node))
                    return GrammarErrorOnFirstToken(node, node.Kind == Kind.MethodDeclaration && !NodeIsPresent(node.Body())
                        ? Diagnostic.DecoratedOverload : Diagnostic.InvalidDecoratorTarget);
                if (compilerOptions.ExperimentalDecorators && node.Kind is Kind.GetAccessor or Kind.SetAccessor &&
                    GetSymbolOfDeclaration(node)?.Declarations?.FirstOrDefault(static d => d.Kind is Kind.GetAccessor or Kind.SetAccessor)
                        is { } firstAccessor && firstAccessor != node &&
                    firstAccessor.Modifiers()?.Any(static m => m.Kind == Kind.Decorator) == true)
                    return GrammarErrorOnFirstToken(node, Diagnostic.DuplicateAccessorDecorators);
                if ((flags & ~(ModifierFlags.ExportDefault | ModifierFlags.Decorator)) != 0)
                    return GrammarErrorOnNode(modifier, Diagnostic.InvalidDecoratorTarget);
                if (hasLeadingDecorators && (flags & ModifierFlags.Modifier) != 0)
                {
                    if (HasParseDiagnostics(GetSourceFileOfNode(modifier)))
                        return false;
                    Error(modifier, Diagnostic.DecoratorOnBothSidesOfExport)
                        .AddRelatedInfo(CreateDiagnosticForNode(firstDecorator!, Diagnostic.DecoratorBeforeExport));
                    return true;
                }
                flags |= ModifierFlags.Decorator;
                if ((flags & ModifierFlags.Modifier) == 0)
                    hasLeadingDecorators = true;
                else if ((flags & ModifierFlags.Export) != 0)
                    sawExportBeforeDecorators = true;
                firstDecorator ??= modifier;
                continue;
            }
            if (modifier.Kind != Kind.ReadonlyKeyword)
            {
                if (node.Kind is Kind.PropertySignature or Kind.MethodSignature)
                    return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_appear_on_a_type_member, TokenToString(modifier.Kind));
                if (node.Kind == Kind.IndexSignature && (modifier.Kind != Kind.StaticKeyword || !IsClassLike(node.Parent!)))
                    return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_appear_on_an_index_signature, TokenToString(modifier.Kind));
            }
            if (modifier.Kind is not (Kind.InKeyword or Kind.OutKeyword or Kind.ConstKeyword))
            {
                if (node.Kind == Kind.TypeParameter)
                    return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_appear_on_a_type_parameter, TokenToString(modifier.Kind));
            }
            if (modifier.Kind == Kind.ExportKeyword && (node.Flags & NodeFlags.Ambient) == 0 &&
                node.Kind is not (Kind.TypeAliasDeclaration or Kind.InterfaceDeclaration or Kind.ModuleDeclaration) &&
                VerbatimCommonJsExport(node))
                return GrammarErrorOnNode(modifier, Diagnostic.VerbatimCommonJsExportError);
            if ((blockScopeKind & NodeFlags.Using) != 0 &&
                modifier.Kind is Kind.ExportKeyword or Kind.DefaultKeyword or Kind.DeclareKeyword)
                return GrammarErrorOnNode(modifier, blockScopeKind == NodeFlags.AwaitUsing
                    ? Diagnostic.ModifierOnAwaitUsing
                    : Diagnostic.ModifierOnUsing, TokenToString(modifier.Kind));
            switch (modifier.Kind)
            {
                case Kind.ConstKeyword:
                {
                    if (node.Kind is not (Kind.EnumDeclaration or Kind.TypeParameter))
                        return GrammarErrorOnNode(node, Diagnostic.A_class_member_cannot_have_the_0_keyword, TokenToString(Kind.ConstKeyword));
                    var parent = node.Parent!;
                    if (node.Kind == Kind.TypeParameter)
                    {
                        if (!(IsFunctionLikeDeclaration(parent) || IsClassLike(parent) || parent.Kind is Kind.FunctionType or Kind.ConstructorType or
                              Kind.CallSignature or Kind.ConstructSignature or Kind.MethodSignature))
                            return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_can_only_appear_on_a_type_parameter_of_a_function_method_or_class, TokenToString(modifier.Kind));
                    }
                    break;
                }
                case Kind.OverrideKeyword:
                    // If node.kind === SyntaxKind.Parameter, checkParameter reports an error if it's not a parameter property.
                    if ((flags & ModifierFlags.Override) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_already_seen, "override");
                    if ((flags & ModifierFlags.Ambient) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_be_used_with_1_modifier, "override", "declare");
                    if ((flags & ModifierFlags.Readonly) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_must_precede_1_modifier, "override", "readonly");
                    if ((flags & ModifierFlags.Accessor) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_must_precede_1_modifier, "override", "accessor");
                    if ((flags & ModifierFlags.Async) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_must_precede_1_modifier, "override", "async");
                    flags |= ModifierFlags.Override;
                    lastOverride = modifier;
                    break;
                case Kind.PublicKeyword or Kind.ProtectedKeyword or Kind.PrivateKeyword:
                {
                    var text = VisibilityToString(ModifierToFlag(modifier.Kind));
                    if ((flags & ModifierFlags.AccessibilityModifier) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.Accessibility_modifier_already_seen);
                    if ((flags & ModifierFlags.Override) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_must_precede_1_modifier, text, "override");
                    if ((flags & ModifierFlags.Static) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_must_precede_1_modifier, text, "static");
                    if ((flags & ModifierFlags.Accessor) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_must_precede_1_modifier, text, "accessor");
                    if ((flags & ModifierFlags.Readonly) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_must_precede_1_modifier, text, "readonly");
                    if ((flags & ModifierFlags.Async) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_must_precede_1_modifier, text, "async");
                    if (node.Parent!.Kind is Kind.ModuleBlock or Kind.SourceFile)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_appear_on_a_module_or_namespace_element, text);
                    if ((flags & ModifierFlags.Abstract) != 0)
                    {
                        if (modifier.Kind == Kind.PrivateKeyword)
                            return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_be_used_with_1_modifier, text, "abstract");
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_must_precede_1_modifier, text, "abstract");
                    }
                    if (IsPrivateIdentifierClassElementDeclaration(node))
                        return GrammarErrorOnNode(modifier, Diagnostic.An_accessibility_modifier_cannot_be_used_with_a_private_identifier);
                    flags |= ModifierToFlag(modifier.Kind);
                    break;
                }
                case Kind.StaticKeyword:
                    if ((flags & ModifierFlags.Static) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_already_seen, "static");
                    if ((flags & ModifierFlags.Readonly) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_must_precede_1_modifier, "static", "readonly");
                    if ((flags & ModifierFlags.Async) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_must_precede_1_modifier, "static", "async");
                    if ((flags & ModifierFlags.Accessor) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_must_precede_1_modifier, "static", "accessor");
                    if (node.Parent!.Kind is Kind.ModuleBlock or Kind.SourceFile)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_appear_on_a_module_or_namespace_element, "static");
                    if (node.Kind == Kind.Parameter)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_appear_on_a_parameter, "static");
                    if ((flags & ModifierFlags.Abstract) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_be_used_with_1_modifier, "static", "abstract");
                    if ((flags & ModifierFlags.Override) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_must_precede_1_modifier, "static", "override");
                    flags |= ModifierFlags.Static;
                    lastStatic = modifier;
                    break;
                case Kind.AccessorKeyword:
                    if ((flags & ModifierFlags.Accessor) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_already_seen, "accessor");
                    if ((flags & ModifierFlags.Readonly) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_be_used_with_1_modifier, "accessor", "readonly");
                    if ((flags & ModifierFlags.Ambient) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_be_used_with_1_modifier, "accessor", "declare");
                    if (node.Kind != Kind.PropertyDeclaration)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_accessor_modifier_can_only_appear_on_a_property_declaration);
                    flags |= ModifierFlags.Accessor;
                    break;
                case Kind.ReadonlyKeyword:
                    if ((flags & ModifierFlags.Readonly) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_already_seen, "readonly");
                    if (node.Kind is not (Kind.PropertyDeclaration or Kind.PropertySignature or Kind.IndexSignature or Kind.Parameter))
                    {
                        // If node.kind === SyntaxKind.Parameter, checkParameter reports an error if it's not a parameter property.
                        return GrammarErrorOnNode(modifier, Diagnostic.X_readonly_modifier_can_only_appear_on_a_property_declaration_or_index_signature);
                    }
                    if ((flags & ModifierFlags.Accessor) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_be_used_with_1_modifier, "readonly", "accessor");
                    flags |= ModifierFlags.Readonly;
                    break;
                case Kind.ExportKeyword:
                    if ((flags & ModifierFlags.Export) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_already_seen, "export");
                    if ((flags & ModifierFlags.Ambient) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_must_precede_1_modifier, "export", "declare");
                    if ((flags & ModifierFlags.Abstract) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_must_precede_1_modifier, "export", "abstract");
                    if ((flags & ModifierFlags.Async) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_must_precede_1_modifier, "export", "async");
                    if (IsClassLike(node.Parent!))
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_appear_on_class_elements_of_this_kind, "export");
                    if (node.Kind == Kind.Parameter)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_appear_on_a_parameter, "export");
                    flags |= ModifierFlags.Export;
                    break;
                case Kind.DefaultKeyword:
                {
                    var container = node.Parent!.Kind == Kind.SourceFile ? node.Parent : node.Parent.Parent!;
                    if (container.Kind == Kind.ModuleDeclaration && !IsAmbientModule(container))
                        return GrammarErrorOnNode(modifier, Diagnostic.A_default_export_can_only_be_used_in_an_ECMAScript_style_module);
                    if ((flags & ModifierFlags.Export) == 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_must_precede_1_modifier, "export", "default");
                    if (sawExportBeforeDecorators)
                        return GrammarErrorOnNode(firstDecorator!, Diagnostic.InvalidDecoratorTarget);
                    flags |= ModifierFlags.Default;
                    break;
                }
                case Kind.DeclareKeyword:
                    if ((flags & ModifierFlags.Ambient) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_already_seen, "declare");
                    if ((flags & ModifierFlags.Abstract) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_must_precede_1_modifier, "declare", "abstract");
                    if ((flags & ModifierFlags.Async) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_be_used_in_an_ambient_context, "async");
                    if ((flags & ModifierFlags.Override) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_be_used_in_an_ambient_context, "override");
                    if (IsClassLike(node.Parent!) && node.Kind != Kind.PropertyDeclaration)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_appear_on_class_elements_of_this_kind, "declare");
                    if (node.Kind == Kind.Parameter)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_appear_on_a_parameter, "declare");
                    if ((node.Parent!.Flags & NodeFlags.Ambient) != 0 && node.Parent.Kind == Kind.ModuleBlock)
                        return GrammarErrorOnNode(modifier, Diagnostic.A_declare_modifier_cannot_be_used_in_an_already_ambient_context);
                    if (IsPrivateIdentifierClassElementDeclaration(node))
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_be_used_with_a_private_identifier, "declare");
                    if ((flags & ModifierFlags.Accessor) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_be_used_with_1_modifier, "declare", "accessor");
                    flags |= ModifierFlags.Ambient;
                    lastDeclare = modifier;
                    break;
                case Kind.AbstractKeyword:
                    if ((flags & ModifierFlags.Abstract) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_already_seen, "abstract");
                    if (node.Kind is not (Kind.ClassDeclaration or Kind.ConstructorType))
                    {
                        if (node.Kind is not (Kind.MethodDeclaration or Kind.PropertyDeclaration or Kind.GetAccessor or Kind.SetAccessor))
                            return GrammarErrorOnNode(modifier, Diagnostic.X_abstract_modifier_can_only_appear_on_a_class_method_or_property_declaration);
                        if (!(node.Parent!.Kind == Kind.ClassDeclaration && HasSyntacticModifier(node.Parent, ModifierFlags.Abstract)))
                        {
                            var message = node.Kind == Kind.PropertyDeclaration
                                ? Diagnostic.Abstract_properties_can_only_appear_within_an_abstract_class
                                : Diagnostic.Abstract_methods_can_only_appear_within_an_abstract_class;
                            return GrammarErrorOnNode(modifier, message);
                        }
                        if ((flags & ModifierFlags.Static) != 0)
                            return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_be_used_with_1_modifier, "static", "abstract");
                        if ((flags & ModifierFlags.Private) != 0)
                            return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_be_used_with_1_modifier, "private", "abstract");
                        if ((flags & ModifierFlags.Async) != 0 && lastAsync is not null)
                            return GrammarErrorOnNode(lastAsync, Diagnostic.X_0_modifier_cannot_be_used_with_1_modifier, "async", "abstract");
                        if ((flags & ModifierFlags.Override) != 0)
                            return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_must_precede_1_modifier, "abstract", "override");
                        if ((flags & ModifierFlags.Accessor) != 0)
                            return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_must_precede_1_modifier, "abstract", "accessor");
                    }
                    if (node.Name() is { Kind: Kind.PrivateIdentifier })
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_be_used_with_a_private_identifier, "abstract");
                    flags |= ModifierFlags.Abstract;
                    break;
                case Kind.AsyncKeyword:
                    if ((flags & ModifierFlags.Async) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_already_seen, "async");
                    if ((flags & ModifierFlags.Ambient) != 0 || (node.Parent!.Flags & NodeFlags.Ambient) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_be_used_in_an_ambient_context, "async");
                    if (node.Kind == Kind.Parameter)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_appear_on_a_parameter, "async");
                    if ((flags & ModifierFlags.Abstract) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_cannot_be_used_with_1_modifier, "async", "abstract");
                    flags |= ModifierFlags.Async;
                    lastAsync = modifier;
                    break;
                case Kind.InKeyword or Kind.OutKeyword:
                {
                    var inOutFlag = modifier.Kind == Kind.InKeyword ? ModifierFlags.In : ModifierFlags.Out;
                    var inOutText = modifier.Kind == Kind.InKeyword ? "in" : "out";
                    var parent = node.Parent;
                    if (node.Kind != Kind.TypeParameter || parent is not null && !(IsInterfaceDeclaration(parent) || IsClassLike(parent) || IsTypeAliasDeclaration(parent)))
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_can_only_appear_on_a_type_parameter_of_a_class_interface_or_type_alias, inOutText);
                    if ((flags & inOutFlag) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_already_seen, inOutText);
                    if ((inOutFlag & ModifierFlags.In) != 0 && (flags & ModifierFlags.Out) != 0)
                        return GrammarErrorOnNode(modifier, Diagnostic.X_0_modifier_must_precede_1_modifier, "in", "out");
                    flags |= inOutFlag;
                    break;
                }
            }
        }
        if (node.Kind == Kind.Constructor)
        {
            if ((flags & ModifierFlags.Static) != 0)
                return GrammarErrorOnNode(lastStatic!, Diagnostic.X_0_modifier_cannot_appear_on_a_constructor_declaration, "static");
            if ((flags & ModifierFlags.Override) != 0)
                return GrammarErrorOnNode(lastOverride!, Diagnostic.X_0_modifier_cannot_appear_on_a_constructor_declaration, "override");
            if ((flags & ModifierFlags.Async) != 0)
                return GrammarErrorOnNode(lastAsync!, Diagnostic.X_0_modifier_cannot_appear_on_a_constructor_declaration, "async");
            return false;
        }
        if (node.Kind is Kind.ImportDeclaration or Kind.ImportEqualsDeclaration && (flags & ModifierFlags.Ambient) != 0)
            return GrammarErrorOnNode(lastDeclare!, Diagnostic.A_0_modifier_cannot_be_used_with_an_import_declaration, "declare");
        if (node.Kind == Kind.Parameter && (flags & ModifierFlags.ParameterPropertyModifier) != 0 && IsBindingPattern(node.Name()))
            return GrammarErrorOnNode(node, Diagnostic.A_parameter_property_may_not_be_declared_using_a_binding_pattern);
        if (node.Kind == Kind.Parameter && (flags & ModifierFlags.ParameterPropertyModifier) != 0 && node.DotDotDotTokenSlot is not null)
            return GrammarErrorOnNode(node, Diagnostic.A_parameter_property_cannot_be_declared_using_a_rest_parameter);
        if ((flags & ModifierFlags.Async) != 0)
            return CheckGrammarAsyncModifier(node, lastAsync!);
        return false;
    }

    private bool ReportObviousModifierErrors(Node node)
    {
        var modifier = FindFirstIllegalModifier(node);
        if (modifier is null)
            return false;
        return GrammarErrorOnFirstToken(modifier, Diagnostic.Modifiers_cannot_appear_here);
    }

    private static Node? FindFirstModifierExcept(Node node, Kind allowedModifier)
    {
        var modifier = WrittenModifiers(node).Find(IsModifierNode);
        return modifier is not null && modifier.Kind != allowedModifier ? modifier : null;
    }

    private static Node? FindFirstIllegalModifier(Node node)
    {
        switch (node.Kind)
        {
            case Kind.GetAccessor or Kind.SetAccessor or Kind.Constructor or Kind.PropertyDeclaration or Kind.PropertySignature or
                Kind.MethodDeclaration or Kind.MethodSignature or Kind.IndexSignature or Kind.ModuleDeclaration or Kind.ImportDeclaration or
                Kind.ImportEqualsDeclaration or Kind.ExportDeclaration or Kind.ExportAssignment or Kind.FunctionExpression or
                Kind.ArrowFunction or Kind.Parameter or Kind.TypeParameter or Kind.JSTypeAliasDeclaration:
                return null;
            case Kind.ClassStaticBlockDeclaration or Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment or
                Kind.NamespaceExportDeclaration or Kind.MissingDeclaration:
                return WrittenModifiers(node).FirstOrDefault(IsModifierNode);
        }
        if (node.Parent!.Kind is Kind.ModuleBlock or Kind.SourceFile)
            return null;
        return node.Kind switch
        {
            Kind.FunctionDeclaration => FindFirstModifierExcept(node, Kind.AsyncKeyword),
            Kind.ClassDeclaration or Kind.ConstructorType => FindFirstModifierExcept(node, Kind.AbstractKeyword),
            Kind.ClassExpression or Kind.InterfaceDeclaration or Kind.TypeAliasDeclaration => WrittenModifiers(node).FirstOrDefault(IsModifierNode),
            Kind.VariableStatement => (node.DeclarationListSlot!.Flags & NodeFlags.Using) != 0
                ? FindFirstModifierExcept(node, Kind.AwaitKeyword)
                : WrittenModifiers(node).FirstOrDefault(IsModifierNode),
            Kind.EnumDeclaration => FindFirstModifierExcept(node, Kind.ConstKeyword),
            _ => null,
        };
    }

    private bool CheckGrammarAsyncModifier(Node node, Node asyncModifier)
    {
        switch (node.Kind)
        {
            case Kind.MethodDeclaration or Kind.FunctionDeclaration or Kind.FunctionExpression or Kind.ArrowFunction:
                return false;
        }
        return GrammarErrorOnNode(asyncModifier, Diagnostic.X_0_modifier_cannot_be_used_here, "async");
    }

    // ---- parameters, signatures and heritage ---------------------------------------------------------

    private bool CheckGrammarTypeParameterList(Node node) =>
        node.TypeParametersList is TypeParameterList { Count: 0 } list &&
        GrammarErrorAtPos(node, list.Start, list.End - list.Start, Diagnostic.Type_parameter_list_cannot_be_empty);

    // grammarchecks.go: checkGrammarForDisallowedTrailingComma. The AST
    // adapter stores the element span but omits the separator. Check the
    // next two tokens so an ordinary separator can never be mistaken for
    // a trailing comma, even when there are comments between the tokens.
    private void CheckTrailingComma(Node last, char close, Diagnostic diagnostic)
    {
        var text = GetSourceFileOfNode(last).SourceText;
        var comma = ErrorRanges.SkipTrivia(text, last.End);
        if (comma >= text.Length || text[comma] != ',')
            return;
        var next = ErrorRanges.SkipTrivia(text, comma + 1);
        if (next < text.Length && text[next] == close)
            GrammarErrorAtPos(last, comma, 1, diagnostic);
    }

    private bool CheckGrammarParameterList(IReadOnlyList<Node> parameters)
    {
        var seenOptionalParameter = false;
        var parameterCount = parameters.Count;
        for (var i = 0; i < parameterCount; i++)
        {
            var parameter = parameters[i];
            if (parameter.DotDotDotTokenSlot is { } dotDotDot)
            {
                if (i != parameterCount - 1)
                    return GrammarErrorOnNode(dotDotDot, Diagnostic.A_rest_parameter_must_be_last_in_a_parameter_list);
                if ((parameter.Flags & NodeFlags.Ambient) == 0)
                    CheckTrailingComma(parameter, ')', Diagnostic.RestTrailingComma);
                if (parameter.QuestionTokenSlot is { } question)
                    return GrammarErrorOnNode(question, Diagnostic.A_rest_parameter_cannot_be_optional);
                if (parameter.Initializer() is not null)
                    return GrammarErrorOnNode(parameter.Name()!, Diagnostic.A_rest_parameter_cannot_have_an_initializer);
            }
            else if (IsOptionalDeclaration(parameter))
            {
                seenOptionalParameter = true;
                if (parameter.QuestionTokenSlot is not null && parameter.Initializer() is not null)
                    return GrammarErrorOnNode(parameter.Name()!, Diagnostic.Parameter_cannot_have_question_mark_and_initializer);
            }
            else if (seenOptionalParameter && parameter.Initializer() is null)
            {
                return GrammarErrorOnNode(parameter.Name()!, Diagnostic.A_required_parameter_cannot_follow_an_optional_parameter);
            }
        }
        return false;
    }

    // binder.FindUseStrictPrologue. Only an exact, unescaped literal in the
    // initial sequence of string statements is a strict-mode directive.
    private static Node? FindUseStrictPrologue(Node body)
    {
        foreach (var statement in body.Statements())
        {
            if (statement.Kind != Kind.ExpressionStatement || statement.Expression() is not { Kind: Kind.StringLiteral } literal)
                break;
            if (GetTextOfNode(literal) is "'use strict'" or "\"use strict\"")
                return statement;
        }
        return null;
    }

    private bool CheckGrammarForUseStrictSimpleParameterList(Node node)
    {
        if (compilerOptions.GetEmitScriptTarget() < ScriptTarget.ES2016 || node.Body() is not { Kind: Kind.Block } body ||
            FindUseStrictPrologue(body) is not { } directive)
            return false;

        // Object literal methods can be checked twice. Attach related locations
        // before adding each diagnostic so the collection sees identical entries.
        CheckerDiagnostic? error = null;
        foreach (var parameter in node.Parameters())
        {
            if (parameter.Initializer() is null && !IsBindingPattern(parameter.Name()) && !IsRestParameter(parameter))
                continue;
            AddDiagnostic(CreateDiagnosticForNode(parameter, Diagnostic.This_parameter_is_not_allowed_with_use_strict_directive)
                .AddRelatedInfo(CreateDiagnosticForNode(directive, Diagnostic.X_use_strict_directive_used_here)));
            var message = error is null ? Diagnostic.Non_simple_parameter_declared_here : Diagnostic.X_and_here;
            error ??= CreateDiagnosticForNode(directive, Diagnostic.X_use_strict_directive_cannot_be_used_with_non_simple_parameter_list);
            error.AddRelatedInfo(CreateDiagnosticForNode(parameter, message));
        }
        if (error is null)
            return false;
        AddDiagnostic(error);
        return true;
    }

    private bool CheckGrammarFunctionLikeDeclaration(Node node) =>
        // Prevent cascading error by short-circuit
        CheckGrammarModifiers(node) || CheckGrammarTypeParameterList(node) ||
        CheckGrammarParameterList(node.Parameters()) || CheckGrammarArrowFunction(node) ||
        IsFunctionLikeDeclaration(node) && CheckGrammarForUseStrictSimpleParameterList(node);

    private bool CheckGrammarClassLikeDeclaration(Node node) =>
        CheckGrammarClassDeclarationHeritageClauses(node) || CheckGrammarTypeParameterList(node);

    private static bool HasMtsOrCtsExtension(SourceFile file) =>
        file.FileName.Length > 4 && (file.FileName.EndsWith(".mts", StringComparison.Ordinal) ||
            file.FileName.EndsWith(".cts", StringComparison.Ordinal));

    private bool CheckGrammarArrowFunction(Node node)
    {
        if (node.Kind != Kind.ArrowFunction)
            return false;
        var file = GetSourceFileOfNode(node);
        var text = file.SourceText;
        if (node.TypeParameters() is [{ ConstraintSlot: null } parameter] && HasMtsOrCtsExtension(file))
        {
            // The adapter preserves each type parameter's span but omits the list punctuation.
            var following = ErrorRanges.SkipTrivia(text, parameter.End);
            if (following >= text.Length || text[following] != ',')
                GrammarErrorOnNode(parameter, Diagnostic.ReservedGenericArrow);
        }
        // The `=>` token: the adapter keeps no token node, so the tokens between the parameters (or
        // the return type) and the body are scanned; the token's full start is the end of the
        // token before it.
        var body = node.Body()!;
        var parameters = node.Parameters();
        var pos = node.Type()?.End ?? (parameters.Count > 0 ? parameters[^1].End : node.Pos);
        var previousEnd = pos;
        while (pos < body.Pos)
        {
            var tokenStart = ErrorRanges.SkipTrivia(text, pos);
            if (tokenStart >= text.Length)
                return false;
            var tokenEnd = ErrorRanges.ScanTokenEnd(text, tokenStart);
            if (tokenEnd - tokenStart == 2 && text[tokenStart] == '=' && text[tokenStart + 1] == '>')
            {
                for (var p = previousEnd; p < tokenStart; p++)
                {
                    if (text[p] is '\n' or '\r' or '\u2028' or '\u2029')
                        return GrammarErrorAtPos(node, tokenStart, 2, Diagnostic.Line_terminator_not_permitted_before_arrow);
                }
                return false;
            }
            if (tokenEnd <= tokenStart)
                return false;
            previousEnd = tokenEnd;
            pos = tokenEnd;
        }
        return false;
    }

    private bool CheckGrammarIndexSignatureParameters(Node node)
    {
        var paramNodes = node.Parameters();
        if (paramNodes.Count == 0)
            return GrammarErrorOnNode(node, Diagnostic.An_index_signature_must_have_exactly_one_parameter);
        var parameter = paramNodes[0];
        if (paramNodes.Count != 1)
            return GrammarErrorOnNode(parameter.Name()!, Diagnostic.An_index_signature_must_have_exactly_one_parameter);
        CheckTrailingComma(parameter, ']', Diagnostic.IndexSignatureTrailingComma);
        if (parameter.DotDotDotTokenSlot is { } dotDotDot)
            return GrammarErrorOnNode(dotDotDot, Diagnostic.An_index_signature_cannot_have_a_rest_parameter);
        if (WrittenModifiers(parameter).Count != 0)
            return GrammarErrorOnNode(parameter.Name()!, Diagnostic.An_index_signature_parameter_cannot_have_an_accessibility_modifier);
        if (parameter.QuestionTokenSlot is { } question)
            return GrammarErrorOnNode(question, Diagnostic.An_index_signature_parameter_cannot_have_a_question_mark);
        if (parameter.Initializer() is not null)
            return GrammarErrorOnNode(parameter.Name()!, Diagnostic.An_index_signature_parameter_cannot_have_an_initializer);
        var typeNode = parameter.Type();
        if (typeNode is null)
            return GrammarErrorOnNode(parameter.Name()!, Diagnostic.An_index_signature_parameter_must_have_a_type_annotation);
        var t = GetTypeFromTypeNode(typeNode);
        if (SomeType(t, static u => (u.Flags & TypeFlags.StringOrNumberLiteralOrUnique) != 0) || IsGenericType(t))
            return GrammarErrorOnNode(parameter.Name()!, Diagnostic.An_index_signature_parameter_type_cannot_be_a_literal_type_or_generic_type_Consider_using_a_mapped_object_type_instead);
        if (!EveryType(t, IsValidIndexKeyType))
            return GrammarErrorOnNode(parameter.Name()!, Diagnostic.An_index_signature_parameter_type_must_be_string_number_symbol_or_a_template_literal_type);
        return false;
    }

    private bool CheckGrammarIndexSignature(Node node) =>
        // Prevent cascading error by short-circuit
        CheckGrammarModifiers(node) || CheckGrammarIndexSignatureParameters(node);

    private bool CheckGrammarTypeArguments(Node node, List<Node>? typeArguments)
    {
        if (typeArguments is not TypeArgumentList list)
            return false;
        if (list.TrailingComma is { } comma)
            return GrammarErrorAtPos(node, comma, 1, Diagnostic.Trailing_comma_not_allowed);
        return list.Count == 0 && GrammarErrorAtPos(node, list.Start, list.End - list.Start, Diagnostic.Type_argument_list_cannot_be_empty);
    }

    private bool CheckGrammarHeritageClause(Node node)
    {
        if (node.TypesList is [.., var last] && node.End > last.End)
            return GrammarErrorAtPos(node, node.End - 1, 1, Diagnostic.Trailing_comma_not_allowed);
        if (node.TypesList is { Count: 0 })
            return GrammarErrorAtPos(node, node.End, 0, Diagnostic.X_0_list_cannot_be_empty,
                node.OperatorKind == Kind.ExtendsKeyword ? "extends" : "implements");
        foreach (var type in node.TypesList ?? [])
        {
            if (CheckGrammarExpressionWithTypeArguments(type))
                return true;
        }
        return false;
    }

    private bool CheckGrammarExpressionWithTypeArguments(Node node)
    {
        if (node.Kind == Kind.ExpressionWithTypeArguments && node.Expression()!.Kind == Kind.ImportKeyword && node.TypeArgumentsList is not null)
            return GrammarErrorOnNode(node, Diagnostic.This_use_of_import_is_invalid_import_calls_can_be_written_but_they_must_have_parentheses_and_cannot_have_type_arguments);
        return CheckGrammarTypeArguments(node, node.TypeArgumentsList);
    }

    private bool CheckGrammarClassDeclarationHeritageClauses(Node node)
    {
        var seenExtendsClause = false;
        var seenImplementsClause = false;
        if (!CheckGrammarModifiers(node) && node.HeritageClausesList is { } heritageClauses)
        {
            foreach (var heritageClause in heritageClauses)
            {
                if (heritageClause.OperatorKind == Kind.ExtendsKeyword)
                {
                    if (seenExtendsClause)
                        return GrammarErrorOnFirstToken(heritageClause, Diagnostic.X_extends_clause_already_seen);
                    if (seenImplementsClause)
                        return GrammarErrorOnFirstToken(heritageClause, Diagnostic.X_extends_clause_must_precede_implements_clause);
                    var typeNodes = heritageClause.TypesList ?? [];
                    if (typeNodes.Count > 1)
                        return GrammarErrorOnFirstToken(typeNodes[1], Diagnostic.Classes_can_only_extend_a_single_class);
                    seenExtendsClause = true;
                }
                else
                {
                    if (seenImplementsClause)
                        return GrammarErrorOnFirstToken(heritageClause, Diagnostic.X_implements_clause_already_seen);
                    seenImplementsClause = true;
                }
                // Grammar checking heritageClause inside class declaration
                CheckGrammarHeritageClause(heritageClause);
            }
        }
        return false;
    }

    private bool CheckGrammarInterfaceDeclaration(Node node)
    {
        if (node.HeritageClausesList is { } heritageClauses)
        {
            var seenExtendsClause = false;
            foreach (var heritageClause in heritageClauses)
            {
                if (heritageClause.OperatorKind == Kind.ExtendsKeyword)
                {
                    if (seenExtendsClause)
                        return GrammarErrorOnFirstToken(heritageClause, Diagnostic.X_extends_clause_already_seen);
                    seenExtendsClause = true;
                }
                else
                {
                    return GrammarErrorOnFirstToken(heritageClause, Diagnostic.Interface_declaration_cannot_have_implements_clause);
                }
                // Grammar checking heritageClause inside class declaration
                CheckGrammarHeritageClause(heritageClause);
            }
        }
        return false;
    }

    private bool CheckGrammarComputedPropertyName(Node node)
    {
        // If node is not a computedPropertyName, just skip the grammar checking
        if (node.Kind != Kind.ComputedPropertyName)
            return false;
        var expression = node.Expression()!;
        if (expression.Kind == Kind.BinaryExpression && expression.OperatorTokenSlot!.Kind == Kind.CommaToken)
            return GrammarErrorOnNode(expression, Diagnostic.A_comma_expression_is_not_allowed_in_a_computed_property_name);
        return false;
    }

    [Flags]
    private enum DeclarationMeaning
    {
        None = 0,
        GetAccessor = 1 << 0,
        SetAccessor = 1 << 1,
        PropertyAssignment = 1 << 2,
        Method = 1 << 3,
        PrivateStatic = 1 << 4,
        GetOrSetAccessor = GetAccessor | SetAccessor,
        PropertyAssignmentOrMethod = PropertyAssignment | Method,
    }

    internal bool CheckGrammarObjectLiteralExpression(Node node, bool inDestructuring)
    {
        var seen = new Dictionary<string, DeclarationMeaning>(StringComparer.Ordinal);
        foreach (var prop in node.PropertiesList ?? [])
        {
            if (prop.Kind == Kind.SpreadAssignment)
            {
                if (inDestructuring)
                {
                    // a rest property cannot be destructured any further
                    var expression = SkipParentheses(prop.Expression()!);
                    if (expression.Kind is Kind.ArrayLiteralExpression or Kind.ObjectLiteralExpression)
                        return GrammarErrorOnNode(prop.Expression()!, Diagnostic.A_rest_element_cannot_contain_a_binding_pattern);
                }
                continue;
            }
            var name = prop.Name()!;
            if (name.Kind == Kind.ComputedPropertyName)
            {
                // If the name is not a ComputedPropertyName, the grammar checking will skip it
                CheckGrammarComputedPropertyName(name);
            }
            if (prop.Kind == Kind.ShorthandPropertyAssignment && !inDestructuring && prop.ObjectAssignmentInitializerSlot is { } initializer)
            {
                // having objectAssignmentInitializer is only valid in an ObjectAssignmentPattern.
                // Outside of destructuring, it is a syntax error.

                // Try to grab the last node prior to the initializer,
                // then error on the first token following (which should be the `=` token).
                Node? lastNodeBeforeInitializer = null;
                foreach (var child in prop.Children)
                {
                    if (child == initializer)
                        break;
                    lastNodeBeforeInitializer = child;
                }
                GrammarErrorOnFirstToken(lastNodeBeforeInitializer!, Diagnostic.Did_you_mean_to_use_a_Colon_An_can_only_follow_a_property_name_when_the_containing_object_literal_is_part_of_a_destructuring_pattern);
            }
            if (name.Kind == Kind.PrivateIdentifier)
                GrammarErrorOnNode(name, Diagnostic.Private_identifiers_are_not_allowed_outside_class_bodies);
            // Modifiers are never allowed on properties except for 'async' on a method declaration
            var modifiers = WrittenModifiers(prop);
            if (modifiers.Count != 0)
            {
                foreach (var mod in modifiers)
                {
                    if (IsModifierNode(mod) && (mod.Kind != Kind.AsyncKeyword || prop.Kind != Kind.MethodDeclaration))
                        GrammarErrorOnNode(mod, Diagnostic.X_0_modifier_cannot_be_used_here, GetTextOfNode(mod));
                }
            }
            // ECMA-262 11.1.5 Object Initializer
            // If previous is not undefined then throw a SyntaxError exception if any of the following conditions are true
            // a.This production is contained in strict code and IsDataDescriptor(previous) is true and
            // IsDataDescriptor(propId.descriptor) is true.
            //    b.IsDataDescriptor(previous) is true and IsAccessorDescriptor(propId.descriptor) is true.
            //    c.IsAccessorDescriptor(previous) is true and IsDataDescriptor(propId.descriptor) is true.
            //    d.IsAccessorDescriptor(previous) is true and IsAccessorDescriptor(propId.descriptor) is true
            // and either both previous and propId.descriptor have[[Get]] fields or both previous and propId.descriptor have[[Set]] fields
            DeclarationMeaning currentKind;
            switch (prop.Kind)
            {
                case Kind.ShorthandPropertyAssignment:
                case Kind.PropertyAssignment:
                    // Grammar checking for computedPropertyName and shorthandPropertyAssignment
                    CheckGrammarForInvalidExclamationToken(prop.PostfixToken(), Diagnostic.A_definite_assignment_assertion_is_not_permitted_in_this_context);
                    CheckGrammarForInvalidQuestionMark(prop.PostfixToken(), Diagnostic.An_object_member_cannot_be_declared_optional);
                    if (name.Kind == Kind.BigIntLiteral)
                        AddErrorOrSuggestion(true, CreateDiagnosticForNode(name, Diagnostic.A_bigint_literal_cannot_be_used_as_a_property_name));
                    currentKind = DeclarationMeaning.PropertyAssignment;
                    break;
                case Kind.MethodDeclaration:
                    currentKind = DeclarationMeaning.Method;
                    break;
                case Kind.GetAccessor:
                    currentKind = DeclarationMeaning.GetAccessor;
                    break;
                case Kind.SetAccessor:
                    currentKind = DeclarationMeaning.SetAccessor;
                    break;
                default:
                    throw new InvalidOperationException($"Unexpected node kind {prop.Kind}");
            }
            if (!inDestructuring)
            {
                if (!TryGetEffectivePropertyNameForPropertyNameNode(name, out var effectiveName))
                    continue;
                if (!seen.TryGetValue(effectiveName, out var existingKind) || existingKind == DeclarationMeaning.None)
                {
                    seen[effectiveName] = currentKind;
                }
                else if ((currentKind & DeclarationMeaning.Method) != 0 && (existingKind & DeclarationMeaning.Method) != 0)
                {
                    GrammarErrorOnNode(name, Diagnostic.Duplicate_identifier_0, GetTextOfNode(name));
                }
                else if ((currentKind & DeclarationMeaning.PropertyAssignment) != 0 && (existingKind & DeclarationMeaning.PropertyAssignment) != 0)
                {
                    GrammarErrorOnNode(name, Diagnostic.An_object_literal_cannot_have_multiple_properties_with_the_same_name, GetTextOfNode(name));
                }
                else if ((currentKind & DeclarationMeaning.GetOrSetAccessor) != 0 && (existingKind & DeclarationMeaning.GetOrSetAccessor) != 0)
                {
                    if (existingKind != DeclarationMeaning.GetOrSetAccessor && currentKind != existingKind)
                        seen[effectiveName] = currentKind | existingKind;
                    else
                        return GrammarErrorOnNode(name, Diagnostic.An_object_literal_cannot_have_multiple_get_Slashset_accessors_with_the_same_name);
                }
                else
                {
                    return GrammarErrorOnNode(name, Diagnostic.An_object_literal_cannot_have_property_and_accessor_with_the_same_name);
                }
            }
        }
        return false;
    }

    private readonly Dictionary<Node, (string Name, bool HasName)> computedNameLinks = [];

    private bool TryGetEffectivePropertyNameForPropertyNameNode(Node node, out string name)
    {
        name = GetPropertyNameForPropertyNameNode(node);
        if (name != InternalSymbolName.Missing)
            return true;
        if (IsComputedPropertyName(node))
        {
            // This is cached so `getTypeOfExpression` isn't constantly reinvoked for every property name lookup
            if (computedNameLinks.TryGetValue(node, out var links))
            {
                name = links.Name;
                return links.HasName;
            }
            var exists = TryGetNameFromType(GetTypeOfExpression(node.Expression()!), out name);
            computedNameLinks[node] = (name, exists);
            return exists;
        }
        name = "";
        return false;
    }

    private bool CheckGrammarForGenerator(Node node)
    {
        if (node.AsteriskTokenSlot is { } asteriskToken)
        {
            if ((node.Flags & NodeFlags.Ambient) != 0)
                return GrammarErrorOnNode(asteriskToken, Diagnostic.Generators_are_not_allowed_in_an_ambient_context);
            if (node.Body() is null)
                return GrammarErrorOnNode(asteriskToken, Diagnostic.An_overload_signature_cannot_be_declared_as_a_generator);
        }
        return false;
    }

    private bool CheckGrammarForInvalidQuestionMark(Node? postfixToken, Diagnostic message) =>
        postfixToken is { Kind: Kind.QuestionToken } && GrammarErrorOnNode(postfixToken, message);

    private bool CheckGrammarForInvalidExclamationToken(Node? postfixToken, Diagnostic message) =>
        postfixToken is { Kind: Kind.ExclamationToken } && GrammarErrorOnNode(postfixToken, message);

    // ---- statements -------------------------------------------------------------------------------

    private bool CheckGrammarForInOrForOfStatement(Node forInOrOfStatement)
    {
        if (CheckGrammarStatementInAmbientContext(forInOrOfStatement))
            return true;
        if (CheckForAwaitContext(forInOrOfStatement))
            return true;
        var initializer = forInOrOfStatement.Initializer()!;
        if (forInOrOfStatement.Kind == Kind.ForOfStatement && !IsInAwaitContext(forInOrOfStatement) && IsIdentifier(initializer) && initializer.Text == "async")
        {
            GrammarErrorOnNode(initializer, Diagnostic.The_left_hand_side_of_a_for_of_statement_may_not_be_async);
            return false;
        }
        if (initializer.Kind == Kind.VariableDeclarationList)
        {
            if (!CheckGrammarVariableDeclarationList(initializer))
            {
                var declarations = initializer.DeclarationsList ?? [];
                // declarations.length can be zero if there is an error in variable declaration in for-of or for-in
                if (declarations.Count == 0)
                    return false;
                if (declarations.Count > 1)
                {
                    var diagnostic = forInOrOfStatement.Kind == Kind.ForInStatement
                        ? Diagnostic.Only_a_single_variable_declaration_is_allowed_in_a_for_in_statement
                        : Diagnostic.Only_a_single_variable_declaration_is_allowed_in_a_for_of_statement;
                    return GrammarErrorOnFirstToken(declarations[1], diagnostic);
                }
                var firstVariableDeclaration = declarations[0];
                if (firstVariableDeclaration.Initializer() is not null)
                {
                    var diagnostic = forInOrOfStatement.Kind == Kind.ForInStatement
                        ? Diagnostic.The_variable_declaration_of_a_for_in_statement_cannot_have_an_initializer
                        : Diagnostic.The_variable_declaration_of_a_for_of_statement_cannot_have_an_initializer;
                    return GrammarErrorOnNode(firstVariableDeclaration.Name()!, diagnostic);
                }
                if (firstVariableDeclaration.Type() is not null)
                {
                    var diagnostic = forInOrOfStatement.Kind == Kind.ForInStatement
                        ? Diagnostic.The_left_hand_side_of_a_for_in_statement_cannot_use_a_type_annotation
                        : Diagnostic.The_left_hand_side_of_a_for_of_statement_cannot_use_a_type_annotation;
                    return GrammarErrorOnNode(firstVariableDeclaration, diagnostic);
                }
            }
        }
        return false;
    }

    // For await…of, keep the upstream diagnostic and its related
    // location when called from either statement checking entry point.
    internal bool CheckForAwaitContext(Node statement)
    {
        if (GetForOfAwaitModifier(statement) is not { } modifier) return false;
        var container = GetContainingFunctionOrClassStaticBlock(statement);
        if (container is not null && IsClassStaticBlockDeclaration(container))
            return GrammarErrorOnNode(modifier, Diagnostic.X_for_await_loops_cannot_be_used_inside_a_class_static_block);
        if ((statement.Flags & NodeFlags.AwaitContext) != 0)
            return false;
        if (IsInTopLevelContext(statement))
        {
            CheckTopLevelAwait(modifier);
            // Continue checking the loop initializer even if its target is unsupported.
            return false;
        }
        var diagnostic = CreateDiagnosticForNode(modifier, Diagnostic.X_for_await_loops_are_only_allowed_within_async_functions_and_at_the_top_levels_of_modules);
        if (container is not null && container.Kind != Kind.Constructor)
            diagnostic.AddRelatedInfo(CreateDiagnosticForNode(container, Diagnostic.Did_you_mean_to_mark_this_function_as_async));
        AddDiagnostic(diagnostic);
        return true;
    }

    // This grammar check needs the enclosing function's async modifier.
    // A static block has parser await context but is not an async function.
    internal static bool IsInAwaitContext(Node node)
    {
        for (var n = node.Parent; n is not null; n = n.Parent)
        {
            if (IsFunctionLike(n))
                return HasSyntacticModifier(n, ModifierFlags.Async);
            if (IsClassStaticBlockDeclaration(n))
                return false;
        }
        return false;
    }

    private bool CheckGrammarBreakOrContinueStatement(Node node)
    {
        var targetLabel = node.LabelSlot;
        var current = node;
        while (current is not null)
        {
            if (IsFunctionLike(current) || IsClassStaticBlockDeclaration(current))
                return GrammarErrorOnNode(node, Diagnostic.Jump_target_cannot_cross_function_boundary);
            switch (current.Kind)
            {
                case Kind.LabeledStatement:
                    if (targetLabel is not null && current.LabelSlot!.Text == targetLabel.Text)
                    {
                        // found matching label - verify that label usage is correct
                        // continue can only target labels that are on iteration statements
                        var isMisplacedContinueLabel = node.Kind == Kind.ContinueStatement && !IsIterationStatement(current.StatementSlot!, true);
                        if (isMisplacedContinueLabel)
                            return GrammarErrorOnNode(node, Diagnostic.A_continue_statement_can_only_jump_to_a_label_of_an_enclosing_iteration_statement);
                        return false;
                    }
                    break;
                case Kind.SwitchStatement:
                    if (node.Kind == Kind.BreakStatement && targetLabel is null)
                    {
                        // unlabeled break within switch statement - ok
                        return false;
                    }
                    break;
                default:
                    if (IsIterationStatement(current, false) && targetLabel is null)
                    {
                        // unlabeled break or continue within iteration statement - ok
                        return false;
                    }
                    break;
            }
            current = current.Parent;
        }
        if (targetLabel is not null)
        {
            var message = node.Kind == Kind.BreakStatement
                ? Diagnostic.A_break_statement_can_only_jump_to_a_label_of_an_enclosing_statement
                : Diagnostic.A_continue_statement_can_only_jump_to_a_label_of_an_enclosing_iteration_statement;
            return GrammarErrorOnNode(node, message);
        }
        else
        {
            var message = node.Kind == Kind.BreakStatement
                ? Diagnostic.A_break_statement_can_only_be_used_within_an_enclosing_iteration_or_switch_statement
                : Diagnostic.A_continue_statement_can_only_be_used_within_an_enclosing_iteration_statement;
            return GrammarErrorOnNode(node, message);
        }
    }

    // ast.IsIterationStatement
    private static bool IsIterationStatement(Node node, bool lookInLabeledStatements)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return node.Kind switch
        {
            Kind.ForStatement or Kind.ForInStatement or Kind.ForOfStatement or Kind.DoStatement or Kind.WhileStatement => true,
            Kind.LabeledStatement => lookInLabeledStatements && IsIterationStatement(node.StatementSlot!, lookInLabeledStatements),
            _ => false,
        };
    }

    private bool CheckGrammarBindingElement(Node node)
    {
        if (node.DotDotDotTokenSlot is not null)
        {
            var elements = node.Parent!.ElementsList ?? [];
            if (node != elements.LastOrDefault())
                return GrammarErrorOnNode(node, Diagnostic.A_rest_element_must_be_last_in_a_destructuring_pattern);
            CheckTrailingComma(node, node.Parent.Kind == Kind.ArrayBindingPattern ? ']' : '}', Diagnostic.RestTrailingComma);
            if (node.PropertyName() is not null)
                return GrammarErrorOnNode(node.Name()!, Diagnostic.A_rest_element_cannot_have_a_property_name);
        }
        if (node.DotDotDotTokenSlot is not null && node.Initializer() is { } initializer)
        {
            // Error on equals token which immediately precedes the initializer
            return GrammarErrorAtPos(node, initializer.Pos - 1, 1, Diagnostic.A_rest_element_cannot_have_an_initializer);
        }
        return false;
    }

    private bool CheckGrammarVariableDeclaration(Node node)
    {
        var nodeFlags = GetCombinedNodeFlags(node);
        var blockScopeKind = nodeFlags & NodeFlags.BlockScoped;
        var resource = (blockScopeKind & NodeFlags.Using) != 0;
        var keyword = blockScopeKind == NodeFlags.AwaitUsing ? "await using" : "using";
        if (resource && IsBindingPattern(node.Name()))
            return GrammarErrorOnNode(node, Diagnostic.BindingPatternInUsingDeclaration, keyword);
        if (node.Parent!.Parent!.Kind is not (Kind.ForInStatement or Kind.ForOfStatement))
        {
            if ((nodeFlags & NodeFlags.Ambient) != 0)
            {
                CheckAmbientInitializer(node);
            }
            else if (node.Initializer() is null)
            {
                if (IsBindingPattern(node.Name()) && !IsBindingPattern(node.Parent))
                    return GrammarErrorOnNode(node, Diagnostic.A_destructuring_declaration_must_have_an_initializer);
                if (blockScopeKind == NodeFlags.Const || resource)
                    return GrammarErrorOnNode(node, Diagnostic.X_0_declarations_must_be_initialized, resource ? keyword : "const");
            }
        }
        if (node.PostfixToken() is { Kind: Kind.ExclamationToken } exclamationToken &&
            (node.Parent.Parent.Kind != Kind.VariableStatement || node.Type() is null || node.Initializer() is not null || (nodeFlags & NodeFlags.Ambient) != 0))
        {
            Diagnostic message;
            if (node.Initializer() is not null)
                message = Diagnostic.Declarations_with_initializers_cannot_also_have_definite_assignment_assertions;
            else if (node.Type() is null)
                message = Diagnostic.Declarations_with_definite_assignment_assertions_must_also_have_type_annotations;
            else
                message = Diagnostic.A_definite_assignment_assertion_is_not_permitted_in_this_context;
            return GrammarErrorOnNode(exclamationToken, message);
        }
        CheckEsModuleMarker(node);
        // 1. LexicalDeclaration : LetOrConst BindingList ;
        // It is a Syntax Error if the BoundNames of BindingList contains "let".
        // 2. ForDeclaration: ForDeclaration : LetOrConst ForBinding
        // It is a Syntax Error if the BoundNames of ForDeclaration contains "let".
        return blockScopeKind != 0 && CheckGrammarNameInLetOrConstDeclarations(node.Name()!);
    }

    private bool CheckGrammarNameInLetOrConstDeclarations(Node name)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (name.Kind == Kind.Identifier)
        {
            if (name.Text == "let")
                return GrammarErrorOnNode(name, Diagnostic.X_let_is_not_allowed_to_be_used_as_a_name_in_let_or_const_declarations);
        }
        else
        {
            foreach (var element in name.ElementsList ?? [])
            {
                if (element.Name() is { } elementName)
                    CheckGrammarNameInLetOrConstDeclarations(elementName);
            }
        }
        return false;
    }

    // Upstream represents the missing list in `for (let of xs)` by a
    // zero-length range immediately after the declaration keyword.
    private bool CheckGrammarVariableDeclarationList(Node declarationList)
    {
        if (declarationList.DeclarationsList is [.., var last] && declarationList.End > last.End)
            return GrammarErrorAtPos(declarationList, declarationList.End - 1, 1, Diagnostic.Trailing_comma_not_allowed);
        if (declarationList.DeclarationsList is { Count: 0 })
            return GrammarErrorAtPos(declarationList, declarationList.End, 0, Diagnostic.Variable_declaration_list_cannot_be_empty);
        return (declarationList.Flags & NodeFlags.Using) != 0 && CheckGrammarUsingList(declarationList);
    }

    private bool CheckGrammarForDisallowedBlockScopedVariableStatement(Node node)
    {
        if (!ContainerAllowsBlockScopedVariable(node.Parent!))
        {
            var blockScopeKind = GetCombinedNodeFlags(node.DeclarationListSlot!) & NodeFlags.BlockScoped;
            if (blockScopeKind != 0)
            {
                var keyword = blockScopeKind switch
                {
                    NodeFlags.Let => "let",
                    NodeFlags.Const => "const",
                    NodeFlags.Using => "using",
                    _ => "await using",
                };
                Error(node, Diagnostic.X_0_declarations_can_only_be_declared_inside_a_block, keyword);
            }
        }
        return false;
    }

    private static bool ContainerAllowsBlockScopedVariable(Node parent)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return parent.Kind switch
        {
            Kind.IfStatement or Kind.DoStatement or Kind.WhileStatement or Kind.WithStatement or Kind.ForStatement or Kind.ForInStatement or Kind.ForOfStatement => false,
            Kind.LabeledStatement => ContainerAllowsBlockScopedVariable(parent.Parent!),
            _ => true,
        };
    }

    private bool CheckGrammarConstructorTypeParameters(Node node)
    {
        var typeParameters = node.TypeParameters();
        if (typeParameters.Count != 0)
        {
            var file = GetSourceFileOfNode(node);
            // TS1092 points to the parameters themselves, excluding the brackets.
            var pos = ErrorRanges.SkipTrivia(file.SourceText, typeParameters[0].Pos);
            var end = typeParameters[^1].End;
            return GrammarErrorAtPos(node, pos, end - pos, Diagnostic.Type_parameters_cannot_appear_on_a_constructor_declaration);
        }
        return false;
    }

    private bool CheckGrammarConstructorTypeAnnotation(Node node)
    {
        if (node.Type() is { } t)
            return GrammarErrorOnNode(t, Diagnostic.Type_annotation_cannot_appear_on_a_constructor_declaration);
        return false;
    }

    private bool CheckGrammarAccessor(Node accessor)
    {
        var body = accessor.Body();
        if ((accessor.Flags & NodeFlags.Ambient) == 0 && accessor.Parent!.Kind is not (Kind.TypeLiteral or Kind.InterfaceDeclaration))
        {
            if (body is null && !HasSyntacticModifier(accessor, ModifierFlags.Abstract))
                return GrammarErrorAtPos(accessor, accessor.End - 1, 1, Diagnostic.X_0_expected, "{");
        }
        if (body is not null)
        {
            if (HasSyntacticModifier(accessor, ModifierFlags.Abstract))
                return GrammarErrorOnNode(accessor, Diagnostic.An_abstract_accessor_cannot_have_an_implementation);
            if (accessor.Parent!.Kind is Kind.TypeLiteral or Kind.InterfaceDeclaration)
                return GrammarErrorOnNode(body, Diagnostic.An_implementation_cannot_be_declared_in_ambient_contexts);
        }
        if (accessor.TypeParametersList is not null)
            return GrammarErrorOnNode(accessor.Name()!, Diagnostic.An_accessor_cannot_have_type_parameters);
        if (!DoesAccessorHaveCorrectParameterCount(accessor))
            return GrammarErrorOnNode(accessor.Name()!, accessor.Kind == Kind.GetAccessor ? Diagnostic.A_get_accessor_cannot_have_parameters : Diagnostic.A_set_accessor_must_have_exactly_one_parameter);
        if (accessor.Kind == Kind.SetAccessor)
        {
            if (accessor.Type() is not null)
                return GrammarErrorOnNode(accessor.Name()!, Diagnostic.A_set_accessor_cannot_have_a_return_type_annotation);
            var parameter = accessor.Parameters().FirstOrDefault(static p => !IsThisParameter(p));
            if (parameter is null)
                return false;
            if (parameter.DotDotDotTokenSlot is { } dotDotDot)
                return GrammarErrorOnNode(dotDotDot, Diagnostic.A_set_accessor_cannot_have_rest_parameter);
            if (parameter.QuestionTokenSlot is { } question)
                return GrammarErrorOnNode(question, Diagnostic.A_set_accessor_cannot_have_an_optional_parameter);
            if (parameter.Initializer() is not null)
                return GrammarErrorOnNode(accessor.Name()!, Diagnostic.A_set_accessor_parameter_cannot_have_an_initializer);
        }
        return false;
    }

    // Does the accessor have the right number of parameters?
    //   A `get` accessor has no parameters or a single `this` parameter.
    //   A `set` accessor has one parameter or a `this` parameter and one more parameter.
    private static bool DoesAccessorHaveCorrectParameterCount(Node accessor)
    {
        var parameters = accessor.Parameters();
        var expected = accessor.Kind == Kind.GetAccessor ? 0 : 1;
        if (parameters.Count == expected + 1 && IsThisParameter(parameters[0]))
            return true;
        return parameters.Count == expected;
    }

    private bool CheckGrammarTypeOperatorNode(Node node)
    {
        if (node.OperatorKind == Kind.UniqueKeyword)
        {
            var innerType = node.Type()!;
            if (innerType.Kind != Kind.SymbolKeyword)
                return GrammarErrorOnNode(innerType, Diagnostic.X_0_expected, TokenToString(Kind.SymbolKeyword));
            var parent = WalkUpParenthesizedTypes(node.Parent!)!;
            switch (parent.Kind)
            {
                case Kind.VariableDeclaration:
                    if (parent.Name()!.Kind != Kind.Identifier)
                        return GrammarErrorOnNode(node, Diagnostic.X_unique_symbol_types_may_not_be_used_on_a_variable_declaration_with_a_binding_name);
                    if (!(parent.Parent?.Parent?.Kind == Kind.VariableStatement))
                        return GrammarErrorOnNode(node, Diagnostic.X_unique_symbol_types_are_only_allowed_on_variables_in_a_variable_statement);
                    if ((parent.Parent!.Flags & NodeFlags.Const) == 0)
                        return GrammarErrorOnNode(parent.Name()!, Diagnostic.A_variable_whose_type_is_a_unique_symbol_type_must_be_const);
                    break;
                case Kind.PropertyDeclaration:
                    if (!IsStatic(parent) || !HasSyntacticModifier(parent, ModifierFlags.Readonly))
                        return GrammarErrorOnNode(parent.Name()!, Diagnostic.A_property_of_a_class_whose_type_is_a_unique_symbol_type_must_be_both_static_and_readonly);
                    break;
                case Kind.PropertySignature:
                    if (!HasSyntacticModifier(parent, ModifierFlags.Readonly))
                        return GrammarErrorOnNode(parent.Name()!, Diagnostic.A_property_of_an_interface_or_type_literal_whose_type_is_a_unique_symbol_type_must_be_readonly);
                    break;
                default:
                    return GrammarErrorOnNode(node, Diagnostic.X_unique_symbol_types_are_not_allowed_here);
            }
        }
        else if (node.OperatorKind == Kind.ReadonlyKeyword)
        {
            var innerType = node.Type()!;
            if (innerType.Kind is not (Kind.ArrayType or Kind.TupleType))
                return GrammarErrorOnFirstToken(node, Diagnostic.X_readonly_type_modifier_is_only_permitted_on_array_and_tuple_literal_types, TokenToString(Kind.SymbolKeyword));
        }
        return false;
    }

    private bool CheckGrammarForInvalidDynamicName(Node node, Diagnostic message)
    {
        if (!IsNonBindableDynamicName(node))
            return false;
        var expression = node.Kind == Kind.ElementAccessExpression ? SkipParentheses(node.ArgumentExpression()!) : node.Expression()!;
        if (!IsEntityNameExpression(expression))
            return GrammarErrorOnNode(node, message);
        return false;
    }

    private bool CheckGrammarMethod(Node node)
    {
        if (CheckGrammarFunctionLikeDeclaration(node))
            return true;
        if (node.Kind == Kind.MethodDeclaration)
        {
            if (node.Parent!.Kind == Kind.ObjectLiteralExpression)
            {
                // We only disallow modifier on a method declaration if it is a property of object-literal-expression
                var modifiers = WrittenModifiers(node);
                if (modifiers.Count != 0 && !(modifiers.Count == 1 && modifiers[0].Kind == Kind.AsyncKeyword))
                    return GrammarErrorOnFirstToken(node, Diagnostic.Modifiers_cannot_appear_here);
                if (CheckGrammarForInvalidQuestionMark(node.PostfixToken(), Diagnostic.An_object_member_cannot_be_declared_optional))
                    return true;
                if (CheckGrammarForInvalidExclamationToken(node.PostfixToken(), Diagnostic.A_definite_assignment_assertion_is_not_permitted_in_this_context))
                    return true;
                if (node.Body() is null)
                    return GrammarErrorAtPos(node, node.End - 1, 1, Diagnostic.X_0_expected, "{");
            }
            if (CheckGrammarForGenerator(node))
                return true;
        }
        if (IsClassLike(node.Parent!))
        {
            if (node.Kind == Kind.MethodDeclaration &&
                CheckGrammarForInvalidExclamationToken(node.PostfixToken(), Diagnostic.A_definite_assignment_assertion_is_not_permitted_in_this_context))
                return true;
            // Technically, computed properties in ambient contexts is disallowed
            // for property declarations and accessors too, not just methods.
            if ((node.Flags & NodeFlags.Ambient) != 0)
                return CheckGrammarForInvalidDynamicName(node.Name()!, Diagnostic.A_computed_property_name_in_an_ambient_context_must_refer_to_an_expression_whose_type_is_a_literal_type_or_a_unique_symbol_type);
            if (node.Kind == Kind.MethodDeclaration && node.Body() is null)
                return CheckGrammarForInvalidDynamicName(node.Name()!, Diagnostic.A_computed_property_name_in_a_method_overload_must_refer_to_an_expression_whose_type_is_a_literal_type_or_a_unique_symbol_type);
        }
        else if (node.Parent!.Kind == Kind.InterfaceDeclaration)
        {
            return CheckGrammarForInvalidDynamicName(node.Name()!, Diagnostic.A_computed_property_name_in_an_interface_must_refer_to_an_expression_whose_type_is_a_literal_type_or_a_unique_symbol_type);
        }
        else if (node.Parent.Kind == Kind.TypeLiteral)
        {
            return CheckGrammarForInvalidDynamicName(node.Name()!, Diagnostic.A_computed_property_name_in_a_type_literal_must_refer_to_an_expression_whose_type_is_a_literal_type_or_a_unique_symbol_type);
        }
        return false;
    }

    private bool CheckGrammarProperty(Node node)
    {
        var propertyName = node.Name()!;
        if (IsComputedPropertyName(propertyName) && IsBinaryExpression(propertyName.Expression()) && propertyName.Expression()!.OperatorTokenSlot!.Kind == Kind.InKeyword)
            return GrammarErrorOnNode(node.Parent!.Members()[0], Diagnostic.A_mapped_type_may_not_declare_properties_or_methods);
        if (IsClassLike(node.Parent!))
        {
            // An unquoted constructor starts a constructor declaration.
            // Only a string-literal field reaches this check, at its full
            // token span, including quotes and any escapes (TS18006).
            if (IsStringLiteral(propertyName) && propertyName.Text == "constructor")
                return GrammarErrorOnNode(propertyName, Diagnostic.Classes_may_not_have_a_field_named_constructor);
            if (CheckGrammarForInvalidDynamicName(propertyName, Diagnostic.A_computed_property_name_in_a_class_property_declaration_must_have_a_simple_literal_type_or_a_unique_symbol_type))
                return true;
            if (IsAutoAccessorPropertyDeclaration(node) && CheckGrammarForInvalidQuestionMark(node.PostfixToken(), Diagnostic.An_accessor_property_cannot_be_declared_optional))
                return true;
        }
        else if (IsInterfaceDeclaration(node.Parent))
        {
            if (CheckGrammarForInvalidDynamicName(propertyName, Diagnostic.A_computed_property_name_in_an_interface_must_refer_to_an_expression_whose_type_is_a_literal_type_or_a_unique_symbol_type))
                return true;
            if (node.Initializer() is { } initializer)
                return GrammarErrorOnNode(initializer, Diagnostic.An_interface_property_cannot_have_an_initializer);
        }
        else if (node.Parent!.Kind == Kind.TypeLiteral)
        {
            if (CheckGrammarForInvalidDynamicName(node.Name()!, Diagnostic.A_computed_property_name_in_a_type_literal_must_refer_to_an_expression_whose_type_is_a_literal_type_or_a_unique_symbol_type))
                return true;
            if (node.Initializer() is { } initializer)
                return GrammarErrorOnNode(initializer, Diagnostic.A_type_literal_property_cannot_have_an_initializer);
        }
        if ((node.Flags & NodeFlags.Ambient) != 0)
            CheckAmbientInitializer(node);
        if (node.Kind == Kind.PropertyDeclaration && node.PostfixToken() is { Kind: Kind.ExclamationToken } postfixToken)
        {
            if (node.Initializer() is not null)
                return GrammarErrorOnNode(postfixToken, Diagnostic.Declarations_with_initializers_cannot_also_have_definite_assignment_assertions);
            if (node.Type() is null)
                return GrammarErrorOnNode(postfixToken, Diagnostic.Declarations_with_definite_assignment_assertions_must_also_have_type_annotations);
            if (!IsClassLike(node.Parent!) || (node.Flags & NodeFlags.Ambient) != 0 || IsStatic(node) || HasSyntacticModifier(node, ModifierFlags.Abstract))
                return GrammarErrorOnNode(postfixToken, Diagnostic.A_definite_assignment_assertion_is_not_permitted_in_this_context);
        }
        return false;
    }

    private bool CheckAmbientInitializer(Node node)
    {
        var initializer = node.Initializer();
        var typeNode = node.Type();
        if (initializer is not null)
        {
            var isInvalidInitializer = !(IsInitializerStringOrNumberLiteralExpression(initializer) || IsInitializerSimpleLiteralEnumReference(initializer) ||
                initializer.Kind is Kind.TrueKeyword or Kind.FalseKeyword || IsInitializerBigIntLiteralExpression(initializer));
            var isConstOrReadonly = HasSyntacticModifier(node, ModifierFlags.Readonly) || IsVariableDeclaration(node) && IsVarConstLike(node);
            if (isConstOrReadonly && typeNode is null)
            {
                if (isInvalidInitializer)
                    return GrammarErrorOnNode(initializer, Diagnostic.A_const_initializer_in_an_ambient_context_must_be_a_string_or_numeric_literal_or_literal_enum_reference);
            }
            else
            {
                return GrammarErrorOnNode(initializer, Diagnostic.Initializers_are_not_allowed_in_ambient_contexts);
            }
        }
        return false;
    }

    private static bool IsInitializerStringOrNumberLiteralExpression(Node expr) =>
        IsStringOrNumericLiteralLike(expr) ||
        expr.Kind == Kind.PrefixUnaryExpression && expr.OperatorKind == Kind.MinusToken && expr.Children.FirstOrDefault()?.Kind == Kind.NumericLiteral;

    private static bool IsInitializerBigIntLiteralExpression(Node expr) =>
        expr.Kind == Kind.BigIntLiteral ||
        expr.Kind == Kind.PrefixUnaryExpression && expr.OperatorKind == Kind.MinusToken && expr.Children.FirstOrDefault()?.Kind == Kind.BigIntLiteral;

    private bool IsInitializerSimpleLiteralEnumReference(Node expr)
    {
        if (IsPropertyAccessExpression(expr))
            return (CheckExpressionCached(expr).Flags & TypeFlags.EnumLike) != 0;
        if (IsElementAccessExpression(expr))
            return IsInitializerStringOrNumberLiteralExpression(expr.ArgumentExpression()!) && IsEntityNameExpression(expr.Expression()!) &&
                (CheckExpressionCached(expr).Flags & TypeFlags.EnumLike) != 0;
        return false;
    }

    // ---- source file and ambient statements -------------------------------------------------------------

    private bool CheckGrammarTopLevelElementForRequiredDeclareModifier(Node node)
    {
        // A declare modifier is required for any top level .d.ts declaration except export=, export default, export as namespace
        // interfaces and imports categories.
        if (node.Kind is Kind.InterfaceDeclaration or Kind.TypeAliasDeclaration or Kind.ImportDeclaration or Kind.ImportEqualsDeclaration or
                Kind.ExportDeclaration or Kind.ExportAssignment or Kind.NamespaceExportDeclaration ||
            HasSyntacticModifier(node, ModifierFlags.Ambient | ModifierFlags.Export | ModifierFlags.Default))
            return false;
        return GrammarErrorOnFirstToken(node, Diagnostic.Top_level_declarations_in_d_ts_files_must_start_with_either_a_declare_or_export_modifier);
    }

    private bool CheckGrammarTopLevelElementsForRequiredDeclareModifier(SourceFile file)
    {
        foreach (var decl in file.Statements())
        {
            if (decl.IsDeclarationNode() || decl.Kind == Kind.VariableStatement)
            {
                if (CheckGrammarTopLevelElementForRequiredDeclareModifier(decl))
                    return true;
            }
        }
        return false;
    }

    private bool CheckGrammarSourceFile(SourceFile node) =>
        (node.Flags & NodeFlags.Ambient) != 0 && CheckGrammarTopLevelElementsForRequiredDeclareModifier(node);

    private bool CheckGrammarStatementInAmbientContext(Node node)
    {
        if ((node.Flags & NodeFlags.Ambient) != 0)
        {
            // Find containing block which is either Block, ModuleBlock, SourceFile
            if (!hasReportedStatementInAmbientContext.Contains(node) && (IsFunctionLike(node.Parent) || node.Parent!.Kind is Kind.GetAccessor or Kind.SetAccessor))
            {
                if (GrammarErrorOnFirstToken(node, Diagnostic.An_implementation_cannot_be_declared_in_ambient_contexts))
                {
                    hasReportedStatementInAmbientContext.Add(node);
                    return true;
                }
                return false;
            }
            // We are either parented by another statement, or some sort of block.
            // If we're in a block, we only want to really report an error once
            // to prevent noisiness.  So use a bit on the block to indicate if
            // this has already been reported, and don't report if it has.
            if (node.Parent!.Kind is Kind.Block or Kind.ModuleBlock or Kind.SourceFile)
            {
                // Check if the containing block ever report this error
                if (!hasReportedStatementInAmbientContext.Contains(node.Parent))
                {
                    if (GrammarErrorOnFirstToken(node, Diagnostic.Statements_are_not_allowed_in_ambient_contexts))
                    {
                        hasReportedStatementInAmbientContext.Add(node.Parent);
                        return true;
                    }
                }
            }
        }
        return false;
    }
}
