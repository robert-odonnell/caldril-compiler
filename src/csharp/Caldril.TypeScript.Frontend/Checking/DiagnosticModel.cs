// Ported from microsoft/TypeScript (revision 502a981):
// - tsc/internal/ast/diagnostic.go: Diagnostic (its fields, Clone, SetMessageChain, AddMessageChain,
//   SetRelatedInfo, AddRelatedInfo), NewDiagnostic, NewDiagnosticChain, NewCompilerDiagnostic,
//   DiagnosticsCollection (Add, GetGlobalDiagnostics, GetDiagnosticsForFile, GetDiagnostics),
//   EqualDiagnostics, EqualDiagnosticsNoRelatedInfo, equalMessageChain, compareMessageChainSize,
//   compareMessageChainContent, compareRelatedInfo, CompareDiagnostics;
// - tsc/internal/diagnostics/diagnostics.go: Category and its names;
// - tsc/internal/checker/utilities.go: NewDiagnosticForNode, NewDiagnosticChainForNode;
// - tsc/internal/scanner/scanner.go: GetErrorRangeForNode, getErrorRangeForArrowFunction,
//   GetRangeOfTokenAtPosition (with the token scan it needs), GetTokenPosOfNode,
//   ComputeLineOfPosition, GetECMALineOfPosition, GetECMAEndLinePosition;
// - tsc/internal/diagnosticwriter/diagnosticwriter.go: FlattenDiagnosticMessage,
//   flattenDiagnosticMessageChain.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. A diagnostic keeps its formatted text beside its message and
// arguments (there is no localization), and the node it was reported at (ours, for the
// frontend's spans). Positions are UTF-16 offsets into the source text, so the columns the
// baselines print are offsets from the line start. The token scan of GetRangeOfTokenAtPosition
// is a small scanner of one token, not upstream's scanner: identifiers and keywords, private
// names, numeric, string and template literals and the punctuators, with `>` always a single
// token as upstream's scanner returns it. JSDoc ranges and reparsed nodes are not translated.

using System.Globalization;
using System.Runtime.CompilerServices;
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal enum DiagnosticCategory
{
    Warning,
    Error,
    Suggestion,
    Message,
}

internal static class DiagnosticCategoryExtensions
{
    public static string Name(this DiagnosticCategory category) => category switch
    {
        DiagnosticCategory.Warning => "warning",
        DiagnosticCategory.Error => "error",
        DiagnosticCategory.Suggestion => "suggestion",
        DiagnosticCategory.Message => "message",
        _ => throw new InvalidOperationException("Unhandled diagnostic category"),
    };
}

internal sealed partial class Diagnostic
{
    // diagnostics.Message.Category. Messages default to errors; the chain and related-information
    // messages are declared with CategoryMessage, as upstream declares them.
    public DiagnosticCategory Category { get; } = DiagnosticCategory.Error;

    public Diagnostic(int code, DiagnosticCategory category, string text) : this(code, text) => Category = category;
}

internal sealed class CheckerTypeLimitException(CheckerDiagnostic diagnostic) : Exception(diagnostic.Message)
{
    public CheckerDiagnostic Diagnostic { get; } = diagnostic;
    public Node? At { get; set; }
}

// ast.Diagnostic
internal sealed class CheckerDiagnostic
{
    public CheckerDiagnostic(SourceFile? file, int pos, int end, int code, DiagnosticCategory category, Diagnostic? message, string[] messageArgs, string text)
    {
        File = file;
        Pos = pos;
        End = end;
        Code = code;
        Category = category;
        MessageKey = message;
        MessageArgs = messageArgs;
        Message = text;
    }

    // Kept for callers that build a diagnostic from a node, a code and a text.
    public CheckerDiagnostic(Node? node, int code, string message)
        : this(node is null ? null : GetSourceFileOfNode(node), 0, 0, code, DiagnosticCategory.Error, null, [], message)
    {
        Node = node;
        if (node is not null && File is not null)
            (Pos, End) = ErrorRanges.GetErrorRangeForNode(File, node);
    }

    public SourceFile? File { get; private set; }

    public int Pos { get; private set; }

    public int End { get; private set; }

    public int Length => End - Pos;

    public int Code { get; }

    public DiagnosticCategory Category { get; set; }

    // The message (diagnostics.Message) and its stringified arguments.
    public Diagnostic? MessageKey { get; }

    public string[] MessageArgs { get; }

    // The localized text of this diagnostic alone (its chain is separate).
    public string Message { get; }

    // The node the diagnostic was reported at, when it was (ours: the frontend's span).
    public Node? Node { get; init; }

    // An elaborated assignment can point inside a default (a property name,
    // array element or arrow body). Retain which check produced the error.
    public bool IsBindingDefaultError { get; set; }

    public List<CheckerDiagnostic>? MessageChain { get; private set; }

    public List<CheckerDiagnostic>? RelatedInformation { get; private set; }

    public bool SkippedOnNoEmit { get; private set; }

    public void SetFile(SourceFile? file) => File = file;

    public void SetLocation(int pos, int end)
    {
        Pos = pos;
        End = end;
    }

    public void SetSkippedOnNoEmit() => SkippedOnNoEmit = true;

    public CheckerDiagnostic SetMessageChain(List<CheckerDiagnostic>? messageChain)
    {
        MessageChain = messageChain;
        return this;
    }

    // Diagnostic.Clone: a shallow copy.
    public CheckerDiagnostic Clone()
    {
        var clone = new CheckerDiagnostic(File, Pos, End, Code, Category, MessageKey, MessageArgs, Message) { Node = Node };
        clone.IsBindingDefaultError = IsBindingDefaultError;
        clone.MessageChain = MessageChain;
        clone.RelatedInformation = RelatedInformation;
        clone.SkippedOnNoEmit = SkippedOnNoEmit;
        return clone;
    }

    public CheckerDiagnostic AddMessageChain(CheckerDiagnostic? messageChain)
    {
        if (messageChain is not null)
            (MessageChain ??= []).Add(messageChain);
        return this;
    }

    public CheckerDiagnostic SetRelatedInfo(List<CheckerDiagnostic>? relatedInformation)
    {
        RelatedInformation = relatedInformation;
        return this;
    }

    public CheckerDiagnostic AddRelatedInfo(CheckerDiagnostic? relatedInformation)
    {
        if (relatedInformation is not null)
            (RelatedInformation ??= []).Add(relatedInformation);
        return this;
    }

    // The message identity CompareDiagnostics orders by (upstream's message key).
    internal string MessageIdentity => MessageKey?.Text ?? Message;

    // ast.NewDiagnostic
    public static CheckerDiagnostic Create(SourceFile? file, int pos, int end, Diagnostic message, params object?[] args)
    {
        var stringified = StringifyArgs(args);
        return new CheckerDiagnostic(file, pos, end, message.Code, message.Category, message, stringified, message.Format(stringified));
    }

    // ast.NewDiagnosticChain. The new head keeps the chain's location, its node included (ours: the
    // frontend locates a diagnostic by its node, so a head without one would span the whole file).
    public static CheckerDiagnostic CreateChain(CheckerDiagnostic? chain, Diagnostic message, params object?[] args)
    {
        if (chain is not null)
        {
            var stringified = StringifyArgs(args);
            return new CheckerDiagnostic(chain.File, chain.Pos, chain.End, message.Code, message.Category, message, stringified, message.Format(stringified)) { Node = chain.Node }
                .AddMessageChain(chain).SetRelatedInfo(chain.RelatedInformation);
        }
        return Create(null, 0, 0, message, args);
    }

    // ast.NewCompilerDiagnostic
    public static CheckerDiagnostic CreateCompilerDiagnostic(Diagnostic message, params object?[] args) => Create(null, -1, -1, message, args);

    // diagnostics.StringifyArgs
    internal static string[] StringifyArgs(object?[] args)
    {
        var result = new string[args.Length];
        for (var i = 0; i < args.Length; i++)
        {
            result[i] = args[i] switch
            {
                null => "",
                string text => text,
                bool flag => flag ? "true" : "false",
                IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
                var other => other.ToString() ?? "",
            };
        }
        return result;
    }

    // diagnosticwriter.FlattenDiagnosticMessage
    public string Flatten(string newLine = "\n")
    {
        var text = new System.Text.StringBuilder(Message);
        foreach (var chain in MessageChain ?? [])
            FlattenChain(text, chain, newLine, 1);
        return text.ToString();
    }

    private static void FlattenChain(System.Text.StringBuilder text, CheckerDiagnostic chain, string newLine, int level)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        text.Append(newLine);
        for (var i = 0; i < level; i++)
            text.Append("  ");
        text.Append(chain.Message);
        foreach (var child in chain.MessageChain ?? [])
            FlattenChain(text, child, newLine, level + 1);
    }

    public override string ToString() => $"{File?.FileName}({Pos},{End}): {Category.Name()} TS{Code}: {Flatten()}";

    // ---- equality and order -------------------------------------------------------------------

    private static string PathOf(CheckerDiagnostic d) => d.File?.FileName ?? "";

    public static bool EqualDiagnostics(CheckerDiagnostic d1, CheckerDiagnostic d2)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (ReferenceEquals(d1, d2))
            return true;
        return EqualDiagnosticsNoRelatedInfo(d1, d2) && SequenceEqual(d1.RelatedInformation, d2.RelatedInformation, EqualDiagnostics);
    }

    public static bool EqualDiagnosticsNoRelatedInfo(CheckerDiagnostic d1, CheckerDiagnostic d2)
    {
        if (ReferenceEquals(d1, d2))
            return true;
        return PathOf(d1) == PathOf(d2) &&
            d1.Pos == d2.Pos && d1.End == d2.End &&
            d1.Code == d2.Code &&
            d1.Category == d2.Category &&
            d1.MessageIdentity == d2.MessageIdentity &&
            d1.MessageArgs.AsSpan().SequenceEqual(d2.MessageArgs) &&
            SequenceEqual(d1.MessageChain, d2.MessageChain, EqualMessageChain);
    }

    private static bool EqualMessageChain(CheckerDiagnostic c1, CheckerDiagnostic c2)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (ReferenceEquals(c1, c2))
            return true;
        return c1.Code == c2.Code &&
            c1.MessageArgs.AsSpan().SequenceEqual(c2.MessageArgs) &&
            SequenceEqual(c1.MessageChain, c2.MessageChain, EqualMessageChain);
    }

    private static bool SequenceEqual(List<CheckerDiagnostic>? a, List<CheckerDiagnostic>? b, Func<CheckerDiagnostic, CheckerDiagnostic, bool> equal)
    {
        var countA = a?.Count ?? 0;
        var countB = b?.Count ?? 0;
        if (countA != countB)
            return false;
        for (var i = 0; i < countA; i++)
        {
            if (!equal(a![i], b![i]))
                return false;
        }
        return true;
    }

    private static int CompareStrings(string[] a, string[] b)
    {
        for (var i = 0; i < a.Length && i < b.Length; i++)
        {
            var c = string.CompareOrdinal(a[i], b[i]);
            if (c != 0)
                return c;
        }
        return a.Length.CompareTo(b.Length);
    }

    private static int CompareMessageChainSize(List<CheckerDiagnostic>? c1, List<CheckerDiagnostic>? c2)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var c = (c2?.Count ?? 0) - (c1?.Count ?? 0);
        if (c != 0)
            return c;
        for (var i = 0; i < (c1?.Count ?? 0); i++)
        {
            c = CompareMessageChainSize(c1![i].MessageChain, c2![i].MessageChain);
            if (c != 0)
                return c;
        }
        return 0;
    }

    private static int CompareMessageChainContent(List<CheckerDiagnostic>? c1, List<CheckerDiagnostic>? c2)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        for (var i = 0; i < (c1?.Count ?? 0); i++)
        {
            var c = CompareStrings(c1![i].MessageArgs, c2![i].MessageArgs);
            if (c != 0)
                return c;
            if (c1[i].MessageChain is not null)
            {
                c = CompareMessageChainContent(c1[i].MessageChain, c2[i].MessageChain);
                if (c != 0)
                    return c;
            }
        }
        return 0;
    }

    private static int CompareRelatedInfo(List<CheckerDiagnostic>? r1, List<CheckerDiagnostic>? r2)
    {
        var c = (r2?.Count ?? 0) - (r1?.Count ?? 0);
        if (c != 0)
            return c;
        for (var i = 0; i < (r1?.Count ?? 0); i++)
        {
            c = CompareDiagnostics(r1![i], r2![i]);
            if (c != 0)
                return c;
        }
        return 0;
    }

    public static int CompareDiagnostics(CheckerDiagnostic d1, CheckerDiagnostic d2)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (ReferenceEquals(d1, d2))
            return 0;
        var c = string.CompareOrdinal(PathOf(d1), PathOf(d2));
        if (c != 0)
            return c;
        c = d1.Pos - d2.Pos;
        if (c != 0)
            return c;
        c = d1.End - d2.End;
        if (c != 0)
            return c;
        c = d1.Code - d2.Code;
        if (c != 0)
            return c;
        c = (int)d1.Category - (int)d2.Category;
        if (c != 0)
            return c;
        c = string.CompareOrdinal(d1.MessageIdentity, d2.MessageIdentity);
        if (c != 0)
            return c;
        c = CompareStrings(d1.MessageArgs, d2.MessageArgs);
        if (c != 0)
            return c;
        c = CompareMessageChainSize(d1.MessageChain, d2.MessageChain);
        if (c != 0)
            return c;
        c = CompareMessageChainContent(d1.MessageChain, d2.MessageChain);
        if (c != 0)
            return c;
        return CompareRelatedInfo(d1.RelatedInformation, d2.RelatedInformation);
    }
}

// ast.DiagnosticsCollection (single-threaded: a checker is used from one thread).
internal sealed class DiagnosticsCollection
{
    private int count;
    private readonly Dictionary<string, List<CheckerDiagnostic>> fileDiagnostics = new(StringComparer.Ordinal);
    private readonly HashSet<string> fileDiagnosticsSorted = new(StringComparer.Ordinal);
    private readonly List<CheckerDiagnostic> nonFileDiagnostics = [];
    private bool nonFileDiagnosticsSorted;
    private readonly Dictionary<(string, int, int, int), CheckerDiagnostic> diagnosticIndex = [];
    private readonly Dictionary<(string, int, int, int), List<CheckerDiagnostic>> diagnosticCollisions = [];

    public int Count => count;
    internal bool TypeLimitReached { get; private set; }

    public CheckerDiagnostic Add(CheckerDiagnostic diagnostic)
    {
        var key = (diagnostic.File?.FileName ?? "", diagnostic.Pos, diagnostic.End, diagnostic.Code);
        if (diagnosticIndex.TryGetValue(key, out var existing))
        {
            if (CheckerDiagnostic.EqualDiagnostics(existing, diagnostic))
                return existing;
            foreach (var collision in diagnosticCollisions.GetValueOrDefault(key) ?? [])
            {
                if (CheckerDiagnostic.EqualDiagnostics(collision, diagnostic))
                    return collision;
            }
            if (!diagnosticCollisions.TryGetValue(key, out var list))
                diagnosticCollisions[key] = list = [];
            list.Add(diagnostic);
        }
        else
        {
            diagnosticIndex[key] = diagnostic;
        }
        count++;
        TypeLimitReached |= Diagnostic.IsTypeLimit(diagnostic.Code);
        if (diagnostic.File is { } file)
        {
            if (!fileDiagnostics.TryGetValue(file.FileName, out var list))
                fileDiagnostics[file.FileName] = list = [];
            list.Add(diagnostic);
            fileDiagnosticsSorted.Remove(file.FileName);
        }
        else
        {
            nonFileDiagnostics.Add(diagnostic);
            nonFileDiagnosticsSorted = false;
        }
        return diagnostic;
    }

    public List<CheckerDiagnostic> GetGlobalDiagnostics()
    {
        if (!nonFileDiagnosticsSorted)
        {
            StableSort(nonFileDiagnostics);
            nonFileDiagnosticsSorted = true;
        }
        return [.. nonFileDiagnostics];
    }

    public List<CheckerDiagnostic> GetDiagnosticsForFile(SourceFile file)
    {
        if (!fileDiagnostics.TryGetValue(file.FileName, out var list))
            return [];
        if (fileDiagnosticsSorted.Add(file.FileName))
            StableSort(list);
        return [.. list];
    }

    public List<CheckerDiagnostic> GetDiagnostics()
    {
        var result = new List<CheckerDiagnostic>(count);
        result.AddRange(nonFileDiagnostics);
        foreach (var list in fileDiagnostics.Values)
            result.AddRange(list);
        result.Sort(CheckerDiagnostic.CompareDiagnostics);
        return result;
    }

    private static void StableSort(List<CheckerDiagnostic> list)
    {
        var sorted = list.Select(static (d, i) => (d, i)).OrderBy(static p => p.d, Comparer<CheckerDiagnostic>.Create(CheckerDiagnostic.CompareDiagnostics)).ThenBy(static p => p.i).Select(static p => p.d).ToList();
        list.Clear();
        list.AddRange(sorted);
    }
}

// The scanner's error-range helpers.
internal static class ErrorRanges
{
    private static readonly ConditionalWeakTable<SourceFile, int[]> LineStarts = new();

    // core.ComputeECMALineStarts (LF, CR, CRLF, LS, PS)
    public static int[] GetECMALineStarts(SourceFile file) => LineStarts.GetValue(file, static f => ComputeECMALineStarts(f.SourceText));

    public static int[] ComputeECMALineStarts(string text) => Caldril.Source.SourceText.ComputeLineStarts(text);

    public static int ComputeLineOfPosition(int[] lineStarts, int pos)
    {
        var low = 0;
        var high = lineStarts.Length - 1;
        while (low <= high)
        {
            var middle = low + ((high - low) >> 1);
            var value = lineStarts[middle];
            if (value < pos)
                low = middle + 1;
            else if (value > pos)
                high = middle - 1;
            else
                return middle;
        }
        return low - 1;
    }

    public static int GetECMALineOfPosition(SourceFile file, int pos) => ComputeLineOfPosition(GetECMALineStarts(file), pos);

    // (line, character), both zero-based; the character is a UTF-16 offset from the line start.
    public static (int Line, int Character) GetLineAndCharacterOfPosition(SourceFile file, int pos)
    {
        var starts = GetECMALineStarts(file);
        var line = ComputeLineOfPosition(starts, pos);
        return (line, pos - starts[line]);
    }

    public static int GetECMAEndLinePosition(SourceFile file, int line)
    {
        var text = file.SourceText;
        var pos = GetECMALineStarts(file)[line];
        while (pos < text.Length && !IsLineBreak(text[pos]))
            pos++;
        return pos - 1;
    }

    private static bool IsLineBreak(char ch) => ch is '\n' or '\r' or '\u2028' or '\u2029';

    public static int SkipTrivia(string text, int pos) => Checker.SkipTriviaAt(text, pos);

    public static (int Pos, int End) GetRangeOfTokenAtPosition(SourceFile file, int pos)
    {
        var text = file.SourceText;
        var start = SkipTrivia(text, pos);
        return (start, ScanTokenEnd(text, start));
    }

    public static int GetTokenPosOfNode(Node node, SourceFile file)
    {
        // With nodes that have no width (i.e. 'Missing' nodes), we actually *don't*
        // want to skip trivia because this will launch us forward to the next token.
        if (NodeIsMissing(node))
            return node.Pos;
        return SkipTrivia(file.SourceText, node.Pos);
    }

    private static (int Pos, int End) GetErrorRangeForArrowFunction(SourceFile file, Node node)
    {
        var pos = SkipTrivia(file.SourceText, node.Pos);
        var body = node.Body();
        if (body is { Kind: Kind.Block })
        {
            var startLine = GetECMALineOfPosition(file, body.Pos);
            var endLine = GetECMALineOfPosition(file, body.End);
            if (startLine < endLine)
            {
                // The arrow function spans multiple lines, make the error span be the first line, inclusive.
                return (pos, GetECMAEndLinePosition(file, startLine) + 1);
            }
        }
        return (pos, node.End);
    }

    public static (int Pos, int End) GetErrorRangeForNode(SourceFile file, Node node)
    {
        var errorNode = (Node?)node;
        switch (node.Kind)
        {
            case Kind.SourceFile:
                {
                    var pos = SkipTrivia(file.SourceText, 0);
                    if (pos == file.SourceText.Length)
                        return (0, 0);
                    return GetRangeOfTokenAtPosition(file, pos);
                }
            // This list is a work in progress. Add missing node kinds to improve their error spans
            case Kind.FunctionDeclaration or Kind.MethodDeclaration or Kind.VariableDeclaration or Kind.BindingElement or
                Kind.ClassDeclaration or Kind.InterfaceDeclaration or Kind.ModuleDeclaration or Kind.EnumDeclaration or
                Kind.EnumMember or Kind.FunctionExpression or Kind.GetAccessor or Kind.SetAccessor or
                Kind.TypeAliasDeclaration or Kind.JSTypeAliasDeclaration or Kind.PropertyDeclaration or
                Kind.PropertySignature or Kind.NamespaceImport:
                errorNode = GetNameOfDeclaration(node);
                break;
            case Kind.ClassExpression:
                errorNode = node.Name();
                break;
            case Kind.ArrowFunction:
                return GetErrorRangeForArrowFunction(file, node);
            case Kind.CaseClause or Kind.DefaultClause:
                {
                    var start = SkipTrivia(file.SourceText, node.Pos);
                    var end = node.End;
                    var statements = node.Statements();
                    if (statements.Count != 0)
                        end = statements[0].Pos;
                    return (start, end);
                }
            case Kind.ReturnStatement or Kind.YieldExpression:
                return GetRangeOfTokenAtPosition(file, SkipTrivia(file.SourceText, node.Pos));
            case Kind.SatisfiesExpression:
                return GetRangeOfTokenAtPosition(file, SkipTrivia(file.SourceText, node.Expression()!.End));
            case Kind.Constructor:
                {
                    // Scan from the node's start to the `constructor` keyword (or a string-literal name).
                    var text = file.SourceText;
                    var start = SkipTrivia(text, node.Pos);
                    var pos = start;
                    while (pos < text.Length)
                    {
                        var end = ScanTokenEnd(text, pos);
                        if (end <= pos)
                            break;
                        if (text.AsSpan(pos, end - pos) is "constructor" || text[pos] is '"' or '\'')
                            return (start, end);
                        pos = SkipTrivia(text, end);
                    }
                    return (start, pos);
                }
        }
        if (errorNode is null)
        {
            // If we don't have a better node, then just set the error on the first token of
            // construct.
            return GetRangeOfTokenAtPosition(file, node.Pos);
        }
        var errorPos = errorNode.Pos;
        if (!NodeIsMissing(errorNode))
            errorPos = SkipTrivia(file.SourceText, errorPos);
        return (errorPos, errorNode.End);
    }

    // The end of the token that starts at `pos` (after trivia), as upstream's scanner scans it.
    public static int ScanTokenEnd(string text, int pos)
    {
        if (pos >= text.Length)
            return pos;
        var ch = text[pos];
        if (IsIdentifierStart(text, pos) || ch == '#' || ch == '\\')
        {
            var p = pos + 1;
            if (ch == '\\')
                p = SkipUnicodeEscape(text, pos);
            while (p < text.Length)
            {
                if (text[p] == '\\')
                {
                    var next = SkipUnicodeEscape(text, p);
                    if (next == p)
                        break;
                    p = next;
                    continue;
                }
                if (!IsIdentifierPart(text, p))
                    break;
                p += char.IsSurrogatePair(text, p) ? 2 : 1;
            }
            return p;
        }
        if (char.IsAsciiDigit(ch) || ch == '.' && pos + 1 < text.Length && char.IsAsciiDigit(text[pos + 1]))
            return ScanNumber(text, pos);
        if (ch is '"' or '\'')
        {
            var p = pos + 1;
            while (p < text.Length)
            {
                var c = text[p];
                if (c == ch)
                    return p + 1;
                if (c == '\\')
                {
                    p += 2;
                    continue;
                }
                if (c is '\n' or '\r')
                    return p;
                p++;
            }
            return p;
        }
        if (ch == '`')
        {
            var p = pos + 1;
            while (p < text.Length)
            {
                var c = text[p];
                if (c == '`')
                    return p + 1;
                if (c == '$' && p + 1 < text.Length && text[p + 1] == '{')
                    return p + 2;
                if (c == '\\')
                {
                    p += 2;
                    continue;
                }
                p++;
            }
            return p;
        }
        foreach (var punctuator in Punctuators)
        {
            if (string.CompareOrdinal(text, pos, punctuator, 0, punctuator.Length) == 0)
            {
                // `?.` followed by a digit is `?` then a numeric literal.
                if (punctuator == "?." && pos + 2 < text.Length && char.IsAsciiDigit(text[pos + 2]))
                    continue;
                return pos + punctuator.Length;
            }
        }
        return pos + (char.IsSurrogatePair(text, pos) ? 2 : 1);
    }

    // Longest first. `>` is always scanned alone (the parser rescans `>=`, `>>` and the rest).
    private static readonly string[] Punctuators =
    [
        "...", "===", "!==", "**=", "<<=", "&&=", "||=", "??=",
        "=>", "==", "!=", "<=", "<<", "++", "--", "+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=", "&&", "||", "??", "?.", "**",
        "{", "}", "(", ")", "[", "]", ".", ";", ",", "<", ">", "+", "-", "*", "/", "%", "&", "|", "^", "!", "~", "?", ":", "=", "@",
    ];

    private static int ScanNumber(string text, int pos)
    {
        var p = pos;
        if (text[p] == '0' && p + 1 < text.Length && text[p + 1] is 'x' or 'X' or 'b' or 'B' or 'o' or 'O')
        {
            p += 2;
            while (p < text.Length && (char.IsAsciiHexDigit(text[p]) || text[p] == '_'))
                p++;
        }
        else
        {
            while (p < text.Length && (char.IsAsciiDigit(text[p]) || text[p] == '_'))
                p++;
            if (p < text.Length && text[p] == '.')
            {
                p++;
                while (p < text.Length && (char.IsAsciiDigit(text[p]) || text[p] == '_'))
                    p++;
            }
            if (p < text.Length && text[p] is 'e' or 'E')
            {
                var q = p + 1;
                if (q < text.Length && text[q] is '+' or '-')
                    q++;
                if (q < text.Length && char.IsAsciiDigit(text[q]))
                {
                    p = q;
                    while (p < text.Length && (char.IsAsciiDigit(text[p]) || text[p] == '_'))
                        p++;
                }
            }
        }
        if (p < text.Length && text[p] == 'n')
            p++;
        return p;
    }

    private static int SkipUnicodeEscape(string text, int pos)
    {
        if (pos + 1 >= text.Length || text[pos + 1] != 'u')
            return pos;
        var p = pos + 2;
        if (p < text.Length && text[p] == '{')
        {
            while (p < text.Length && text[p] != '}')
                p++;
            return Math.Min(p + 1, text.Length);
        }
        return Math.Min(pos + 6, text.Length);
    }

    internal static bool IsIdentifierStart(string text, int pos)
    {
        var ch = text[pos];
        if (ch < 128)
            return char.IsAsciiLetter(ch) || ch is '$' or '_';
        var category = char.IsSurrogatePair(text, pos) ? CharUnicodeInfo.GetUnicodeCategory(char.ConvertToUtf32(text, pos)) : CharUnicodeInfo.GetUnicodeCategory(ch);
        return category is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter or
            UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter or UnicodeCategory.LetterNumber;
    }

    private static bool IsIdentifierPart(string text, int pos)
    {
        var ch = text[pos];
        if (ch < 128)
            return char.IsAsciiLetterOrDigit(ch) || ch is '$' or '_';
        if (ch is '‌' or '‍')
            return true;
        var category = char.IsSurrogatePair(text, pos) ? CharUnicodeInfo.GetUnicodeCategory(char.ConvertToUtf32(text, pos)) : CharUnicodeInfo.GetUnicodeCategory(ch);
        return category is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter or
            UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter or UnicodeCategory.LetterNumber or
            UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.DecimalDigitNumber or
            UnicodeCategory.ConnectorPunctuation;
    }
}

internal sealed partial class Checker
{
    // NewDiagnosticForNode
    internal static CheckerDiagnostic NewDiagnosticForNode(Node? node, Diagnostic message, params object?[] args)
    {
        SourceFile? file = null;
        int pos = 0, end = 0;
        if (node is not null)
        {
            file = GetSourceFileOfNode(node);
            (pos, end) = ErrorRanges.GetErrorRangeForNode(file, node);
        }
        var stringified = CheckerDiagnostic.StringifyArgs(args);
        return new CheckerDiagnostic(file, pos, end, message.Code, message.Category, message, stringified, message.Format(stringified)) { Node = node };
    }

    // NewDiagnosticChainForNode
    internal static CheckerDiagnostic NewDiagnosticChainForNode(CheckerDiagnostic? chain, Node? node, Diagnostic message, params object?[] args)
    {
        if (chain is not null)
            return CheckerDiagnostic.CreateChain(chain, message, args);
        return NewDiagnosticForNode(node, message, args);
    }

    // createDiagnosticForNode (the related-information form: the node's own range).
    internal static CheckerDiagnostic CreateDiagnosticForNode(Node node, Diagnostic message, params object?[] args) => NewDiagnosticForNode(node, message, args);
}
