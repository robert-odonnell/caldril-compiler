// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/compiler/program.go:
// getBindAndCheckDiagnosticsWithChecker (bind diagnostics, the checker's diagnostics for the
// file, and the comment directives), getDiagnosticsWithPrecedingDirectives, isCommentOrBlankLine,
// FilterNoEmitSemanticDiagnostics, SortAndDeduplicateDiagnostics, compactAndMergeRelatedInfos;
// tsc/internal/scanner/scanner.go: processCommentDirective (the directive syntax).
// tsc/internal/parser/parser.go: extractPragmas, processPragmasIntoFields (leading check directives).
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Binding and checking share the same diagnostic. The comment
// directives are found in the source text outside the string, template and regular expression
// literals of the AST, as upstream's scanner records them while scanning comments.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal static class ProgramDiagnostics
{
    private enum CommentDirectiveKind
    {
        Ignore,
        ExpectError,
    }

    private sealed record CommentDirective(int Pos, int End, CommentDirectiveKind Kind);

    // The program's semantic diagnostics for a file: the binder's, then the checker's, filtered by
    // the comment directives, with an unused @ts-expect-error reported.
    // A profile pass's own diagnostics (profile) for the file join the checker's before the
    // directives apply, as one collection would hold them: one equal to a checker diagnostic is
    // that diagnostic.
    public static List<CheckerDiagnostic> GetSemanticDiagnostics(Checker checker, SourceFile sourceFile, bool keepConsumed = false,
        DiagnosticsCollection? profile = null)
    {
        var diags = new List<CheckerDiagnostic>(sourceFile.BindDiagnostics);
        var checkerDiagnostics = checker.GetDiagnostics(sourceFile);
        diags.AddRange(checkerDiagnostics);
        if (profile is not null)
            diags.AddRange(profile.GetDiagnosticsForFile(sourceFile)
                .Where(own => !checkerDiagnostics.Any(found => CheckerDiagnostic.EqualDiagnostics(found, own))));
        var (filtered, directivesByLine) = GetDiagnosticsWithPrecedingDirectives(sourceFile, diags);
        if (keepConsumed)
            filtered = diags;
        filtered.AddRange(UnusedExpectErrors(sourceFile, directivesByLine));
        // As in program.go, comment directives consume diagnostics before
        // the program removes checks that only apply to generated JS.
        if (checker.NoEmit)
            filtered.RemoveAll(static d => d.SkippedOnNoEmit);
        return filtered;
    }

    // Profile §1, rule 4. Compilation keeps the original bind/check
    // errors even if a comment consumes them for analysis. The separate
    // program-level errors on unused expectations still apply to both.
    // spec: CMP-SOURCE-006(5). With a profile pass's sink, its diagnostics are merged into the
    // same output, sorted and deduplicated with the checker's.
    internal static CheckerDiagnostic[] Errors(Checker checker, IReadOnlyList<SourceFile> files, bool keepConsumed,
        DiagnosticsCollection? profile = null)
    {
        foreach (var file in checker.InDependencyOrder(files))
            checker.GetDiagnostics(file);
        var globals = checker.GetGlobalDiagnostics();
        var errors = files.SelectMany(file => GetSemanticDiagnostics(checker, file, keepConsumed, profile))
            .Concat(globals);
        if (profile is not null)
            errors = errors.Concat(profile.GetGlobalDiagnostics());
        // Compilation must also fail closed on an erroneous generated declaration
        // or on a broken ambient library, even when there is no user location.
        if (keepConsumed)
            errors = errors.Concat(checker.Diagnostics.Where(d => d.File is not null && !files.Contains(d.File)));
        if (keepConsumed && profile is not null)
            errors = errors.Concat(profile.GetDiagnostics().Where(d => d.File is not null && !files.Contains(d.File)));
        return [.. SortAndDeduplicateDiagnostics(errors.Where(static d => d.Category == DiagnosticCategory.Error))];
    }

    private static IEnumerable<CheckerDiagnostic> UnusedExpectErrors(
        SourceFile file, Dictionary<int, CommentDirective> directives)
    {
        foreach (var directive in directives.Values)
            if (directive.Kind == CommentDirectiveKind.ExpectError)
                yield return CheckerDiagnostic.Create(file, directive.Pos, directive.End, Diagnostic.Unused_ts_expect_error_directive);
    }

    // compiler.SortAndDeduplicateDiagnostics: sorted, with duplicates removed and the related
    // information of diagnostics that differ only by it merged (compactAndMergeRelatedInfos).
    public static List<CheckerDiagnostic> SortAndDeduplicateDiagnostics(IEnumerable<CheckerDiagnostic> input)
    {
        var diagnostics = input.ToList();
        diagnostics.Sort(CheckerDiagnostic.CompareDiagnostics);
        var result = new List<CheckerDiagnostic>(diagnostics.Count);
        var i = 0;
        while (i < diagnostics.Count)
        {
            var d = diagnostics[i];
            var n = 1;
            while (i + n < diagnostics.Count && CheckerDiagnostic.EqualDiagnosticsNoRelatedInfo(d, diagnostics[i + n]))
                n++;
            if (n > 1)
            {
                var relatedInfos = new List<CheckerDiagnostic>();
                var any = false;
                for (var k = 0; k < n; k++)
                {
                    if (diagnostics[i + k].RelatedInformation is { } related)
                    {
                        any = true;
                        relatedInfos.AddRange(related);
                    }
                }
                if (any)
                {
                    relatedInfos.Sort(CheckerDiagnostic.CompareDiagnostics);
                    var compacted = new List<CheckerDiagnostic>();
                    foreach (var info in relatedInfos)
                    {
                        if (compacted.Count == 0 || !CheckerDiagnostic.EqualDiagnostics(compacted[^1], info))
                            compacted.Add(info);
                    }
                    d = d.Clone().SetRelatedInfo(compacted);
                }
            }
            result.Add(d);
            i += n;
        }
        return result;
    }

    private static (List<CheckerDiagnostic>, Dictionary<int, CommentDirective>) GetDiagnosticsWithPrecedingDirectives(SourceFile sourceFile, List<CheckerDiagnostic> diags)
    {
        var directives = GetCommentDirectives(sourceFile);
        var directivesByLine = new Dictionary<int, CommentDirective>();
        if (directives.Count == 0)
            return (diags, directivesByLine);
        // Build map of directives by line number
        foreach (var directive in directives)
            directivesByLine[ErrorRanges.GetECMALineOfPosition(sourceFile, directive.Pos)] = directive;
        var lineStarts = ErrorRanges.GetECMALineStarts(sourceFile);
        var filtered = new List<CheckerDiagnostic>(diags.Count);
        foreach (var diagnostic in diags)
        {
            var ignoreDiagnostic = false;
            if (diagnostic.File != sourceFile)
            {
                filtered.Add(diagnostic);
                continue;
            }
            for (var line = ErrorRanges.ComputeLineOfPosition(lineStarts, diagnostic.Pos) - 1; line >= 0; line--)
            {
                // If line contains a @ts-ignore or @ts-expect-error directive, ignore this diagnostic and change
                // the directive kind to @ts-ignore to indicate it was used.
                if (directivesByLine.TryGetValue(line, out var directive))
                {
                    ignoreDiagnostic = true;
                    directivesByLine[line] = directive with { Kind = CommentDirectiveKind.Ignore };
                    break;
                }
                // Stop searching backwards when we encounter a line that isn't blank or a comment.
                if (!IsCommentOrBlankLine(sourceFile.SourceText, lineStarts[line]))
                    break;
            }
            if (!ignoreDiagnostic)
                filtered.Add(diagnostic);
        }
        return (filtered, directivesByLine);
    }

    private static bool IsCommentOrBlankLine(string text, int pos)
    {
        while (pos < text.Length && text[pos] is ' ' or '\t')
            pos++;
        return pos == text.Length ||
            pos < text.Length && text[pos] is '\r' or '\n' ||
            pos + 1 < text.Length && text[pos] == '/' && text[pos + 1] == '/';
    }

    // processPragmasIntoFields takes the last leading single-line check
    // or nocheck pragma. A missing pragma leaves the file policy to the host.
    internal static bool? LeadingCheckDirective(string text, int start = 0)
    {
        bool? check = null;
        if (!text.Contains("ts-check", StringComparison.OrdinalIgnoreCase) &&
            !text.Contains("ts-nocheck", StringComparison.OrdinalIgnoreCase))
            return null;

        var trivia = text.AsSpan(start, ErrorRanges.SkipTrivia(text, start) - start);
        while (trivia.IndexOf('/') is var slash && slash >= 0 && slash + 1 < trivia.Length)
        {
            trivia = trivia[(slash + 1)..];
            if (trivia[0] == '*')
            {
                trivia = trivia[1..];
                var close = trivia.IndexOf("*/", StringComparison.Ordinal);
                if (close < 0)
                    break;
                trivia = trivia[(close + 2)..];
                continue;
            }
            var end = trivia.IndexOfAny("\r\n\u2028\u2029");
            if (end < 0)
                end = trivia.Length;
            var line = trivia[1..end];
            trivia = trivia[end..];
            if (line.StartsWith("/"))
                line = line[1..];
            line = line.TrimStart(" \t");
            if (!line.StartsWith("@"))
                continue;
            var i = 1;
            while (i < line.Length && (char.IsAsciiLetter(line[i]) || line[i] == '-'))
                i++;
            if (line[1..i].Equals("ts-check", StringComparison.OrdinalIgnoreCase))
                check = true;
            else if (line[1..i].Equals("ts-nocheck", StringComparison.OrdinalIgnoreCase))
                check = false;
        }
        return check;
    }

    // The scanner's comment directives: the comments of the source text, outside the literals.
    private static List<CommentDirective> GetCommentDirectives(SourceFile file)
    {
        var text = file.SourceText;
        var literals = new List<(int Start, int End)>();
        CollectLiteralRanges(file, text, literals);
        literals.Sort();
        var result = new List<CommentDirective>();
        var literalIndex = 0;
        var pos = 0;
        while (pos < text.Length)
        {
            while (literalIndex < literals.Count && literals[literalIndex].End <= pos)
                literalIndex++;
            if (literalIndex < literals.Count && literals[literalIndex].Start <= pos)
            {
                pos = literals[literalIndex].End;
                continue;
            }
            if (text[pos] == '/' && pos + 1 < text.Length && text[pos + 1] == '/')
            {
                var start = pos;
                while (pos < text.Length && text[pos] is not ('\n' or '\r' or '\u2028' or '\u2029'))
                    pos++;
                ProcessCommentDirective(text, start, pos, false, result);
                continue;
            }
            if (text[pos] == '/' && pos + 1 < text.Length && text[pos + 1] == '*')
            {
                var lastLineStart = pos;
                pos += 2;
                while (pos < text.Length && !(text[pos] == '*' && pos + 1 < text.Length && text[pos + 1] == '/'))
                {
                    if (text[pos] is '\n' or '\r' or '\u2028' or '\u2029')
                        lastLineStart = pos + 1;
                    pos++;
                }
                pos = Math.Min(pos + 2, text.Length);
                ProcessCommentDirective(text, lastLineStart, pos, true, result);
                continue;
            }
            pos++;
        }
        // A file opted out of semantic checking has no unused
        // expectations. This does not suppress the original errors
        // collected independently by the production compiler.
        if (text.Contains("ts-nocheck", StringComparison.OrdinalIgnoreCase) && LeadingCheckDirective(text) == false)
            for (var i = 0; i < result.Count; i++)
                result[i] = result[i] with { Kind = CommentDirectiveKind.Ignore };
        return result;
    }

    private static void CollectLiteralRanges(Node node, string text, List<(int, int)> ranges)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (node.Kind is Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral or Kind.TemplateExpression or Kind.RegularExpressionLiteral or Kind.TemplateLiteralType)
        {
            ranges.Add((ErrorRanges.SkipTrivia(text, node.Pos), node.End));
            if (node.Kind is not (Kind.TemplateExpression or Kind.TemplateLiteralType))
                return;
        }
        foreach (var child in node.Children)
            CollectLiteralRanges(child, text, ranges);
    }

    private static void ProcessCommentDirective(string text, int start, int end, bool multiline, List<CommentDirective> result)
    {
        // Skip starting slashes and whitespace
        var pos = start;
        if (multiline)
        {
            // Skip whitespace
            while (pos < end && text[pos] is ' ' or '\t')
                pos++;
            // Skip combinations of / and *
            while (pos < end && text[pos] is '/' or '*')
                pos++;
        }
        else
        {
            // Skip opening //
            pos += 2;
            // Skip another / if present
            while (pos < end && text[pos] == '/')
                pos++;
        }
        // Skip whitespace
        while (pos < end && text[pos] is ' ' or '\t')
            pos++;
        // Directive must start with '@'
        if (!(pos < end && text[pos] == '@'))
            return;
        pos++;
        CommentDirectiveKind kind;
        if (string.CompareOrdinal(text, pos, "ts-expect-error", 0, "ts-expect-error".Length) == 0)
            kind = CommentDirectiveKind.ExpectError;
        else if (string.CompareOrdinal(text, pos, "ts-ignore", 0, "ts-ignore".Length) == 0)
            kind = CommentDirectiveKind.Ignore;
        else
            return;
        result.Add(new CommentDirective(start, end, kind));
    }
}
