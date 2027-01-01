using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

// `e satisfies T` checks e against T, and is e. T is the contextual type of e, which types the
// parameters and literals in it, and is not what e is stored as: `{ a: 1 } satisfies { a: number | string }`
// is a { a: number }, and `{ a: 1 } satisfies Record<string, number>` an object with one field. The
// place of e is that of the whole expression and, where it has none, the type e itself has.
internal sealed partial class Checker
{
    // Whether an expression is what a `satisfies` checks, or a part of it that T gives its context to.
    private static bool IsSatisfied(Node expression)
    {
        for (var value = expression; value.Parent is { } parent;)
        {
            if (parent.Kind == Kind.SatisfiesExpression)
                return true;
            if (EntryOf(parent, value))
                value = parent.Parent!;
            else if (parent.Kind == Kind.ArrayLiteralExpression || PassesContext(parent, value))
                value = parent;
            else if (ReturnedBy(parent, value) is { } function)
            {
                if (function.Kind != Kind.MethodDeclaration)
                    value = function;
                else if (function.Parent is { Kind: Kind.ObjectLiteralExpression } literal)
                    value = literal;
                else
                    return false;
            }
            else
                return false;
        }
        return false;
    }

    // The place of an expression that IsSatisfied.
    private Type? SatisfiedPlace(Node expression)
    {
        var parent = expression.Parent!;
        if (parent.Kind == Kind.SatisfiesExpression)
        {
            // Literals of different members make an array of their union, each built as its own member (Values.Representations.cs, StoredTypeOf).
            var own = GetTypeAtLocation(parent);
            return StorageContextOf(parent) ?? (IsArrayType(own) && (GetTypeArguments(own)[0].Flags & TypeFlags.Union) != 0 ? null : own);
        }
        if (EntryOf(parent, expression))
            return PlaceOfMember(parent) is { } member ? SatisfiedArrayStorage(parent, member) : null;
        if (parent.Kind == Kind.ArrayLiteralExpression)
        {
            var elements = parent.ElementsList!;
            return StorageContextOf(parent) is not { } array ? null : GetContextualTypeForElementExpression(GetNonNullableType(array), elements.IndexOf(expression), elements.Count,
                elements.FindIndex(static element => element.Kind == Kind.SpreadElement), elements.FindLastIndex(static element => element.Kind == Kind.SpreadElement));
        }
        if (ReturnedBy(parent, expression) is not { } function)
            return StorageContextOf(parent);
        var type = function.Kind == Kind.MethodDeclaration ? PlaceOfMember(function) : StorageContextOf(function);
        return type is not null && GetSignaturesOfType(GetNonNullableType(type), SignatureKind.Call) is [var signature]
            ? UnwrapReturnType(GetReturnTypeOfSignature(signature), GetFunctionFlags(function)) : GetContextualTypeOf(expression);
    }

    // A fresh [] has no element to infer storage from. Keep its inferred never[]
    // for checking, but use the array type supplied by satisfies for its slot.
    internal Type SatisfiedArrayStorage(Node? property, Type inferred) =>
        property is { Kind: Kind.PropertyAssignment } && property.Initializer() is { } value && IsEmptyArrayLiteral(value) &&
        IsEmptyArrayLiteralType(inferred) && IsSatisfied(value) && GetContextualTypeOf(value) is { } array && IsArrayType(array)
            ? array : inferred;

    private Type? PlaceOfMember(Node member) => HasBindableName(member) && GetSymbolOfDeclaration(member) is { } symbol && StorageContextOf(member.Parent!) is { } literal
        ? GetTypeOfPropertyOfContextualTypeEx(GetNonNullableType(literal), symbol.Name, ValueSymbolLinksOf(symbol).NameType) : null;

    private static bool EntryOf(Node parent, Node value) => parent.Kind is Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment &&
        parent.Parent?.Kind == Kind.ObjectLiteralExpression && (parent.Initializer() ?? parent.Name()) == value;

    // The function without a written result type that the expression is a result of.
    private static Node? ReturnedBy(Node parent, Node value) =>
        (parent.Kind == Kind.ArrowFunction ? parent.Body() == value ? parent : null :
            parent.Kind == Kind.ReturnStatement ? GetContainingFunction(parent) : null) is { Kind: Kind.ArrowFunction or Kind.FunctionExpression or Kind.MethodDeclaration } function &&
        function.Type() is null ? function : null;
}
