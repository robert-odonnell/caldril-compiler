using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    // Profile section 6, Promise.all: "A result needed as an array takes the array's element type at every position."
    // The joined array is new, so it is built at the element type of the array it goes to:
    // `const shapes: Shape[] = await Promise.all([circle(), square()])`. So is a literal given to Promise.resolve,
    // as in `return Promise.resolve([])`. This is the storage of the result alone. The checker has typed the call as
    // TypeScript does, and nothing here changes that.
    // The node is the call, which stores a task, or the await of it, which stores the value.
    internal Type? BuiltTaskStorage(Node node)
    {
        var value = SkipParentheses(node);
        var awaited = value.Kind == Kind.AwaitExpression;
        var call = awaited ? SkipParentheses(value.Expression()!) : value;
        var resolved = ResolvedLiteral(call);
        if (resolved is null && !IsPromiseCall(call, "all") || GetPromisedTypeOfPromise(GetTypeAtLocation(call)) is not { } given)
            return null;
        // TypeScript types the joined tasks of an array literal as a tuple, or as an array where it goes to one.
        if (resolved is null && !IsTupleType(given) && !(IsArrayType(given) && call.ArgumentsList is [var tasks] && SkipParentheses(tasks) is
                { Kind: Kind.ArrayLiteralExpression, ElementsList: { } inputs } && inputs.All(static input => input.Kind is not (Kind.SpreadElement or Kind.OmittedExpression))))
            return null;
        return BuiltTaskStorage(value, given, awaited);
    }

    // Apart from the question above, which is asked of every expression: nearly none is such a task.
    private Type? BuiltTaskStorage(Node value, Type given, bool awaited)
    {
        var holder = ProfileOutsideParentheses(value);
        var context = StorageContextOf(!awaited && holder.Parent is { Kind: Kind.AwaitExpression } consumer ? consumer : value);
        if (context is null)
            return null;
        var destinations = ((context.Flags & TypeFlags.Union) != 0 ? context.Types() : [context])
            .Select(member => IsArrayOrTupleType(member) ? member : awaited ? null : GetPromisedTypeOfPromise(member))
            .OfType<Type>().Distinct().ToArray();
        if (destinations is not [var destination] || !IsArrayType(destination))
            return null;
        var stored = ProfileRelation(ProfileRules.All | ProfileRules.WritableMembers);
        var positions = IsTupleType(given) ? GetTypeArguments(given) : IsArrayType(given) ? [ProfileElementTypeOf(given)] : null;
        if (positions is null || !positions.All(position => IsTypeRelatedTo(position, ProfileElementTypeOf(destination), stored)))
            return null;
        return awaited ? destination : CreatePromiseType(destination);
    }

    // The literal that `Promise.resolve([])` gives its task.
    private Node? ResolvedLiteral(Node call) =>
        IsPromiseCall(call, "resolve") && call.TypeArguments().Count == 0 && call.ArgumentsList is [var argument] && SkipParentheses(argument) is { Kind: Kind.ArrayLiteralExpression } literal ? literal : null;

    // The type such a literal is built at; null where it is not the destination's.
    private Type? ResolvedLiteralStorage(Node literal) =>
        literal.Kind == Kind.ArrayLiteralExpression && ProfileOutsideParentheses(literal).Parent is { Kind: Kind.CallExpression } call && ResolvedLiteral(call) == literal &&
        BuiltTaskStorage(call) is { } task ? GetPromisedTypeOfPromise(task) : null;

    private bool IsPromiseCall(Node node, string name) =>
        node.Kind == Kind.CallExpression && SkipParentheses(node.Expression()!) is { Kind: Kind.PropertyAccessExpression or Kind.ElementAccessExpression } &&
        GetResolvedSignatureAt(node).Declaration is { } declaration && declaration.Name()?.Text == name &&
        declaration.Parent?.Symbol() == Library.RuntimeSymbols.Instance.PromiseConstructor;
}
