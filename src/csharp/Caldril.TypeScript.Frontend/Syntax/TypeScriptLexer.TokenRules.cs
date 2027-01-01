using System.Globalization;
using Rdpg.Runtime;

#if TSPARSE
namespace TsParse.Generated;
#else
namespace Caldril.TypeScript.Frontend.Syntax.Generated;
#endif

// Actions of @validate alternatives in TypeScript.ebnf. Both generated
// lexers use the same rules and diagnostics, before the parser sees a token.
partial class TypeScriptLexer
{
    protected override void Validate(ushort code, ReadOnlySpan<char> token, int start)
    {
        switch ((TypeScriptLexerError)code)
        {
            case TypeScriptLexerError.IdentifierEscape:
                CheckIdentifier(token, start);
                break;
            case TypeScriptLexerError.StringEscape:
                CheckEscapes(token[1..^1], start + 1, false, ReportError);
                break;
            case TypeScriptLexerError.UnterminatedString:
                var end = start + token.Length;
                CheckEscapes(token[1..], start + 1, end == SourceLength, ReportError);
                if (Errors.Count == 0 || Errors[^1].Start != end)
                    ReportError(code, end, 0);
                break;
            default:
                throw new InvalidOperationException($"Unknown TypeScript token validation {code}.");
        }
    }

    private void CheckIdentifier(ReadOnlySpan<char> token, int start)
    {
        // UnicodeEscape guarantees complete hex groups. The pin checks
        // each escape individually, even a pair of surrogate escapes.
        for (var pos = 0; pos < token.Length;)
        {
            var slash = token[pos..].IndexOf('\\');
            if (slash < 0)
                break;
            var at = pos + slash;
            var braced = token[at + 2] == '{';
            var first = at + (braced ? 3 : 2);
            var count = braced ? token[first..].IndexOf('}') : 4;
            if (!TryCodePoint(token.Slice(first, count), out var scalar) ||
                scalar is >= 0xd800 and <= 0xdfff || !IsIdentifierCharacter(scalar, at == 0))
                ReportError((ushort)TypeScriptLexerError.InvalidCharacter, start + at, 1);
            pos = first + count + (braced ? 1 : 0);
        }
    }

    private static bool IsIdentifierCharacter(int scalar, bool first)
    {
        if (scalar < 128)
            return char.IsAsciiLetter((char)scalar) || scalar is '$' or '_' || !first && char.IsAsciiDigit((char)scalar);
        // Ask the grammar's own WordStart/WordPart tables. Prefixing an
        // identifier start selects WordPart for the single decoded scalar.
        var value = char.ConvertFromUtf32(scalar);
        if (!first)
            value = "_" + value;
        var token = new TypeScriptLexer(value.AsMemory()).Next();
        return token.Kind == (ushort)TokenKind.Identifier && token.Length == value.Length;
    }

    private static bool TryCodePoint(ReadOnlySpan<char> hex, out int value) =>
        int.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value) &&
        value is >= 0 and <= 0x10ffff;

    // scanner.scanEscapeSequence and scanUnicodeEscape. String literals
    // validate here. Untagged template pieces share this scanner once the
    // parser has distinguished them from tagged templates.
    internal static void CheckEscapes(ReadOnlySpan<char> body, int offset, bool atEof, Action<ushort, int, int> report)
    {
        for (var pos = 0; pos < body.Length;)
        {
            var slash = body[pos..].IndexOf('\\');
            if (slash < 0)
                break;
            var at = pos + slash;
            pos = at + 1;
            if (pos == body.Length)
            {
                if (atEof)
                    report(1126, offset + pos, 0);
                break;
            }

            var escape = body[pos++];
            switch (escape)
            {
                case '0' when pos == body.Length || !char.IsAsciiDigit(body[pos]):
                    break;
                case >= '0' and <= '7':
                    var limit = at + (escape <= '3' ? 4 : 3);
                    while (pos < body.Length && pos < limit && body[pos] is >= '0' and <= '7')
                        pos++;
                    report(1487, offset + at, pos - at);
                    break;
                case '8' or '9':
                    report(1488, offset + at, 2);
                    break;
                case 'u' when pos < body.Length && body[pos] == '{':
                    var first = ++pos;
                    while (pos < body.Length && char.IsAsciiHexDigit(body[pos]))
                        pos++;
                    if (pos == first)
                    {
                        report(1125, offset + pos, 0);
                        break;
                    }
                    if (!TryCodePoint(body[first..pos], out _))
                        report(1198, offset + first, pos - first);
                    if (pos < body.Length && body[pos] == '}')
                        pos++;
                    else if (pos == body.Length && atEof)
                        report(1126, offset + pos, 0);
                    else
                        report(1199, offset + pos, 0);
                    break;
                case 'u' or 'x':
                    var width = escape == 'u' ? 4 : 2;
                    while (width > 0 && pos < body.Length && char.IsAsciiHexDigit(body[pos]))
                    {
                        pos++;
                        width--;
                    }
                    if (width > 0)
                        report(1125, offset + pos, 0);
                    break;
            }
        }
    }

    internal static string EscapeMessage(ushort code, ReadOnlySpan<char> text) => code switch
    {
        1125 => "Hexadecimal digit expected.",
        1126 => "Unexpected end of text.",
        1198 => "An extended Unicode escape value must be between 0x0 and 0x10FFFF inclusive.",
        1199 => "Unterminated Unicode escape sequence.",
        1487 => string.Create(CultureInfo.InvariantCulture,
            $"Octal escape sequences are not allowed. Use the syntax '\\x{Convert.ToInt32(text[1..].ToString(), 8):x2}'."),
        1488 => $"Escape sequence '{text}' is not allowed.",
        _ => throw new InvalidOperationException($"Unknown TypeScript escape diagnostic {code}."),
    };

    // Translate generated error symbols to the pin's code and UTF-16 range.
    // The minus preceding an octal literal contributes one unit, including
    // when the scanner skipped trivia before the number (scanNumber).
    internal static (int Code, int Start, int Length, string Message)? DiagnosticFor(string source, LexError error)
    {
        var (code, start, length) = error;
        switch ((TypeScriptLexerError)code)
        {
            case TypeScriptLexerError.NegativeLegacyOctal:
            case TypeScriptLexerError.LegacyOctal:
                var negative = code == (ushort)TypeScriptLexerError.NegativeLegacyOctal;
                var digits = source.AsSpan(start, length).TrimStart('0');
                // strconv.ParseInt saturates at the largest signed 64-bit value.
                var octal = digits.Length switch { 0 => "0", > 21 => "777777777777777777777", _ => digits.ToString() };
                var prefix = negative ? "-0o" : "0o";
                return (1121, negative ? start - 1 : start, negative ? length + 1 : length,
                    $"Octal literals are not allowed. Use the syntax '{prefix}{octal}'.");
            case TypeScriptLexerError.SeparatorAfterZero:
                return (6188, start + 1, 1, "Numeric separators are not allowed here.");
            case TypeScriptLexerError.LeadingZeroDecimal:
                return (1489, start, length, "Decimals with leading zeros are not allowed.");
            case TypeScriptLexerError.MalformedLeadingZero:
                // scanNumberFragment diagnoses separators or a missing
                // exponent digit before scanNumber reports the leading zero.
                for (var i = start + 1; i < start + length; i++)
                {
                    if (source[i] != '_')
                        continue;
                    if (char.IsAsciiDigit(source[i - 1]) && i + 1 < start + length)
                    {
                        if (source[i + 1] == '_')
                            return (6189, i + 1, 1, "Multiple consecutive numeric separators are not permitted.");
                        if (char.IsAsciiDigit(source[i + 1]))
                            continue;
                    }
                    return (6188, i, 1, "Numeric separators are not allowed here.");
                }
                return (1124, start + length, 0, "Digit expected.");
            case TypeScriptLexerError.InvalidCharacter:
                return (1127, start, length, "Invalid character.");
            case TypeScriptLexerError.UnterminatedString:
                return (1002, start, length, "Unterminated string literal.");
            case TypeScriptLexerError.UnterminatedBlockComment:
                return (1010, start, length, "'*/' expected.");
            case TypeScriptLexerError.UnterminatedRegularExpression:
                return (1161, start, length, "Unterminated regular expression literal.");
            case TypeScriptLexerError.UnterminatedTemplate:
                return (1160, start, length, "Unterminated template literal.");
            case TypeScriptLexerError.MalformedNumber:
                return null;
            default:
                return (code, start, length, EscapeMessage(code, source.AsSpan(start, length)));
        }
    }
}
