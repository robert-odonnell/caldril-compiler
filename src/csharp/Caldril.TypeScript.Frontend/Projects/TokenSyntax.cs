using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Library;

namespace Caldril.TypeScript.Frontend.Projects;

// CMP-TOKEN-002(1). Resolve the library symbols so user declarations with
// the same spellings retain their ordinary meaning.
internal static class TokenSyntax
{
    internal static bool IsTopLevelConst(Node? declaration) =>
        declaration is { Kind: Kind.VariableDeclaration, Parent: { Flags: var flags,
            Parent: { Kind: Kind.VariableStatement, Parent: SourceFile } }, } &&
        (flags & NodeFlags.Const) != 0 && declaration.Name()?.Kind == Kind.Identifier;

    // spec: CMP-TOKEN-001(1). Only one evaluation belongs to a declaration identity.
    internal static bool IsOrdinarySymbol(Node call, Func<Node, Symbol?> symbolAt, Func<Symbol, bool>? builtin = null)
    {
        var initializer = call;
        while (initializer.Parent is { Kind: Kind.ParenthesizedExpression } wrapper)
            initializer = wrapper;
        var declaration = initializer.Parent;
        return call.Kind == Kind.CallExpression && IsTopLevelConst(declaration) &&
            declaration!.Initializer() == initializer &&
            (declaration.Type() is null || declaration.Type() is { Kind: Kind.TypeOperator, OperatorKind: Kind.UniqueKeyword } annotation &&
                annotation.Type()?.Kind == Kind.SymbolKeyword) &&
            call.TypeArguments().Count == 0 && (call.Flags & NodeFlags.OptionalChain) == 0 &&
            (call.ArgumentsList is null or [] or [{ Kind: Kind.StringLiteral }]) &&
            Utilities.SkipParentheses(call.Expression()!) is { Kind: Kind.Identifier, Text: "Symbol" } callee &&
            symbolAt(callee) is { } symbol && (builtin?.Invoke(symbol) ?? ReferenceEquals(symbol, CollectionSymbols.Instance.Symbol));
    }

    // spec: TS-TOKEN-006(8), TS-TOKEN-006(9)
    internal static bool IsLiteralCall(Node call) =>
        call.ArgumentsList is [{ Kind: Kind.StringLiteral }] &&
        call.TypeArguments().Count == 0 && (call.Flags & NodeFlags.OptionalChain) == 0;
}
