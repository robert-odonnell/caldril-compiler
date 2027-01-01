// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// getLegacyDecoratorCallSignature, newTypedPropertyDescriptorType,
// getParentTypeOfClassElement and getClassElementPropertyKeyType.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The shared decorator signature cache is in Checker.Decorators.cs.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private Signature? LegacyDecoratorSignature(Node node)
    {
        switch (node.Kind)
        {
            case Kind.ClassDeclaration or Kind.ClassExpression:
            {
                var target = GetTypeOfSymbol(GetSymbolOfDeclaration(node)!);
                return NewDecoratorFunction(null, [NewParameter("target", target)], GetUnionType([target, VoidType]));
            }
            case Kind.Parameter:
            {
                var method = node.Parent!;
                if (method.Kind is not (Kind.Constructor or Kind.MethodDeclaration or Kind.SetAccessor) ||
                    !IsClassLike(method.Parent!) || GetThisParameter(method) == node)
                    return null;
                // The explicit 'this' parameter has no runtime position.
                var index = IndexOf(method.Parameters(), node) - (GetThisParameter(method) is null ? 0 : 1);
                var target = method.Kind == Kind.Constructor
                    ? GetTypeOfSymbol(GetSymbolOfDeclaration(method.Parent!)!) : ParentTypeOfClassElement(method);
                var key = method.Kind == Kind.Constructor ? UndefinedType : ClassElementPropertyKeyType(method);
                return NewDecoratorFunction(null, [NewParameter("target", target), NewParameter("propertyKey", key),
                    NewParameter("parameterIndex", GetNumberLiteralType(index))], VoidType);
            }
            case Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor or Kind.PropertyDeclaration
                when IsClassLike(node.Parent!):
            {
                var target = NewParameter("target", ParentTypeOfClassElement(node));
                var key = NewParameter("propertyKey", ClassElementPropertyKeyType(node));
                if (node.Kind == Kind.PropertyDeclaration && !HasAccessorModifier(node))
                    return NewDecoratorFunction(null, [target, key], VoidType);
                var descriptor = CreateTypeFromGenericGlobalType(getGlobalTypedPropertyDescriptorType(), [GetTypeOfNode(node)]);
                var result = node.Kind == Kind.PropertyDeclaration ? VoidType : GetUnionType([descriptor, VoidType]);
                return NewDecoratorFunction(null, [target, key, NewParameter("descriptor", descriptor)], result);
            }
            default:
                return null;
        }
    }

    private Type ParentTypeOfClassElement(Node node)
    {
        var symbol = GetSymbolOfNode(node.Parent!)!;
        return IsStatic(node) ? GetTypeOfSymbol(symbol) : GetDeclaredTypeOfSymbol(symbol);
    }

    private Type ClassElementPropertyKeyType(Node element)
    {
        var name = element.Name()!;
        if (name.Kind is Kind.Identifier or Kind.NumericLiteral or Kind.StringLiteral)
            return GetStringLiteralType(name.Text);
        if (name.Kind != Kind.ComputedPropertyName)
            return ErrorType;
        var type = CheckComputedPropertyName(name);
        return IsTypeAssignableToKind(type, TypeFlags.ESSymbolLike) ? type : StringType;
    }
}
