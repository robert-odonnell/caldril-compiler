using Caldril.TypeScript.Frontend.Findings;
using System.Collections.Immutable;
using Rdpg.Runtime;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Syntax.Generated;

namespace Caldril.TypeScript.Frontend.Syntax;

// In TSX, trivia and quotes have different meanings in code, tags, and text.
// Keep UTF-16 offsets into the original input in all three modes. Ordinary
// code (including every {...} and type argument list) uses the RDPG lexer.
internal sealed class TsxScanner(SourceId source, string text, DiagnosticBag diagnostics, HashSet<int>? identifiers)
{
    private readonly ImmutableArray<SyntaxToken>.Builder tokens = ImmutableArray.CreateBuilder<SyntaxToken>();
    // Mode ids follow Default, Template and TemplateExpression in TypeScript.ebnf.
    private const ushort TagMode = 3;
    private const ushort ChildrenMode = 4;
    private int pos;
    private char Current => pos < text.Length ? text[pos] : '\0';

    internal static ImmutableArray<SyntaxToken> Lex(SourceId source, string text, DiagnosticBag diagnostics, HashSet<int>? identifiers)
    {
        var scanner = new TsxScanner(source, text, diagnostics, identifiers);
        scanner.Code(hole: false);
        return scanner.tokens.ToImmutable();
    }

    private void Emit(TokenKind kind, int start, bool newline = false)
    {
        CompilationBudget.Checkpoint();
        tokens.Add(new SyntaxToken(kind, new SourceSpan(source, start, pos - start), TokenText.Of(text.AsSpan(start, pos - start)), newline));
    }

    private void One(TokenKind kind, bool newline = false)
    {
        var start = pos++;
        Emit(kind, start, newline);
    }

    private void Code(bool hole)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var lexer = new TypeScriptLexer(text.AsMemory());
        if (hole)
            lexer.ResumeAfter(pos, (ushort)TokenKind.OpenBrace);
        var slash = new SlashContext(expression: hole);
        var depth = 0;
        var jsxStart = -1;
        var adjacentEnd = -1;
        while (true)
        {
            var statement = slash.AtStatementStart;
            var before = slash.Previous;
            var t = slash.Scan(lexer, identifiers);
            var kind = (TokenKind)t.Kind;
            pos = t.Start;
            if (kind == TokenKind.LessThan && StartsElement(statement || t.NewlineBefore && AfterModuleSpecifier(), before, t.NewlineBefore))
            {
                Element(t.NewlineBefore);
                if (jsxStart >= 0)
                    adjacentEnd = pos;
                else
                    jsxStart = t.Start;
                lexer.ResumeAfter(pos, (ushort)TokenKind.Identifier);
                continue;
            }
            if (adjacentEnd >= 0)
                diagnostics.Report(TypeScriptCodes.Syntax(new SourceSpan(source, jsxStart, adjacentEnd - jsxStart),
                    2657, "JSX expressions must have one parent element."));
            jsxStart = adjacentEnd = -1;
            if (kind == TokenKind.EndOfInput && hole)
                break;
            pos = t.End;
            Emit(kind, t.Start, t.NewlineBefore);
            if (kind == TokenKind.EndOfInput)
                break;
            if (kind == TokenKind.OpenBrace)
                depth++;
            if (kind == TokenKind.CloseBrace)
            {
                if (hole && depth == 0)
                    break;
                depth = Math.Max(0, depth - 1);
            }
        }
        ReportErrors(lexer);
    }

    private void ReportErrors(TypeScriptLexer lexer)
    {
        foreach (var e in lexer.Errors)
            diagnostics.Report(SyntaxParser.LexicalError(source, text, e));
    }

    // A module specifier ends an import or re-export declaration. Unlike
    // an ordinary string expression, it cannot continue with a comparison.
    private bool AfterModuleSpecifier() =>
        tokens.Count >= 2 && tokens[^1].Kind == TokenKind.StringLiteral &&
        tokens[^2].Kind is TokenKind.Import or TokenKind.From;

    // The TSX lookahead in parser.go gives <T,>, <T = ...> and <T extends U>
    // to a generic arrow. An angle bracket after an operand remains an
    // operator or the start of type arguments, e.g. items.map<Row>(...).
    // A contextual word used as a name is an operand too (api.get<View>(...),
    // of<T>(x)); `before` is the code context's reading of that last token.
    // On a new line it may instead end a type annotation, as in `let a: any`.
    private bool StartsElement(bool statement, TokenKind before, bool newline)
    {
        if (tokens.Count > 0 && !statement)
        {
            var previous = tokens[^1].Kind;
            if (!newline && previous is >= TokenKind.Async and <= TokenKind.Out &&
                (before == previous || before == TokenKind.Identifier))
                return false;
            if (previous is TokenKind.Identifier or TokenKind.StringLiteral or TokenKind.CloseParen or TokenKind.CloseBracket
                or TokenKind.This or TokenKind.Super or TokenKind.Dot or TokenKind.QuestionMarkDot
                or TokenKind.Function or TokenKind.New or TokenKind.Class or TokenKind.Interface
                or TokenKind.TypeAlias or TokenKind.Async or TokenKind.Extends or TokenKind.As or TokenKind.NotAfterOperand
                or >= TokenKind.DecimalLiteral and <= TokenKind.BigBinaryIntegerLiteral)
                return false;
            // `i++ < n`, `null < x`: what ends an operand has no element after it on its line.
            if (!newline && (previous is TokenKind.BackTick or TokenKind.Null or TokenKind.True or TokenKind.False or TokenKind.RegularExpressionLiteral ||
                previous is TokenKind.PlusPlus or TokenKind.MinusMinus && tokens.Count > 1 && EndsOperand(tokens[^2].Kind)))
                return false;
            // `f as (<T>(x: T) => T)`: the brackets hold a type.
            var outer = tokens.Count - 1;
            while (outer > 0 && tokens[outer].Kind == TokenKind.OpenParen) outer--;
            if (outer > 0 && outer < tokens.Count - 1 && !tokens[outer].NewlineBefore && tokens[outer].Kind is TokenKind.As or TokenKind.Satisfies && EndsOperand(tokens[outer - 1].Kind))
                return false;
        }
        var look = new TypeScriptLexer(text.AsMemory());
        look.ResumeAfter(pos + 1, (ushort)TokenKind.LessThan);
        var name = (TokenKind)look.Next().Kind;
        if (name == TokenKind.MoreThan)
            return true;
        if (name == TokenKind.Const)
        {
            look.ResumeAfter(look.Position, (ushort)TokenKind.Identifier);
            name = (TokenKind)look.Next().Kind;
            if (name is TokenKind.Divide or TokenKind.MoreThan or TokenKind.Dot or TokenKind.Colon)
                return true;
        }
        if (name is not (TokenKind.Identifier or >= TokenKind.True and <= TokenKind.Out))
            return false;
        var next = (TokenKind)look.Next().Kind;
        if (next == TokenKind.Extends)
        {
            // In <T extends/> the slash closes the tag. A code lexer
            // following the extends keyword would open a regular expression.
            look.ResumeAfter(look.Position, (ushort)TokenKind.Identifier);
            return (TokenKind)look.Next().Kind is TokenKind.Assign or TokenKind.MoreThan or TokenKind.Divide;
        }
        if (next == TokenKind.MoreThan && tokens.Count > 0 &&
            (tokens[^1].Kind is TokenKind.Colon or TokenKind.OpenBrace ||
             tokens.Count >= 3 && tokens[^3].Kind == TokenKind.TypeAlias) &&
            (TokenKind)look.Next().Kind == TokenKind.OpenParen)
            return false;
        return next is not (TokenKind.Comma or TokenKind.Assign);
    }

    // Whether `as` after it is the operator, and no name.
    private static bool EndsOperand(TokenKind kind) => kind is TokenKind.Identifier or TokenKind.StringLiteral or TokenKind.CloseParen or TokenKind.CloseBracket or TokenKind.CloseBrace or TokenKind.This or TokenKind.BackTick or
        TokenKind.NotAfterOperand or TokenKind.Null or TokenKind.True or TokenKind.False or TokenKind.MoreThan or >= TokenKind.Async and <= TokenKind.Out or >= TokenKind.DecimalLiteral and <= TokenKind.BigBinaryIntegerLiteral;

    private void Element(bool newline = false)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        // The expression lookahead has already recognized '<'. A comment
        // immediately following it is tag trivia, even in </**/div>.
        One(TokenKind.JsxOpen, newline);
        SkipTagTrivia();
        if (Current != '>')
        {
            TagName();
            if (Current == '<')
                TypeArguments();
            SkipTagTrivia();
            while (pos < text.Length && Current is not ('>' or '/'))
            {
                if (Current == '{')
                    Hole();
                else
                {
                    if (!Name())
                        return;
                    NamespaceSuffix();
                    if (Current == '=')
                    {
                        One(TokenKind.Assign);
                        SkipTagTrivia();
                        if (Current == '{')
                            Hole();
                        else if (Current == '<')
                            Element();
                        else if (Current is '"' or '\'')
                            Read(TagMode);
                        else
                            return;
                    }
                }
                SkipTagTrivia();
            }
            if (Current == '/')
            {
                One(TokenKind.Divide);
                SkipTagTrivia();
                if (Current == '>')
                    One(TokenKind.MoreThan);
                return;
            }
        }
        if (Current != '>')
            return;
        One(TokenKind.MoreThan);
        while (pos < text.Length)
        {
            if (Current == '{')
                Hole();
            else if (Current == '<')
            {
                if (text.AsSpan(pos).StartsWith("</"))
                {
                    Read(ChildrenMode);
                    SkipTagTrivia();
                    if (Current != '>')
                        TagName();
                    if (Current == '>')
                        One(TokenKind.MoreThan);
                    return;
                }
                Element();
            }
            else
            {
                var from = pos;
                Read(ChildrenMode);
                for (var at = from; at < pos; at++)
                    if (text[at] is '>' or '}')
                        diagnostics.Report(TypeScriptCodes.Syntax(new SourceSpan(source, at, 1),
                            text[at] == '>' ? 1382 : 1381, $"Unexpected token '{text[at]}' in JSX text."));
            }
        }
    }

    // Tag punctuation admits ordinary TypeScript trivia, including comments
    // between attributes and in fragment delimiters. Child text never does.
    private void SkipTagTrivia()
    {
        if (!char.IsWhiteSpace(Current) && Current is not ('\uFEFF' or '/'))
            return;
        var lexer = new TypeScriptLexer(text.AsMemory());
        lexer.ResumeAfter(pos, (ushort)TokenKind.Identifier);
        pos = lexer.Next().Start;
        // Only consume the trivia. The next token belongs to the tag lexer,
        // which treats quoted attribute values differently from TS strings.
        foreach (var e in lexer.Errors)
            if (e.Start < pos)
                diagnostics.Report(SyntaxParser.LexicalError(source, text, e));
    }

    private void TagName()
    {
        if (!Name())
            return;
        if (Current == ':')
        {
            NamespaceSuffix();
            if (Current == '.')
                InvalidName();
            return;
        }
        while (Current == '.')
        {
            One(TokenKind.Dot);
            SkipTagTrivia();
            if (!Name())
                return;
            if (Current == ':')
                InvalidName();
        }
    }

    private void InvalidName() =>
        diagnostics.Report(TypeScriptCodes.Syntax(new SourceSpan(source, pos, 1), 1003, "Identifier expected."));

    private void NamespaceSuffix()
    {
        if (Current != ':')
            return;
        One(TokenKind.Colon);
        SkipTagTrivia();
        Name();
    }

    private bool Name()
    {
        if (pos >= text.Length || Read(TagMode) != TokenKind.JsxName)
            return false;
        SkipTagTrivia();
        return true;
    }

    private TokenKind Read(ushort mode)
    {
        var lexer = new TypeScriptLexer(text.AsMemory());
        lexer.StartInMode(mode, pos);
        var token = lexer.Next();
        pos = token.End;
        Emit((TokenKind)token.Kind, token.Start);
        ReportErrors(lexer);
        return (TokenKind)token.Kind;
    }

    private void Hole()
    {
        One(TokenKind.OpenBrace);
        Code(hole: true);
    }

    private void TypeArguments()
    {
        var lexer = new TypeScriptLexer(text.AsMemory());
        lexer.ResumeAfter(pos, (ushort)TokenKind.Identifier);
        var depth = 0;
        do
        {
            var t = lexer.Next();
            pos = t.Start;
            var kind = (TokenKind)t.Kind;
            if (kind == TokenKind.EndOfInput)
                break;
            if (kind is TokenKind.MoreThan or TokenKind.RightShiftArithmetic or TokenKind.RightShiftLogical or
                TokenKind.GreaterThanEquals or TokenKind.RightShiftArithmeticAssign or TokenKind.RightShiftLogicalAssign)
            {
                while (Current == '>' && depth > 0)
                {
                    One(TokenKind.MoreThan);
                    depth--;
                }
                if (depth == 0)
                    break;
                if (pos < t.End)
                    One(TokenKind.Assign);
                continue;
            }
            if (kind == TokenKind.LessThan)
                depth++;
            else if (kind == TokenKind.LeftShiftArithmetic)
                depth += 2;
            pos = t.End;
            Emit(kind, t.Start, t.NewlineBefore);
        }
        while (depth > 0);
        ReportErrors(lexer);
    }
}
