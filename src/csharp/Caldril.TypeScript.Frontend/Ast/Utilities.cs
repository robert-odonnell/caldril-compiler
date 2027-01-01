// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/ast/utilities.go and
// tsc/internal/ast/ast.go: the node predicates and helpers the binder, the name resolver
// and the symbol baseline walker call (IsFunctionLike, IsClassElement, IsStatic,
// GetNameOfDeclaration, GetAssignedName, HasDynamicName, GetRootDeclaration,
// GetCombinedModifierFlags, GetCombinedNodeFlags, IsBlockOrCatchScoped,
// IsParameterPropertyDeclaration, IsDeclarationName, IsExpressionNode,
// IsInExpressionContext, IsPartOfTypeNode, GetImmediatelyInvokedFunctionExpression,
// IsAsyncFunction, IsEnumConst, IsAmbientModule, ...).
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. JSDoc and JavaScript-file branches are omitted.
// Also ported: upstream 982f62e "Add flow path for a falsy, non-nullish left operand of `??` and
// `??=`" (#65409) — WalkUpParenthesizedExpressions, which the binder's bindNullishCoalescingLeft calls.

namespace Caldril.TypeScript.Frontend.Ast;

internal static partial class Utilities
{
    // --- kind predicates -------------------------------------------------------------

    public static bool IsIdentifier(Node? node) => node?.Kind == Kind.Identifier;
    public static bool IsPrivateIdentifier(Node? node) => node?.Kind == Kind.PrivateIdentifier;
    public static bool IsSourceFile(Node? node) => node?.Kind == Kind.SourceFile;
    public static bool IsExportSpecifier(Node? node) => node?.Kind == Kind.ExportSpecifier;
    public static bool IsImportSpecifier(Node? node) => node?.Kind == Kind.ImportSpecifier;
    public static bool IsImportOrExportSpecifier(Node? node) => IsImportSpecifier(node) || IsExportSpecifier(node);
    public static bool IsExportAssignment(Node? node) => node?.Kind == Kind.ExportAssignment;
    public static bool IsExportDeclaration(Node? node) => node?.Kind == Kind.ExportDeclaration;
    public static bool IsComputedPropertyName(Node? node) => node?.Kind == Kind.ComputedPropertyName;
    public static bool IsModuleDeclaration(Node? node) => node?.Kind == Kind.ModuleDeclaration;
    public static bool IsModuleBlock(Node? node) => node?.Kind == Kind.ModuleBlock;
    public static bool IsTypeAliasDeclaration(Node? node) => node?.Kind == Kind.TypeAliasDeclaration;
    public static bool IsConditionalTypeNode(Node? node) => node?.Kind == Kind.ConditionalType;
    public static bool IsClassStaticBlockDeclaration(Node? node) => node?.Kind == Kind.ClassStaticBlockDeclaration;
    public static bool IsFunctionExpression(Node? node) => node?.Kind == Kind.FunctionExpression;
    public static bool IsArrowFunction(Node? node) => node?.Kind == Kind.ArrowFunction;
    public static bool IsFunctionExpressionOrArrowFunction(Node? node) => IsFunctionExpression(node) || IsArrowFunction(node);
    public static bool IsClassExpression(Node? node) => node?.Kind == Kind.ClassExpression;
    public static bool IsClassDeclaration(Node? node) => node?.Kind == Kind.ClassDeclaration;
    public static bool IsFunctionDeclaration(Node? node) => node?.Kind == Kind.FunctionDeclaration;
    public static bool IsInterfaceDeclaration(Node? node) => node?.Kind == Kind.InterfaceDeclaration;
    public static bool IsVariableDeclaration(Node? node) => node?.Kind == Kind.VariableDeclaration;
    public static bool IsParameterDeclaration(Node? node) => node?.Kind == Kind.Parameter;
    public static bool IsBindingElement(Node? node) => node?.Kind == Kind.BindingElement;
    public static bool IsObjectBindingPattern(Node? node) => node?.Kind == Kind.ObjectBindingPattern;
    public static bool IsPropertyDeclaration(Node? node) => node?.Kind == Kind.PropertyDeclaration;
    public static bool IsPropertyAccessExpression(Node? node) => node?.Kind == Kind.PropertyAccessExpression;
    public static bool IsElementAccessExpression(Node? node) => node?.Kind == Kind.ElementAccessExpression;
    public static bool IsCallExpression(Node? node) => node?.Kind == Kind.CallExpression;
    public static bool IsParenthesizedExpression(Node? node) => node?.Kind == Kind.ParenthesizedExpression;
    public static bool IsBinaryExpression(Node? node) => node?.Kind == Kind.BinaryExpression;
    public static bool IsQualifiedName(Node? node) => node?.Kind == Kind.QualifiedName;
    public static bool IsTypeQueryNode(Node? node) => node?.Kind == Kind.TypeQuery;
    public static bool IsHeritageClause(Node? node) => node?.Kind == Kind.HeritageClause;
    public static bool IsNamespaceExport(Node? node) => node?.Kind == Kind.NamespaceExport;
    public static bool IsNumericLiteral(Node? node) => node?.Kind == Kind.NumericLiteral;
    public static bool IsStringLiteral(Node? node) => node?.Kind == Kind.StringLiteral;
    public static bool IsTypeReferenceNode(Node? node) => node?.Kind == Kind.TypeReference;

    public static bool IsStringLiteralLike(Node node) => node.Kind is Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral;

    public static bool IsStringOrNumericLiteralLike(Node node) => IsStringLiteralLike(node) || IsNumericLiteral(node);

    public static bool IsPropertyNameLiteral(Node node) =>
        node.Kind is Kind.Identifier or Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral or Kind.NumericLiteral;

    public static bool IsSignedNumericLiteral(Node node) =>
        node.Kind == Kind.PrefixUnaryExpression &&
        node.OperatorKind is Kind.PlusToken or Kind.MinusToken &&
        IsNumericLiteral(node.ExpressionSlot);

    public static bool IsBindingPattern(Node? node) => node is not null && node.Kind is Kind.ObjectBindingPattern or Kind.ArrayBindingPattern;

    public static bool IsEntityName(Node node) => node.Kind is Kind.Identifier or Kind.QualifiedName;

    public static bool IsEntityNameExpression(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return IsIdentifier(node) || IsPropertyAccessExpression(node) && IsIdentifier(node.Name()) && IsEntityNameExpression(node.Expression()!);
    }

    public static bool ExpressionIsAlias(Node node) => IsEntityNameExpression(node) || IsClassExpression(node);

    private static bool IsFunctionLikeDeclarationKind(Kind kind) => kind is
        Kind.FunctionDeclaration or Kind.MethodDeclaration or Kind.Constructor or Kind.GetAccessor or
        Kind.SetAccessor or Kind.FunctionExpression or Kind.ArrowFunction;

    // Determines if a node is function-like (but is not a signature declaration)
    public static bool IsFunctionLikeDeclaration(Node? node) => node is not null && IsFunctionLikeDeclarationKind(node.Kind);

    public static bool IsFunctionLikeKind(Kind kind) => kind is
        Kind.MethodSignature or Kind.CallSignature or Kind.ConstructSignature or Kind.IndexSignature or
        Kind.FunctionType or Kind.ConstructorType || IsFunctionLikeDeclarationKind(kind);

    // Determines if a node is function- or signature-like.
    public static bool IsFunctionLike(Node? node) => node is not null && IsFunctionLikeKind(node.Kind);

    public static bool IsClassLike(Node node) => node.Kind is Kind.ClassDeclaration or Kind.ClassExpression;

    public static bool IsClassOrInterfaceLike(Node node) => node.Kind is Kind.ClassDeclaration or Kind.ClassExpression or Kind.InterfaceDeclaration;

    public static bool IsClassElement(Node node) => node.Kind is
        Kind.Constructor or Kind.PropertyDeclaration or Kind.MethodDeclaration or Kind.GetAccessor or
        Kind.SetAccessor or Kind.IndexSignature or Kind.ClassStaticBlockDeclaration or Kind.SemicolonClassElement;

    public static bool IsObjectLiteralOrClassExpressionMethodOrAccessor(Node node) =>
        node.Kind is Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor &&
        node.Parent!.Kind is Kind.ObjectLiteralExpression or Kind.ClassExpression;

    public static bool IsObjectLiteralMethod(Node? node) =>
        node is not null && node.Kind == Kind.MethodDeclaration && node.Parent!.Kind == Kind.ObjectLiteralExpression;

    public static bool IsAutoAccessorPropertyDeclaration(Node node) => IsPropertyDeclaration(node) && HasAccessorModifier(node);

    public static bool IsParameterPropertyDeclaration(Node node, Node parent) =>
        IsParameterDeclaration(node) && HasSyntacticModifier(node, ModifierFlags.ParameterPropertyModifier) && parent.Kind == Kind.Constructor;

    public static bool IsModuleOrEnumDeclaration(Node node) => node.Kind is Kind.ModuleDeclaration or Kind.EnumDeclaration;

    public static bool IsTypeNodeKind(Kind kind) => kind is
        Kind.AnyKeyword or Kind.UnknownKeyword or Kind.NumberKeyword or Kind.BigIntKeyword or Kind.ObjectKeyword or
        Kind.BooleanKeyword or Kind.StringKeyword or Kind.SymbolKeyword or Kind.VoidKeyword or Kind.UndefinedKeyword or
        Kind.NeverKeyword or Kind.IntrinsicKeyword or Kind.JSDocAllType or Kind.JSDocNullableType or
        Kind.JSDocNonNullableType or Kind.JSDocOptionalType or Kind.JSDocVariadicType ||
        kind >= Kind.FirstTypeNode && kind <= Kind.LastTypeNode;

    public static bool IsTypeNode(Node node) => IsTypeNodeKind(node.Kind);

    public static bool IsOptionalChain(Node node) =>
        (node.Flags & NodeFlags.OptionalChain) != 0 &&
        node.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression or Kind.CallExpression or Kind.NonNullExpression;

    public static bool IsNullishCoalesce(Node node) =>
        node.Kind == Kind.BinaryExpression && node.OperatorTokenSlot!.Kind == Kind.QuestionQuestionToken;

    // Whether an expression gives its operand's value on as it is: parentheses, `satisfies`, and `!` after an object or array
    // literal, which is never absent.
    public static bool PassesOn(Node node)
    {
        if (node.Kind is Kind.ParenthesizedExpression or Kind.SatisfiesExpression)
            return true;
        var operand = node;
        while (operand.Kind is Kind.ParenthesizedExpression or Kind.SatisfiesExpression or Kind.NonNullExpression)
            operand = operand.Expression()!;
        return node.Kind == Kind.NonNullExpression && operand.Kind is (Kind.ObjectLiteralExpression or Kind.ArrayLiteralExpression);
    }

    public static bool IsConstAssertion(Node node) =>
        node.Kind is Kind.AsExpression or Kind.TypeAssertionExpression &&
        node.Type() is { Kind: Kind.TypeReference } reference &&
        IsIdentifier(reference.NameSlot) && reference.NameSlot!.Text == "const";

    // --- modifiers and flags ---------------------------------------------------------

    public static bool HasSyntacticModifier(Node node, ModifierFlags flags) => (node.ModifierFlags() & flags) != 0;

    public static bool HasAccessorModifier(Node node) => HasSyntacticModifier(node, ModifierFlags.Accessor);

    public static bool HasStaticModifier(Node node) => HasSyntacticModifier(node, ModifierFlags.Static);

    // https://tc39.es/ecma262/#sec-static-semantics-isstatic
    public static bool IsStatic(Node node) => IsClassElement(node) && HasStaticModifier(node) || IsClassStaticBlockDeclaration(node);

    public static Node GetRootDeclaration(Node node)
    {
        while (node.Kind == Kind.BindingElement)
            node = node.Parent!.Parent!;
        return node;
    }

    public static ModifierFlags GetCombinedModifierFlags(Node node)
    {
        Node? current = GetRootDeclaration(node);
        var flags = current.ModifierFlags();
        if (current.Kind == Kind.VariableDeclaration)
            current = current.Parent;
        if (current is not null && current.Kind == Kind.VariableDeclarationList)
        {
            flags |= current.ModifierFlags();
            current = current.Parent;
        }
        if (current is not null && current.Kind == Kind.VariableStatement)
            flags |= current.ModifierFlags();
        return flags;
    }

    public static NodeFlags GetCombinedNodeFlags(Node node)
    {
        Node? current = GetRootDeclaration(node);
        var flags = current.Flags;
        if (current.Kind == Kind.VariableDeclaration)
            current = current.Parent;
        if (current is not null && current.Kind == Kind.VariableDeclarationList)
        {
            flags |= current.Flags;
            current = current.Parent;
        }
        if (current is not null && current.Kind == Kind.VariableStatement)
            flags |= current.Flags;
        return flags;
    }

    public static bool IsBlockOrCatchScoped(Node declaration) =>
        (GetCombinedNodeFlags(declaration) & NodeFlags.BlockScoped) != 0 || IsCatchClauseVariableDeclarationOrBindingElement(declaration);

    public static bool IsCatchClauseVariableDeclarationOrBindingElement(Node declaration)
    {
        var node = GetRootDeclaration(declaration);
        return node.Kind == Kind.VariableDeclaration && node.Parent!.Kind == Kind.CatchClause;
    }

    // This function returns true if the this node's root declaration is a parameter.
    public static bool IsPartOfParameterDeclaration(Node node) => GetRootDeclaration(node).Kind == Kind.Parameter;

    public static bool IsEnumConst(Node node) => (GetCombinedModifierFlags(node) & ModifierFlags.Const) != 0;

    public static bool IsAsyncFunction(Node node) => node.Kind switch
    {
        Kind.FunctionDeclaration or Kind.FunctionExpression or Kind.ArrowFunction or Kind.MethodDeclaration =>
            node.Body() is not null && node.AsteriskTokenSlot is null && HasSyntacticModifier(node, ModifierFlags.Async),
        _ => false,
    };

    // --- modules -----------------------------------------------------------------------

    public static bool IsGlobalScopeAugmentation(Node node) =>
        IsModuleDeclaration(node) && node.OperatorKind == Kind.GlobalKeyword;

    public static bool IsAmbientModule(Node node) =>
        IsModuleDeclaration(node) && (node.Name()!.Kind == Kind.StringLiteral || IsGlobalScopeAugmentation(node));

    public static bool IsExternalModule(SourceFile file) => file.ExternalModuleIndicator is not null;

    // JS: CommonJS module indicators are not in the profile.
    public static bool IsExternalOrCommonJSModule(SourceFile file) => file.ExternalModuleIndicator is not null;

    public static bool IsGlobalSourceFile(Node node) => node is SourceFile file && !IsExternalOrCommonJSModule(file);

    public static bool ModuleExportNameIsDefault(Node node) => node.Text == InternalSymbolName.Default;

    // --- names -------------------------------------------------------------------------

    public static Node? GetNameOfDeclaration(Node? declaration)
    {
        if (declaration is null)
            return null;
        if (GetNonAssignedNameOfDeclaration(declaration) is { } nonAssignedName)
            return nonAssignedName;
        if (IsFunctionExpression(declaration) || IsArrowFunction(declaration) || IsClassExpression(declaration))
            return GetAssignedName(declaration);
        return null;
    }

    // GetAssignmentDeclarationKind for TypeScript. Property assignments
    // through a dotted entity name may declare a function property.
    public static bool IsExpandoPropertyAssignment(Node node) =>
        node is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken, LeftSlot: { } left } &&
        (IsPropertyAccessExpression(left) && IsIdentifier(left.Name()) || IsElementAccessExpression(left)) &&
        IsEntityNameExpression(left.Expression()!);

    public static Node? GetNonAssignedNameOfDeclaration(Node declaration) => declaration.Kind switch
    {
        Kind.BinaryExpression when IsExpandoPropertyAssignment(declaration) =>
            GetExpandoName(declaration.LeftSlot!),
        Kind.BinaryExpression or Kind.CallExpression => null,
        Kind.ExportAssignment => IsIdentifier(declaration.Expression()) ? declaration.Expression() : null,
        _ => declaration.Name(),
    };

    private static Node GetExpandoName(Node left)
    {
        if (IsPropertyAccessExpression(left))
            return left.Name()!;
        var key = SkipParentheses(left.ArgumentExpression()!);
        return IsStringOrNumericLiteralLike(key) ? key : left;
    }

    public static Node? GetAssignedName(Node node)
    {
        var parent = node.Parent;
        if (parent is null)
            return null;
        switch (parent.Kind)
        {
            case Kind.PropertyAssignment:
            case Kind.BindingElement:
                return parent.Name();
            case Kind.BinaryExpression:
                if (node == parent.RightSlot)
                {
                    var left = parent.LeftSlot!;
                    switch (left.Kind)
                    {
                        case Kind.Identifier:
                            return left;
                        case Kind.PropertyAccessExpression:
                            return left.Name();
                        case Kind.ElementAccessExpression:
                            var argument = SkipParentheses(left.ArgumentExpression()!);
                            if (IsStringOrNumericLiteralLike(argument))
                                return argument;
                            break;
                    }
                }
                break;
            case Kind.VariableDeclaration:
                if (IsIdentifier(parent.Name()))
                    return parent.Name();
                break;
        }
        return null;
    }

    public static Node SkipParentheses(Node node)
    {
        while (node.Kind == Kind.ParenthesizedExpression)
            node = node.Expression()!;
        return node;
    }

    public static Node? WalkUpParenthesizedExpressions(Node? node)
    {
        while (node is not null && node.Kind == Kind.ParenthesizedExpression)
            node = node.Parent;
        return node;
    }

    // A declaration has a dynamic name if it has a computed property name that is not a
    // string, numeric or signed numeric literal.
    public static bool HasDynamicName(Node declaration) =>
        GetNameOfDeclaration(declaration) is { } name && IsDynamicName(name);

    public static bool IsDynamicName(Node name)
    {
        Node expression;
        switch (name.Kind)
        {
            case Kind.ComputedPropertyName:
                expression = name.Expression()!;
                break;
            case Kind.ElementAccessExpression:
                expression = SkipParentheses(name.ArgumentExpression()!);
                break;
            default:
                return false;
        }
        return !IsStringOrNumericLiteralLike(expression) && !IsSignedNumericLiteral(expression);
    }

    public static bool IsDeclaration(Node node) =>
        node.Kind == Kind.TypeParameter ? node.Parent is not null : node.IsDeclarationNode();

    // True if `name` is the name of a declaration node
    public static bool IsDeclarationName(Node name) =>
        !IsSourceFile(name) && !IsBindingPattern(name) && name.Parent is { } parent && IsDeclaration(parent) && parent.Name() == name;

    // Like 'isDeclarationName', but returns true for LHS of `import { x as y }` or `export { x as y }`.
    public static bool IsDeclarationNameOrImportPropertyName(Node name) => name.Parent!.Kind switch
    {
        Kind.ImportSpecifier or Kind.ExportSpecifier => IsIdentifier(name) || name.Kind == Kind.StringLiteral,
        _ => IsDeclarationName(name),
    };

    public static bool IsRightSideOfQualifiedNameOrPropertyAccess(Node node)
    {
        var parent = node.Parent!;
        return parent.Kind switch
        {
            Kind.QualifiedName => parent.RightSlot == node,
            Kind.PropertyAccessExpression => parent.Name() == node,
            Kind.MetaProperty => parent.Name() == node,
            _ => false,
        };
    }

    public static bool IsPartOfTypeQuery(Node node)
    {
        while (node.Kind is Kind.QualifiedName or Kind.Identifier)
            node = node.Parent!;
        return node.Kind == Kind.TypeQuery;
    }

    // --- ancestry ----------------------------------------------------------------------

    public static Node? FindAncestor(Node? node, Func<Node, bool> callback)
    {
        while (node is not null)
        {
            if (callback(node))
                return node;
            node = node.Parent;
        }
        return null;
    }

    public static Node? GetContainingClass(Node node) => FindAncestor(node.Parent, IsClassLike);

    public static SourceFile GetSourceFileOfNode(Node node)
    {
        while (node is not SourceFile)
            node = node.Parent!;
        return (SourceFile)node;
    }

    public static Node? GetImmediatelyInvokedFunctionExpression(Node fn)
    {
        if (IsFunctionExpressionOrArrowFunction(fn))
        {
            var previous = fn;
            var parent = fn.Parent;
            while (IsParenthesizedExpression(parent))
            {
                previous = parent!;
                parent = parent!.Parent;
            }
            if (IsCallExpression(parent) && parent!.Expression() == previous)
                return parent;
        }
        return null;
    }

    public static Node? GetDeclarationOfKind(Symbol symbol, Kind kind) =>
        symbol.Declarations?.FirstOrDefault(declaration => declaration.Kind == kind);

    public static Node? FindConstructorDeclaration(Node classLike) =>
        classLike.Members().FirstOrDefault(member => member.Kind == Kind.Constructor && member.Body() is not null);

    // --- expressions and types (the baseline walker's predicates) ----------------------

    public static bool IsExpressionNode(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (node.Kind)
        {
            case Kind.SuperKeyword or Kind.NullKeyword or Kind.TrueKeyword or Kind.FalseKeyword or Kind.RegularExpressionLiteral or
                Kind.ArrayLiteralExpression or Kind.ObjectLiteralExpression or Kind.PropertyAccessExpression or Kind.ElementAccessExpression or
                Kind.CallExpression or Kind.NewExpression or Kind.TaggedTemplateExpression or Kind.AsExpression or Kind.TypeAssertionExpression or
                Kind.SatisfiesExpression or Kind.NonNullExpression or Kind.ParenthesizedExpression or Kind.FunctionExpression or
                Kind.ClassExpression or Kind.ArrowFunction or Kind.VoidExpression or Kind.DeleteExpression or Kind.TypeOfExpression or
                Kind.PrefixUnaryExpression or Kind.PostfixUnaryExpression or Kind.BinaryExpression or Kind.ConditionalExpression or
                Kind.SpreadElement or Kind.TemplateExpression or Kind.OmittedExpression or Kind.YieldExpression or Kind.AwaitExpression:
                return true;
            case Kind.JsxElement or Kind.JsxSelfClosingElement or Kind.JsxFragment or Kind.JsxExpression or Kind.JsxAttributes:
            case Kind.TemplateStringsArgument:
            case Kind.MetaProperty:
                return true;
            case Kind.ExpressionWithTypeArguments:
                return !IsHeritageClause(node.Parent);
            case Kind.QualifiedName:
                while (node.Parent!.Kind == Kind.QualifiedName)
                    node = node.Parent;
                return IsTypeQueryNode(node.Parent);
            case Kind.PrivateIdentifier:
                return IsBinaryExpression(node.Parent) && node.Parent!.LeftSlot == node && node.Parent.OperatorTokenSlot!.Kind == Kind.InKeyword;
            case Kind.Identifier:
                if (IsTypeQueryNode(node.Parent))
                    return true;
                return IsInExpressionContext(node);
            case Kind.NumericLiteral or Kind.BigIntLiteral or Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral or Kind.ThisKeyword:
                return IsInExpressionContext(node);
            default:
                return false;
        }
    }

    public static bool IsInExpressionContext(Node node)
    {
        var parent = node.Parent!;
        switch (parent.Kind)
        {
            case Kind.VariableDeclaration or Kind.Parameter or Kind.PropertyDeclaration or Kind.PropertySignature or Kind.EnumMember or
                Kind.PropertyAssignment or Kind.BindingElement:
                return parent.Initializer() == node;
            case Kind.ExpressionStatement or Kind.IfStatement or Kind.DoStatement or Kind.WhileStatement or Kind.ReturnStatement or
                Kind.WithStatement or Kind.SwitchStatement or Kind.CaseClause or Kind.DefaultClause or Kind.ThrowStatement or
                Kind.TypeAssertionExpression or Kind.AsExpression or Kind.TemplateSpan or Kind.ComputedPropertyName or Kind.SatisfiesExpression:
                return parent.Expression() == node;
            case Kind.ForStatement:
                return parent.InitializerSlot == node && node.Kind != Kind.VariableDeclarationList ||
                    parent.ConditionSlot == node || parent.IncrementorSlot == node;
            case Kind.ForInStatement or Kind.ForOfStatement:
                return parent.InitializerSlot == node && node.Kind != Kind.VariableDeclarationList || parent.Expression() == node;
            case Kind.Decorator or Kind.SpreadAssignment:
                return true;
            case Kind.JsxAttribute:
                return parent.Initializer() == node;
            case Kind.JsxOpeningElement or Kind.JsxSelfClosingElement or Kind.JsxClosingElement or Kind.JsxExpression or Kind.JsxSpreadAttribute:
            case Kind.ImportAttribute:
                return parent.Expression() == node;
            case Kind.ExpressionWithTypeArguments:
                return parent.Expression() == node && !IsPartOfTypeNode(parent);
            case Kind.ShorthandPropertyAssignment:
                return parent.ObjectAssignmentInitializerSlot == node;
            case Kind.FunctionExpression or Kind.ClassExpression:
                // The name of a function or class expression is a declaration name, not an expression.
                return parent.Name() != node;
            default:
                return IsExpressionNode(parent);
        }
    }

    public static bool IsPartOfTypeNode(Node node)
    {
        if (node.Kind >= Kind.FirstTypeNode && node.Kind <= Kind.LastTypeNode)
            return true;
        switch (node.Kind)
        {
            case Kind.AnyKeyword or Kind.UnknownKeyword or Kind.NumberKeyword or Kind.BigIntKeyword or Kind.StringKeyword or
                Kind.BooleanKeyword or Kind.SymbolKeyword or Kind.ObjectKeyword or Kind.UndefinedKeyword or Kind.NullKeyword or Kind.NeverKeyword:
                return true;
            case Kind.VoidKeyword:
                return node.Parent!.Kind != Kind.VoidExpression;
            case Kind.ExpressionWithTypeArguments:
                return IsPartOfTypeExpressionWithTypeArguments(node);
            case Kind.TypeParameter:
                return node.Parent!.Kind is Kind.MappedType or Kind.InferType;
            case Kind.Identifier:
                var parent = node.Parent!;
                if (IsQualifiedName(parent) && parent.RightSlot == node)
                    return IsPartOfTypeNodeInParent(parent);
                if (IsPropertyAccessExpression(parent) && parent.Name() == node)
                    return IsPartOfTypeNodeInParent(parent);
                return IsPartOfTypeNodeInParent(node);
            case Kind.QualifiedName or Kind.PropertyAccessExpression or Kind.ThisKeyword:
                return IsPartOfTypeNodeInParent(node);
        }
        return false;
    }

    private static bool IsPartOfTypeNodeInParent(Node node)
    {
        var parent = node.Parent!;
        if (parent.Kind == Kind.TypeQuery)
            return false;
        if (parent.Kind == Kind.ImportType)
            return !parent.IsTypeOf;
        if (parent.Kind >= Kind.FirstTypeNode && parent.Kind <= Kind.LastTypeNode)
            return true;
        switch (parent.Kind)
        {
            case Kind.ExpressionWithTypeArguments:
                return IsPartOfTypeExpressionWithTypeArguments(parent);
            case Kind.TypeParameter:
                return node == parent.ConstraintSlot;
            case Kind.VariableDeclaration or Kind.Parameter or Kind.PropertyDeclaration or Kind.PropertySignature or Kind.FunctionDeclaration or
                Kind.FunctionExpression or Kind.ArrowFunction or Kind.Constructor or Kind.MethodDeclaration or Kind.MethodSignature or
                Kind.GetAccessor or Kind.SetAccessor or Kind.CallSignature or Kind.ConstructSignature or Kind.IndexSignature or
                Kind.TypeAssertionExpression:
                return node == parent.Type();
            case Kind.JsxOpeningElement or Kind.JsxSelfClosingElement:
            case Kind.CallExpression or Kind.NewExpression or Kind.TaggedTemplateExpression:
                return parent.TypeArguments().Contains(node);
        }
        return false;
    }

    private static bool IsPartOfTypeExpressionWithTypeArguments(Node node)
    {
        var parent = node.Parent!;
        return IsHeritageClause(parent) && (!IsClassLike(parent.Parent!) || parent.OperatorKind == Kind.ImplementsKeyword);
    }

    public static bool IsExpressionWithTypeArgumentsInClassExtendsClause(Node node) =>
        node.Kind == Kind.ExpressionWithTypeArguments && IsHeritageClause(node.Parent) &&
        node.Parent!.OperatorKind == Kind.ExtendsKeyword && IsClassLike(node.Parent.Parent!);
}
