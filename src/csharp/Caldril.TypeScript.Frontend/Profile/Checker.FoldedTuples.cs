using System.Runtime.CompilerServices;
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

// spec: TS-PATTERN-019(26)
// `pairs.reduce([1, 0], (best, pair) => pair[1] > best[1] ? pair : best)`: from `[1, 0]` TypeScript takes the result to be a `number[]`,
// and the callback gives a `[number, number]`. A writable array could change the length of the tuple, so nobody may write this
// one: the called function holds it as a type parameter without a constraint, and the callbacks and the caller only read it.
internal sealed partial class Checker
{
    // The instantiated callback signature says which positions can receive
    // its previous result. The caller can be read-only even when one of
    // those parameters is written during the next invocation.
    internal bool WritesFoldedTuple(Node implementation, Signature callback, Type result)
    {
        var declared = implementation.Parameters();
        for (var i = 0; i < callback.Parameters.Count; i++)
        {
            if (GetTypeAtPosition(callback, i) != result) continue;
            if (i >= declared.Count)
            {
                if (declared.Any(static parameter => parameter.DotDotDotTokenSlot != null)) return true;
                continue;
            }
            var parameter = declared[i];
            if (parameter.DotDotDotTokenSlot != null || parameter.Initializer() != null ||
                !OnlyRead(parameter, implementation.Body()!, implementation)) return true;
        }
        return false;
    }

    private static List<Node> Results(Node function)
    {
        if (function.Body() is not { Kind: Kind.Block } block)
            return [SkipParentheses(function.Body()!)];
        var results = new List<Node>();
        ForEachReturnStatement(block, statement => { if (statement.Expression() is { } value) results.Add(SkipParentheses(value)); });
        return results;
    }

    // `a` and `b` of `c ? a : b`.
    private static bool IsArmOf(Node value, Node result)
    {
        for (var outside = ProfileOutsideParentheses(value); outside.Parent is { Kind: Kind.ConditionalExpression } choice && choice.ConditionSlot != outside; outside = ProfileOutsideParentheses(choice))
            if (choice == result)
                return true;
        return false;
    }

    // The callback may return this parameter unchanged.
    private bool OnlyRead(Node declaration, Node code, Node giver)
    {
        if (declaration.Name() is { Kind: Kind.ArrayBindingPattern } pattern)
            return pattern.ElementsList!.All(static element => element.DotDotDotTokenSlot is null);
        if (declaration.Name() is not { Kind: Kind.Identifier } name || declaration.Symbol() is not { } held)
            return false;
        var results = Results(giver);
        return Reads(code);

        bool Reads(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (node.Kind == Kind.Identifier && node != name && node.Text == name.Text)
            {
                if (node.Parent is { Kind: Kind.ShorthandPropertyAssignment } shorthand && shorthand.Name() == node)
                    return GetResolvedSymbol(node) != held;
                return GetSymbolAtLocation(node, ignoreErrors: true) != held || IsArrayRead(ProfileOutsideParentheses(node)) || results.Any(result => node == result || IsArmOf(node, result));
            }
            return node.Children.All(Reads);
        }
    }

    private bool IsArrayRead(Node array)
    {
        if (array.Parent is not { } use)
            return false;
        switch (use.Kind)
        {
            case Kind.ElementAccessExpression:
                return use.Expression() == array && !IsAssignmentTarget(ProfileOutsideParentheses(use)) && !IsUpdated(use);
            case Kind.SpreadElement or Kind.TemplateSpan:
                return true;
            case Kind.ForOfStatement:
                return use.Expression() == array;
            case Kind.VariableDeclaration:
                return use.Initializer() == array && use.Type() is null && use.Name() is { Kind: Kind.ArrayBindingPattern } pattern && pattern.ElementsList!.All(static element => element.DotDotDotTokenSlot is null);
            case Kind.CallExpression:
                return use.Expression() != array && SkipParentheses(use.Expression()!) is { Kind: Kind.PropertyAccessExpression } log && IsProfileArrayGlobal(log.Expression()!, "console");
            case Kind.PropertyAccessExpression when use.Expression() == array:
                var member = ProfileOutsideParentheses(use);
                if (use.Name()!.Text == "length")
                    return !IsAssignmentTarget(member) && !IsUpdated(member);
                return member.Parent is { Kind: Kind.CallExpression } call && call.Expression() == member && ProfileArrayMethod(call) is "at" or "includes" or "indexOf" or "lastIndexOf" or "join" or "slice";
            default:
                return false;
        }

        static bool IsUpdated(Node target) => ProfileOutsideParentheses(target).Parent is { Kind: Kind.PostfixUnaryExpression or Kind.DeleteExpression } or { Kind: Kind.PrefixUnaryExpression, OperatorKind: Kind.PlusPlusToken or Kind.MinusMinusToken };
    }
}
