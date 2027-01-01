// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// getPropertyTypeForIndexType, getIndexNodeForAccessExpression, errorIfWritingToReadonlyIndex,
// getSuggestionForNonexistentProperty, getSuggestionForNonexistentIndexSignature; and
// tsc/internal/checker/utilities.go: tryGetPropertyAccessOrIdentifierToString.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. This replaces wave 1's version, which computed the same types
// without reporting. Not translated: deprecation suggestions and JS literal types.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private Type? GetPropertyTypeForIndexType(Type originalObjectType, Type objectType, Type indexType, Type fullIndexType, Node? accessNode, AccessFlags accessFlags)
    {
        var accessExpression = accessNode is not null && IsElementAccessExpression(accessNode) ? accessNode : null;
        var propName = "";
        var hasPropName = false;
        if (!(accessNode is not null && IsPrivateIdentifier(accessNode)))
        {
            propName = GetPropertyNameFromIndex(indexType, accessNode);
            hasPropName = propName != InternalSymbolName.Missing;
        }
        if (hasPropName)
        {
            if ((accessFlags & AccessFlags.Contextual) != 0)
                return GetTypeOfPropertyOfContextualType(objectType, propName) ?? AnyType;
            var prop = GetPropertyOfType(objectType, propName);
            if (prop is not null)
            {
                if (accessExpression is not null)
                {
                    MarkPropertyAsReferenced(prop, accessExpression, accessExpression.Expression()!, objectType.Symbol);
                    if (IsAssignmentToReadonlyEntity(accessExpression, prop, GetAssignmentTargetKind(accessExpression)))
                    {
                        Error(accessExpression.ArgumentExpression(), Diagnostic.Cannot_assign_to_0_because_it_is_a_read_only_property, SymbolToString(prop));
                        return null;
                    }
                    if ((accessFlags & AccessFlags.CacheSymbol) != 0)
                        resolvedSymbols.Set(accessNode!.Id, prop);
                    if (IsThisPropertyAccessInConstructor(accessExpression, prop))
                        return autoType;
                }
                var propType = (accessFlags & AccessFlags.Writing) != 0 ? GetWriteTypeOfSymbol(prop) : GetTypeOfSymbol(prop);
                if (accessExpression is not null && GetAssignmentTargetKind(accessExpression) != AssignmentKind.Definite)
                    return GetFlowTypeOfReference(accessExpression, propType);
                if (accessNode is not null && accessNode.Kind == Kind.IndexedAccessType && ContainsMissingType(propType))
                    return GetUnionType([propType, UndefinedType]);
                return propType;
            }
            if (EveryType(objectType, IsTupleType) && JsNumber.IsNumericLiteralName(propName))
            {
                var index = JsNumber.FromString(propName);
                if (accessNode is not null && EveryType(objectType, static u => (u.TargetTupleType().CombinedFlags & ElementFlags.Variable) == 0) &&
                    (accessFlags & AccessFlags.AllowMissing) == 0)
                {
                    var indexNode = GetIndexNodeForAccessExpression(accessNode);
                    if (IsTupleType(objectType))
                    {
                        if (index < 0)
                        {
                            Error(indexNode, Diagnostic.A_tuple_type_cannot_be_indexed_with_a_negative_value);
                            return UndefinedType;
                        }
                        Error(indexNode, Diagnostic.Tuple_type_0_of_length_1_has_no_element_at_index_2, TypeToString(objectType), GetTypeReferenceArity(objectType), propName);
                    }
                    else
                    {
                        Error(indexNode, Diagnostic.Property_0_does_not_exist_on_type_1, propName, TypeToString(objectType));
                    }
                }
                if (index >= 0)
                {
                    ErrorIfWritingToReadonlyIndex(GetIndexInfoOfType(objectType, NumberType), objectType, accessExpression);
                    return GetTupleElementTypeOutOfStartCount(objectType, index, (accessFlags & AccessFlags.IncludeUndefined) != 0 ? missingType : null);
                }
            }
        }
        if ((indexType.Flags & TypeFlags.Nullable) == 0 && IsTypeAssignableToKind(indexType, TypeFlags.StringLike | TypeFlags.NumberLike | TypeFlags.ESSymbolLike))
        {
            if ((objectType.Flags & (TypeFlags.Any | TypeFlags.Never)) != 0)
                return objectType;
            // If no index signature is applicable, we default to the string index signature. In effect, this means the string
            // index signature applies even when accessing with a symbol-like type.
            var indexInfo = GetApplicableIndexInfo(objectType, indexType) ?? GetIndexInfoOfType(objectType, StringType);
            if (indexInfo is not null)
            {
                if ((accessFlags & AccessFlags.NoIndexSignatures) != 0 && indexInfo.KeyType != NumberType)
                {
                    if (accessExpression is not null)
                    {
                        if ((accessFlags & AccessFlags.Writing) != 0)
                            Error(accessExpression, Diagnostic.Type_0_is_generic_and_can_only_be_indexed_for_reading, TypeToString(originalObjectType));
                        else
                            Error(accessExpression, Diagnostic.Type_0_cannot_be_used_to_index_type_1, TypeToString(indexType), TypeToString(originalObjectType));
                    }
                    return null;
                }
                if (accessNode is not null && indexInfo.KeyType == StringType && !IsTypeAssignableToKind(indexType, TypeFlags.String | TypeFlags.Number))
                {
                    var indexNode = GetIndexNodeForAccessExpression(accessNode);
                    Error(indexNode, Diagnostic.Type_0_cannot_be_used_as_an_index_type, TypeToString(indexType));
                    return (accessFlags & AccessFlags.IncludeUndefined) != 0 ? GetUnionType([indexInfo.ValueType, missingType]) : indexInfo.ValueType;
                }
                ErrorIfWritingToReadonlyIndex(indexInfo, objectType, accessExpression);
                // When accessing an enum object with its own type,
                // e.g. E[E.A] for enum E { A }, undefined shouldn't
                // be included in the result type
                if ((accessFlags & AccessFlags.IncludeUndefined) != 0 &&
                    !(objectType.Symbol is not null && (objectType.Symbol.Flags & (SymbolFlags.RegularEnum | SymbolFlags.ConstEnum)) != 0 &&
                      indexType.Symbol is not null && (indexType.Flags & TypeFlags.EnumLiteral) != 0 && GetParentOfSymbol(indexType.Symbol) == objectType.Symbol))
                    return GetUnionType([indexInfo.ValueType, missingType]);
                return indexInfo.ValueType;
            }
            if ((indexType.Flags & TypeFlags.Never) != 0)
                return NeverType;
            if (accessExpression is not null && !IsConstEnumObjectType(objectType))
            {
                if (IsObjectLiteralType(objectType))
                {
                    if (noImplicitAny && (indexType.Flags & (TypeFlags.StringLiteral | TypeFlags.NumberLiteral)) != 0)
                    {
                        AddDiagnostic(CreateDiagnosticForNode(accessExpression, Diagnostic.Property_0_does_not_exist_on_type_1, LiteralValueText(indexType), TypeToString(objectType)));
                        return UndefinedType;
                    }
                    if ((indexType.Flags & (TypeFlags.Number | TypeFlags.String)) != 0)
                        return GetUnionType([.. ((StructuredType)objectType).GetProperties().Select(GetTypeOfSymbol), UndefinedType]);
                }
                if (objectType.Symbol == globalThisSymbol && hasPropName && globalThisSymbol.Exports?.Get(propName) is { } globalProp && (globalProp.Flags & SymbolFlags.BlockScoped) != 0)
                {
                    Error(accessExpression, Diagnostic.Property_0_does_not_exist_on_type_1, propName, TypeToString(objectType));
                }
                else if (noImplicitAny && (accessFlags & AccessFlags.SuppressNoImplicitAnyError) == 0)
                {
                    if (hasPropName && TypeHasStaticProperty(propName, objectType))
                    {
                        var typeName = TypeToString(objectType);
                        Error(accessExpression, Diagnostic.Property_0_does_not_exist_on_type_1_Did_you_mean_to_access_the_static_member_2_instead, propName, typeName,
                            typeName + "[" + GetTextOfNode(accessExpression.ArgumentExpression()!) + "]");
                    }
                    else if (GetIndexTypeOfType(objectType, NumberType) is not null)
                    {
                        Error(accessExpression.ArgumentExpression(), Diagnostic.Element_implicitly_has_an_any_type_because_index_expression_is_not_of_type_number);
                    }
                    else
                    {
                        var suggestion = hasPropName ? GetSuggestionForNonexistentProperty(propName, objectType) : "";
                        if (suggestion != "")
                        {
                            Error(accessExpression.ArgumentExpression(), Diagnostic.Property_0_does_not_exist_on_type_1_Did_you_mean_2, propName, TypeToString(objectType), suggestion);
                        }
                        else
                        {
                            suggestion = GetSuggestionForNonexistentIndexSignature(objectType, accessExpression, indexType);
                            if (suggestion != "")
                            {
                                Error(accessExpression, Diagnostic.Element_implicitly_has_an_any_type_because_type_0_has_no_index_signature_Did_you_mean_to_call_1, TypeToString(objectType), suggestion);
                            }
                            else
                            {
                                CheckerDiagnostic? diagnostic = null;
                                if ((indexType.Flags & TypeFlags.EnumLiteral) != 0)
                                    diagnostic = NewDiagnosticForNode(accessExpression, Diagnostic.Property_0_does_not_exist_on_type_1, "[" + TypeToString(indexType) + "]", TypeToString(objectType));
                                else if ((indexType.Flags & TypeFlags.UniqueESSymbol) != 0)
                                    diagnostic = NewDiagnosticForNode(accessExpression, Diagnostic.Property_0_does_not_exist_on_type_1, "[" + SymbolToString(indexType.Symbol!) + "]", TypeToString(objectType));
                                else if ((indexType.Flags & (TypeFlags.StringLiteral | TypeFlags.NumberLiteral)) != 0)
                                    diagnostic = NewDiagnosticForNode(accessExpression, Diagnostic.Property_0_does_not_exist_on_type_1, LiteralValueText(indexType), TypeToString(objectType));
                                else if ((indexType.Flags & (TypeFlags.Number | TypeFlags.String)) != 0)
                                    diagnostic = NewDiagnosticForNode(accessExpression, Diagnostic.No_index_signature_with_a_parameter_of_type_0_was_found_on_type_1, TypeToString(indexType), TypeToString(objectType));
                                AddDiagnostic(NewDiagnosticChainForNode(diagnostic, accessExpression, Diagnostic.Element_implicitly_has_an_any_type_because_expression_of_type_0_can_t_be_used_to_index_type_1,
                                    TypeToString(fullIndexType), TypeToString(objectType)));
                            }
                        }
                    }
                }
                return null;
            }
        }
        if ((accessFlags & AccessFlags.AllowMissing) != 0 && IsObjectLiteralType(objectType))
            return UndefinedType;
        if (accessNode is not null)
        {
            var indexNode = GetIndexNodeForAccessExpression(accessNode);
            if (indexNode.Kind != Kind.BigIntLiteral && (indexType.Flags & (TypeFlags.StringLiteral | TypeFlags.NumberLiteral)) != 0)
                Error(indexNode, Diagnostic.Property_0_does_not_exist_on_type_1, LiteralValueText(indexType), TypeToString(objectType));
            else if ((indexType.Flags & (TypeFlags.String | TypeFlags.Number)) != 0)
                Error(indexNode, Diagnostic.Type_0_has_no_matching_index_signature_for_type_1, TypeToString(objectType), TypeToString(indexType));
            else
                Error(indexNode, Diagnostic.Type_0_cannot_be_used_as_an_index_type, indexNode.Kind == Kind.BigIntLiteral ? "bigint" : TypeToString(indexType));
        }
        if (IsTypeAny(indexType))
            return indexType;
        return null;
    }

    // The value of a string or number literal type as the message argument prints it (Go's %v).
    private static string LiteralValueText(Type t) => t.AsLiteralType().Value switch
    {
        double number => JsNumber.ToString(number),
        var value => value?.ToString() ?? "",
    };

    private static Node GetIndexNodeForAccessExpression(Node accessNode) => accessNode.Kind switch
    {
        Kind.ElementAccessExpression => accessNode.ArgumentExpression()!,
        Kind.IndexedAccessType => accessNode.ExpressionSlot!,
        Kind.ComputedPropertyName => accessNode.Expression()!,
        _ => accessNode,
    };

    private void ErrorIfWritingToReadonlyIndex(IndexInfo? indexInfo, Type objectType, Node? accessExpression)
    {
        if (indexInfo is { IsReadonly: true } && accessExpression is not null && (IsAssignmentTarget(accessExpression) || IsDeleteTarget(accessExpression)))
            Error(accessExpression, Diagnostic.Index_signature_in_type_0_only_permits_reading, TypeToString(objectType));
    }

    private string GetSuggestionForNonexistentProperty(string name, Type containingType) =>
        GetSpellingSuggestionForName(name, GetPropertiesOfType(containingType), SymbolFlags.Value)?.Name ?? "";

    private string GetSuggestionForNonexistentIndexSignature(Type objectType, Node expr, Type keyedType)
    {
        // check if object type has setter or getter
        bool HasProp(string name)
        {
            var prop = GetPropertyOfObjectType(objectType, name);
            if (prop is not null)
            {
                var s = GetSingleCallSignature(GetTypeOfSymbol(prop));
                return s is not null && GetMinArgumentCount(s) >= 1 && IsTypeAssignableTo(keyedType, GetTypeAtPosition(s, 0));
            }
            return false;
        }
        var suggestedMethod = IsAssignmentTarget(expr) ? "set" : "get";
        if (!HasProp(suggestedMethod))
            return "";
        var suggestion = TryGetPropertyAccessOrIdentifierToString(expr.Expression()!);
        return suggestion == "" ? suggestedMethod : suggestion + "." + suggestedMethod;
    }

    private static string TryGetPropertyAccessOrIdentifierToString(Node expr)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (expr.Kind)
        {
            case Kind.PropertyAccessExpression:
            {
                var baseStr = TryGetPropertyAccessOrIdentifierToString(expr.Expression()!);
                if (baseStr != "")
                    return baseStr + "." + EntityNameToString(expr.Name()!);
                break;
            }
            case Kind.ElementAccessExpression:
            {
                var baseStr = TryGetPropertyAccessOrIdentifierToString(expr.Expression()!);
                if (baseStr != "" && IsPropertyName(expr.ArgumentExpression()!))
                    return baseStr + "." + GetPropertyNameForPropertyNameNode(expr.ArgumentExpression()!);
                break;
            }
            case Kind.Identifier:
                return expr.Text;
        }
        return "";
    }
}
