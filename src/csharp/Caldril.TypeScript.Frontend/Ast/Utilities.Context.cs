// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/ast/utilities.go:
// IsIdentifierName, isDeclarationStatementKind, IsInTopLevelContext and GetThisContainer.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C# and shared by binding and checking.

namespace Caldril.TypeScript.Frontend.Ast;

internal static partial class Utilities
{
    internal static bool IsIdentifierName(Node node)
    {
        var parent = node.Parent!;
        return parent.Kind switch
        {
            Kind.PropertyDeclaration or Kind.PropertySignature or Kind.MethodDeclaration or Kind.MethodSignature or
                Kind.GetAccessor or Kind.SetAccessor or Kind.EnumMember or Kind.PropertyAssignment or
                Kind.PropertyAccessExpression => parent.Name() == node,
            Kind.QualifiedName => parent.RightSlot == node,
            Kind.BindingElement or Kind.ImportSpecifier => parent.PropertyName() == node,
            Kind.ExportSpecifier or Kind.JsxAttribute or Kind.JsxSelfClosingElement or
                Kind.JsxOpeningElement or Kind.JsxClosingElement => true,
            _ => false,
        };
    }

    internal static bool IsInTopLevelContext(Node node)
    {
        // A declaration name is bound in the surrounding context.
        if (IsIdentifier(node) && node.Parent is { Kind: Kind.ClassDeclaration or Kind.FunctionDeclaration } parent &&
            parent.Name() == node)
            node = parent;
        return GetThisContainer(node, includeArrowFunctions: true, includeClassComputedPropertyName: false) is SourceFile;
    }

    internal static bool IsDeclarationStatementKind(Kind kind) => kind is Kind.FunctionDeclaration or Kind.MissingDeclaration or Kind.ClassDeclaration or
        Kind.InterfaceDeclaration or Kind.TypeAliasDeclaration or Kind.JSTypeAliasDeclaration or Kind.EnumDeclaration or Kind.ModuleDeclaration or
        Kind.ImportDeclaration or Kind.JSImportDeclaration or Kind.ImportEqualsDeclaration or Kind.ExportDeclaration or Kind.ExportAssignment or
        Kind.NamespaceExportDeclaration;

    internal static Node GetThisContainer(Node node, bool includeArrowFunctions, bool includeClassComputedPropertyName)
    {
        while (true)
        {
            node = node.Parent ?? throw new InvalidOperationException("No parent in getThisContainer");
            switch (node.Kind)
            {
                case Kind.ComputedPropertyName:
                    if (includeClassComputedPropertyName && IsClassLike(node.Parent!.Parent!))
                        return node;
                    node = node.Parent!.Parent!;
                    break;
                case Kind.Decorator:
                    if (node.Parent!.Kind == Kind.Parameter && IsClassElement(node.Parent.Parent!))
                        node = node.Parent.Parent!;
                    else if (IsClassElement(node.Parent))
                        node = node.Parent;
                    break;
                case Kind.ArrowFunction:
                    if (!includeArrowFunctions)
                        continue;
                    return node;
                case Kind.FunctionDeclaration:
                case Kind.FunctionExpression:
                case Kind.ModuleDeclaration:
                case Kind.ClassStaticBlockDeclaration:
                case Kind.PropertyDeclaration:
                case Kind.PropertySignature:
                case Kind.MethodDeclaration:
                case Kind.MethodSignature:
                case Kind.Constructor:
                case Kind.GetAccessor:
                case Kind.SetAccessor:
                case Kind.CallSignature:
                case Kind.ConstructSignature:
                case Kind.IndexSignature:
                case Kind.EnumDeclaration:
                case Kind.SourceFile:
                    return node;
            }
        }
    }
}
