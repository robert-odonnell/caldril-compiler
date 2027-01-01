using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

// `A extends unknown[]` for the arguments of a function: `function memoize<A extends unknown[], R>(f: (...args: A) => R)`.
//
// spec: TS-PATTERN-019(33), TS-PATTERN-019(42)
// The bound is an array that can be written, and `A` is mostly a tuple, whose length and elements a write through the bound
// could change. Most such code only hands an `A` on as an `A`, or reads it. A declaration in which nothing else happens to a
// value of the type is one whose bound could as well be `readonly unknown[]`, and is taken as that. So is the bound of
// `class Emitter<Events extends Record<string, unknown[]>>`, for the arrays `Events[K]`.
internal sealed partial class Checker
{
    private readonly Dictionary<Symbol, bool> keptArrays = [];

    internal bool KeepsArrays(Symbol binder)
    {
        if (keptArrays.TryGetValue(binder, out var known))
            return known;
        // A library's declarations state what was found in its bodies. An interface and an alias have none.
        if (binder.Declarations is [{ Parent: { } published }] && (published.Flags & NodeFlags.Ambient) != 0 && published.Kind is not (Kind.InterfaceDeclaration or Kind.TypeAliasDeclaration))
            return keptArrays[binder] = Projects.CompilerTags.KeepsArray(binder);
        // A definition that calls itself writes the array only where something else in it does.
        keptArrays[binder] = true;
        var keeps = binder.Declarations is [{ ConstraintSlot: not null, Parent: { } definition }] && IsWrittenHere(definition) && !MayBeOverridden(definition) &&
            GetDeclaredTypeOfSymbol(binder) is var array && IsWritableBound(array) && !Writes(definition, binder, array);
        if (!keeps)   // what was found meanwhile may have relied on it
            foreach (var other in keptArrays.Where(static found => found.Value).Select(static found => found.Key).ToList())
                keptArrays.Remove(other);
        return keptArrays[binder] = keeps;

        static bool IsWrittenHere(Node definition) => definition.Kind is Kind.InterfaceDeclaration or Kind.TypeAliasDeclaration ||
            definition.Kind is Kind.FunctionDeclaration or Kind.MethodDeclaration or Kind.ClassDeclaration or Kind.ArrowFunction or Kind.FunctionExpression &&
            definition.Symbol()?.Declarations is [_] && (definition.Kind == Kind.ClassDeclaration || definition.Body() is not null);
    }

    private bool IsWritableBound(Type parameter) => GetBaseConstraintOrType(parameter) is var bound && (GetDictionaryIndex(bound)?.ValueType ?? bound) is var held &&
        IsArrayType(held) && !IsReadonlyArrayType(held) && (GetElementTypeOfArrayType(held)!.Flags & TypeFlags.AnyOrUnknown) != 0;

    // The bound of a type parameter that keeps its arrays, for the check of a type argument: `Record<string, readonly unknown[]>`.
    internal Type KeptBound(Type bound) => GetDictionaryIndex(bound) is { ValueType: var held } index && IsArrayType(held)
        ? NewAnonymousType(null, null, null, null, [NewIndexInfo(index.KeyType, CreateArrayTypeEx(GetElementTypeOfArrayType(held)!, true), true, null, null)]) : IsArrayType(bound) ? CreateArrayTypeEx(GetElementTypeOfArrayType(bound)!, true) : bound;

    // A call through the class runs a subclass's method, which may write what this one only reads.
    private static bool MayBeOverridden(Node method) =>
        method.Kind == Kind.MethodDeclaration && !HasSyntacticModifier(method, ModifierFlags.Static | ModifierFlags.Private) && !IsPrivateIdentifier(method.Name()) &&
        (method.Parent!.Kind != Kind.ClassDeclaration || HasSyntacticModifier(method.Parent, ModifierFlags.Export) || method.Parent.HeritageClausesList is { Count: > 0 } ||
         GetSourceFileOfNode(method)!.Statements().Any(static statement => statement.Kind is Kind.ExportDeclaration or Kind.ExportAssignment) ||
         HasSubclass(GetSourceFileOfNode(method)!, method.Parent.Symbol()!));

    private static bool HasSubclass(Node node, Symbol @class) =>
        node.Kind is Kind.ClassDeclaration or Kind.ClassExpression && node.HeritageClausesList?.SelectMany(static clause => clause.Children)
            .Any(super => super.Expression() is not { Kind: Kind.Identifier } name || name.Text == @class.Name) == true ||
        node.Children.Any(child => HasSubclass(child, @class));

    private bool Writes(Node node, Symbol binder, Type array)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        if (IsExpressionNode(node) && node.Kind != Kind.SpreadElement && GetTypeAtLocation(node) is var type && Names(type) && MayWrite(ProfileOutsideParentheses(node), type) ||
            node.Kind is Kind.CallExpression or Kind.NewExpression && ConstraintSites(node).Any(given => given.Parameter is { } next && next != binder && Names(given.Site.Source) &&
                IsWritableBound(GetDeclaredTypeOfSymbol(next)) && !KeepsArrays(next)))
            return true;
        return node.Children.Any(child => Writes(child, binder, array));

        // A function or an object written here is of the declaration's type parameters, whether its parts name one or not.
        bool Names(Type type, int depth = 0) => InstantiateType(type, TypeMapper.NewTypeMapper([array], [NeverType])) != type &&
            !(depth < 8 && (type.Flags & TypeFlags.Object) != 0 && (type.ObjectFlags & ObjectFlags.Anonymous) != 0 && GetIndexInfosOfType(type).Count == 0 &&
                GetSignaturesOfType(type, SignatureKind.Construct).Count == 0 && GetSignaturesOfType(type, SignatureKind.Call) is var calls &&
                !GetPropertiesOfType(type).Any(member => Names(GetTypeOfSymbol(member), depth + 1)) && !calls.Any(call => Names(GetReturnTypeOfSignature(call), depth + 1) || call.Parameters.Any(parameter => Names(GetTypeOfSymbol(parameter), depth + 1))));

        bool IsOpenArray(Type member) => (member.Flags & TypeFlags.TypeVariable) != 0 && IsArrayType(GetNonNullableType(GetBaseConstraintOrType(member)));

        bool MayWrite(Node value, Type type)
        {
            // The object of the arrays: `events[key]` is one of them, and any other use may give one out as `unknown[]`.
            if (GetNonNullableType(type) == array && !IsOpenArray(array) && value.Parent is { } reader && (reader.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression && reader.Expression() == value
                    ? !Names(GetTypeAtLocation(reader)) || IsAssignmentTarget(reader) || reader.Parent?.Kind == Kind.DeleteExpression
                    : GetContextualType(value, ContextFlags.None) is not { } taken || !Names(taken)))
                return true;
            if (value.Parent is not { } use || use.Kind == Kind.SpreadElement ||
                use.Kind == Kind.VariableDeclaration && use.Initializer() == value && use.Type() is null && use.Name()!.Kind != Kind.Identifier)
                return false;   // its elements are copied
            var isArray = ((type.Flags & TypeFlags.Union) != 0 ? type.Types() : [type]).Any(member => IsOpenArray(GetNonNullableType(member)) || (member.Flags & TypeFlags.TypeParameter) == 0 && IsArrayType(member));
            if (use.Kind == Kind.ElementAccessExpression && use.Expression() == value)
                return isArray && (IsAssignmentTarget(use) || use.Parent?.Kind == Kind.DeleteExpression || !IsTypeAssignableToKind(GetTypeAtLocation(use.ArgumentExpression()!), TypeFlags.NumberLike));
            if (use.Kind == Kind.PropertyAccessExpression && use.Expression() == value)
                return IsOpenArray(GetNonNullableType(type)) && !Reads(use);
            if (GetContextualType(value, ContextFlags.None) is not { } place || Names(place) || (place.Flags & (TypeFlags.AnyOrUnknown | TypeFlags.Primitive)) != 0)
                return false;
            // The library's functions that change an array have it as their receiver.
            if (use is { IsCall: true } or { Kind: Kind.NewExpression } && use.Expression() != value && GetResolvedSignatureAt(use).Declaration is { } called && IsSourceFileDefaultLibrary(GetSourceFileOfNode(called)))
                return IsArrayType(GetNonNullableType(place)) && !IsReadonlyArrayType(GetNonNullableType(place));
            return !IsReadonlyArrayType(GetNonNullableType(place));
        }

        bool Reads(Node member)
        {
            var name = member.Name()!.Text;
            if (name == "length")
                return !IsAssignmentTarget(member);
            if (member.Parent is not { IsCall: true } call || call.Expression() != member)
                return false;
            switch (name)
            {
                case "keys" or "values" or "entries" or "at" or "includes" or "indexOf" or "lastIndexOf" or "join" or "slice" or "concat" or "flat" or "with" or
                    "toReversed" or "toSpliced" or "toSorted":
                    return true;
                case "map" or "flatMap" or "filter" or "forEach" or "some" or "every" or "find" or "findLast" or "findIndex" or "findLastIndex" or "reduce" or "reduceRight":
                    // The callback of these is given the array itself too.
                    return call.ArgumentsList is [var first, ..] && SkipParentheses(first) is { Kind: Kind.ArrowFunction or Kind.FunctionExpression } callback &&
                        callback.Parameters().Count <= (name is "reduce" or "reduceRight" ? 3 : 2) && callback.Parameters().All(static parameter => parameter.DotDotDotTokenSlot is null);
                default:
                    return false;
            }
        }
    }
}
