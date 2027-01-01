// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// checkDecorators, checkDecorator, resolveDecorator, getEffectiveDecoratorArguments,
// getESDecoratorCallSignature, newClassMemberDecoratorContextTypeForNode,
// getClassMemberDecoratorContextOverrideType, newESDecoratorCallSignature and newCallSignature.
// tsc/internal/checker/utilities.go: getContainingClassExcludingClassDecorators.
// tsc/internal/ast/utilities.go: NodeCanBeDecorated.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Context and descriptor types come from the
// selected libraries. The checker host does not emit decorator metadata.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

public sealed partial record CompilerOptions
{
    public bool ExperimentalDecorators { get; init; }
    public bool EmitDecoratorMetadata { get; init; }
}

internal sealed partial class Checker
{
    // A class decorator is evaluated in the enclosing private-name scope.
    // Member decorators see private names declared by their own class.
    private static Node? GetContainingClassExcludingClassDecorators(Node node)
    {
        for (var parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            if (IsClassLike(parent))
                return parent;
            if (parent.Kind == Kind.Decorator && IsClassLike(parent.Parent!))
                return GetContainingClass(parent.Parent!);
        }
        return null;
    }

    private static bool CanHaveDecorators(Node node) => node.Kind is Kind.Parameter or Kind.PropertyDeclaration or
        Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor or Kind.ClassExpression or Kind.ClassDeclaration;

    private bool NodeCanBeDecorated(Node node)
    {
        var legacy = compilerOptions.ExperimentalDecorators;
        if (legacy && node.Name() is { Kind: Kind.PrivateIdentifier })
            return false;
        return node.Kind switch
        {
            Kind.ClassDeclaration => true,
            Kind.ClassExpression => !legacy,
            Kind.PropertyDeclaration => legacy ? IsClassDeclaration(node.Parent) :
                IsClassLike(node.Parent!) && !HasSyntacticModifier(node, ModifierFlags.Abstract | ModifierFlags.Ambient),
            Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor => node.Body() is not null &&
                (legacy ? IsClassDeclaration(node.Parent) : IsClassLike(node.Parent!)),
            Kind.Parameter => legacy && node.Parent is { Kind: Kind.Constructor or Kind.MethodDeclaration or Kind.SetAccessor } method &&
                method.Body() is not null && GetThisParameter(method) != node && IsClassDeclaration(method.Parent),
            _ => false,
        };
    }

    private void CheckDecorators(Node node)
    {
        if (node.Modifiers() is null || !NodeCanBeDecorated(node))
            return;
        if (compilerOptions.ExperimentalDecorators && node.Kind == Kind.ClassDeclaration &&
            node.Modifiers()!.FirstOrDefault(static modifier => modifier.Kind == Kind.Decorator) is { } first &&
            node.Members().Any(static member => HasStaticModifier(member) && IsPrivateIdentifierClassElementDeclaration(member)))
            GrammarErrorOnNode(first, Diagnostic.ClassDecoratorOnStaticPrivate);
        foreach (var decorator in node.Modifiers() ?? [])
        {
            if (decorator.Kind != Kind.Decorator)
                continue;
            CheckGrammarDecorator(decorator);
            var signature = GetResolvedSignature(decorator, CheckMode.Normal);
            var result = GetReturnTypeOfSignature(signature);
            if ((result.Flags & TypeFlags.Any) == 0 && GetDecoratorCallSignature(decorator)?.ResolvedReturnType is { } expected)
            {
                var message = compilerOptions.ExperimentalDecorators && node.Kind is Kind.PropertyDeclaration or Kind.Parameter
                    ? Diagnostic.LegacyDecoratorResult : Diagnostic.InvalidDecoratorResult;
                CheckTypeAssignableTo(result, expected, decorator.Expression(), message);
            }
        }
    }

    private Signature ResolveDecorator(Node decorator, CheckMode checkMode)
    {
        if (!CanHaveDecorators(decorator.Parent!))
            return ResolveErrorCall(decorator);
        var expression = decorator.Expression()!;
        var type = CheckExpression(expression);
        if (ResolveCallTarget(decorator, type, out var apparent, out var signatures, out _) is { } fallback)
            return fallback;
        if (signatures.Count > 0 && expression.Kind != Kind.ParenthesizedExpression &&
            signatures.All(s => s.MinArgumentCount == 0 && !SignatureHasRestParameter(s) && s.Parameters.Count < DecoratorArgumentCount(decorator, s)))
        {
            Error(decorator, Diagnostic.UncalledDecorator, GetTextOfNode(expression));
            return ResolveErrorCall(decorator);
        }
        var head = decorator.Parent!.Kind switch
        {
            Kind.ClassDeclaration or Kind.ClassExpression => Diagnostic.ClassDecoratorSignature,
            Kind.PropertyDeclaration => Diagnostic.PropertyDecoratorSignature,
            Kind.Parameter => Diagnostic.ParameterDecoratorSignature,
            _ => Diagnostic.MethodDecoratorSignature,
        };
        if (signatures.Count == 0)
        {
            AddDiagnostic(CheckerDiagnostic.CreateChain(InvocationErrorDetails(expression, apparent, SignatureKind.Call), head));
            return ResolveErrorCall(decorator);
        }
        if (GetDecoratorCallSignature(decorator) is null)
            return ResolveErrorCall(decorator);
        return ResolveCall(decorator, signatures, checkMode, SignatureFlags.None, head);
    }

    private int DecoratorArgumentCount(Node decorator, Signature signature)
    {
        if (!compilerOptions.ExperimentalDecorators)
            return Math.Clamp(GetParameterCount(signature), 1, 2);
        return decorator.Parent!.Kind switch
        {
            Kind.ClassDeclaration or Kind.ClassExpression => 1,
            Kind.PropertyDeclaration => HasAccessorModifier(decorator.Parent) ? 3 : 2,
            Kind.Parameter => 3,
            _ => GetParameterCount(signature) <= 2 ? 2 : 3,
        };
    }

    private List<Node> GetEffectiveDecoratorArguments(Node decorator)
    {
        if (effectiveCallArguments.TryGetValue(decorator, out var args))
            return args;
        if (GetDecoratorCallSignature(decorator) is not { } signature)
            return [];
        return effectiveCallArguments[decorator] = [.. signature.Parameters.Select(parameter =>
            CreateSyntheticExpression(decorator.Expression()!, GetTypeOfSymbol(parameter), false, null))];
    }

    // The contextual type of an inline decorator and the arguments used for
    // resolving an overloaded decorator both describe the same runtime call.
    private Signature? GetDecoratorCallSignature(Node decorator)
    {
        var node = decorator.Parent!;
        var links = SignatureLinksOf(node);
        if (links.DecoratorSignature is null)
        {
            // Break cycles through the class or a member's inferred type.
            links.DecoratorSignature = anySignature;
            if (compilerOptions.ExperimentalDecorators)
                links.DecoratorSignature = LegacyDecoratorSignature(node) ?? anySignature;
            else if (IsClassLike(node) && GetSymbolOfDeclaration(node) is { } symbol)
            {
                var target = GetTypeOfSymbol(symbol);
                links.DecoratorSignature = NewDecoratorSignature(target, DecoratorType("ClassDecoratorContext", [target]), target);
            }
            else if (node.Kind is Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor or Kind.PropertyDeclaration &&
                node.Parent is { } parent && IsClassLike(parent) && GetSymbolOfDeclaration(parent) is { } classSymbol)
            {
                var value = node.Kind == Kind.MethodDeclaration
                    ? GetOrCreateTypeFromSignature(GetSignatureFromDeclaration(node)) : GetTypeOfNode(node);
                var receiver = HasStaticModifier(node) ? GetTypeOfSymbol(classSymbol) : GetDeclaredTypeOfClassOrInterface(classSymbol);
                var context = GetMemberDecoratorContext(node, receiver, value);
                Type target, result;
                if (node.Kind == Kind.PropertyDeclaration)
                {
                    if (IsAutoAccessorPropertyDeclaration(node))
                    {
                        target = DecoratorType("ClassAccessorDecoratorTarget", [receiver, value]);
                        result = DecoratorType("ClassAccessorDecoratorResult", [receiver, value]);
                    }
                    else
                    {
                        target = UndefinedType;
                        result = GetOrCreateTypeFromSignature(NewDecoratorFunction(NewParameter("this", receiver),
                            [NewParameter("value", value)], value));
                    }
                }
                else
                {
                    target = result = node.Kind switch
                    {
                        Kind.GetAccessor => GetOrCreateTypeFromSignature(NewDecoratorFunction(null, [], value)),
                        Kind.SetAccessor => GetOrCreateTypeFromSignature(NewDecoratorFunction(null, [NewParameter("value", value)], VoidType)),
                        _ => value,
                    };
                }
                links.DecoratorSignature = NewDecoratorSignature(target, context, result);
            }
        }
        return links.DecoratorSignature == anySignature ? null : links.DecoratorSignature;
    }

    private Type DecoratorType(string name, List<Type> arguments) =>
        TryCreateTypeReference(GetGlobalType(name, arguments.Count, true), arguments);

    private Type GetMemberDecoratorContext(Node node, Type receiver, Type value)
    {
        var contextName = node.Kind switch
        {
            Kind.MethodDeclaration => "ClassMethodDecoratorContext",
            Kind.GetAccessor => "ClassGetterDecoratorContext",
            Kind.SetAccessor => "ClassSetterDecoratorContext",
            _ when IsAutoAccessorPropertyDeclaration(node) => "ClassAccessorDecoratorContext",
            _ => "ClassFieldDecoratorContext",
        };
        var context = DecoratorType(contextName, [receiver, value]);
        var name = node.Name()!;
        var isPrivate = IsPrivateIdentifier(name);
        var isStatic = HasStaticModifier(node);
        var nameType = isPrivate ? GetStringLiteralType(name.Text) : GetLiteralTypeFromPropertyName(name);
        var kind = isPrivate
            ? isStatic ? CachedTypeKind.DecoratorContextPrivateStatic : CachedTypeKind.DecoratorContextPrivate
            : isStatic ? CachedTypeKind.DecoratorContextStatic : CachedTypeKind.DecoratorContext;
        var key = (kind, nameType.Id);
        if (!cachedTypes.TryGetValue(key, out var overrides))
        {
            var members = new SymbolTable();
            members.Set("name", NewProperty("name", nameType));
            members.Set("private", NewProperty("private", isPrivate ? trueType : falseType));
            members.Set("static", NewProperty("static", isStatic ? trueType : falseType));
            overrides = cachedTypes[key] = NewAnonymousType(null, members, null, null, null);
        }
        return GetIntersectionType([context, overrides]);
    }

    private Signature NewDecoratorSignature(Type target, Type context, Type result) =>
        NewDecoratorFunction(null, [NewParameter("target", target), NewParameter("context", context)], GetUnionType([result, VoidType]));

    private Signature NewDecoratorFunction(Symbol? receiver, List<Symbol> parameters, Type result) =>
        NewSignature(SignatureFlags.None, new Node(Kind.FunctionType, -1, -1), null, receiver, parameters, result, null, parameters.Count);
}
