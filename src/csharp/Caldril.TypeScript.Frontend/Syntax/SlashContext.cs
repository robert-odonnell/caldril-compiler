using Rdpg.Runtime;
using Caldril.TypeScript.Frontend.Syntax.Generated;

namespace Caldril.TypeScript.Frontend.Syntax;

// TypeScript rescans a slash when parsing an operand. RDPG lexes before it
// parses, so supply the same lexical goal to @after at the delimiters where
// the last token alone is ambiguous. No token, trivia or span is inserted
// into the stream. The generated lexer still owns the literal and its errors.
internal sealed class SlashContext(bool expression = false)
{
    private enum Body : byte { None, Declaration, Expression }

    // A nested expression (including a template substitution) cannot close
    // its enclosing header or consume its pending function/class body.
    private readonly record struct Frame(TokenKind Close, bool EndsStatement, Body Pending, bool ForHead = false);
    private readonly Stack<Frame> frames = new();
    private TokenKind previous;
    private TokenKind beforePrevious;
    private bool statement = !expression;
    private bool startedStatement;
    private Body pending;

    internal bool AtStatementStart => statement;

    // The last token's kind as this context read it: a contextual word stays
    // itself where it is a name, and `of` in a for-of head reads as `in`.
    internal TokenKind Previous => previous;

    internal LexToken Scan(TypeScriptLexer lexer, HashSet<int>? identifiers = null)
    {
        var token = lexer.Next();
        var kind = identifiers?.Contains(token.Start) == true ? TokenKind.Identifier : (TokenKind)token.Kind;

        // A reserved word after a dot is a name. In particular, obj.if(x)
        // ends an expression and obj.return / x divides.
        if (previous is TokenKind.Dot or TokenKind.QuestionMarkDot or TokenKind.Hashtag &&
            kind is >= TokenKind.True and <= TokenKind.Out)
            kind = TokenKind.Identifier;

        var nextStatement = false;
        switch (kind)
        {
            case TokenKind.Function:
            case TokenKind.Class:
                var declaration = statement || previous is TokenKind.Default or TokenKind.Export or TokenKind.Declare or TokenKind.Abstract ||
                    previous == TokenKind.Async && (startedStatement || beforePrevious is TokenKind.Default or TokenKind.Export) ||
                    token.NewlineBefore && previous is TokenKind.Identifier or TokenKind.CloseParen or TokenKind.CloseBrace;
                pending = declaration ? Body.Declaration : Body.Expression;
                break;

            case TokenKind.OpenParen:
                var forHead = previous == TokenKind.For || previous == TokenKind.Await && beforePrevious == TokenKind.For;
                Push(TokenKind.CloseParen, forHead || previous is TokenKind.If or TokenKind.While or TokenKind.With or
                    TokenKind.Catch or TokenKind.Switch, forHead);
                break;

            case TokenKind.OpenBrace:
                // An arrow's block ends its expression, unlike the body of
                // a function expression. Neither an object literal nor an
                // expression's class body starts a new statement at its end.
                var body = previous == TokenKind.Colon ? Body.None : pending;
                nextStatement = body != Body.None || statement || previous is TokenKind.ARROW or TokenKind.CloseParen ||
                    previous is TokenKind.Identifier or TokenKind.StringLiteral &&
                        beforePrevious is TokenKind.Interface or TokenKind.Enum or TokenKind.Namespace or TokenKind.Module ||
                    token.NewlineBefore && previous is TokenKind.Return or TokenKind.Identifier or TokenKind.CloseBrace;
                if (body != Body.None)
                    pending = Body.None;
                Push(TokenKind.CloseBrace, nextStatement && body != Body.Expression);
                break;

            case TokenKind.OpenBracket:
                Push(TokenKind.CloseBracket, false);
                break;
            case TokenKind.TemplateStringStartExpression:
                Push(TokenKind.TemplateCloseBrace, false);
                break;

            case TokenKind.CloseParen:
            case TokenKind.CloseBracket:
            case TokenKind.CloseBrace:
            case TokenKind.TemplateCloseBrace:
                if (frames.TryPop(out var frame) && frame.Close == kind)
                {
                    pending = frame.Pending;
                    nextStatement = frame.EndsStatement;
                    if (nextStatement)
                        kind = TokenKind.SemiColon;
                }
                break;

            case TokenKind.Of when frames.TryPeek(out var header) && header.ForHead &&
                previous is TokenKind.Identifier or TokenKind.CloseBrace or TokenKind.CloseBracket:
                kind = TokenKind.In;
                break;

            case TokenKind.SemiColon:
                pending = Body.None;
                nextStatement = !frames.TryPeek(out var enclosing) || !enclosing.ForHead;
                break;
            case TokenKind.Else or TokenKind.Do or TokenKind.Try or TokenKind.Finally or TokenKind.Catch:
                nextStatement = true;
                break;
            case TokenKind.Colon:
                nextStatement = beforePrevious == TokenKind.Case ||
                    startedStatement && previous is TokenKind.Identifier or TokenKind.Default;
                break;
            case TokenKind.NotAfterOperand when token.NewlineBefore:
                kind = TokenKind.Not;
                break;
        }

        if ((ushort)kind != token.Kind)
            lexer.ResumeAfter(token.End, (ushort)kind);
        beforePrevious = previous;
        previous = kind;
        startedStatement = statement;
        statement = nextStatement;
        return token;
    }

    private void Push(TokenKind close, bool endsStatement, bool forHead = false)
    {
        frames.Push(new Frame(close, endsStatement, pending, forHead));
        pending = Body.None;
    }
}
