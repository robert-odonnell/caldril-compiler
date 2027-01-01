// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// checkSuperExpression, needCollisionCheckForIdentifier,
// recordPotentialCollisionWithReflectInGeneratedCode, checkReflectCollision
// and checkClassNameCollisionWithObject.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The host supplies each source file's module format.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private void CheckClassNameCollisionWithObject(Node name)
    {
        if (name.Text == "Object" && GetEmitModuleFormatOfFile(GetSourceFileOfNode(name)) < ModuleKind.ES2015)
            Error(name, Diagnostic.ObjectClassNameCollision, compilerOptions.GetEmitModuleKind().ToString());
    }

    // Downlevel static initializers use Reflect for super.x and super[x].
    // Mark all scopes enclosing the access, including any intervening arrows.
    private void MarkStaticSuperScopes(Node node)
    {
        for (var scope = GetEnclosingBlockScopeContainer(node.Parent!); scope is not null;
            scope = GetEnclosingBlockScopeContainer(scope))
            if (scope is not SourceFile file || IsExternalOrCommonJSModule(file))
                NodeLinksOf(scope).Flags |= NodeCheckFlags.ContainsSuperPropertyInStaticInitializer;
    }

    private void RecordPotentialReflectCollision(Node node)
    {
        if ((node.Flags & NodeFlags.Ambient) != 0 || node.Kind is Kind.PropertyDeclaration or Kind.PropertySignature or
            Kind.MethodDeclaration or Kind.MethodSignature or Kind.GetAccessor or Kind.SetAccessor or Kind.PropertyAssignment)
            return;
        if (node.IsTypeOnly || node.Kind == Kind.ImportSpecifier && node.Parent?.Parent?.IsTypeOnly == true)
            return;
        if (node.Kind == Kind.ImportSpecifier && node.Parent?.Parent?.Parent?.ModuleSpecifierSlot is { } module &&
            ResolveImportModule(module, reportErrors: false) is null)
            return;
        if (GetRootDeclaration(node) is { Kind: Kind.Parameter } parameter && NodeIsMissing(parameter.Parent!.Body()))
            return;
        // The colliding declaration can precede the static initializer.
        AddDeferredDiagnostic(() => CheckReflectCollision(node));
    }

    private void CheckReflectCollision(Node node)
    {
        bool HasStaticSuper(Node scope) =>
            (NodeLinksOf(scope).Flags & NodeCheckFlags.ContainsSuperPropertyInStaticInitializer) != 0;

        // Expression names are visible inside the expression only.
        var collision = node.Kind switch
        {
            Kind.ClassExpression => node.Members().Any(HasStaticSuper),
            Kind.FunctionExpression => HasStaticSuper(node),
            _ => GetEnclosingBlockScopeContainer(node) is { } scope && HasStaticSuper(scope),
        };
        if (collision)
            ErrorSkippedOnNoEmit(node, Diagnostic.ReflectCollision, DeclarationNameToString(node.Name()), "Reflect");
    }
}
