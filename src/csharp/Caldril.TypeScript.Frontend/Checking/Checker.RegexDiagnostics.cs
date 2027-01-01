using Caldril.TypeScript.Frontend.Syntax;
// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/
// {checker,grammarchecks}.go and tsc/internal/scanner/{scanner,regexp}.go.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: rescan the delimited literal in UTF-16, using an explicit stack for
// nested alternatives. The VM profile's portable regex validator is separate.
using System.Text;
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private Type CheckRegularExpressionLiteral(Node node)
    {
        var links = NodeLinksOf(node);
        if ((links.Flags & NodeCheckFlags.TypeChecked) == 0)
        {
            links.Flags |= NodeCheckFlags.TypeChecked;
            var file = GetSourceFileOfNode(node);
            if (!HasParseDiagnostics(file))
            {
                var text = file.SourceText;
                var start = SkipTriviaAt(text, node.Pos);
                if (start < node.End && text[start] == '/')
                {
                    int end = start + text.AsSpan(start, node.End - start).LastIndexOf('/');
                    if (end > start)
                        new RegexLiteralScanner(this, node, text, end).Scan(start + 1);
                }
            }
        }
        return globalRegExpType;
    }

    private sealed class RegexLiteralScanner(Checker checker, Node literal, string text, int end)
    {
        private readonly ScriptTarget target = checker.compilerOptions.GetEmitScriptTarget();
        private int lastError = -1;
        private bool unicode;
        private bool sets;
        private int captures;
        private bool namedCaptureGroups;
        private readonly HashSet<string> names = [];
        private readonly List<(int Start, int End, string Name)> references = [];
        private readonly List<(int Start, int End, int Value)> decimalEscapes = [];

        // At '|' the preceding branch's names become available again. At ')'
        // names from every branch are visible to later siblings in the parent.
        private readonly HashSet<string> active = [];
        private readonly List<string> added = [];
        private readonly Stack<(int Start, HashSet<string>? Prior)> stack = new();

        private void Report(int start, int after, Diagnostic message, object? argument = null,
            string? misspelling = null, IEnumerable<string>? candidates = null)
        {
            if (lastError == start) return;
            lastError = start;
            var diagnostic = checker.AddDiagnostic(CheckerDiagnostic.Create(
                GetSourceFileOfNode(literal), start, after, message, argument is null ? [] : [argument]));
            // checkGrammarRegularExpressionLiteral attaches the suggestion to
            // the primary error at its original span. It never adds a second error.
            if (misspelling is not null && candidates is not null &&
                GetSpellingSuggestion(misspelling, candidates, CandidateName, string.CompareOrdinal) is { } suggestion)
                diagnostic.AddRelatedInfo(CheckerDiagnostic.Create(null, start, after, Diagnostic.Did_you_mean_0, suggestion));
        }

        private string CandidateName(string name)
        {
            CheckBudget();
            return name;
        }

        // A single literal can dominate the input. Account for rescanning
        // even when no additional AST nodes are visited.
        private int remaining = 1024;

        private void CheckBudget()
        {
            if (--remaining != 0) return;
            Caldril.Core.CompilationBudget.Checkpoint();
            remaining = 1024;
        }

        private char At(int pos)
        {
            CheckBudget();
            return pos < end ? text[pos] : '\0';
        }

        private int Flags(ref int pos, int limit, bool modifiers, int seen = 0)
        {
            const string flags = "dgimsuvy";
            while (pos < limit && Rune.TryGetRuneAt(text, pos, out var rune) && RegexIdentifiers.Accepts(rune.Value, false))
            {
                CheckBudget();
                var start = pos;
                var ch = text[pos];
                pos += rune.Utf16SequenceLength;
                int index = flags.IndexOf(ch);
                int bit = 1 << index;
                if (index < 0)
                    Report(start, pos, Diagnostic.UnknownRegexFlag);
                else if ((seen & bit) != 0)
                    Report(start, pos, Diagnostic.DuplicateRegexFlag);
                else if (modifiers && ch is not ('i' or 'm' or 's'))
                    Report(start, pos, Diagnostic.InvalidSubpatternFlag);
                else if (!modifiers && ch is 'u' or 'v' && unicode)
                    Report(start, pos, Diagnostic.ConflictingUnicodeFlags);
                else
                {
                    seen |= bit;
                    if (modifiers) continue;
                    unicode |= ch is 'u' or 'v';
                    sets |= ch == 'v';
                    var minimum = ch switch
                    {
                        'd' => ScriptTarget.ES2022, 's' => ScriptTarget.ES2018, 'v' => ScriptTarget.ES2024,
                        _ => ScriptTarget.None
                    };
                    if (target < minimum)
                        Report(start, pos, Diagnostic.RegexFlagTarget, minimum.ToString().ToLowerInvariant());
                }
            }
            return seen;
        }

        // ReScanSlashToken's delimiter pass recognizes named captures anywhere
        // in the body, including those following an otherwise legal identity
        // escape. Only legacy-mode \k needs this lookahead.
        private bool HasNamedCapture(int pos)
        {
            bool inClass = false;
            while (pos < end)
            {
                CheckBudget();
                switch (text[pos++])
                {
                    case '\\': pos++; break;
                    case '[': inClass = true; break;
                    case ']': inClass = false; break;
                    case '(' when !inClass && At(pos) == '?' && At(pos + 1) == '<' && At(pos + 2) is not ('!' or '='):
                        return true;
                }
            }
            return false;
        }

        internal void Scan(int pos)
        {
            int flags = end + 1;
            Flags(ref flags, literal.End, false);
            if (!unicode && text.AsSpan(pos, end - pos).Contains(@"\k", StringComparison.Ordinal))
                namedCaptureGroups = HasNamedCapture(pos);
            stack.Push((0, null));
            var groups = new Stack<bool>();
            bool quantifiable = false;
            while (pos < end)
            {
                CheckBudget();
                var start = pos;
                bool previousTerm = quantifiable;
                quantifiable = true;
                switch (text[pos++])
                {
                    case '^': case '$':
                        quantifiable = false;
                        break;
                    case '*': case '+': case '?': case '{':
                        quantifiable = Quantifier(ref pos, previousTerm);
                        break;
                    case '(':
                        bool mayRepeat = true;
                        if (At(pos) != '?')
                            captures++;
                        else
                        {
                            pos++;
                            if (At(pos) is '=' or '!') { pos++; mayRepeat = !unicode; }
                            else if (At(pos) == '<')
                            {
                                pos++;
                                if (At(pos) is '=' or '!') { pos++; mayRepeat = false; }
                                else
                                {
                                    GroupName(ref pos, false);
                                    captures++;
                                }
                            }
                            else
                            {
                                int from = pos;
                                int selected = Flags(ref pos, end, true);
                                if (At(pos) == '-')
                                {
                                    pos++;
                                    Flags(ref pos, end, true, selected);
                                    if (pos == from + 1)
                                        Report(from, pos, Diagnostic.MissingSubpatternFlags);
                                }
                                if (pos != from && target < ScriptTarget.ES2025)
                                    Report(from, pos, Diagnostic.RegexModifierTarget, "es2025");
                                if (At(pos) == ':') pos++;
                                else Report(pos, pos, Diagnostic.X_0_expected, ":");
                            }
                        }
                        groups.Push(mayRepeat);
                        quantifiable = false;
                        stack.Push((added.Count, null));
                        break;
                    case '|':
                        quantifiable = false;
                        var (first, prior) = stack.Pop();
                        for (int i = first; i < added.Count; i++)
                        {
                            CheckBudget();
                            (prior ??= []).Add(added[i]);
                            active.Remove(added[i]);
                        }
                        added.RemoveRange(first, added.Count - first);
                        stack.Push((first, prior));
                        break;
                    case ')':
                        quantifiable = groups.Count == 0 || groups.Pop();
                        if (stack.Count == 1)
                            Report(start, pos, Diagnostic.UnexpectedRegexCharacter, ")");
                        else if (stack.Pop().Prior is { } previous)
                            foreach (var name in previous)
                            {
                                CheckBudget();
                                if (active.Add(name)) added.Add(name);
                            }
                        break;
                    case '[':
                        if (sets) ClassSet(ref pos);
                        else ClassRanges(ref pos);
                        break;
                    case '\\':
                        quantifiable = At(pos) is not ('b' or 'B');
                        if (At(pos) == 'k' && At(pos + 1) == '<')
                        {
                            pos += 2;
                            GroupName(ref pos, true);
                        }
                        else if (At(pos) is >= '1' and <= '9')
                        {
                            int digits = pos;
                            while (char.IsAsciiDigit(At(pos))) pos++;
                            decimalEscapes.Add((digits, pos, int.TryParse(text.AsSpan(digits, pos - digits), out int n) ? n : int.MaxValue));
                        }
                        else
                            Escape(ref pos, false);
                        break;
                    case ']' or '}' when unicode:
                        Report(start, pos, Diagnostic.UnexpectedRegexCharacter, text[start]);
                        break;
                }
            }
            if (stack.Count > 1) Report(end, end, Diagnostic.X_0_expected, ")");
            foreach (var reference in references)
                if (!names.Contains(reference.Name))
                    Report(reference.Start, reference.End, Diagnostic.MissingCaptureGroupName, reference.Name, reference.Name, names);
            foreach (var escape in decimalEscapes)
                if (escape.Value > captures)
                {
                    if (captures == 0)
                        Report(escape.Start, escape.End, Diagnostic.NoCapturingGroups);
                    else
                        Report(escape.Start, escape.End, Diagnostic.InvalidBackreference, captures);
                }
        }

        // Annex B treats an incomplete quantifier as literal text. Compare
        // decimal strings directly so an arbitrarily large bound cannot wrap.
        private bool Quantifier(ref int pos, bool hasOperand)
        {
            int start = pos - 1;
            if (text[start] == '{')
            {
                int first = pos;
                while (char.IsAsciiDigit(At(pos))) pos++;
                int comma = pos;
                if (comma == first && !unicode) return true;
                if (At(pos) == ',')
                {
                    int second = ++pos;
                    while (char.IsAsciiDigit(At(pos))) pos++;
                    if (comma == first)
                    {
                        if (pos == second && At(pos) != '}')
                        {
                            Report(start, start + 1, Diagnostic.UnexpectedRegexCharacter, "{");
                            return true;
                        }
                        Report(first, first, Diagnostic.IncompleteQuantifier);
                    }
                    else if (pos != second && (unicode || At(pos) == '}'))
                    {
                        var lower = text.AsSpan(first, comma - first).TrimStart('0');
                        var upper = text.AsSpan(second, pos - second).TrimStart('0');
                        if (lower.Length > upper.Length || lower.Length == upper.Length && lower.SequenceCompareTo(upper) > 0)
                            Report(first, pos, Diagnostic.InvalidQuantifierRange);
                    }
                }
                else if (comma == first)
                {
                    Report(start, start + 1, Diagnostic.UnexpectedRegexCharacter, "{");
                    return true;
                }
                if (At(pos) == '}') pos++;
                else if (!unicode) return true;
                else Report(pos, pos, Diagnostic.X_0_expected, "}");
            }
            if (At(pos) == '?') pos++;
            if (!hasOperand) Report(start, pos, Diagnostic.NothingToRepeat);
            return false;
        }

        private void GroupName(ref int pos, bool reference)
        {
            int start = pos;
            var name = new StringBuilder();
            while (pos < end)
            {
                int next = pos;
                int point;
                if (At(pos) == '\\' && At(pos + 1) == 'u')
                {
                    next += 2;
                    point = HexEscape(ref next, true, true);
                }
                else if (Rune.TryGetRuneAt(text, pos, out var rune))
                {
                    point = rune.Value;
                    next += rune.Utf16SequenceLength;
                }
                else break;
                if (!RegexIdentifiers.Accepts(point, start == pos)) break;
                name.Append(char.ConvertFromUtf32(point));
                pos = next;
            }
            string value = name.ToString();
            if (pos == start)
                Report(pos, pos, Diagnostic.ExpectedCaptureGroupName);
            else if (reference)
                references.Add((start, pos, value));
            else if (!active.Add(value))
                Report(start, pos, Diagnostic.ConflictingCaptureGroupName);
            else
            {
                added.Add(value);
                if (!names.Add(value) && target is >= ScriptTarget.ES2018 and < ScriptTarget.ES2025)
                    Report(start, pos, Diagnostic.DuplicateCaptureGroupTarget, "es2025");
            }
            if (At(pos) == '>') pos++;
            else Report(pos, pos, Diagnostic.X_0_expected, ">");
            if (!reference && target < ScriptTarget.ES2018)
                Report(start - 1, pos, Diagnostic.NamedCaptureGroupTarget);
        }

        // In a group name, peek without reporting. A rejected escape is then
        // rescanned in the pattern after reporting the missing name or '>'.
        private int HexEscape(ref int pos, bool isUnicode, bool peek)
        {
            int slash = pos - 2;
            bool extended = isUnicode && At(pos) == '{';
            if (extended) pos++;
            int start = pos;
            int count = extended ? int.MaxValue : isUnicode ? 4 : 2;
            int value = 0;
            while (pos - start < count && char.IsAsciiHexDigit(At(pos)))
            {
                var c = text[pos++];
                if (value <= 0x10ffff)
                    value = value * 16 + (char.IsAsciiDigit(c) ? c - '0' : (c | 32) - 'a' + 10);
            }
            if (pos == start || !extended && pos - start != count)
            {
                if (!peek) Report(pos, pos, Diagnostic.HexadecimalDigitExpected);
                value = -1;
            }
            else if (extended)
            {
                if (value > 0x10ffff)
                {
                    if (!peek) Report(start, pos, Diagnostic.ExtendedUnicodeEscapeOutOfRange);
                    value = -1;
                }
                if (At(pos) == '}') pos++;
                else
                {
                    if (!peek && pos == end) Report(pos, pos, Diagnostic.UnexpectedEndOfText);
                    else if (!peek) Report(pos, pos, Diagnostic.UnterminatedUnicodeEscape);
                    value = -1;
                }
            }
            else if ((unicode || peek) && value is >= 0xd800 and <= 0xdbff &&
                At(pos) == '\\' && At(pos + 1) == 'u' && At(pos + 2) != '{' && pos + 6 <= end &&
                int.TryParse(text.AsSpan(pos + 2, 4), System.Globalization.NumberStyles.AllowHexSpecifier, null, out int low) &&
                low is >= 0xdc00 and <= 0xdfff)
            {
                pos += 6;
                value = char.ConvertToUtf32((char)value, (char)low);
            }
            if (extended && !peek && !unicode)
                Report(slash, pos, Diagnostic.UnicodeEscapeRequiresFlag);
            return value;
        }

        // A negative result denotes a class rather than a single character.
        private int Escape(ref int pos, bool inClass, bool inString = false)
        {
            if (pos >= end)
            {
                // Defensive scanner check. A dangling backslash in a source
                // literal normally makes its closing slash unavailable (TS1161).
                Report(pos - 1, pos, Diagnostic.UndeterminedCharacterEscape);
                return InvalidCharacter;
            }
            int start = pos - 1;
            char ch = text[pos++];
            switch (ch)
            {
                case 'u': case 'x':
                    return HexEscape(ref pos, ch == 'u', false);
                case 'w' or 'W' or 's' or 'S' or 'd' or 'D' when !inString: return Set;
                case 'k' when !inClass:
                    if (unicode || namedCaptureGroups)
                        Report(start, pos, Diagnostic.MissingNamedReference);
                    return ch;
                case 'q' when sets && !inString:
                    if (inClass) return ClassStrings(ref pos);
                    Report(start, pos, Diagnostic.StringEscapeOutsideCharacterClass);
                    return Set;
                case 'p' or 'P' when !inString: return PropertyEscape(ref pos, start, ch);
                case 'c':
                    if (char.IsAsciiLetter(At(pos))) return text[pos++] & 0x1f;
                    if (unicode) Report(start, pos, Diagnostic.InvalidControlEscape);
                    return -1;
                case 'b': return '\b';
                case 't': return '\t';
                case 'n': return '\n';
                case 'v': return '\v';
                case 'f': return '\f';
                case 'r': return '\r';
                case '0' when !char.IsAsciiDigit(At(pos)): return 0;
                case >= '0' and <= '7':
                    int octal = ch - '0';
                    if (ch <= '3' && At(pos) is >= '0' and <= '7') octal = 8 * octal + text[pos++] - '0';
                    if (At(pos) is >= '0' and <= '7') octal = 8 * octal + text[pos++] - '0';
                    if (inClass && ch != '0')
                        Report(start, pos, Diagnostic.OctalEscapeInCharacterClass, $"\\x{octal:x2}");
                    else
                        Report(start, pos, Diagnostic.InvalidOctalEscape, $"\\x{octal:x2}");
                    return octal;
                case '8': case '9':
                    Report(start, pos, Diagnostic.DecimalEscapeInCharacterClass);
                    return ch;
            }
            if (unicode && !"^$/\\.*+?()[]{}|'\"".Contains(ch) && !(ch == 'B' && !inClass) &&
                !(inClass && (ch == '-' || sets && "&!#%,:;<=>@`~".Contains(ch))))
            {
                if (char.IsSurrogatePair(ch, At(pos))) pos++;
                Report(start, pos, Diagnostic.InvalidRegexEscape);
            }
            return ch;
        }

        private string PropertyWord(ref int pos)
        {
            int start = pos;
            while (char.IsAsciiLetterOrDigit(At(pos)) || At(pos) == '_') pos++;
            return text[start..pos];
        }

        private int PropertyEscape(ref int pos, int start, char ch)
        {
            if (At(pos) != '{')
            {
                if (unicode)
                    Report(start, pos, Diagnostic.MissingUnicodeProperty, ch);
                return ch;
            }
            int property = Set;
            int first = ++pos;
            string name = PropertyWord(ref pos);
            if (At(pos) == '=')
            {
                var values = name switch
                {
                    "General_Category" or "gc" => RegexUnicodeProperties.Categories,
                    "Script" or "sc" or "Script_Extensions" or "scx" => RegexUnicodeProperties.Scripts,
                    _ => null
                };
                if (name.Length == 0) Report(pos, pos, Diagnostic.ExpectedUnicodePropertyName);
                else if (values is null)
                    Report(first, pos, Diagnostic.UnknownUnicodePropertyName, misspelling: name, candidates: RegexUnicodeProperties.NonBinary);
                int second = ++pos;
                string value = PropertyWord(ref pos);
                if (value.Length == 0) Report(pos, pos, Diagnostic.ExpectedUnicodePropertyValue);
                else if (values is not null && !values.Contains(value))
                    Report(second, pos, Diagnostic.UnknownUnicodePropertyValue, misspelling: value, candidates: values);
            }
            else if (name.Length == 0) Report(pos, pos, Diagnostic.ExpectedUnicodePropertyNameOrValue);
            else if (RegexUnicodeProperties.Strings.Contains(name))
            {
                if (!sets)
                    Report(first, pos, Diagnostic.UnicodePropertyRequiresSets);
                else if (ch == 'P')
                    Report(first, pos, Diagnostic.StringsInNegatedClass);
                else
                    property = SetWithStrings;
            }
            else if (!RegexUnicodeProperties.Categories.Contains(name) && !RegexUnicodeProperties.Binary.Contains(name))
                Report(first, pos, Diagnostic.UnknownUnicodePropertyNameOrValue, misspelling: name, candidates:
                    RegexUnicodeProperties.Categories.Concat(RegexUnicodeProperties.Binary).Concat(RegexUnicodeProperties.Strings));
            if (At(pos) == '}') pos++;
            else Report(pos, pos, Diagnostic.X_0_expected, "}");
            if (!unicode)
                Report(start, pos, Diagnostic.UnicodePropertyRequiresFlag);
            return property;
        }

        private int ClassAtom(ref int pos)
        {
            char ch = text[pos++];
            if (ch == '\\') return Escape(ref pos, true);
            if (unicode && char.IsSurrogatePair(ch, At(pos))) return char.ConvertToUtf32(ch, text[pos++]);
            return ch;
        }

        // scanner/regexp.go, scanClassSetExpression. Every nested bracket pair
        // chooses its own operator. Keep an explicit stack so deeply nested
        // literals do not consume the process call stack.
        private const int Set = -1;
        private const int SetWithStrings = -2;
        private const int InvalidCharacter = -3;

        private enum SetMode { First, Union, Intersection, Subtraction }

        private struct SetExpression(int start, bool negated)
        {
            public readonly int Start = start;
            public readonly bool Negated = negated;
            public SetMode Mode;
            public bool Strings;
            public int OperandStart;
            public bool Range;
            public int LowStart;
            public int Low;
        }

        private void ClassSet(ref int pos)
        {
            var parents = new Stack<SetExpression>();
            var current = BeginSet(ref pos);
            while (true)
            {
                int atom;
                if (pos >= end || At(pos) == ']')
                {
                    if (current.Negated && current.Mode == SetMode.Intersection && current.Strings)
                        Report(current.Start, pos, Diagnostic.StringsInNegatedClass);
                    if (pos < end) pos++;
                    else Report(pos, pos, Diagnostic.X_0_expected, "]");
                    if (parents.Count == 0) return;
                    atom = current.Strings && !current.Negated ? SetWithStrings : Set;
                    current = parents.Pop();
                }
                else
                {
                    char ch = At(pos);
                    bool pair = ch is '-' or '&' && At(pos + 1) == ch;
                    if (current.Mode is SetMode.Intersection or SetMode.Subtraction)
                    {
                        int from = pos;
                        if (ch is '-' or '&')
                        {
                            pos += pair ? 2 : 1;
                            if (!pair && ch == '&')
                                Unexpected(from);
                            else if (!pair || (ch == '&') != (current.Mode == SetMode.Intersection))
                                Report(from, pos, Diagnostic.MixedCharacterClassOperators);
                            if (pair && ch == '&' && At(pos) == '&') Unexpected(pos++);
                        }
                        else
                            Report(pos, pos, Diagnostic.X_0_expected, current.Mode == SetMode.Intersection ? "&&" : "--");
                        if (pos >= end || At(pos) == ']')
                        {
                            Report(pos, pos, Diagnostic.ExpectedClassSetOperand);
                            continue;
                        }
                    }
                    else if (current.Mode == SetMode.Union && !current.Range && pair)
                    {
                        Report(pos, pos + 2, Diagnostic.MixedCharacterClassOperators);
                        pos += 2;
                        if (ch == '&' && At(pos) == '&') Unexpected(pos++);
                        continue;
                    }

                    current.OperandStart = pos;
                    if (current.Mode == SetMode.First && pair)
                    {
                        Report(pos, pos, Diagnostic.ExpectedClassSetOperand);
                        atom = Set;
                    }
                    else if (At(pos) == '[')
                    {
                        parents.Push(current);
                        pos++;
                        current = BeginSet(ref pos);
                        continue;
                    }
                    else atom = ClassSetCharacter(ref pos, false);
                }

                int start = current.OperandStart;
                if (current.Mode == SetMode.Intersection)
                {
                    current.Strings &= atom == SetWithStrings;
                    continue;
                }
                // Subtraction can only retain strings already in the left operand.
                if (current.Mode == SetMode.Subtraction) continue;
                if (current.Mode == SetMode.First)
                    current.Mode = At(pos) == At(pos + 1) ? At(pos) switch
                    {
                        '&' => SetMode.Intersection,
                        '-' => SetMode.Subtraction,
                        _ => SetMode.Union
                    } : SetMode.Union;

                if (atom == SetWithStrings)
                {
                    current.Strings = true;
                    if (current.Negated && current.Mode != SetMode.Intersection)
                        Report(start, pos, Diagnostic.StringsInNegatedClass);
                }
                if (current.Mode != SetMode.Union) continue;
                if (current.Range)
                {
                    if (atom is Set or SetWithStrings)
                        Report(start, pos, Diagnostic.InvalidCharacterClassBound);
                    else if (atom >= 0 && current.Low > atom)
                        Report(current.LowStart, pos, Diagnostic.ReversedCharacterClassRange);
                    current.Range = false;
                }
                else if (At(pos) == '-' && At(pos + 1) != '-')
                {
                    if (pos + 1 < end && At(pos + 1) != ']')
                    {
                        if (atom is Set or SetWithStrings)
                            Report(start, pos, Diagnostic.InvalidCharacterClassBound);
                        current.Range = true;
                        current.Low = atom;
                        current.LowStart = start;
                    }
                    pos++;
                }
            }
        }

        private SetExpression BeginSet(ref int pos)
        {
            bool negated = At(pos) == '^';
            if (negated) pos++;
            return new SetExpression(pos, negated);
        }

        private void Unexpected(int start) =>
            Report(start, start + 1, Diagnostic.UnexpectedRegexCharacter, text[start]);

        private int ClassSetCharacter(ref int pos, bool inString)
        {
            int start = pos;
            char ch = text[pos];
            if (ch == '\\')
            {
                pos++;
                return Escape(ref pos, true, inString);
            }
            if (ch == At(pos + 1) && "&!#%*+,.:;<=>?@`~".Contains(ch))
            {
                pos += 2;
                Report(start, pos, Diagnostic.ReservedDoublePunctuator);
                return InvalidCharacter;
            }
            if ("/()[]{}-|".Contains(ch)) Unexpected(pos);
            return ClassAtom(ref pos);
        }

        private int ClassStrings(ref int pos)
        {
            if (At(pos) != '{')
            {
                Report(pos - 2, pos, Diagnostic.MissingStringAlternatives);
                return 'q';
            }
            pos++;
            bool strings = false;
            int count = 0;
            while (pos < end)
            {
                if (At(pos) is '|' or '}')
                {
                    strings |= count != 1;
                    count = 0;
                    if (text[pos++] == '}') return strings ? SetWithStrings : Set;
                }
                else
                {
                    ClassSetCharacter(ref pos, true);
                    count++;
                }
            }
            Report(pos, pos, Diagnostic.X_0_expected, "}");
            return strings ? SetWithStrings : Set;
        }

        private void ClassRanges(ref int pos)
        {
            if (At(pos) == '^') pos++;
            while (pos < end)
            {
                if (At(pos) == ']')
                {
                    pos++;
                    return;
                }
                int start = pos;
                int low = ClassAtom(ref pos);
                if (At(pos) != '-' || At(pos + 1) == ']' || pos + 1 >= end) continue;
                if (low < 0 && unicode)
                    Report(start, pos, Diagnostic.InvalidCharacterClassBound);
                int highStart = ++pos;
                int high = ClassAtom(ref pos);
                if (high < 0 && unicode)
                    Report(highStart, pos, Diagnostic.InvalidCharacterClassBound);
                else if (high >= 0 && low > high)
                {
                    // The native scanner splits astral characters into two units
                    // in legacy mode but cannot place a span inside a UTF-8 rune.
                    if (!unicode && char.IsLowSurrogate(text[start]) && char.IsHighSurrogate(text[start - 1])) start--;
                    int after = !unicode && char.IsSurrogatePair(text[pos - 1], At(pos)) ? pos - 1 : pos;
                    Report(start, after, Diagnostic.ReversedCharacterClassRange);
                }
            }
            Report(end, end, Diagnostic.X_0_expected, "]");
        }
    }
}
