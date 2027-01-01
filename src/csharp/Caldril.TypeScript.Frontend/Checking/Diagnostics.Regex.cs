// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/diagnostics/diagnostics_generated.go.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#.

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Diagnostic
{
    public static readonly Diagnostic HexadecimalDigitExpected = new(1125,
        "Hexadecimal digit expected.");
    public static readonly Diagnostic UnexpectedEndOfText = new(1126,
        "Unexpected end of text.");
    public static readonly Diagnostic ExtendedUnicodeEscapeOutOfRange = new(1198,
        "An extended Unicode escape value must be between 0x0 and 0x10FFFF inclusive.");
    public static readonly Diagnostic UnterminatedUnicodeEscape = new(1199,
        "Unterminated Unicode escape sequence.");
    public static readonly Diagnostic InvalidOctalEscape = new(1487,
        "Octal escape sequences are not allowed. Use the syntax '{0}'.");
    public static readonly Diagnostic UnknownRegexFlag = new(1499,
        "Unknown regular expression flag.");
    public static readonly Diagnostic DuplicateRegexFlag = new(1500,
        "Duplicate regular expression flag.");
    public static readonly Diagnostic RegexFlagTarget = new(1501,
        "This regular expression flag is only available when targeting '{0}' or later.");
    public static readonly Diagnostic ConflictingUnicodeFlags = new(1502,
        "The Unicode (u) flag and the Unicode Sets (v) flag cannot be set simultaneously.");
    public static readonly Diagnostic NamedCaptureGroupTarget = new(1503,
        "Named capturing groups are only available when targeting 'ES2018' or later.");
    public static readonly Diagnostic MissingSubpatternFlags = new(1504,
        "Subpattern flags must be present when there is a minus sign.");
    public static readonly Diagnostic IncompleteQuantifier = new(1505,
        "Incomplete quantifier. Digit expected.");
    public static readonly Diagnostic InvalidQuantifierRange = new(1506,
        "Numbers out of order in quantifier.");
    public static readonly Diagnostic NothingToRepeat = new(1507,
        "There is nothing available for repetition.");
    public static readonly Diagnostic UnexpectedRegexCharacter = new(1508,
        "Unexpected '{0}'. Did you mean to escape it with backslash?");
    public static readonly Diagnostic InvalidSubpatternFlag = new(1509,
        "This regular expression flag cannot be toggled within a subpattern.");
    public static readonly Diagnostic MissingNamedReference = new(1510,
        "'\\k' must be followed by a capturing group name enclosed in angle brackets.");
    public static readonly Diagnostic StringEscapeOutsideCharacterClass = new(1511,
        "'\\q' is only available inside character class.");
    public static readonly Diagnostic InvalidControlEscape = new(1512,
        "'\\c' must be followed by an ASCII letter.");
    public static readonly Diagnostic UndeterminedCharacterEscape = new(1513,
        "Undetermined character escape.");
    public static readonly Diagnostic ExpectedCaptureGroupName = new(1514,
        "Expected a capturing group name.");
    public static readonly Diagnostic ConflictingCaptureGroupName = new(1515,
        "Named capturing groups with the same name must be mutually exclusive to each other.");
    public static readonly Diagnostic InvalidCharacterClassBound = new(1516,
        "A character class range must not be bounded by another character class.");
    public static readonly Diagnostic ReversedCharacterClassRange = new(1517,
        "Range out of order in character class.");
    public static readonly Diagnostic StringsInNegatedClass = new(1518,
        "Anything that would possibly match more than a single character is invalid inside a negated character class.");
    public static readonly Diagnostic MixedCharacterClassOperators = new(1519,
        "Operators must not be mixed within a character class. Wrap it in a nested class instead.");
    public static readonly Diagnostic ExpectedClassSetOperand = new(1520,
        "Expected a class set operand.");
    public static readonly Diagnostic MissingStringAlternatives = new(1521,
        "'\\q' must be followed by string alternatives enclosed in braces.");
    public static readonly Diagnostic ReservedDoublePunctuator = new(1522,
        "A character class must not contain a reserved double punctuator. Did you mean to escape it with backslash?");
    public static readonly Diagnostic ExpectedUnicodePropertyName = new(1523,
        "Expected a Unicode property name.");
    public static readonly Diagnostic UnknownUnicodePropertyName = new(1524,
        "Unknown Unicode property name.");
    public static readonly Diagnostic ExpectedUnicodePropertyValue = new(1525,
        "Expected a Unicode property value.");
    public static readonly Diagnostic UnknownUnicodePropertyValue = new(1526,
        "Unknown Unicode property value.");
    public static readonly Diagnostic ExpectedUnicodePropertyNameOrValue = new(1527,
        "Expected a Unicode property name or value.");
    public static readonly Diagnostic UnicodePropertyRequiresSets = new(1528,
        "Any Unicode property that would possibly match more than a single character is only available when the Unicode Sets (v) flag is set.");
    public static readonly Diagnostic UnknownUnicodePropertyNameOrValue = new(1529,
        "Unknown Unicode property name or value.");
    public static readonly Diagnostic UnicodePropertyRequiresFlag = new(1530,
        "Unicode property value expressions are only available when the Unicode (u) flag or the Unicode Sets (v) flag is set.");
    public static readonly Diagnostic MissingUnicodeProperty = new(1531,
        "'\\{0}' must be followed by a Unicode property value expression enclosed in braces.");
    public static readonly Diagnostic MissingCaptureGroupName = new(1532,
        "There is no capturing group named '{0}' in this regular expression.");
    public static readonly Diagnostic InvalidBackreference = new(1533,
        "This backreference refers to a group that does not exist. There are only {0} capturing groups in this regular expression.");
    public static readonly Diagnostic NoCapturingGroups = new(1534,
        "This backreference refers to a group that does not exist. There are no capturing groups in this regular expression.");
    public static readonly Diagnostic InvalidRegexEscape = new(1535,
        "This character cannot be escaped in a regular expression.");
    public static readonly Diagnostic OctalEscapeInCharacterClass = new(1536,
        "Octal escape sequences and backreferences are not allowed in a character class. If this was intended as an escape sequence, use the syntax '{0}' instead.");
    public static readonly Diagnostic DecimalEscapeInCharacterClass = new(1537,
        "Decimal escape sequences and backreferences are not allowed in a character class.");
    public static readonly Diagnostic UnicodeEscapeRequiresFlag = new(1538,
        "Unicode escape sequences are only available when the Unicode (u) flag or the Unicode Sets (v) flag is set.");
    public static readonly Diagnostic RegexModifierTarget = new(18062,
        "Regular expression pattern modifiers are only available when targeting '{0}' or later.");
    public static readonly Diagnostic DuplicateCaptureGroupTarget = new(18063,
        "Duplicate named capturing groups are only available when targeting '{0}' or later.");
}
