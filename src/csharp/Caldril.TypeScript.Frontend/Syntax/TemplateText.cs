// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/scanner/scanner.go.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: cook one segment of an already tokenized template.

using System.Globalization;
using System.Text;

namespace Caldril.TypeScript.Frontend.Syntax;

internal static class TemplateText
{
    // The cooked value of raw template text (scanner.go scanTemplateAndSetTokenValue with
    // scanEscapeSequence): line terminators normalized, escapes interpreted.
    internal static string Cook(string raw)
    {
        if (raw.IndexOf('\\', StringComparison.Ordinal) < 0 && raw.IndexOf('\r', StringComparison.Ordinal) < 0)
            return raw;
        var sb = new StringBuilder(raw.Length);
        for (var i = 0; i < raw.Length; i++)
        {
            var ch = raw[i];
            if (ch == '\r')
            {
                if (i + 1 < raw.Length && raw[i + 1] == '\n')
                    i++;
                sb.Append('\n');
                continue;
            }
            if (ch != '\\' || i + 1 >= raw.Length)
            {
                sb.Append(ch);
                continue;
            }
            var e = raw[++i];
            switch (e)
            {
                case '0' when i + 1 >= raw.Length || !char.IsAsciiDigit(raw[i + 1]):
                    sb.Append('\0');
                    break;
                case >= '0' and <= '9':
                    // A tagged template can contain an invalid numeric escape.
                    // The scanner keeps its spelling. The profile checks the raw segment.
                    sb.Append('\\').Append(e);
                    break;
                case 'b':
                    sb.Append('\b');
                    break;
                case 't':
                    sb.Append('\t');
                    break;
                case 'n':
                    sb.Append('\n');
                    break;
                case 'v':
                    sb.Append('\v');
                    break;
                case 'f':
                    sb.Append('\f');
                    break;
                case 'r':
                    sb.Append('\r');
                    break;
                case 'x' when i + 2 < raw.Length && char.IsAsciiHexDigit(raw[i + 1]) && char.IsAsciiHexDigit(raw[i + 2]):
                    sb.Append((char)int.Parse(raw.AsSpan(i + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    i += 2;
                    break;
                case 'u' when i + 1 < raw.Length && raw[i + 1] == '{':
                {
                    // An invalid escape keeps its raw text (the cooked value of an invalid
                    // escape is the escape as written, which is what the baselines print).
                    var close = i + 2;
                    while (close < raw.Length && char.IsAsciiHexDigit(raw[close]))
                        close++;
                    if (close == raw.Length || raw[close] != '}' ||
                        !int.TryParse(raw.AsSpan(i + 2, close - i - 2), NumberStyles.AllowHexSpecifier,
                            CultureInfo.InvariantCulture, out var codePoint) || codePoint is < 0 or > 0x10FFFF)
                    {
                        sb.Append('\\').Append(e);
                        break;
                    }
                    if (codePoint <= char.MaxValue)
                        sb.Append((char)codePoint);
                    else
                        sb.Append(char.ConvertFromUtf32(codePoint));
                    i = close;
                    break;
                }
                case 'u' when i + 4 < raw.Length && raw.AsSpan(i + 1, 4).ToString().All(char.IsAsciiHexDigit):
                    sb.Append((char)int.Parse(raw.AsSpan(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    i += 4;
                    break;
                case 'x':
                case 'u':
                    sb.Append('\\').Append(e);
                    break;
                case '\r':
                    if (i + 1 < raw.Length && raw[i + 1] == '\n')
                        i++;
                    break;
                case '\n':
                case '\u2028':
                case '\u2029':
                    break;
                default:
                    sb.Append(e);
                    break;
            }
        }
        return sb.ToString();
    }
}
