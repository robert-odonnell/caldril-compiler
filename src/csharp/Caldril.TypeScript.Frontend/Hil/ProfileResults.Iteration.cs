using Caldril.TypeScript.Frontend.Findings;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class ProfileResults
{
    // spec: CMP-HIL-017(1), TS-ITERATION-005(8). An early exit closes
    // the iterator without a value. A required parameter of a user
    // return method must accept the argument it will actually receive.
    private void CheckIteratorClose(Node node)
    {
        var source = node.Kind switch
        {
            Kind.ForOfStatement => node.ExpressionSlot,
            Kind.YieldExpression when node.AsteriskTokenSlot != null => node.ExpressionSlot,
            Kind.VariableDeclaration when node.NameSlot?.Kind == Kind.ArrayBindingPattern => node.InitializerSlot,
            Kind.BinaryExpression when node.OperatorTokenSlot?.Kind == Kind.EqualsToken &&
                node.LeftSlot?.Kind == Kind.ArrayLiteralExpression => node.RightSlot,
            _ => null,
        };
        if (source == null) return;
        var waits = node.Kind == Kind.ForOfStatement ? Checker.GetForOfAwaitModifier(node) != null :
            node.Kind == Kind.YieldExpression && FindAncestor(node.Parent, IsFunctionLikeDeclaration) is { } generator &&
                HasSyntacticModifier(generator, ModifierFlags.Async);
        foreach (var arm in Arms(At(source)))
        {
            var hook = (waits ? Hook(arm, "asyncIterator") : null) ?? Hook(arm, "iterator");
            if (hook == null) continue;
            foreach (var signature in checker.GetSignaturesOfType(checker.GetNonNullableType(hook), SignatureKind.Call))
            foreach (var cursor in Arms(checker.GetReturnTypeOfSignature(signature)))
            {
                // The generator protocol resumes a frame directly. Its
                // public return(value) overload is not the user hook.
                if (cursor.Symbol is { Name: "Generator" or "AsyncGenerator" } generatorType && builtin(generatorType))
                    continue;
                if (checker.GetTypeOfPropertyOfType(cursor, "return") is not { } close) continue;
                var methods = checker.GetSignaturesOfType(checker.GetNonNullableType(close), SignatureKind.Call);
                if (methods.Count == 0 || methods.Any(AcceptsMissing)) continue;
                rule(source, "Closing an iterator whose return method requires a value",
                    "An early exit calls return() without an argument. Accept undefined, make the parameter optional or leave it out.",
                    Refusals.IteratorProtocol);
                return;
            }
        }

        Type? Hook(Type arm, string name) => checker.GetPropertyNameForKnownSymbolName(name) is { } key
            ? checker.GetTypeOfPropertyOfType(arm, key) : null;

        bool AcceptsMissing(Signature method) => Enumerable.Range(0, checker.GetMinArgumentCount(method))
            .All(i => checker.IsTypeAssignableTo(checker.UndefinedType, checker.GetTypeAtPosition(method, i)));
    }
}
