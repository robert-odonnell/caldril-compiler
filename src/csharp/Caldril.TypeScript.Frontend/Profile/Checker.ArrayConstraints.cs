using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    // spec: CMP-HIL-004(5), CMP-HIL-009(1). Inference checks the argument against T.
    // The body can also write through T's instantiated constraint.
    internal AssignmentSite? BroadenedArray(Node call, Symbol binder, AssignmentSite constraint)
    {
        if (FreshConstraintStorage(call, binder, constraint)) return null;
        const ProfileRules held = ProfileRules.WritableArrays | ProfileRules.HeldLiterals;
        if (constraint.Source != constraint.Target && !IsTypeProfileAssignableTo(constraint.Source, constraint.Target, held))
            return CanWrite(constraint, held) ? constraint : null;

        // An explicit or jointly inferred T may itself be wider than one argument.
        if (IsProfileWritableArrayType(constraint.Target))
            foreach (var argument in ArgumentSites(call))
                if (argument.Expression != null && argument.Target == constraint.Source && argument.Source != argument.Target &&
                    !IsTypeProfileAssignableTo(argument.Source, argument.Target, ProfileRules.WritableArrays) &&
                    CanWrite(argument, ProfileRules.WritableArrays))
                    return argument;
        return null;

        bool CanWrite(AssignmentSite site, ProfileRules rules)
        {
            // A proof for the outer array says nothing about its items.
            if (KeepsArrays(binder) || ReadsArrayConstraint(binder))
                return !IsTypeProfileAssignableTo(site.Source, KeptBound(site.Target), rules);
            return !OnlyReadsValues(binder);
        }
    }

    // spec: CMP-HIL-006(12), CMP-HIL-009(2), CMP-HIL-012(6). Only a new container
    // whose inferred type cannot be observed elsewhere can use the bound.
    private bool FreshConstraintStorage(Node call, Symbol binder, AssignmentSite site)
    {
        if (call.Kind != Kind.CallExpression || call.TypeArguments().Count != 0 ||
            !IsArrayType(site.Target) || GetResolvedSignatureAt(call) is not
                { Mapper: { } mapper, Target: { TypeParameters: [var parameter] } declared } ||
            parameter.Symbol != binder || declared.Parameters is not [var input] ||
            GetTypeOfSymbol(input) != parameter || declared.Declaration is not { } declaration ||
            declaration.Parameters() is not [{ InitializerSlot: null } formal] ||
            !GetReturnTypeOfSignature(declared).Distributed().All(t => (t.Flags & TypeFlags.Primitive) != 0))
            return false;

        if (formal.DotDotDotTokenSlot != null)
        {
            // Rest gathering copies only the outer tuple. A nested value
            // may still be shared. Unknown permits no writes through it.
            return IsTupleType(site.Source) && GetElementTypeOfArrayType(site.Target) == UnknownType &&
                GetTypeArguments(site.Source).All(t => t.Distributed().All(a => (a.Flags & TypeFlags.Primitive) != 0));
        }
        return call.ArgumentsList is [var argument] && EmptyTree(argument) &&
            EmptyStorage(parameter, mapper, site.Target) && declaration.BodySlot != null &&
            !MayBeOverridden(declaration);
    }

    internal static bool EmptyTree(Node value)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return SkipParentheses(value) is { Kind: Kind.ArrayLiteralExpression } array &&
            (array.ElementsList ?? []).All(EmptyTree);
    }

    internal bool EmptyStorage(Type parameter, TypeMapper mapper, Type storage)
    {
        var inferred = InstantiateType(parameter, mapper)!;
        while (IsArrayType(inferred) && IsArrayType(storage))
            (inferred, storage) = (GetTypeArguments(inferred)[0], GetTypeArguments(storage)[0]);
        return (inferred.Flags & TypeFlags.Never) != 0 && (storage.Flags & TypeFlags.Never) == 0;
    }

    // spec: CMP-HIL-004(5). Account for every parameter that could carry T.
    private bool ReadsArrayConstraint(Symbol binder) =>
        binder.Declarations is [{ Parent: { } owner, ConstraintSlot: not null }] &&
        !MayBeOverridden(owner) && IsProfileWritableArrayType(GetBaseConstraintOrType(GetDeclaredTypeOfSymbol(binder))) &&
        owner.Parameters().All(p => p.Type() is { } annotation && GetTypeFromTypeNode(annotation) is var type &&
            (type.Symbol == binder || !CouldContainTypeVariables(type))) &&
        ReadOnlyArrayParameter(binder, out _);

    // spec: CMP-HIL-004(5). Reading a primitive through a record or tuple does not expose its arrays.
    private bool OnlyReadsValues(Symbol binder)
    {
        if (binder.Declarations is not [{ Parent: { } owner }] || MayBeOverridden(owner))
            return false;
        var function = owner;
        if (owner.Kind == Kind.ClassDeclaration)
        {
            if (owner.Members() is not [{ Kind: Kind.Constructor } constructor]) return false;
            function = constructor;
        }
        if (function.BodySlot == null || function.Parameters() is not [{ TypeSlot: { } type, NameSlot: { Kind: Kind.Identifier } name,
            ModifiersList: null } parameter] || GetTypeFromTypeNode(type).Symbol != binder || parameter.Symbol() is not { } symbol)
            return false;
        return Reads(function);

        bool Reads(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (node.Kind == Kind.Identifier && node != name && node.Text == name.Text &&
                (node.Parent?.Kind == Kind.ShorthandPropertyAssignment || GetSymbolAtLocationOf(node) == symbol))
            {
                var value = ProfileOutsideParentheses(node);
                while (value.Parent is { Kind: Kind.ElementAccessExpression or Kind.PropertyAccessExpression } part &&
                    part.ExpressionSlot == value && !IsAssignmentTarget(part) && part.Parent?.Kind != Kind.DeleteExpression)
                {
                    if (GetTypeAtLocation(part).Distributed().All(static t => (t.Flags & TypeFlags.Primitive) != 0))
                        return true;
                    value = ProfileOutsideParentheses(part);
                }
                return false;
            }
            return node.Children.All(Reads);
        }
    }

    // spec: CMP-HIL-006(12). A read of T can have the type of the bound.
    // Whether the value is one that an array of the kind holds: a read of it, the variable of a loop over it, what a method that
    // looks for an element gives, or the element that a callback of a method is given. With `present`, one that is never absent for want of an element.
    // A read `xs[9]` traps where it is not tested, which one held in a variable can be.
    internal static bool IsElementOf(Node source, Func<Type, bool> isArray, Func<Node, Type> typeAt,
        Func<Node, Symbol?> symbolAt, Func<Symbol, bool> fixedReceiver, bool present = false)
    {
        return FromArray(source, false);

        bool FromArray(Node value, bool isHeld)
        {
            var inner = SkipParentheses(value);
            switch (inner.Kind)
            {
                case Kind.NonNullExpression:
                    return FromArray(inner.Expression()!, isHeld);
                case Kind.ElementAccessExpression:
                    return !(present && isHeld) && isArray(typeAt(inner.Expression()!)) && (typeAt(inner.ArgumentExpression()!).Flags & TypeFlags.NumberLike) != 0;
                case Kind.CallExpression:
                    return !present && inner.Expression() is { Kind: Kind.PropertyAccessExpression, NameSlot.Text: "at" or "find" or "findLast" } method && isArray(typeAt(method.Expression()!));
                case Kind.ConditionalExpression:
                    return FromArray(inner.WhenTrueSlot!, isHeld) && FromArray(inner.WhenFalseSlot!, isHeld);
                case Kind.Identifier:
                    return symbolAt(inner) is { ValueDeclaration: { } declaration } symbol && declaration.Name() is { Kind: Kind.Identifier } && declaration.Type() is null &&
                        fixedReceiver(symbol) && Declared(declaration);
                default:
                    return false;
            }

            bool Declared(Node declaration) => declaration.Kind switch
            {
                Kind.VariableDeclaration when declaration.Initializer() is { } initial => FromArray(initial, isHeld: true),
                Kind.VariableDeclaration => declaration.Parent?.Parent is { Kind: Kind.ForOfStatement } loop && !loop.Children.Any(static child => child.Kind == Kind.AwaitKeyword) && isArray(typeAt(loop.Expression()!)),
                Kind.Parameter => declaration.Initializer() is null && declaration.DotDotDotTokenSlot is null && declaration.Parent is { Kind: Kind.ArrowFunction or Kind.FunctionExpression } callback &&
                    callback.Parent is { Kind: Kind.CallExpression, ArgumentsList: [var first, ..] } call && first == callback &&
                    call.Expression() is { Kind: Kind.PropertyAccessExpression } method && isArray(typeAt(method.Expression()!)) &&
                    method.NameSlot!.Text is var name && callback.ParametersList is { } parameters && parameters.IndexOf(declaration) == (name is "reduce" or "reduceRight" ? 1 : 0) &&
                    name is "map" or "flatMap" or "forEach" or "filter" or "some" or "every" or "find" or "findLast" or "findIndex" or "findLastIndex" or "reduce" or "reduceRight",
                _ => false,
            };
        }
    }
}
