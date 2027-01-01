using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

// Post-check navigation of source tokens. The symbol and type at a
// token can describe the declaration being navigated to even when the
// language checker treats the containing expression as a single unit.
internal sealed partial class Checker
{
    // A standalone token query can run flow again outside CheckBlock. A
    // cutoff reached there applies only to queries in that same body.
    internal void BeginNavigation(Node node)
    {
        if (flowAnalysisDisabled && FindAncestor(node, IsFunctionOrModuleBlock) != flowCutoffBlock)
            flowAnalysisDisabled = false;
    }

    internal Type NavigationType(Node node)
    {
        if ((node.Flags & NodeFlags.InWithStatement) != 0)
            return ErrorType;
        // The raw identifier is an expression in the lexical scope. The
        // index exposes the tag's attributes instead, like its symbol query.
        if (IsIntrinsicJsxTag(node))
            return GetIntrinsicJsxProps(node) ?? ErrorType;
        // The checker reports the attribute declaration and its value. The
        // public index navigates to the contextual prop and displays its type.
        if (node.Parent?.Kind == Kind.JsxAttribute && node.Parent.Name() == node)
            return GetContextualTypeForObjectLiteralElement(node.Parent, ContextFlags.None) ?? ErrorType;
        return ImportTypeOfQualifier(node) is { IsTypeOf: true } import
            ? ImportedQualifierType(node, import) : GetTypeOfNode(node);
    }

    internal Symbol? NavigationSymbol(Node node)
    {
        if ((node.Flags & NodeFlags.InWithStatement) != 0)
            return null;
        if (node.Parent is { Kind: Kind.JsxAttribute } attribute && attribute.Name() == node)
            return GetContextualType(attribute.Parent!, ContextFlags.None) is { } props ? GetPropertyOfType(props, node.Text) : null;
        // Navigate through parentheses around literal keys, including
        // qualified global reads such as globalThis[("Number")].
        if (node.Kind is Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral or Kind.NumericLiteral &&
            node.Parent is { Kind: Kind.ParenthesizedExpression } parent &&
            WalkUpParenthesizedExpressions(parent) is { Kind: Kind.ElementAccessExpression } access &&
            SkipParentheses(access.ArgumentExpression()!) == node)
            return GetPropertyOfType(GetTypeOfExpression(access.Expression()!), node.Text);
        return GetSymbolAtLocation(node, ignoreErrors: true);
    }
}
