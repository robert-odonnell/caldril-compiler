using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Syntax.Generated;

namespace Caldril.TypeScript.Frontend;

// A parser recovery tree may contain missing children. Never pass that tree
// to AstBuilder. Use its statement boundaries to omit damaged list elements,
// then require a clean parse. Keep the original diagnostics, line breaks and
// UTF-16 offsets. The checker reads the same whitespace the parser saw.
internal static class AnalysisRecovery
{
    internal static (SyntaxTree Tree, string Text)? Reparse(TypeScriptSourceFile input, SourceId source,
        SyntaxTree damaged, DiagnosticBag diagnostics)
    {
        var errors = diagnostics.Freeze().Items.Where(d => d.IsError && d.Span.Source == source)
            .Select(static d => d.Span).OrderBy(static span => span.Start).ToArray();
        if (errors.Length == 0)
            return null;

        var buffer = input.Text.ToCharArray();
        // First omit the innermost broken statements, retaining local scopes.
        // If that leaves an incomplete enclosing statement, try the top level
        // once. No loop of retries per diagnostic or fragment.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var token = 0;
            var changed = false;
            foreach (var error in errors)
            {
                CompilationBudget.Checkpoint();
                while (token < damaged.Tokens.Length && damaged.Tokens[token].Span.Start < error.Start)
                    token++;
                var position = error.Start;
                // A missing operand can be reported on the next declaration.
                // Locate the incomplete statement by its trailing operator.
                if (token > 0 && (error.Length == 0 || damaged.Tokens[token - 1].Text is "=" or "(" or ":" or "=>" or "," or "."))
                    position = damaged.Tokens[token - 1].Span.Start;
                var span = ElementAt(damaged.Root, position, outermost: attempt != 0) ?? error;
                // When there is no legal statement separator the parser may
                // have split one damaged statement into two ("let x = 1 2;").
                if (span.Start == error.Start && token > 0 && token < damaged.Tokens.Length &&
                    !damaged.Tokens[token].NewlineBefore && damaged.Tokens[token - 1].Text is not (";" or "{" or "}") &&
                    ElementAt(damaged.Root, damaged.Tokens[token - 1].Span.Start, outermost: attempt != 0) is { } previous &&
                    previous.End <= span.Start)
                    span = SourceSpan.Join(previous, span);
                for (var i = span.Start; i < span.End; i++)
                {
                    if ((i & 4095) == 0)
                        CompilationBudget.Checkpoint();
                    if (buffer[i] is ' ' or '\r' or '\n' or '\u2028' or '\u2029')
                        continue;
                    buffer[i] = ' ';
                    changed = true;
                }
            }
            if (!changed)
                return null;

            var text = new string(buffer);
            var trial = new DiagnosticBag(diagnostics.ErrorLimit);
            var tree = SyntaxParser.Parse(source, text, trial, path: input.Path, moduleOptions: damaged.ModuleOptions);
            if (trial.ResourceLimitReached)
            {
                diagnostics.ResourceLimitReached = true;
                foreach (var diagnostic in trial.Freeze().Items)
                    if (diagnostic.Code is DiagnosticCode.ParserNestingLimit or DiagnosticCode.ParserWorkLimit)
                        diagnostics.Report(diagnostic);
                return null;
            }
            if (tree is null && !trial.HasErrors)
            {
                diagnostics.Report(Diagnostic.Error(DiagnosticCode.InternalCompilerError, new SourceSpan(source, 0, 0),
                    "Internal error in the TypeScript parser: missing recovery tree."));
                return null;
            }
            if (tree is not null && !trial.HasErrors)
                return (tree, text);
        }
        return null;
    }

    // Omitting a required statement (for instance, an if body) would change
    // the meaning of the next sibling. Only remove elements of a list.
    private static SourceSpan? ElementAt(SyntaxNode root, int position, bool outermost)
    {
        SourceSpan? selected = null;
        var parent = root.Kind;
        var current = root;
        while (true)
        {
            SyntaxNode? next = null;
            foreach (var child in current.Children)
            {
                if (child.Node is not { } node || node.Span.Start > position || node.Span.End <= position)
                    continue;
                next = node;
                break;
            }
            if (next is null)
                return selected;
            if (next.Kind == NodeKind.ClassElement || next.Kind == NodeKind.Statement &&
                parent is NodeKind.Program or NodeKind.Block or NodeKind.FunctionBody or NodeKind.ModuleBlock or NodeKind.CaseClause)
            {
                if (outermost)
                    return next.Span;
                selected = next.Span;
            }
            if (!next.IsSynthetic)
                parent = next.Kind;
            current = next;
        }
    }
}
