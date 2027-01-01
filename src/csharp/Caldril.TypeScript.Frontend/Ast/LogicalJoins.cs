using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Ast;

internal static class LogicalJoins
{
    public static bool IsAnd(Kind op) => op is Kind.AmpersandAmpersandToken or Kind.AmpersandAmpersandEqualsToken;

    // `a && b` or `a || b`, through parentheses.
    public static bool Is(Node node) => Is(node, Kind.AmpersandAmpersandToken) || Is(node, Kind.BarBarToken);

    public static bool Is(Node node, Kind op) =>
        SkipParentheses(node) is { Kind: Kind.BinaryExpression } binary && binary.OperatorTokenSlot!.Kind == op;
}
