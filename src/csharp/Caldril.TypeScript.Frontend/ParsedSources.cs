using Caldril.TypeScript.Frontend.Findings;
using System.Collections.Immutable;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using CompilerOptions = Caldril.TypeScript.Frontend.Checking.CompilerOptions;
using Caldril.TypeScript.Frontend.Syntax;

namespace Caldril.TypeScript.Frontend;

// One slot per input, in manifest order, including malformed files. Keeping the concrete
// tree alongside the AST lets later consumers inspect trivia without re-parsing source.
internal sealed partial class ParsedSources
{
    private ParsedSources(ImmutableArray<SyntaxTree?> trees, ImmutableArray<SourceFile> files, SourceSpans spans)
    {
        Trees = trees;
        Files = files;
        Spans = spans;
    }

    internal ImmutableArray<SyntaxTree?> Trees { get; }
    internal ImmutableArray<SourceFile> Files { get; }
    internal SourceSpans Spans { get; }

    internal static ParsedSources Parse(ImmutableArray<TypeScriptSourceFile> sources, DiagnosticBag diagnostics,
        CompilerOptions? options = null) =>
        Collect(ParseFiles(sources, options ?? CompilerOptions.Profile), sources.Length, diagnostics);

    // Only the entry-file host needs discovery. Parse real import and export
    // declarations so comments, strings and dynamic calls never cause file I/O.
    // Charge this pass to the invocation even across asynchronous file reads.
    internal static string[] RelativeImports(TypeScriptSourceFile input, ref long remaining, CancellationToken token)
    {
        if (!input.Text.Contains("import", StringComparison.Ordinal) && !input.Text.Contains("export", StringComparison.Ordinal))
            return [];
        var start = GC.GetAllocatedBytesForCurrentThread();
        using var budget = new CompilationBudget(remaining, token);
        try
        {
            var file = ParseFile(input, 0, CompilerOptions.Profile).File;
            if (file is null)
                return []; // The normal pass publishes all syntax diagnostics with the correct source id.
            return [.. Projects.ModuleResolution.Specifiers(file)
                .Select(static specifier => specifier.Text)
                .Where(name => name.StartsWith("./", StringComparison.Ordinal) || name.StartsWith("../", StringComparison.Ordinal))];
        }
        catch (Exception error) when (TypeScriptCompiler.ResourceFailure(error) is not null)
        {
            remaining = 0;
            return [];
        }
        finally
        {
            remaining -= GC.GetAllocatedBytesForCurrentThread() - start;
        }
    }

    // The relative names one file imports or exports from, or null when the file cannot be read to its end.
    internal static string[]? RelativeImports(TypeScriptSourceFile input, long limit, CancellationToken token)
    {
        using var budget = new CompilationBudget(limit, token);
        try
        {
            return ParseFile(input, 0, CompilerOptions.Profile).File is not { } file ? null :
                [.. Projects.ModuleResolution.Specifiers(file)
                    .Select(static specifier => specifier.Text)
                    .Where(name => name.StartsWith("./", StringComparison.Ordinal) || name.StartsWith("../", StringComparison.Ordinal))];
        }
        catch (Exception error) when (TypeScriptCompiler.ResourceFailure(error) is not null)
        {
            return null;
        }
    }

    internal static ParsedSources ParseForAnalysis(ImmutableArray<TypeScriptSourceFile> sources, DiagnosticBag diagnostics,
        CompilerOptions? options = null) =>
        Collect(ParseFiles(sources, options ?? CompilerOptions.Profile).Select(static part => Recover(part)), sources.Length, diagnostics);

    // spec: CMP-DRIVER-008(3). Each project source is parsed and bound once, within its own
    // budget (SourceBudgets), before any checker exists: parsing and binding read and write
    // only the source's own tree and symbols, so a source refused at either is an empty file
    // and the others' trees are unchanged. A source that reaches its budget or a parser limit
    // keeps its slot as an empty file; its limit diagnostic is its refusal and none of its
    // other diagnostics are published. Checking, which every source shares, can still refuse a
    // source; each attempt (Attempt) then reuses these trees and makes the refused ones empty.
    internal static Prepared PrepareForAnalysis(ImmutableArray<TypeScriptSourceFile> sources, CompilerOptions options,
        SourceBudgets budgets, bool sharesLibrary = false, Action<SourceFile>? beforeBinding = null)
    {
        ParsedFile ParseProject(TypeScriptSourceFile input, int index)
        {
            var part = ParseWithin(budgets, input, index, options, asWritten: sharesLibrary);
            return sharesLibrary ? WithoutTree(part) : part;
        }

        // The shared-library analysis keeps the bound AST. Release the larger
        // concrete tree before reading the next source.
        var parts = sources.Select((input, index) => index < budgets.ProjectCount ? ParseProject(input, index)
            : sharesLibrary ? Shared(input, options) with { Source = new(index + 1) } : Recover(ParseFile(input, index, options))).ToArray();
        var files = new SourceFile[parts.Length];
        var emptied = new bool[parts.Length];
        var bound = sharesLibrary ? new Node.BoundNodes() : null;
        for (var index = 0; index < parts.Length; index++)
        {
            var file = files[index] = parts[index].File ?? new SourceFile(parts[index].Input.Path, parts[index].Input.Text);
            // Nothing of it could be read.
            if (parts[index].File is null && parts[index].Diagnostics.Freeze().Items.FirstOrDefault(static item => item.IsError) is { } refused)
            {
                file.Refused = refused;
                if (SyntaxParser.IsJavaScript(file.FileName)) file.Format = parts[index].Input.Format == JavaScriptFormat.Unsaid ? JavaScriptFormat.Script : parts[index].Input.Format;
            }
            if (index >= budgets.ProjectCount && sharesLibrary)
                continue;
            if (index >= budgets.ProjectCount || (emptied[index] = budgets.IsRefused(index)))
                Binder.BindSourceFile(file);
            else if (!budgets.Charge(index, () =>
            {
                if (file.Refused == null) beforeBinding?.Invoke(file);
                Binder.BindSourceFile(file);
            }))
            {
                (parts[index], files[index]) = Empty(parts[index]);
                emptied[index] = true;
            }
            bound?.Pack(files[index]);
        }
        // The rewriting is for the compiler's own lowering. The high-level IL describes the source as it is written.
        if (!sharesLibrary)
            foreach (var file in files)
                ConstructedCalls.Rewrite(file);
        return new(parts, files, emptied);
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Path, string Text), Lazy<ParsedFile>> Libraries = new();

    // spec: CMP-HIL-001(5). Prepare exactly the entries analysis will use.
    internal static void WarmLibrary(ImmutableArray<TypeScriptSourceFile> library)
    {
        foreach (var file in library)
            Shared(file.WithoutLeadingBom(), Hil.HilCompiler.Ordinary);
    }

    // spec: CMP-DRIVER-008(4). A stopped command must not cache its failure.
    private static ParsedFile Shared(TypeScriptSourceFile input, CompilerOptions options)
    {
        var key = (input.Path, input.Text);
        var entry = Libraries.GetOrAdd(key, _ => new(() => ParseLibraryFile(input, options)));
        try { return entry.Value; }
        catch (Exception error) when (CompilationBudget.IsAbort(error))
        {
            Libraries.TryRemove(KeyValuePair.Create(key, entry));
            throw;
        }
    }

    private static ParsedFile ParseLibraryFile(TypeScriptSourceFile input, CompilerOptions options)
    {
        var part = Recover(ParseFile(input, 0, options, asWritten: true), asWritten: true);
        if (part.File is null) part = part with { File = new SourceFile(input.Path, input.Text) };
        Binder.BindSourceFile(part.File);
        new Node.BoundNodes().Pack(part.File);
        part.File.IsShared = true;
        return WithoutTree(part);
    }

    // The parsed and bound sources of an analysis (PrepareForAnalysis).
    internal sealed class Prepared(ParsedFile[] parts, SourceFile[] files, bool[] emptied)
    {
        // The sources for one checking attempt, each source refused so far an empty file, with
        // their parse diagnostics reported to `diagnostics`.
        internal ParsedSources Attempt(DiagnosticBag diagnostics, SourceBudgets budgets)
        {
            for (var index = 0; index < budgets.ProjectCount; index++)
            {
                if (!budgets.IsRefused(index) || emptied[index])
                    continue;
                (parts[index], files[index]) = Empty(parts[index]);
                emptied[index] = true;
            }
            return Collect(parts, parts.Length, diagnostics, files);
        }
    }

    // A refused source: an empty file of its text, bound, with no diagnostics.
    private static (ParsedFile, SourceFile) Empty(ParsedFile part)
    {
        var file = new SourceFile(part.Input.Path, part.Input.Text);
        Binder.BindSourceFile(file);
        return (new(part.Input, part.Source, new DiagnosticBag(int.MaxValue), null, null, []), file);
    }

    private static ParsedFile ParseWithin(SourceBudgets budgets, TypeScriptSourceFile input, int index, CompilerOptions options, bool asWritten = false)
    {
        var parsed = default(ParsedFile);
        if (!budgets.IsRefused(index) && budgets.Charge(index, () => parsed = Recover(ParseFile(input, index, options, asWritten), asWritten)))
        {
            if (!parsed.Diagnostics.ResourceLimitReached)
                return parsed;
            if (parsed.Diagnostics.Freeze().Items.FirstOrDefault(static d =>
                d.Code is DiagnosticCode.ParserNestingLimit or DiagnosticCode.ParserWorkLimit) is { } limit)
                budgets.Refuse(index, limit);
            else
                budgets.Refuse(index, "it reached a parser limit");
        }
        return new(input, new SourceId(index + 1), new DiagnosticBag(int.MaxValue), null, null, []);
    }

    internal readonly record struct ParsedFile(TypeScriptSourceFile Input, SourceId Source, DiagnosticBag Diagnostics,
        SyntaxTree? Tree, SourceFile? File, ImmutableArray<int> TokenStarts)
    {
        // It was read whole, and its tree was let go since.
        internal bool HadTree { get; init; }
    }

    private static ParsedFile WithoutTree(ParsedFile part) => part with { Tree = null, HadTree = part.Tree is not null };

    private static IEnumerable<ParsedFile> ParseFiles(ImmutableArray<TypeScriptSourceFile> sources, CompilerOptions options)
    {
        for (var index = 0; index < sources.Length; index++)
            yield return ParseFile(sources[index], index, options);
    }

    // ast/parseoptions.go, GetExternalModuleIndicatorOptions, and
    // core/compileroptions.go, GetEmitModuleDetectionKind.
    private static ExternalModuleIndicatorOptions ModuleOptions(TypeScriptSourceFile input, CompilerOptions options)
    {
        var path = input.Path;
        // The options are of TypeScript's own files. What a file of JavaScript is, its runtime says.
        if (SyntaxParser.IsJavaScript(path))
            return new(Force: input.Format == JavaScriptFormat.Module || path.EndsWith(".mjs", StringComparison.OrdinalIgnoreCase), Jsx: false);
        if (AstBuilder.IsDeclarationFileName(path))
            return default;
        var detection = options.ModuleDetection?.Trim().ToLowerInvariant();
        if (detection == "legacy")
            return default;
        if (detection == "force" || detection is null && options.GetEmitModuleKind() is
            >= Checking.ModuleKind.Node16 and <= Checking.ModuleKind.NodeNext)
            return new(Force: true, Jsx: false);
        return ExternalModuleIndicatorOptions.Auto(path, options.Jsx is "react-jsx" or "react-jsxdev");
    }

    private static ParsedFile ParseFile(TypeScriptSourceFile input, int index, CompilerOptions options, bool asWritten = false)
    {
        CompilationBudget.Checkpoint();
        var source = new SourceId(index + 1);
        // Syntax checks and recovery need all local errors, even after the
        // publication limit has been reached in this or an earlier file.
        var local = new DiagnosticBag(int.MaxValue);
        if (input.Path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && TryParseJson(input, source) is { } json)
            return new(input, source, local, null, json.File, json.TokenStarts);

        var tree = SyntaxParser.Parse(source, input.Text, local, path: input.Path, moduleOptions: ModuleOptions(input, options));
        SourceFile? file = null;
        if (!local.HasErrors)
        {
            if (tree is null)
                local.Report(Diagnostic.Error(DiagnosticCode.InternalCompilerError, new SourceSpan(source, 0, 0),
                    "Internal error in the TypeScript parser: missing source tree."));
            else
                file = Build(input.Path, input.Text, source, tree, local, asWritten);
        }
        return new(input, source, local, tree, Formatted(file, input, tree, local), file is null ? [] : SourceSpans.StartsOf(tree!.Tokens));
    }

    // One that imports or exports is a module, whatever it is said to be: a bundler takes it so, and Node too where nothing is said.
    private static SourceFile? Formatted(SourceFile? file, TypeScriptSourceFile input, SyntaxTree? tree, DiagnosticBag said)
    {
        if (file is null || !SyntaxParser.IsJavaScript(input.Path)) return file;
        file.Sloppy = tree?.Sloppy ?? [];
        // What is left of a file that cannot be read whole is no program of JavaScript.
        file.Refused = said.Freeze().Items.Where(static item => item.IsError).OrderBy(static item => item.Span.Start).FirstOrDefault();
        file.Format = input.Format == JavaScriptFormat.Script ? JavaScriptFormat.Script
            : file.ExternalModuleIndicator is not null ? JavaScriptFormat.Module
            : input.Format == JavaScriptFormat.CommonJs || input.Path.EndsWith(".cjs", StringComparison.OrdinalIgnoreCase) ? JavaScriptFormat.CommonJs : JavaScriptFormat.Script;
        // Its names are its own.
        if (file.Format == JavaScriptFormat.CommonJs) file.ExternalModuleIndicator = file;
        return file;
    }

    // A damaged tree can supply statement boundaries to the language service.
    // Neither that tree nor the repair can serve as a concrete profile input.
    private static ParsedFile Recover(ParsedFile parsed, bool asWritten = false)
    {
        var (input, source, diagnostics, tree, file, _) = parsed;
        if (file is not null || tree is null || diagnostics.ResourceLimitReached ||
            AnalysisRecovery.Reparse(input, source, tree, diagnostics) is not { } repaired)
            return parsed;
        file = Build(input.Path, repaired.Text, source, repaired.Tree, diagnostics, asWritten);
        return new(input, source, diagnostics, null, Formatted(file, input, repaired.Tree, diagnostics), file is null ? [] : SourceSpans.StartsOf(repaired.Tree.Tokens));
    }

    // `bound` holds each source's bound file (PrepareForAnalysis).
    private static ParsedSources Collect(IEnumerable<ParsedFile> parsed, int count, DiagnosticBag diagnostics,
        SourceFile[]? bound = null)
    {
        var trees = ImmutableArray.CreateBuilder<SyntaxTree?>(count);
        var files = ImmutableArray.CreateBuilder<SourceFile>(count);
        SourceSpans? spans = null;
        foreach (var (input, source, local, tree, ast, starts) in parsed)
        {
            diagnostics.ResourceLimitReached |= local.ResourceLimitReached;
            foreach (var error in local.Freeze().Items)
                diagnostics.Report(error);
            trees.Add(ast is null ? null : tree);
            var file = bound?[files.Count] ?? ast ?? new SourceFile(input.Path, input.Text);
            files.Add(file);
            spans ??= new SourceSpans(source, input, starts);
            spans.Add(file, source, input, starts);
        }
        return new(trees.MoveToImmutable(), files.MoveToImmutable(), spans!);
    }

    // Use the ordinary expression parser after checking the JSON grammar.
    // Parentheses keep an object literal from parsing as a statement block.
    // Discard them and translate every token and AST range back to the input.
    private static (SourceFile File, ImmutableArray<int> TokenStarts)? TryParseJson(
        TypeScriptSourceFile input, SourceId source)
    {
        if (string.IsNullOrWhiteSpace(input.Text))
        {
            // The native checker gives a JSON file without a statement
            // the empty object type. No fabricated object literal site.
            var empty = new SourceFile(input.Path, input.Text) { Flags = NodeFlags.JsonFile };
            empty.EndOfFileToken = new Node(Kind.EndOfFile, 0, input.Text.Length) { Parent = empty };
            empty.Children.Add(empty.EndOfFileToken);
            return (empty, []);
        }
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(input.Text, new()
            {
                MaxDepth = SyntaxParser.NestingLimit,
                AllowTrailingCommas = true,
                CommentHandling = System.Text.Json.JsonCommentHandling.Skip,
            });
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }

        var wrapped = "(" + input.Text + "\n)";
        var trial = new DiagnosticBag(1);
        var tree = SyntaxParser.Parse(source, wrapped, trial);
        if (tree is null || trial.HasErrors ||
            Build(input.Path, wrapped, source, tree, trial)?.Statements() is not
                [{ ExpressionSlot: { Kind: Kind.ParenthesizedExpression, ExpressionSlot: { } value } }])
            return null;

        var pending = new Stack<Node>();
        pending.Push(value);
        while (pending.TryPop(out var node))
        {
            CompilationBudget.Checkpoint();
            node.Flags |= NodeFlags.JsonFile;
            node.Pos--;
            node.End--;
            foreach (var child in node.Children)
                pending.Push(child);
        }
        var file = new SourceFile(input.Path, input.Text) { Flags = NodeFlags.JsonFile };
        var statement = new Node(Kind.ExpressionStatement, 0, value.End)
        {
            Flags = NodeFlags.JsonFile, Parent = file, ExpressionSlot = value,
        };
        value.Parent = statement;
        statement.Children.Add(value);
        file.StatementsList = [statement];
        file.Children.Add(statement);
        file.EndOfFileToken = new Node(Kind.EndOfFile, value.End, input.Text.Length) { Parent = file };
        file.Children.Add(file.EndOfFileToken);
        return (file, [.. SourceSpans.StartsOf(tree.Tokens).Where(start => start > 0 && start <= input.Text.Length).Select(static start => start - 1)]);
    }

    private static SourceFile? Build(string path, string text, SourceId source, SyntaxTree tree, DiagnosticBag diagnostics, bool asWritten = false)
    {
        try
        {
            var file = AstBuilder.Build(path, text, tree, asWritten);
            // Parsing, AST construction and binding can walk long binary chains
            // iteratively. Keep the shared pipeline's budget here until the
            // recursive checker, indexer and emitter can consume them safely.
            if (tree.Root.Height <= SyntaxParser.NestingLimit)
                return file;
            diagnostics.Report(Diagnostic.Error(DiagnosticCode.ParserNestingLimit, new SourceSpan(source, 0, 0),
                $"The Bind stage cannot represent this program: Input nesting exceeds the limit of {SyntaxParser.NestingLimit}.").Refused(Refusals.ParserNesting));
            return null;
        }
        catch (UnsupportedSyntaxException error)
        {
            var span = error.Span ?? new SourceSpan(source, 0, text.Length);
            var message = error.Diagnostic ?? $"Internal error building the TypeScript AST: {error.Message}";
            diagnostics.Report(error.InvalidSource ? TypeScriptCodes.Syntax(span, 1005, message)
                : Diagnostic.Error(DiagnosticCode.InternalCompilerError, span, message));
            return null;
        }
    }

    internal void Bind()
    {
        foreach (var file in Files)
        {
            Binder.BindSourceFile(file);
            ConstructedCalls.Rewrite(file);
        }
    }
}
