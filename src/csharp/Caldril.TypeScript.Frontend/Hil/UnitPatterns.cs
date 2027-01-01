using Caldril.TypeScript.Frontend.Syntax;

namespace Caldril.TypeScript.Frontend.Hil;

internal static class UnitPatterns
{
    // spec: INTRINSIC-014(2). A literal and a constant constructor
    // have the same grammar, flags and expanded size limit.
    internal static string? Problem(string pattern, string flags) =>
        Problem(pattern, flags, out _);

    internal static string? Problem(string pattern, string flags, out bool legacy)
    {
        var code = RegexSyntax.Inspect(pattern, flags, byUnits: true).Diagnostic.Code;
        legacy = code == RegexSyntax.Error.Syntax && !flags.Contains('u');
        return code switch
        {
            RegexSyntax.Error.None => null,
            RegexSyntax.Error.Flag => "Use only d, g, i, m, s, u and y, each at most once.",
            RegexSyntax.Error.NeedsUnicode => "This escape needs the u flag.",
            RegexSyntax.Error.Unicode => "Use a Unicode code point at most U+10FFFF.",
            RegexSyntax.Error.Property => "Use a known Unicode property and its exact spelling.",
            RegexSyntax.Error.Backreference => "Compare the captures after the match instead of using a backreference.",
            RegexSyntax.Error.Limit => "Split the regular expression into smaller patterns.",
            _ => @"Invalid regular expression syntax. Escape literal brackets and braces as \], \{ or \}. Use complete escapes and repeat a consuming atom.",
        };
    }
}
