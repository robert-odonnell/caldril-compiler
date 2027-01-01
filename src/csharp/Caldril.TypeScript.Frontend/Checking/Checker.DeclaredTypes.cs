// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// getDeclaredTypeOfClassOrInterface, isThislessInterface, getTypeAliasInstantiation,
// getDeclaredTypeOfSymbol, tryGetDeclaredTypeOfSymbol, getTypeReferenceName, getAliasForTypeNode,
// getAliasSymbolForTypeNode, getTypeArgumentsForAliasSymbol,
// getOuterTypeParametersOfClassOrInterface, getClassOrInterfaceLikeDeclaration,
// getOuterTypeParameters, getInferTypeParameters,
// getLocalTypeParametersOfClassOrInterfaceOrTypeAlias,
// appendLocalTypeParametersOfClassOrInterfaceOrTypeAlias, appendTypeParameters,
// getDeclaredTypeOfTypeParameter, getDeclaredTypeOfTypeAlias, getDeclaredTypeOfEnum,
// getEnumMemberValue, createComputedEnumType, getDeclaredTypeOfEnumMember,
// computeEnumMemberValues, computeEnumMemberValue, computeConstantEnumMemberValue,
// evaluateEntity, evaluateEnumMember, getDeclaredTypeOfAlias, getBaseTypes, getTupleBaseType,
// resolveBaseTypesOfClass, getBaseTypeNodeOfClass, getInstantiatedConstructorsForTypeArguments,
// getConstructorsForTypeArguments, resolveBaseTypesOfInterface, areAllOuterTypeParametersApplied,
// isValidBaseType, hasBaseType, getTargetType, getTypeWithThisArgument, addInheritedMembers,
// isInheritedMember, resolveDeclaredMembers, getIndexInfosOfSymbol, getIndexInfosOfIndexSymbol,
// getObjectLiteralIndexInfo, isSymbolWithSymbolName, isSymbolWithNumericName,
// isSymbolWithComputedName, isNumericName, isNumericComputedName, isValidIndexKeyType,
// findIndexInfo, getIndexSymbol.
// From tsc/internal/evaluator/evaluator.go: NewEvaluator (the evaluate function),
// evaluateTemplateExpression, AnyToString.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The evaluator's Result is EvaluatorResult.

using System.Text;
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal readonly record struct EvaluatorResult(object? Value, bool IsSyntacticallyString, bool ResolvedOtherFiles, bool HasExternalReferences);

internal sealed partial class Checker
{
    internal Type GetDeclaredTypeOfClassOrInterface(Symbol symbol)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var links = DeclaredTypeLinksOf(symbol);
        if (links.DeclaredType is null)
        {
            var kind = (symbol.Flags & SymbolFlags.Class) != 0 ? ObjectFlags.Class : ObjectFlags.Interface;
            var t = NewObjectType(kind, symbol);
            links.DeclaredType = t;
            var outerTypeParameters = GetOuterTypeParametersOfClassOrInterface(symbol);
            var typeParameters = AppendLocalTypeParametersOfClassOrInterfaceOrTypeAlias(outerTypeParameters is null ? null : [.. outerTypeParameters], symbol);
            // A class or interface is generic if it has type parameters or a "this" type. We always give classes a "this" type
            // because it is not feasible to analyze all members to determine if the "this" type escapes the class (in particular,
            // property types inferred from initializers and method return types inferred from return statements are very hard
            // to exhaustively analyze). We give interfaces a "this" type if we can't definitely determine that they are free of
            // "this" references.
            if (typeParameters is not null || kind == ObjectFlags.Class || !IsThislessInterface(symbol))
            {
                t.ObjectFlags |= ObjectFlags.Reference;
                var d = t.AsInterfaceType()!;
                d.ThisType = NewTypeParameter(symbol);
                d.ThisType.AsTypeParameter().IsThisType = true;
                d.ThisType.AsTypeParameter().Constraint = t;
                d.AllTypeParameters = [.. typeParameters ?? [], d.ThisType];
                d.OuterTypeParameterCount = outerTypeParameters?.Count ?? 0;
                d.ResolvedTypeArguments = [.. d.TypeParameters()];
                d.Instantiations = new Dictionary<string, Type>(StringComparer.Ordinal) { [GetTypeListKey(d.ResolvedTypeArguments)] = t };
                d.TargetType = t;
            }
        }
        return links.DeclaredType;
    }

    // Returns true if the interface given by the symbol is free of "this" references.
    //
    // Specifically, the result is true if the interface itself contains no references
    // to "this" in its body, if all base types are interfaces,
    // and if none of the base interfaces have a "this" type.
    private bool IsThislessInterface(Symbol symbol)
    {
        foreach (var declaration in symbol.Declarations ?? [])
        {
            if (IsInterfaceDeclaration(declaration))
            {
                if ((declaration.Flags & NodeFlags.ContainsThis) != 0)
                    return false;
                foreach (var node in GetExtendsHeritageClauseElements(declaration))
                {
                    var name = node.HeritageName()!;
                    if (IsEntityName(name) || IsEntityNameExpression(name))
                    {
                        var baseSymbol = ResolveEntityName(name, SymbolFlags.Type, true, false, null);
                        if (baseSymbol is null || (baseSymbol.Flags & SymbolFlags.Interface) == 0 || GetDeclaredTypeOfClassOrInterface(baseSymbol).AsInterfaceType()!.ThisType is not null)
                            return false;
                    }
                }
            }
        }
        return true;
    }

    internal Type GetTypeAliasInstantiation(Symbol symbol, List<Type> typeArguments, TypeAlias? alias)
    {
        var t = GetDeclaredTypeOfSymbol(symbol);
        if (t == intrinsicMarkerType && IntrinsicTypeKinds.TryGetValue(symbol.Name, out var typeKind) && typeArguments.Count == 1)
        {
            return typeKind == IntrinsicTypeKind.NoInfer ? GetNoInferType(typeArguments[0]) : GetStringMappingType(symbol, typeArguments[0]);
        }
        var links = TypeAliasLinksOf(symbol);
        var typeParameters = links.TypeParameters ?? [];
        var key = GetTypeAliasInstantiationKey(typeArguments, alias);
        links.Instantiations ??= new Dictionary<string, Type>(StringComparer.Ordinal);
        if (!links.Instantiations.TryGetValue(key, out var instantiation))
        {
            var mapper = TypeMapper.NewTypeMapper(typeParameters, FillMissingTypeArguments(typeArguments, typeParameters, false));
            instantiation = InstantiateTypeWithAlias(t, mapper, alias)!;
            links.Instantiations[key] = instantiation;
        }
        return instantiation;
    }

    private static readonly Dictionary<string, IntrinsicTypeKind> IntrinsicTypeKinds = new(StringComparer.Ordinal)
    {
        ["Uppercase"] = IntrinsicTypeKind.Uppercase,
        ["Lowercase"] = IntrinsicTypeKind.Lowercase,
        ["Capitalize"] = IntrinsicTypeKind.Capitalize,
        ["Uncapitalize"] = IntrinsicTypeKind.Uncapitalize,
        ["NoInfer"] = IntrinsicTypeKind.NoInfer,
    };

    public Type GetDeclaredTypeOfSymbol(Symbol symbol)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return TryGetDeclaredTypeOfSymbol(symbol) ?? ErrorType;
    }

    private Type? TryGetDeclaredTypeOfSymbol(Symbol symbol)
    {
        if ((symbol.Flags & (SymbolFlags.Class | SymbolFlags.Interface)) != 0)
            return GetDeclaredTypeOfClassOrInterface(symbol);
        if ((symbol.Flags & SymbolFlags.TypeParameter) != 0)
            return GetDeclaredTypeOfTypeParameter(symbol);
        if ((symbol.Flags & SymbolFlags.TypeAlias) != 0)
            return GetDeclaredTypeOfTypeAlias(symbol);
        if ((symbol.Flags & SymbolFlags.Enum) != 0)
            return GetDeclaredTypeOfEnum(symbol);
        if ((symbol.Flags & SymbolFlags.EnumMember) != 0)
            return GetDeclaredTypeOfEnumMember(symbol);
        if ((symbol.Flags & SymbolFlags.Alias) != 0)
            return GetDeclaredTypeOfAlias(symbol);
        return null;
    }

    private static Node? GetTypeReferenceName(Node node)
    {
        switch (node.Kind)
        {
            case Kind.TypeReference:
                return node.Name();
            case Kind.ExpressionWithTypeArguments:
                // We only support expressions that are simple qualified names. For other
                // expressions this produces nil
                var expr = node.Expression()!;
                if (IsEntityNameExpression(expr))
                    return expr;
                break;
        }
        return null;
    }

    internal TypeAlias? GetAliasForTypeNode(Node node)
    {
        var symbol = GetAliasSymbolForTypeNode(node);
        if (symbol is not null)
            return new TypeAlias(symbol, GetTypeArgumentsForAliasSymbol(symbol));
        return null;
    }

    private Symbol? GetAliasSymbolForTypeNode(Node node)
    {
        var host = node.Parent!;
        while (host.Kind == Kind.ParenthesizedType || host.Kind == Kind.TypeOperator && host.OperatorKind == Kind.ReadonlyKeyword)
            host = host.Parent!;
        if (IsTypeAlias(host))
            return GetSymbolOfDeclaration(host);
        return null;
    }

    private static bool IsTypeAlias(Node node) => node.Kind is Kind.TypeAliasDeclaration or Kind.JSTypeAliasDeclaration;

    private List<Type>? GetTypeArgumentsForAliasSymbol(Symbol? symbol) =>
        symbol is not null ? GetLocalTypeParametersOfClassOrInterfaceOrTypeAlias(symbol) : null;

    private List<Type>? GetOuterTypeParametersOfClassOrInterface(Symbol symbol)
    {
        var declaration = GetClassOrInterfaceLikeDeclaration(symbol);
        return declaration is null ? null : GetOuterTypeParameters(declaration, false);
    }

    // Returns the declaration used to obtain a class, interface, or function symbol's outer type parameters.
    private static Node? GetClassOrInterfaceLikeDeclaration(Symbol symbol)
    {
        if ((symbol.Flags & (SymbolFlags.Class | SymbolFlags.Function)) != 0)
            return symbol.ValueDeclaration;
        return symbol.Declarations?.FirstOrDefault(d =>
            IsInterfaceDeclaration(d) || IsVariableDeclaration(d) && d.Initializer() is { } initializer && IsFunctionExpressionOrArrowFunction(initializer));
    }

    // Return the outer type parameters of a node or undefined if the node has no outer type parameters.
    internal List<Type>? GetOuterTypeParameters(Node node, bool includeThisTypes)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        while (true)
        {
            node = node.Parent!;
            if (node is null)
                return null;
            var kind = node.Kind;
            switch (kind)
            {
                case Kind.ClassDeclaration:
                case Kind.ClassExpression:
                case Kind.InterfaceDeclaration:
                case Kind.CallSignature:
                case Kind.ConstructSignature:
                case Kind.MethodSignature:
                case Kind.FunctionType:
                case Kind.ConstructorType:
                case Kind.FunctionDeclaration:
                case Kind.MethodDeclaration:
                case Kind.FunctionExpression:
                case Kind.ArrowFunction:
                case Kind.TypeAliasDeclaration:
                case Kind.JSTypeAliasDeclaration:
                case Kind.MappedType:
                case Kind.ConditionalType:
                {
                    var outerTypeParameters = GetOuterTypeParameters(node, includeThisTypes);
                    if ((kind == Kind.FunctionExpression || kind == Kind.ArrowFunction || IsObjectLiteralMethod(node)) && IsContextSensitive(node))
                    {
                        var signature = FirstOrNil(GetSignaturesOfType(GetTypeOfSymbol(GetSymbolOfDeclaration(node)!), SignatureKind.Call));
                        if (signature?.TypeParameters is { Count: > 0 } signatureTypeParameters)
                            return [.. outerTypeParameters ?? [], .. signatureTypeParameters];
                    }
                    if (kind == Kind.MappedType)
                        return [.. outerTypeParameters ?? [], GetDeclaredTypeOfTypeParameter(GetSymbolOfDeclaration(node.TypeParameterSlot!)!)];
                    if (kind == Kind.ConditionalType)
                        return [.. outerTypeParameters ?? [], .. GetInferTypeParameters(node)];
                    var outerAndOwnTypeParameters = AppendTypeParameters(outerTypeParameters, node.TypeParameters());
                    Type? thisType = null;
                    if (includeThisTypes && kind is Kind.ClassDeclaration or Kind.ClassExpression or Kind.InterfaceDeclaration)
                        thisType = GetDeclaredTypeOfClassOrInterface(GetSymbolOfDeclaration(node)!).AsInterfaceType()!.ThisType;
                    if (thisType is not null)
                        return [.. outerAndOwnTypeParameters ?? [], thisType];
                    return outerAndOwnTypeParameters;
                }
            }
        }
    }

    private List<Type> GetInferTypeParameters(Node node)
    {
        var result = new List<Type>();
        foreach (var (_, symbol) in node.Locals()?.All() ?? [])
        {
            if ((symbol.Flags & SymbolFlags.TypeParameter) != 0)
                result.Add(GetDeclaredTypeOfSymbol(symbol));
        }
        result.Sort(CompareTypes);
        return result;
    }

    // The local type parameters are the combined set of type parameters from all declarations of the class,
    // interface, or type alias.
    internal List<Type>? GetLocalTypeParametersOfClassOrInterfaceOrTypeAlias(Symbol symbol) =>
        AppendLocalTypeParametersOfClassOrInterfaceOrTypeAlias(null, symbol);

    private List<Type>? AppendLocalTypeParametersOfClassOrInterfaceOrTypeAlias(List<Type>? types, Symbol symbol)
    {
        foreach (var node in symbol.Declarations ?? [])
        {
            if (node.Kind is Kind.InterfaceDeclaration or Kind.ClassDeclaration or Kind.ClassExpression || IsTypeAlias(node))
                types = AppendTypeParameters(types, node.TypeParameters());
        }
        return types;
    }

    // Appends the type parameters given by a list of declarations to a set of type parameters and returns the resulting set.
    private List<Type>? AppendTypeParameters(List<Type>? typeParameters, IReadOnlyList<Node> declarations)
    {
        foreach (var declaration in declarations)
        {
            var t = GetDeclaredTypeOfTypeParameter(GetSymbolOfDeclaration(declaration)!);
            typeParameters ??= [];
            if (!typeParameters.Contains(t))
                typeParameters.Add(t);
        }
        return typeParameters;
    }

    internal Type GetDeclaredTypeOfTypeParameter(Symbol symbol)
    {
        var links = DeclaredTypeLinksOf(symbol);
        return links.DeclaredType ??= NewTypeParameter(symbol);
    }

    private Type GetDeclaredTypeOfTypeAlias(Symbol symbol)
    {
        var links = TypeAliasLinksOf(symbol);
        if (links.DeclaredType is null)
        {
            // Note that we use the links object as the target here because the symbol object is used as the unique
            // identity for resolution of the 'type' property in SymbolLinks.
            if (!PushTypeResolution(symbol, TypeSystemPropertyName.DeclaredType))
                return ErrorType;
            var declaration = symbol.Declarations!.First(IsTypeAlias);
            var typeNode = declaration.Type();
            var t = typeNode is null ? ErrorType : GetTypeFromTypeNode(typeNode);
            if (PopTypeResolution())
            {
                var typeParameters = GetLocalTypeParametersOfClassOrInterfaceOrTypeAlias(symbol);
                if (typeParameters is { Count: > 0 })
                {
                    // Initialize the instantiation cache for generic type aliases. The declared type corresponds to
                    // an instantiation of the type alias with the type parameters supplied as type arguments.
                    links.TypeParameters = typeParameters;
                    links.Instantiations = new Dictionary<string, Type>(StringComparer.Ordinal) { [GetTypeListKey(typeParameters)] = t };
                }
                if (t == intrinsicMarkerType && symbol.Name == "BuiltinIteratorReturn")
                    t = GetBuiltinIteratorReturnType();
            }
            else
            {
                RecordCircularTypeFailure(declaration, $"type alias '{symbol.Name}'");
                Error(declaration.Name() ?? declaration, Diagnostic.Type_alias_0_circularly_references_itself, SymbolToString(symbol));
                t = ErrorType;
            }
            links.DeclaredType ??= t;
        }
        return links.DeclaredType;
    }

    private Type GetBuiltinIteratorReturnType() => strictBuiltinIteratorReturn ? UndefinedType : AnyType;

    private Type GetDeclaredTypeOfEnum(Symbol symbol)
    {
        var links = DeclaredTypeLinksOf(symbol);
        if (links.DeclaredType is null)
        {
            var memberTypeList = new List<Type>();
            foreach (var declaration in symbol.Declarations ?? [])
            {
                if (declaration.Kind == Kind.EnumDeclaration)
                {
                    foreach (var member in declaration.Members())
                    {
                        if (!HasDynamicName(member))
                        {
                            var memberSymbol = GetSymbolOfDeclaration(member)!;
                            var value = GetEnumMemberValue(member).Value;
                            var memberType = value is not null ? GetEnumLiteralType(value, symbol, memberSymbol) : CreateComputedEnumType(memberSymbol);
                            DeclaredTypeLinksOf(memberSymbol).DeclaredType = GetFreshTypeOfLiteralType(memberType);
                            memberTypeList.Add(memberType);
                        }
                    }
                }
            }
            var enumType = memberTypeList.Count != 0
                ? GetUnionTypeEx(memberTypeList, UnionReduction.Literal, new TypeAlias(symbol, null), null)
                : CreateComputedEnumType(symbol);
            if ((enumType.Flags & TypeFlags.Union) != 0)
            {
                enumType.Flags |= TypeFlags.EnumLiteral;
                enumType.Symbol = symbol;
            }
            links.DeclaredType = enumType;
        }
        return links.DeclaredType;
    }

    private EvaluatorResult GetEnumMemberValue(Node node)
    {
        ComputeEnumMemberValues(node.Parent!);
        var links = EnumMemberLinksOf(node);
        return new EvaluatorResult(links.Value, links.IsSyntacticallyString, links.ResolvedOtherFiles, false);
    }

    private LiteralType CreateComputedEnumType(Symbol symbol)
    {
        var regularType = NewLiteralType(TypeFlags.Enum, null, null);
        regularType.Symbol = symbol;
        var freshType = NewLiteralType(TypeFlags.Enum, null, regularType);
        freshType.Symbol = symbol;
        regularType.AsLiteralType().FreshType = freshType;
        freshType.AsLiteralType().FreshType = freshType;
        return regularType;
    }

    private Type GetDeclaredTypeOfEnumMember(Symbol symbol)
    {
        var links = DeclaredTypeLinksOf(symbol);
        if (links.DeclaredType is null)
        {
            var enumType = GetDeclaredTypeOfEnum(GetParentOfSymbol(symbol)!);
            links.DeclaredType ??= enumType;
        }
        return links.DeclaredType;
    }

    private void ComputeEnumMemberValues(Node node)
    {
        var nodeLinks = NodeLinksOf(node);
        if ((nodeLinks.Flags & NodeCheckFlags.EnumValuesComputed) == 0)
        {
            nodeLinks.Flags |= NodeCheckFlags.EnumValuesComputed;
            double? autoValue = 0;
            Node? previous = null;
            foreach (var member in node.Members())
            {
                var result = ComputeEnumMemberValue(member, autoValue, previous);
                var links = EnumMemberLinksOf(member);
                links.Value = result.Value;
                links.HasValue = true;
                links.IsSyntacticallyString = result.IsSyntacticallyString;
                links.ResolvedOtherFiles = result.ResolvedOtherFiles;
                autoValue = result.Value is double value ? value + 1 : null;
                previous = member;
            }
        }
    }

    private EvaluatorResult ComputeEnumMemberValue(Node member, double? autoValue, Node? previous)
    {
        var name = member.Name()!;
        if (IsComputedNonLiteralName(name))
            Error(name, Diagnostic.Computed_property_names_are_not_allowed_in_enums);
        else if (name.Kind == Kind.BigIntLiteral || TryGetTextOfPropertyName(name) is { } text &&
            text is not ("Infinity" or "-Infinity" or "NaN") && JsNumber.IsNumericLiteralName(text))
            Error(name, Diagnostic.An_enum_member_cannot_have_a_numeric_name);
        if (member.Initializer() is not null)
            return ComputeConstantEnumMemberValue(member);
        // In ambient non-const numeric enum declarations, enum members without initializers are
        // considered computed members (as opposed to having auto-incremented values).
        if ((member.Parent!.Flags & NodeFlags.Ambient) != 0 && !IsEnumConst(member.Parent))
            return default;
        // If the member declaration specifies no value, the member is considered a constant enum member.
        // If the member is the first member in the enum declaration, it is assigned the value zero.
        // Otherwise, it is assigned the value of the immediately preceding member plus one, and an error
        // occurs if the immediately preceding member is not a constant enum member.
        if (autoValue is null)
        {
            Error(name, Diagnostic.Enum_member_must_have_initializer);
            return default;
        }
        if (compilerOptions.GetIsolatedModules() && previous?.Initializer() is not null)
        {
            var value = GetEnumMemberValue(previous);
            if (value.Value is not double || value.ResolvedOtherFiles)
                Error(name, Diagnostic.Enum_member_following_a_non_literal_numeric_member_must_have_an_initializer_when_isolatedModules_is_enabled);
        }
        return new EvaluatorResult(autoValue.Value, false, false, false);
    }

    private EvaluatorResult ComputeConstantEnumMemberValue(Node member)
    {
        var declaration = member.Parent!;
        var isConstEnum = IsEnumConst(declaration);
        var initializer = member.Initializer()!;
        var result = Evaluate(initializer, member);
        if (result.Value is not null)
        {
            if (isConstEnum && result.Value is double number && !double.IsFinite(number))
                Error(initializer, double.IsNaN(number)
                    ? Diagnostic.X_const_enum_member_initializer_was_evaluated_to_disallowed_value_NaN
                    : Diagnostic.X_const_enum_member_initializer_was_evaluated_to_a_non_finite_value);
            if (compilerOptions.GetIsolatedModules() && result.Value is string && !result.IsSyntacticallyString)
                Error(initializer, Diagnostic.X_0_has_a_string_type_but_must_have_syntactically_recognizable_string_syntax_when_isolatedModules_is_enabled,
                    declaration.Name()!.Text + "." + member.Name()!.Text);
        }
        else if (isConstEnum)
            Error(initializer, Diagnostic.X_const_enum_member_initializers_must_be_constant_expressions);
        else if ((declaration.Flags & NodeFlags.Ambient) != 0)
            Error(initializer, Diagnostic.In_ambient_enum_declarations_member_initializer_must_be_constant_expression);
        else
            CheckTypeAssignableTo(CheckExpression(initializer), NumberType, initializer,
                Diagnostic.Type_0_is_not_assignable_to_type_1_as_required_for_computed_enum_member_values);
        return result;
    }

    // evaluator.NewEvaluator(c.evaluateEntity, ast.OEKParentheses)
    private EvaluatorResult Evaluate(Node expr, Node? location)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var isSyntacticallyString = false;
        var resolvedOtherFiles = false;
        var hasExternalReferences = false;
        expr = SkipOuterExpressions(expr, OuterExpressionKinds.Parentheses);
        switch (expr.Kind)
        {
            case Kind.PrefixUnaryExpression:
            {
                var result = Evaluate(expr.Expression()!, location);
                resolvedOtherFiles = result.ResolvedOtherFiles;
                hasExternalReferences = result.HasExternalReferences;
                if (result.Value is double value)
                {
                    switch (expr.OperatorKind)
                    {
                        case Kind.PlusToken:
                            return new EvaluatorResult(value, isSyntacticallyString, resolvedOtherFiles, hasExternalReferences);
                        case Kind.MinusToken:
                            return new EvaluatorResult(-value, isSyntacticallyString, resolvedOtherFiles, hasExternalReferences);
                        case Kind.TildeToken:
                            return new EvaluatorResult((double)~JsNumber.ToInt32(value), isSyntacticallyString, resolvedOtherFiles, hasExternalReferences);
                    }
                }
                break;
            }
            case Kind.BinaryExpression:
            {
                var left = Evaluate(expr.LeftSlot!, location);
                var right = Evaluate(expr.RightSlot!, location);
                var op = expr.OperatorTokenSlot!.Kind;
                isSyntacticallyString = (left.IsSyntacticallyString || right.IsSyntacticallyString) && op == Kind.PlusToken;
                resolvedOtherFiles = left.ResolvedOtherFiles || right.ResolvedOtherFiles;
                hasExternalReferences = left.HasExternalReferences || right.HasExternalReferences;
                if (left.Value is double l && right.Value is double r)
                {
                    double? number = op switch
                    {
                        Kind.BarToken => JsNumber.ToInt32(l) | JsNumber.ToInt32(r),
                        Kind.AmpersandToken => JsNumber.ToInt32(l) & JsNumber.ToInt32(r),
                        Kind.GreaterThanGreaterThanToken => JsNumber.ToInt32(l) >> (int)(JsNumber.ToUint32(r) & 31),
                        Kind.GreaterThanGreaterThanGreaterThanToken => JsNumber.ToUint32(l) >> (int)(JsNumber.ToUint32(r) & 31),
                        Kind.LessThanLessThanToken => JsNumber.ToInt32(l) << (int)(JsNumber.ToUint32(r) & 31),
                        Kind.CaretToken => JsNumber.ToInt32(l) ^ JsNumber.ToInt32(r),
                        Kind.AsteriskToken => l * r,
                        Kind.SlashToken => l / r,
                        Kind.PlusToken => l + r,
                        Kind.MinusToken => l - r,
                        Kind.PercentToken => JsNumber.Remainder(l, r),
                        Kind.AsteriskAsteriskToken => EnumPower.Pow(l, r),
                        _ => null,
                    };
                    if (number is not null)
                        return new EvaluatorResult(number.Value, isSyntacticallyString, resolvedOtherFiles, hasExternalReferences);
                }
                if (left.Value is string or double && right.Value is string or double && op == Kind.PlusToken)
                    return new EvaluatorResult(AnyToString(left.Value) + AnyToString(right.Value), isSyntacticallyString, resolvedOtherFiles, hasExternalReferences);
                break;
            }
            case Kind.StringLiteral:
            case Kind.NoSubstitutionTemplateLiteral:
                return new EvaluatorResult(expr.Text, true, false, false);
            case Kind.TemplateExpression:
                return EvaluateTemplateExpression(expr, location);
            case Kind.NumericLiteral:
                return new EvaluatorResult(JsNumber.FromString(expr.Text), false, false, false);
            case Kind.Identifier:
                return EvaluateEntity(expr, location);
            case Kind.ElementAccessExpression:
            case Kind.PropertyAccessExpression:
                if (IsEntityNameExpression(expr.Expression()!))
                    return EvaluateEntity(expr, location);
                break;
        }
        return new EvaluatorResult(null, isSyntacticallyString, resolvedOtherFiles, hasExternalReferences);
    }

    private EvaluatorResult EvaluateTemplateExpression(Node expr, Node? location)
    {
        var sb = new StringBuilder(GetTemplateHeadText(expr));
        var resolvedOtherFiles = false;
        var hasExternalReferences = false;
        foreach (var span in GetTemplateSpans(expr))
        {
            var spanResult = Evaluate(span.Expression()!, location);
            if (spanResult.Value is null)
                return new EvaluatorResult(null, true, false, false);
            sb.Append(AnyToString(spanResult.Value)).Append(GetTemplateSpanLiteralText(span));
            resolvedOtherFiles = resolvedOtherFiles || spanResult.ResolvedOtherFiles;
            hasExternalReferences = hasExternalReferences || spanResult.HasExternalReferences;
        }
        return new EvaluatorResult(sb.ToString(), true, resolvedOtherFiles, hasExternalReferences);
    }

    internal static string AnyToString(object? v) => v switch
    {
        string s => s,
        double d => JsNumber.ToString(d),
        bool b => b ? "true" : "false",
        PseudoBigInt p => p.ToString(),
        _ => throw new InvalidOperationException("Unhandled case in AnyToString"),
    };

    private EvaluatorResult EvaluateEntity(Node expr, Node? location)
    {
        switch (expr.Kind)
        {
            case Kind.Identifier:
            case Kind.PropertyAccessExpression:
            {
                var symbol = ResolveEntityName(expr, SymbolFlags.Value, true, false, null);
                if (symbol is null)
                    return default;
                if (expr.Kind == Kind.Identifier && expr.Text is "Infinity" or "NaN" && symbol == GetGlobalSymbol(expr.Text, SymbolFlags.Value))
                {
                    // Technically we resolved a global lib file here, but the decision to treat this as numeric
                    // is more predicated on the fact that the single-file resolution *didn't* resolve to a
                    // different meaning of `Infinity` or `NaN`. Transpilers handle this no problem.
                    return new EvaluatorResult(JsNumber.FromString(expr.Text), false, false, false);
                }
                if ((symbol.Flags & SymbolFlags.EnumMember) != 0)
                    return location is not null ? EvaluateEnumMember(expr, symbol, location) : GetEnumMemberValue(symbol.ValueDeclaration!);
                if (IsConstantVariable(symbol))
                {
                    var declaration = symbol.ValueDeclaration;
                    if (declaration is not null && IsVariableDeclaration(declaration) && declaration.Type() is null && declaration.Initializer() is not null &&
                        (location is null || declaration != location && IsBlockScopedNameDeclaredBeforeUse(declaration, location)))
                    {
                        var result = Evaluate(declaration.Initializer()!, declaration);
                        if (location is not null && GetSourceFileOfNode(location) != GetSourceFileOfNode(declaration))
                            return new EvaluatorResult(result.Value, false, true, true);
                        return result with { HasExternalReferences = true };
                    }
                }
                return default;
            }
            case Kind.ElementAccessExpression:
            {
                var root = expr.Expression()!;
                var argument = expr.ArgumentExpression();
                if (IsEntityNameExpression(root) && argument is not null && IsStringLiteralLike(argument))
                {
                    var rootSymbol = ResolveEntityName(root, SymbolFlags.Value, true, false, null);
                    if (rootSymbol is not null && (rootSymbol.Flags & SymbolFlags.Enum) != 0)
                    {
                        var member = rootSymbol.Exports?.Get(argument.Text);
                        if (member is not null && (member.Flags & SymbolFlags.EnumMember) != 0)
                            return location is not null ? EvaluateEnumMember(expr, member, location) : GetEnumMemberValue(member.ValueDeclaration!);
                    }
                }
                return default;
            }
        }
        return default;
    }

    private EvaluatorResult EvaluateEnumMember(Node expr, Symbol symbol, Node location)
    {
        var declaration = symbol.ValueDeclaration;
        if (declaration is null || declaration == location)
        {
            Error(expr, Diagnostic.Property_0_is_used_before_being_assigned, SymbolToString(symbol));
            return default;
        }
        if (!IsBlockScopedNameDeclaredBeforeUse(declaration, location))
        {
            Error(expr, Diagnostic.A_member_initializer_in_a_enum_declaration_cannot_reference_members_declared_after_it_including_members_defined_in_other_enums);
            return new EvaluatorResult(0.0, false, false, false);
        }
        var value = GetEnumMemberValue(declaration);
        if (location.Parent != declaration.Parent)
            return value with { HasExternalReferences = true };
        return value;
    }

    // isBlockScopedNameDeclaredBeforeUse: Checker.NameResolution.cs.

    internal static bool IsConstantVariable(Symbol symbol) =>
        (symbol.Flags & SymbolFlags.Variable) != 0 && (GetDeclarationNodeFlagsFromSymbol(symbol) & NodeFlags.Constant) != 0;

    private Type GetDeclaredTypeOfAlias(Symbol symbol)
    {
        var links = DeclaredTypeLinksOf(symbol);
        return links.DeclaredType ??= GetDeclaredTypeOfSymbol(ResolveAlias(symbol));
    }

    // ---- base types --------------------------------------------------------------------------

    internal static IndexInfo? FindIndexInfo(IReadOnlyList<IndexInfo>? indexInfos, Type keyType)
    {
        foreach (var info in indexInfos ?? [])
        {
            if (info.KeyType == keyType)
                return info;
        }
        return null;
    }

    internal IReadOnlyList<Type> GetBaseTypes(Type t)
    {
        if ((t.ObjectFlags & (ObjectFlags.ClassOrInterface | ObjectFlags.Tuple)) == 0)
            return [];
        var data = t.AsInterfaceType()!;
        if (!data.BaseTypesResolved)
        {
            if (!PushTypeResolution(t, TypeSystemPropertyName.ResolvedBaseTypes))
                return data.ResolvedBaseTypes ?? [];
            if ((t.ObjectFlags & ObjectFlags.Tuple) != 0)
            {
                data.ResolvedBaseTypes = [GetTupleBaseType(t)];
            }
            else if ((t.Symbol!.Flags & (SymbolFlags.Class | SymbolFlags.Interface)) != 0)
            {
                if ((t.Symbol.Flags & SymbolFlags.Class) != 0)
                    ResolveBaseTypesOfClass(t);
                if ((t.Symbol.Flags & SymbolFlags.Interface) != 0)
                    ResolveBaseTypesOfInterface(t);
            }
            if (!PopTypeResolution() && t.Symbol?.Declarations is { } declarations)
            {
                foreach (var declaration in declarations)
                {
                    if (IsClassDeclaration(declaration) || IsInterfaceDeclaration(declaration))
                    {
                        RecordCircularTypeFailure(declaration, $"base type of '{t.Symbol.Name}'");
                        Error(declaration, Diagnostic.Type_0_recursively_references_itself_as_a_base_type, TypeToStringEx(t, null, TypeFormatFlags.WriteArrayAsGenericType));
                    }
                }
            }
            t.ObjectFlags &= ~ObjectFlags.MembersResolved;
            data.BaseTypesResolved = true;
        }
        return data.ResolvedBaseTypes ?? [];
    }

    private Type GetTupleBaseType(Type t)
    {
        var tuple = t.AsTupleType();
        var typeParameters = tuple.TypeParameters();
        var elementTypes = new List<Type>(typeParameters.Count);
        for (var i = 0; i < typeParameters.Count; i++)
            elementTypes.Add((tuple.ElementInfos[i].Flags & ElementFlags.Variadic) != 0 ? GetIndexedAccessType(typeParameters[i], NumberType) : typeParameters[i]);
        return CreateArrayTypeEx(GetUnionType(elementTypes), tuple.Readonly);
    }

    private void ResolveBaseTypesOfClass(Type t)
    {
        var baseConstructorType = GetApparentType(GetBaseConstructorTypeOfClass(t));
        if ((baseConstructorType.Flags & (TypeFlags.Object | TypeFlags.Intersection | TypeFlags.Any)) == 0)
            return;
        var baseTypeNode = GetBaseTypeNodeOfClass(t)!;
        Type baseType;
        var originalBaseType = baseConstructorType.Symbol is not null ? GetDeclaredTypeOfSymbol(baseConstructorType.Symbol) : null;
        if (baseConstructorType.Symbol is not null && (baseConstructorType.Symbol.Flags & SymbolFlags.Class) != 0 && AreAllOuterTypeParametersApplied(originalBaseType!))
        {
            baseType = GetTypeFromClassOrInterfaceReference(baseTypeNode, baseConstructorType.Symbol);
        }
        else if ((baseConstructorType.Flags & TypeFlags.Any) != 0)
        {
            baseType = baseConstructorType;
        }
        else
        {
            var constructors = GetInstantiatedConstructorsForTypeArguments(baseConstructorType, baseTypeNode.TypeArguments(), baseTypeNode);
            if (constructors.Count == 0)
            {
                Error(baseTypeNode.Expression(), Diagnostic.No_base_constructor_has_the_specified_number_of_type_arguments);
                return;
            }
            baseType = GetReturnTypeOfSignature(constructors[0]);
        }
        if (IsErrorType(baseType))
            return;
        var reducedBaseType = GetReducedType(baseType);
        if (!IsValidBaseType(reducedBaseType))
        {
            Error(baseTypeNode.Expression(), Diagnostic.Base_constructor_return_type_0_is_not_an_object_type_or_intersection_of_object_types_with_statically_known_members, TypeToString(reducedBaseType));
            return;
        }
        if (t == reducedBaseType || HasBaseType(reducedBaseType, t))
        {
            RecordCircularTypeFailure(t.Symbol!.ValueDeclaration, $"base type of '{t.Symbol!.Name}'");
            Error(t.Symbol!.ValueDeclaration, Diagnostic.Type_0_recursively_references_itself_as_a_base_type, TypeToString(t));
            return;
        }
        t.AsInterfaceType()!.ResolvedBaseTypes = [reducedBaseType];
    }

    internal static Node? GetBaseTypeNodeOfClass(Type t)
    {
        var decl = GetClassLikeDeclarationOfSymbol(t.Symbol!);
        return decl is not null ? GetClassExtendsHeritageElement(decl) : null;
    }

    private List<Signature> GetInstantiatedConstructorsForTypeArguments(Type t, IReadOnlyList<Node> typeArgumentNodes, Node location)
    {
        var signatures = GetConstructorsForTypeArguments(t, typeArgumentNodes, location);
        var typeArguments = GetTypeArgumentsFromNodes(typeArgumentNodes);
        return [.. signatures.Select(sig => sig.TypeParameters is { Count: > 0 } ? GetSignatureInstantiation(sig, typeArguments, false, null) : sig)];
    }

    private List<Signature> GetConstructorsForTypeArguments(Type t, IReadOnlyList<Node> typeArgumentNodes, Node location)
    {
        var typeArgCount = typeArgumentNodes.Count;
        return [.. GetSignaturesOfType(t, SignatureKind.Construct).Where(sig =>
            GetTypeArgumentArity(sig.TypeParameters).Accepts(typeArgCount))];
    }

    private void ResolveBaseTypesOfInterface(Type t)
    {
        var data = t.AsInterfaceType()!;
        foreach (var declaration in t.Symbol!.Declarations ?? [])
        {
            if (IsInterfaceDeclaration(declaration))
            {
                foreach (var node in GetExtendsHeritageClauseElements(declaration))
                {
                    var baseType = GetReducedType(GetTypeFromTypeNode(node));
                    if (!IsErrorType(baseType))
                    {
                        if (IsValidBaseType(baseType))
                        {
                            if (t != baseType && !HasBaseType(baseType, t))
                                (data.ResolvedBaseTypes ??= []).Add(baseType);
                            else
                            {
                                RecordCircularTypeFailure(declaration, $"base type of '{t.Symbol!.Name}'");
                                Error(declaration, Diagnostic.Type_0_recursively_references_itself_as_a_base_type, TypeToStringEx(t, null, TypeFormatFlags.WriteArrayAsGenericType));
                            }
                        }
                        else
                            Error(node, Diagnostic.An_interface_can_only_extend_an_object_type_or_intersection_of_object_types_with_statically_known_members);
                    }
                }
            }
        }
    }

    private bool AreAllOuterTypeParametersApplied(Type t)
    {
        var outerTypeParameters = t.AsInterfaceType()!.OuterTypeParameters();
        if (outerTypeParameters.Count != 0)
        {
            var last = outerTypeParameters.Count - 1;
            var typeArguments = GetTypeArguments(t);
            return outerTypeParameters[last].Symbol != typeArguments[last].Symbol;
        }
        return true;
    }

    internal bool IsValidBaseType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.TypeParameter) != 0)
        {
            var constraint = GetBaseConstraintOfType(t);
            if (constraint is not null)
                return IsValidBaseType(constraint);
        }
        return (t.Flags & (TypeFlags.Object | TypeFlags.NonPrimitive | TypeFlags.Any)) != 0 && !IsGenericMappedType(t) ||
            (t.Flags & TypeFlags.Intersection) != 0 && t.Types().All(IsValidBaseType);
    }

    internal bool HasBaseType(Type t, Type checkBase)
    {
        var visited = new HashSet<Type>();
        bool Check(Type t1)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if ((t1.ObjectFlags & (ObjectFlags.ClassOrInterface | ObjectFlags.Reference)) != 0)
            {
                var target = GetTargetType(t1);
                if (target == checkBase)
                    return true;
                return visited.Add(target) && GetBaseTypes(target).Any(Check);
            }
            if ((t1.Flags & TypeFlags.Intersection) != 0)
                return visited.Add(t1) && t1.Types().Any(Check);
            return false;
        }
        return Check(t);
    }

    internal static Type GetTargetType(Type t) => (t.ObjectFlags & ObjectFlags.Reference) != 0 ? t.Target()! : t;

    internal Type GetTypeWithThisArgument(Type t, Type? thisArgument, bool needApparentType)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.ObjectFlags & ObjectFlags.Reference) != 0)
        {
            var target = t.Target()!;
            var typeArguments = GetTypeArguments(t);
            if (target.AsInterfaceType()!.TypeParameters().Count == typeArguments.Count)
            {
                thisArgument ??= target.AsInterfaceType()!.ThisType!;
                return CreateTypeReference(target, [.. typeArguments, thisArgument]);
            }
            return t;
        }
        if ((t.Flags & TypeFlags.Intersection) != 0)
        {
            var types = t.Types();
            var newTypes = SameMap(types, u => GetTypeWithThisArgument(u, thisArgument, needApparentType));
            if (ReferenceEquals(newTypes, types))
                return t;
            return GetIntersectionType(newTypes);
        }
        return needApparentType ? GetApparentType(t) : t;
    }

    private static SymbolTable? AddInheritedMembers(SymbolTable? symbols, IReadOnlyList<Symbol> baseSymbols)
    {
        foreach (var b in baseSymbols)
        {
            if (IsInheritedMember(symbols, b))
            {
                symbols ??= new SymbolTable();
                symbols.Set(b.Name, b);
            }
        }
        return symbols;
    }

    private static bool IsInheritedMember(SymbolTable? symbols, Symbol b)
    {
        if (IsStaticPrivateIdentifierProperty(b))
            return false;
        var s = symbols?.Get(b.Name);
        return s is null || (s.Flags & SymbolFlags.Value) == 0;
    }

    private static bool IsStaticPrivateIdentifierProperty(Symbol s) =>
        s.ValueDeclaration is { } declaration && IsPrivateIdentifierClassElementDeclaration(declaration) && IsStatic(declaration);

    private static bool IsPrivateIdentifierClassElementDeclaration(Node node) =>
        (IsPropertyDeclaration(node) || IsMethodOrAccessor(node)) && IsPrivateIdentifier(node.Name());

    private static bool IsMethodOrAccessor(Node node) => node.Kind is Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor;

    internal InterfaceType ResolveDeclaredMembers(Type t)
    {
        var d = t.AsInterfaceType()!;
        if (!d.DeclaredMembersResolved)
        {
            var members = GetMembersOfSymbol(t.Symbol!);
            d.DeclaredMembersResolved = true;
            d.DeclaredMembers = members;
            d.DeclaredCallSignatures = GetSignaturesOfSymbol(members.Get(InternalSymbolName.Call));
            d.DeclaredConstructSignatures = GetSignaturesOfSymbol(members.Get(InternalSymbolName.New));
            d.DeclaredIndexInfos = GetIndexInfosOfSymbol(t.Symbol!);
        }
        return d;
    }

    internal List<IndexInfo>? GetIndexInfosOfSymbol(Symbol symbol)
    {
        var indexSymbol = GetIndexSymbol(symbol);
        if (indexSymbol is not null)
            return GetIndexInfosOfIndexSymbol(indexSymbol, [.. GetMembersOfSymbol(symbol).All().Select(static pair => pair.Value)]);
        return null;
    }

    private List<IndexInfo> GetIndexInfosOfIndexSymbol(Symbol indexSymbol, List<Symbol> siblingSymbols)
    {
        var indexInfos = new List<IndexInfo>();
        var computed = TypeFlags.None;
        var writable = TypeFlags.None;
        var propertySymbols = new List<Symbol>();
        foreach (var declaration in indexSymbol.Declarations ?? [])
        {
            if (declaration.Kind == Kind.IndexSignature)
            {
                var parameters = declaration.Parameters();
                var returnTypeNode = declaration.Type();
                if (parameters.Count == 1)
                {
                    var typeNode = parameters[0].Type();
                    if (typeNode is not null)
                    {
                        var valueType = returnTypeNode is not null ? GetTypeFromTypeNode(returnTypeNode) : AnyType;
                        ForEachType(GetTypeFromTypeNode(typeNode), keyType =>
                        {
                            if (IsValidIndexKeyType(keyType) && FindIndexInfo(indexInfos, keyType) is null)
                                indexInfos.Add(NewIndexInfo(keyType, valueType, HasSyntacticModifier(declaration, ModifierFlags.Readonly), declaration, null));
                        });
                    }
                }
            }
            else if (HasLateBindableIndexSignature(declaration))
            {
                var declName = IsBinaryExpression(declaration) ? declaration.LeftSlot! : declaration.Name()!;
                var keyType = IsElementAccessExpression(declName) ? CheckExpressionCached(declName.ArgumentExpression()!) : CheckComputedPropertyName(declName);
                if (FindIndexInfo(indexInfos, keyType) is not null)
                    continue;
                var kind = ComputedIndexKind(keyType);
                if (kind != TypeFlags.None)
                {
                    computed |= kind;
                    if (!HasSyntacticModifier(declaration, ModifierFlags.Readonly))
                        writable |= kind;
                    propertySymbols.Add(declaration.Symbol()!);
                }
            }
        }
        if (computed != TypeFlags.None)
        {
            foreach (var sym in siblingSymbols)
            {
                if (sym != indexSymbol)
                    propertySymbols.Add(sym);
            }
            AppendComputedIndexes(indexInfos, propertySymbols, computed, writable);
        }
        return indexInfos;
    }

    // A computed key contributes to one index. Keys spanning several domains
    // use the string index. Test number first, as for an any-typed key.
    internal TypeFlags ComputedIndexKind(Type keyType)
    {
        if (!IsTypeAssignableTo(keyType, stringNumberSymbolType))
            return TypeFlags.None;
        if (IsTypeAssignableTo(keyType, NumberType))
            return TypeFlags.Number;
        return IsTypeAssignableTo(keyType, EsSymbolType) ? TypeFlags.ESSymbol : TypeFlags.String;
    }

    // Explicit signatures take precedence. A single writable declaration
    // makes its whole index writable. Preserve the order used by type display.
    internal void AppendComputedIndexes(List<IndexInfo> indexes, IReadOnlyList<Symbol> properties, TypeFlags computed, TypeFlags writable)
    {
        Append(StringType);
        Append(NumberType);
        Append(EsSymbolType);

        void Append(Type key)
        {
            if ((computed & key.Flags) != 0 && FindIndexInfo(indexes, key) is null)
                indexes.Add(GetObjectLiteralIndexInfo((writable & key.Flags) == 0, properties, key));
        }
    }

    internal IndexInfo GetObjectLiteralIndexInfo(bool isReadonly, IReadOnlyList<Symbol> properties, Type keyType)
    {
        var propTypes = new List<Type>();
        var components = new List<Node>();
        foreach (var prop in properties)
        {
            if (keyType == StringType && !IsSymbolWithSymbolName(prop) ||
                keyType == NumberType && IsSymbolWithNumericName(prop) ||
                keyType == EsSymbolType && IsSymbolWithSymbolName(prop))
            {
                propTypes.Add(GetTypeOfSymbol(prop));
                if (IsSymbolWithComputedName(prop))
                    components.Add(prop.Declarations![0]);
            }
        }
        var unionType = propTypes.Count != 0 ? GetUnionTypeEx(propTypes, UnionReduction.Subtype, null, null) : UndefinedType;
        return NewIndexInfo(keyType, unionType, isReadonly, null, components.Count != 0 ? components : null);
    }

    private bool IsSymbolWithSymbolName(Symbol symbol)
    {
        if (IsKnownSymbol(symbol))
            return true;
        if (symbol.Declarations is { Count: > 0 } declarations)
        {
            var name = declarations[0].Name();
            return name is not null && IsComputedPropertyName(name) && IsTypeAssignableToKind(CheckComputedPropertyName(name), TypeFlags.ESSymbol);
        }
        return false;
    }

    private static bool IsKnownSymbol(Symbol symbol) => symbol.Name.StartsWith(InternalSymbolName.Prefix + "@", StringComparison.Ordinal);

    private bool IsSymbolWithNumericName(Symbol symbol)
    {
        if (JsNumber.IsNumericLiteralName(symbol.Name))
            return true;
        if (symbol.Declarations is { Count: > 0 } declarations)
        {
            var name = declarations[0].Name();
            return name is not null && IsNumericName(name);
        }
        return false;
    }

    private static bool IsSymbolWithComputedName(Symbol symbol) =>
        symbol.Declarations is { Count: > 0 } declarations && declarations[0].Name() is { } name && IsComputedPropertyName(name);

    internal bool IsNumericName(Node name) => name.Kind switch
    {
        Kind.ComputedPropertyName => IsNumericComputedName(name),
        Kind.Identifier or Kind.NumericLiteral or Kind.StringLiteral => JsNumber.IsNumericLiteralName(name.Text),
        _ => false,
    };

    private bool IsNumericComputedName(Node name) => IsTypeAssignableToKind(CheckComputedPropertyName(name), TypeFlags.NumberLike);

    internal bool IsValidIndexKeyType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return (t.Flags & (TypeFlags.String | TypeFlags.Number | TypeFlags.ESSymbol)) != 0 ||
            IsPatternLiteralType(t) ||
            (t.Flags & TypeFlags.Intersection) != 0 && !IsGenericType(t) && t.Types().Any(IsValidIndexKeyType);
    }

    private Symbol? GetIndexSymbol(Symbol symbol) => GetMembersOfSymbol(symbol).Get(InternalSymbolName.Index);
}
