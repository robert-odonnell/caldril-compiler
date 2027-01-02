using Caldril.TypeScript.Frontend.Findings;
using System.Collections.Immutable;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Library;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend;

// A default array selects the bundled declarations. An explicit array, including
// an empty one, replaces them for this analysis only.
// SourceAllocationLimit is each project source's budget (SourceBudgets), and
// UnlimitedAllocation lifts it. With CollectOccurrences, analysis also collects every
// project source's occurrences and edges within that budget, and GetProjectOccurrences
// and GetProjectEdges return them. ModuleResolver answers for a project's own packages and
// aliases; without it, only relative and supplied node_modules paths resolve.
public sealed record TypeScriptAnalysisOptions(
    ImmutableArray<TypeScriptSourceFile> LibraryDeclarations = default,
    CompilerOptions? CompilerOptions = null,
    int DiagnosticErrorLimit = TypeScriptCompiler.DefaultDiagnosticErrorLimit,
    long QueryAllocationLimit = TypeScriptCompiler.DefaultAllocationLimit,
    long SourceAllocationLimit = TypeScriptCompiler.DefaultAllocationLimit,
    bool CollectOccurrences = false,
    TypeScriptModuleResolver? ModuleResolver = null)
{
    // The library's files are parsed and bound once in a process, for every analysis given the same ones, and are not
    // checked themselves. A checker keeps what it finds in tables of its own and never changes a bound file. The
    // symbols of the sources are not listed: this is for a compiler, which asks the checker.
    internal bool SharesLibrary { get; init; }
    internal Hil.HilProject? Project { get; init; }
    // Object declarations supplement the project's configured ambient
    // library. They participate in name resolution without being checked.
    internal ImmutableArray<TypeScriptSourceFile> ModuleDeclarations { get; init; } = [];
}

public static partial class TypeScriptCompiler
{
    // A language-service entry point. It has no linked modules or emitter.
    public static TypeScriptAnalysis Analyze(ImmutableArray<TypeScriptSourceFile> files,
        CancellationToken cancellationToken = default) =>
        Analyze(files, new TypeScriptAnalysisOptions(), cancellationToken);

    public static TypeScriptAnalysis Analyze(ImmutableArray<TypeScriptSourceFile> files,
        TypeScriptAnalysisOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.DiagnosticErrorLimit);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.QueryAllocationLimit);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.SourceAllocationLimit);
        if (files.IsDefaultOrEmpty)
            throw new ArgumentException("Analysis requires at least one source file.", nameof(files));
        cancellationToken.ThrowIfCancellationRequested();
        // Warm the shared, bound declarations outside this call's cancellable budget.
        var library = options.LibraryDeclarations.IsDefault ? ProfileLibrary.Instance.File : null;
        var budgets = new SourceBudgets(files.Length, options.SourceAllocationLimit, cancellationToken);
        // Keep project ids unchanged. User-supplied declaration files follow
        // the project in SourcePaths and are addressable by the same queries.
        var inputs = (library is null ? files.AddRange(options.LibraryDeclarations) : files).AddRange(options.ModuleDeclarations);
        var paths = new HashSet<string>(StringComparer.Ordinal);
        using (new CompilationBudget(budgets.RunLimit, cancellationToken))
        {
            foreach (var file in inputs)
            {
                CompilationBudget.Checkpoint();
                ArgumentNullException.ThrowIfNull(file);
                ArgumentNullException.ThrowIfNull(file.Text);
                ArgumentException.ThrowIfNullOrWhiteSpace(file.Path);
                if (file.Path.Contains('\\') || file.Path.Contains(':') ||
                    file.Path.Split('/').Any(static segment => segment is "" or "." or "..") || !paths.Add(file.Path))
                    throw new ArgumentException($"Expected a unique project-relative source path, got '{file.Path}'.", nameof(files));
            }
        }
        var texts = inputs.Select(static file => file.WithoutLeadingBom()).ToImmutableArray();
        ParsedSources.Prepared prepared;
        try
        {
            using (new CompilationBudget(budgets.RunLimit, cancellationToken))
                prepared = ParsedSources.PrepareForAnalysis(texts, options.CompilerOptions ?? CompilerOptions.Profile,
                    budgets, options.SharesLibrary, options.Project?.BeforeBinding);
        }
        catch (Exception error) when (ResourceFailure(error) is { } limit)
        {
            throw new ResourceLimitException(limit.Message);
        }
        budgets.EndPreparation();

        // Every attempt after the first has refused one more source, so there are at most
        // as many attempts as project sources, plus one. An attempt redoes only checking and
        // what reads the checker: the sources were parsed and bound once, above.
        while (true)
        {
            var refused = budgets.RefusedCount;
            budgets.BeginAttempt();
            using var budget = new CompilationBudget(budgets.RunLimit, cancellationToken);
            try
            {
                // Apply the publication cap after ordering and selecting project errors.
                var diagnostics = new DiagnosticBag(int.MaxValue);
                return new TypeScriptAnalysis(prepared.Attempt(diagnostics, budgets), files.Length, library, diagnostics, options, budgets);
            }
            catch (AnalysisRestartException)
            {
            }
            catch (Exception error) when (ResourceFailure(error) is { } limit)
            {
                throw new ResourceLimitException(limit.Message);
            }
            if (budgets.RefusedCount == refused)
                throw new InvalidOperationException("An analysis attempt ended without refusing a source.");
            // The abandoned attempt's checker is garbage now. Collect it before the next one
            // allocates, so the peak stays one attempt's checker, not the sum of them.
            GC.Collect();
        }
    }
}

public sealed record TypeScriptTypeInfo(string Display, bool IsError);

// Container is the innermost symbol whose declaration holds the name, or null at the top
// level of a module or script. Use says how a reference uses its symbol (TypeScriptUse).
public sealed record TypeScriptOccurrence(TypeScriptSymbol Symbol, SourceSpan Span, bool IsDeclaration,
    bool IsWrite, TypeScriptTypeInfo? Type)
{
    public TypeScriptSymbol? Container { get; init; }
    public TypeScriptUse Use { get; init; }
}

public sealed partial class TypeScriptAnalysis
{
    public ImmutableArray<string> SourcePaths { get; }
    public DiagnosticSnapshot Diagnostics { get; }
    // True when a project source was refused at a limit. Refusals holds the diagnostic that
    // names each refused source, in input order, whether or not the error cap published it.
    public bool LimitExceeded => !Refusals.IsEmpty;
    public ImmutableArray<Caldril.Diagnostics.Diagnostic> Refusals { get; }
    public ImmutableArray<TypeScriptSymbol> Symbols { get; }

    private readonly Dictionary<string, SourceFile> files;
    // One symbol a name stands for. Declaration is the declaration the name declares, or null
    // for a use. A name can stand for several symbols, such as a property of a union or the
    // variable and the property of `{ name }`; First marks the one that byName holds and
    // queries answer with.
    private sealed record NamedSymbol(Node Node, TypeScriptSymbol Symbol, Node? Declaration, bool IsValue, bool First);

    private readonly Dictionary<Node, NamedSymbol> byName = [];
    private readonly Dictionary<Symbol, TypeScriptSymbol> bySymbol = [];
    private readonly List<NamedSymbol> namesInSourceOrder = [];
    private readonly int[] nameStarts;
    private readonly int projectNameCount;
    private readonly int projectSourceCount;
    private readonly ImmutableArray<SourceFile> sourceFiles;
    private readonly ImmutableArray<TypeScriptOccurrence> collected;
    private readonly ImmutableArray<TypeScriptEdge> collectedEdges;
    private readonly SourceSpans spans;
    private readonly Checker checker;
    // For the high-level IL, which describes what was analysed (Hil/HilCompiler.cs).
    internal Checker Language => checker;
    internal VariableRepairs NewVariableRepairs() => new(checker.GetSymbolAtLocationOf, spans);
    internal IEnumerable<SourceFile> ProjectFiles => sourceFiles.Take(projectSourceCount);
    private readonly Lock queryLock = new();
    private readonly long queryAllocationLimit;
    private bool checkerPoisoned;

    // Throws AnalysisRestartException once a source is refused after its work reached the
    // checker (SourceBudgets). Work that belongs to no source throws ResourceLimitException.
    internal TypeScriptAnalysis(ParsedSources parsed, int projectCount, SourceFile? library, DiagnosticBag diagnostics,
        TypeScriptAnalysisOptions options, SourceBudgets budgets)
    {
        queryAllocationLimit = options.QueryAllocationLimit;
        SourcePaths = [.. parsed.Files.Select(static file => file.FileName)];
        files = parsed.Files.ToDictionary(static file => file.FileName, StringComparer.Ordinal);
        sourceFiles = parsed.Files;
        projectSourceCount = projectCount;
        spans = parsed.Spans;
        nameStarts = new int[parsed.Files.Length + 1];
        // Bind ambient names before scripts, independently of publication order.
        SourceFile[] program = library is null
            ? [.. parsed.Files.Skip(projectCount), .. parsed.Files.Take(projectCount)]
            : [library, .. parsed.Files];
        var layout = options.Project?.Resolve(parsed);
        if (options.Project?.Link != null) program = [.. program, .. options.Project.Contracts.Keys];
        checker = new Checker(program, options.CompilerOptions ?? CompilerOptions.Profile,
            moduleHost: new(specifier => layout?.Resolve(specifier) ?? options.Project?.ContractOf(specifier) ?? AnalysisModules.Resolve(files, specifier, options.ModuleResolver)));
        // spec: CMP-HIL-001(1). Compilation checks even deferred import arguments.
        checker.ChecksImportTypeArguments = layout is not null;
        // spec: CMP-HIL-005(1). Ordinary analysis keeps TypeScript's flow types.
        checker.ChecksMissingEntries = layout is not null;
        // spec: CMP-HIL-005(3,4). Level 4 refuses a read whose earlier test may no longer hold.
        checker.KeepsNulls = options.Project is { Level4: false };
        // CheckedProgram's work, with each project source checked within its own budget.
        checker.MergeModuleAugmentations();
        if (checker.TypeLimitReached)
            throw new ResourceLimitException("The library declarations reached a TypeScript type limit.");
        var index = new Dictionary<SourceFile, int>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < projectCount; i++)
            index[parsed.Files[i]] = i;
        foreach (var file in checker.InDependencyOrder(parsed.Files))
        {
            if (!index.TryGetValue(file, out var i))
            {
                if (!options.SharesLibrary)
                    checker.GetDiagnostics(file);
            }
            else if (!budgets.Charge(i, () => checker.GetDiagnostics(file)) ||
                checker.TypeLimitReached && budgets.RefuseAtTypeLimit(i, checker))
                throw new AnalysisRestartException();
        }
        // spec: CMP-HIL-001(1). Every compile, including inspection of a
        // library, preserves errors that editor-only directives suppress.
        var checkedErrors = ProgramDiagnostics.Errors(checker, options.SharesLibrary ? parsed.Files[..projectCount] : parsed.Files,
            keepConsumed: layout != null);
        if (layout != null)
            TypeScriptCompiler.ObserveErrors(checkedErrors.Where(error => error.File == null || index.ContainsKey(error.File)));
        foreach (var error in checkedErrors)
        {
            // spec: CMP-SOURCE-005(6). A missing file has one diagnostic.
            // The resolution advice goes on the checker's own error.
            string? import = null;
            if (error.Node is { } specifier && layout != null && layout.Unresolved.Remove(specifier, out var problem))
            {
                if (problem.Rule is { } rule) { spans.Error(diagnostics, specifier, problem.Message, rule); continue; }
                if (problem.IsLink) { spans.LinkError(diagnostics, specifier, problem.Message); continue; }
                import = problem.Message;
            }
            // spec: CMP-HIL-001(1). Preserve the TypeScript message and code.
            var advice = layout == null ? null : error.Code switch
            {
                7027 => "Remove the unreachable statement or move it before the exit.",
                7028 => "Remove the unused label.",
                7029 => "End the case with break, return or throw, or group empty cases together.",
                7030 => "Return a value on every path, using an explicit undefined if the result is optional.",
                _ => import,
            };
            var notes = advice != null ? [new DiagnosticNote(Range(error), advice)] :
                (error.RelatedInformation ?? []).Select(info => new DiagnosticNote(Range(info), info.Flatten())).ToImmutableArray();
            if (layout != null && error.Node is { } location && error.File is { } file && index.ContainsKey(file) &&
                DeclarationAdvice(error.Code, location) is { } hint)
                notes = notes.Add(new DiagnosticNote(Range(error), hint));
            if (error.Code is 2322 or 2345 && options.Project is { } project && error.Node is { } site &&
                error.File is { } input && index.ContainsKey(input))
                notes = notes.AddRange(project.JsonStoreNotes(checker, site));
            diagnostics.Report(TypeScriptCodes.Checker(error, Range(error), error.Flatten()) with
            {
                Fixes = error.Code == 2348 && layout is not null && error.File is { } source && index.ContainsKey(source)
                    ? Hil.HilProject.Construct(source, error.Pos, spans) : [],
                Notes = notes,
            });
        }
        // Preserve each TypeScript error and its related locations. Only
        // attach declaration advice to the syntax that can be corrected.
        string? DeclarationAdvice(int code, Node at)
        {
            switch (code)
            {
                case 2322:
                    for (var n = at; n != null; n = n.Parent)
                    {
                        if (n.Kind == Kind.BindingElement && n.InitializerSlot != null)
                            return "Give the binding a default value that fits the declared type.";
                        if (n.Kind == Kind.MappedType)
                            return "Use a property key type such as string, number, symbol or a union of literal keys.";
                        if (n.Kind is Kind.VariableStatement or Kind.SourceFile) break;
                    }
                    break;
                case 2339 when FindAncestor(at, static n => n.Kind == Kind.VariableDeclaration) is
                    { Parent.Kind: Kind.CatchClause, NameSlot.Kind: Kind.ObjectBindingPattern }:
                    return "A thrown value can have any type. Give it a name and test it with 'instanceof Error' before reading its message.";
                case 2348:
                    return "Write 'new' before the constructor call to create an instance.";
                case 2536 when FindAncestor(at, static n => n.Kind == Kind.IndexedAccessType) is { } access &&
                    access.Type() is { } owner && access.Expression() is { } key &&
                    checker.GetTypeFromTypeNode(owner) is TypeParameter { Symbol: { } container } &&
                    checker.GetTypeFromTypeNode(key) is TypeParameter { Symbol: { } parameter }:
                    return $"Constrain the key parameter with '{parameter.Name} extends keyof {container.Name}'.";
                case 7006 when FindAncestor(at, static n => n.Kind == Kind.Parameter) is { NameSlot: { Kind: Kind.Identifier } name } input:
                    var example = input.Parent?.Kind == Kind.ArrowFunction
                        ? $"Give the parameter a type where the arrow is defined, for example '({name.Text}: number) => ...'."
                        : $"Give the parameter its input type, for example '{name.Text}: number' for numeric input.";
                    return example + " For input of any type write 'unknown', and test the value before using it.";
                case 7031:
                    return "Give the whole binding pattern a type or annotate the parameter that supplies it.";
            }
            return null;
        }

        // A side-effect-only import can lack a language diagnostic.
        if (layout != null)
            foreach (var (specifier, problem) in layout.Unresolved)
                if (problem.Rule is { } rule) spans.Error(diagnostics, specifier, problem.Message, rule);
                else spans.LinkError(diagnostics, specifier, problem.Message);
        if (!diagnostics.HasErrors) options.Project?.CheckContracts(checker, diagnostics);
        if (checker.TypeLimitReached)
            throw new ResourceLimitException("The program's global declarations reached a TypeScript type limit.");
        checker.SettledNulls = true;
        Refusals = budgets.Refusals;
        foreach (var refusal in Refusals)
            diagnostics.Report(refusal);
        // A language-service query can trigger lazy checking. Freeze program
        // diagnostics before the first query, including symbol collection.
        var published = new DiagnosticBag(options.DiagnosticErrorLimit);
        foreach (var diagnostic in TypeScriptCompiler.InSourceOrder(diagnostics.Freeze()).Items)
            if (!diagnostic.Span.IsValid || diagnostic.Span.Source.Value <= projectCount)
                published.Report(diagnostic);
        Diagnostics = published.Freeze();
        if (options.SharesLibrary)
            (Symbols, projectNameCount) = ([], 0);
        else
            Symbols = ReadSymbols(parsed.Files, projectCount, budgets, out projectNameCount);
        if (options.CollectOccurrences)
            (collected, collectedEdges) = CollectOccurrences(projectCount, budgets);

        SourceSpan Range(CheckerDiagnostic error) => error.File is { } file && file != library
            ? spans.OfRange(file, error.Pos, error.End) : SourceSpan.None;
    }

    public TypeScriptSymbol? SymbolAt(string path, int position, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Query(() => Find(path, position, byName.ContainsKey) is { } node ? byName[node].Symbol : null,
            cancellationToken);
    }

    public TypeScriptTypeInfo? TypeAt(string path, int position, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Query(() =>
        {
            var node = Find(path, position, static n => IsExpressionNode(n) || IsPartOfTypeNode(n) ||
                IsDeclarationNameOrImportPropertyName(n) || n.Kind is Kind.Identifier or Kind.PrivateIdentifier);
            return node is null ? null : TypeFor(node);
        }, cancellationToken);
    }

    // Report read-modify-write operations as writes. Symbols span multiple
    // files, so order the names themselves, independently of symbol groups.
    public ImmutableArray<TypeScriptOccurrence> GetOccurrences(CancellationToken cancellationToken = default) =>
        GetOccurrences(namesInSourceOrder.Count, cancellationToken);

    // Skip type and write queries inside ambient libraries. Project uses still
    // carry the original symbol and its full list of declaration ranges.
    // Collected occurrences (CollectOccurrences) need no further query.
    public ImmutableArray<TypeScriptOccurrence> GetProjectOccurrences(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return collected.IsDefault ? GetOccurrences(projectNameCount, cancellationToken) : collected;
    }

    // The project sources' edges (TypeScriptEdge), in source order. Collected edges
    // (CollectOccurrences) need no further query.
    public ImmutableArray<TypeScriptEdge> GetProjectEdges(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!collectedEdges.IsDefault)
            return collectedEdges;
        return Query(() =>
        {
            var edges = ImmutableArray.CreateBuilder<TypeScriptEdge>();
            var project = ProjectSymbols();
            for (var i = 0; i < projectSourceCount; i++)
                AddEdges(edges, i, project);
            return edges.ToImmutable();
        }, cancellationToken);
    }

    private ImmutableArray<TypeScriptOccurrence> GetOccurrences(int count, CancellationToken cancellationToken) =>
        Query(() =>
        {
            var result = ImmutableArray.CreateBuilder<TypeScriptOccurrence>(count);
            AddOccurrences(result, 0, count);
            return result.MoveToImmutable();
        }, cancellationToken);

    // Each project source's occurrences and edges are collected within its own budget
    // (SourceBudgets).
    private (ImmutableArray<TypeScriptOccurrence>, ImmutableArray<TypeScriptEdge>) CollectOccurrences(int projectCount,
        SourceBudgets budgets)
    {
        var result = ImmutableArray.CreateBuilder<TypeScriptOccurrence>(projectNameCount);
        var edges = ImmutableArray.CreateBuilder<TypeScriptEdge>();
        var project = ProjectSymbols();
        for (var i = 0; i < projectCount; i++)
        {
            var (start, end) = (nameStarts[i], nameStarts[i + 1]);
            var source = i;
            // A source without names can still re-export another module's names.
            if ((!budgets.Charge(i, () =>
                {
                    AddOccurrences(result, start, end);
                    AddEdges(edges, source, project);
                }) ||
                checker.TypeLimitReached && budgets.RefuseAtTypeLimit(i, checker)))
                throw new AnalysisRestartException();
        }
        return (result.MoveToImmutable(), edges.ToImmutable());
    }

    private void AddOccurrences(ImmutableArray<TypeScriptOccurrence>.Builder result, int start, int end)
    {
        for (var i = start; i < end; i++)
        {
            CompilationBudget.Checkpoint();
            var binding = namesInSourceOrder[i];
            var node = binding.Node;
            var isDeclaration = binding.Declaration is not null;
            var target = node.Parent is { Kind: Kind.ElementAccessExpression } access && access.ArgumentExpression() == node
                && IsStringOrNumericLiteralLike(node) ? access : node;
            var write = !isDeclaration && Checker.IsWriteAccess(target);
            // The type belongs to the name, whatever number of symbols it stands for.
            var type = binding.First && (isDeclaration || binding.IsValue) ? TypeFor(node) : null;
            result.Add(new(binding.Symbol, spans.Of(node), isDeclaration, write, type)
            {
                Container = binding.Declaration is { } declaration ? DeclaringSymbol(declaration) : ContainerOf(node),
                Use = isDeclaration ? TypeScriptUse.Declaration : UseOf(node, write),
            });
        }
    }

    private T Query<T>(Func<T> read, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (queryLock)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (checkerPoisoned)
                throw new InvalidOperationException("A previous TypeScript query failed. Analyze the sources again.");
            using var budget = new CompilationBudget(queryAllocationLimit, cancellationToken);
            try
            {
                var value = read();
                CompilationBudget.Checkpoint();
                if (checker.TypeLimitReached)
                    throw new ResourceLimitException("TypeScript type expansion exceeded its limit.");
                return value;
            }
            catch (Exception error)
            {
                // A failed resolution can leave stacks, flow state and lazy
                // links half-updated. Never expose this checker again.
                checkerPoisoned = true;
                cancellationToken.ThrowIfCancellationRequested();
                if (TypeScriptCompiler.ResourceFailure(error) is { } limit)
                    throw new ResourceLimitException(limit.Message);
                throw;
            }
        }
    }

    private TypeScriptTypeInfo TypeFor(Node node)
    {
        // The identifier naming T in T<U> is part of the type reference.
        while (node.Parent is { Kind: Kind.QualifiedName } qualified && qualified.RightSlot == node)
            node = qualified;
        if (node.Parent is { Kind: Kind.TypeReference } reference && reference.Name() == node)
            node = reference;
        if (node.Kind == Kind.PrivateIdentifier && node.Parent is { Kind: Kind.PropertyAccessExpression } access)
            node = access;
        checker.BeginNavigation(node);
        var type = checker.NavigationType(node);
        return new(checker.TypeToString(type), checker.IsErrorTypeOf(type));
    }

    private Node? Find(string path, int position, Func<Node, bool> applies)
    {
        if (!files.TryGetValue(path, out var file) || position < 0 || position >= file.End)
            return null;
        Node? match = null;
        Node parent = file;
        while (true)
        {
            Node? next = null;
            foreach (var child in parent.Children)
            {
                CompilationBudget.Checkpoint();
                if (position < child.End && position >= spans.Start(child))
                {
                    next = child;
                    break;
                }
            }
            if (next is null)
                break;
            if (applies(next))
                match = next;
            parent = next;
        }
        return match;
    }
}
