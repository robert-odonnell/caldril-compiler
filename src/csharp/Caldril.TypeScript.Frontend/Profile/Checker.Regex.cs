using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    // The flags of the pattern an expression reads, where the program text fixes them: a literal,
    // a `new RegExp` with its flags written out, or the const that holds either. A library's
    // const states them in a tag (Projects/CompilerTags.cs).
    internal bool TryKnownRegex(Node expression, out string flags)
    {
        flags = "";
        expression = SkipParentheses(expression);
        if (IsIdentifier(expression))
        {
            var symbol = GetResolvedSymbol(expression);
            if ((symbol.Flags & SymbolFlags.Alias) != 0)
                symbol = ResolveAlias(symbol);
            // In its own file an exported const resolves to the local half of its symbol.
            symbol = GetExportSymbolOfValueSymbolIfExported(symbol)!;
            if (!IsConstantVariable(symbol) || symbol.ValueDeclaration is not { Kind: Kind.VariableDeclaration } declaration)
                return false;
            if (Projects.CompilerTags.RegexFlagsOf(declaration) is { } published)
            {
                flags = published;
                return true;
            }
            if (declaration.Initializer() is not { } value)
                return false;
            expression = SkipParentheses(value);
        }
        if (expression.Kind == Kind.RegularExpressionLiteral)
        {
            var text = GetSourceFileOfNode(expression).SourceText;
            (_, flags) = RegexSyntax.Literal(text[SkipTriviaAt(text, expression.Pos)..expression.End]);
            return true;
        }
        if (expression.Kind != Kind.NewExpression || expression.Expression() is not { } constructor || !IsIdentifier(constructor) ||
            GetResolvedSymbol(constructor) != Library.RuntimeSymbols.Instance.RegExp)
            return false;
        switch (expression.ArgumentsList)
        {
            case [{ Kind: not Kind.SpreadElement }]:
                return true;
            case [{ Kind: not Kind.SpreadElement }, { Kind: Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral } written]:
                flags = written.Text;
                return true;
            default:
                return false;
        }
    }
}
