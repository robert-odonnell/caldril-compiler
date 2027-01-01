using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Caldril.TypeScript.Frontend.Tests.Checking;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using Caldril.TypeScript.Frontend.Syntax;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Tests.Binding;

// Measures the binder's control flow against what the upstream baselines expose of it. No
// baseline prints the flow graph, so this compares the checker diagnostics that are decided
// by the flow graph and the binder's flags, recomputed from our binder with the checker's
// rules (FlowReachability), with the same diagnostics in the .errors.txt baseline of the
// case's configuration (no .errors.txt means no errors):
//   - TS7027 Unreachable code detected (checkSourceElementUnreachable), for cases with
//     `// @allowUnreachableCode: false` (otherwise it is a suggestion, not in the baseline);
//   - TS2378 A 'get' accessor must return a value (HasImplicitReturn without
//     HasExplicitReturn, binder flags only), for every get accessor with a body;
//   - the missing-return family of checkAllCodePathsInNonVoidFunctionReturnOrThrow: TS2355,
//     TS2366, TS2534 and TS7030, for every function whose diagnostic depends on whether its
//     end is reachable and whose return type is decidable without the checker;
//   - TS7029 Fallthrough case in switch, under noFallthroughCasesInSwitch;
//   - TS7028 Unused label, for cases with `// @allowUnusedLabels: false`.
// A verdict that depends on types (a call that may return never, an exhaustive switch, a
// return type behind a type reference) is counted as not attempted, with its reason.
internal sealed partial class FlowBaselineComparison
{
    private static readonly int ExamplesPerCategory = int.TryParse(Environment.GetEnvironmentVariable("RILL_TS_BINDER_EXAMPLES"), out var examples) ? examples : 4;

    public const string Unreachable = "TS7027 unreachable code";
    public const string Getter = "TS2378 get accessor must return a value";
    public const string MissingReturn = "TS2355/TS2366/TS2534/TS7030 missing return";
    public const string Fallthrough = "TS7029 fallthrough case";
    public const string UnusedLabel = "TS7028 unused label";
    public static readonly string[] Measures = [Unreachable, Getter, MissingReturn, Fallthrough, UnusedLabel];

    private static readonly int[] MissingReturnCodes = [2355, 2366, 2534, 7030];

    // Lib interfaces whose instances are object types (undefined is not assignable to them
    // under strictNullChecks), for return annotations naming them.
    private static readonly HashSet<string> LibObjectTypes = new(StringComparer.Ordinal)
    {
        "Array", "ReadonlyArray", "Date", "RegExp", "Object", "Function", "String", "Number", "Boolean", "Map", "Set",
        "WeakMap", "WeakSet", "Error", "PromiseLike", "Promise", "ArrayLike", "RegExpMatchArray", "Record",
    };

    public int Cases;
    public int Compared;
    public readonly SortedDictionary<string, int> Skipped = new(StringComparer.Ordinal);
    public readonly Dictionary<string, SortedDictionary<string, int>> Matched = Measures.ToDictionary(static m => m, static _ => new SortedDictionary<string, int>(StringComparer.Ordinal));
    public readonly Dictionary<string, SortedDictionary<string, int>> Mismatched = Measures.ToDictionary(static m => m, static _ => new SortedDictionary<string, int>(StringComparer.Ordinal));
    public readonly Dictionary<string, SortedDictionary<string, int>> NotAttempted = Measures.ToDictionary(static m => m, static _ => new SortedDictionary<string, int>(StringComparer.Ordinal));
    public readonly Dictionary<string, int> CasesMeasured = Measures.ToDictionary(static m => m, static _ => 0);
    public readonly Dictionary<string, List<string>> Examples = new(StringComparer.Ordinal);

    public int MatchedTotal(string measure) => Matched[measure].Values.Sum();

    public int MismatchedTotal(string measure) => Mismatched[measure].Values.Sum();

    public int NotAttemptedTotal(string measure) => NotAttempted[measure].Values.Sum();

    public bool HasFailures => Ledger.HasFailures;

    [GeneratedRegex(@"^\/{2}\s*@(\w+)\s*:\s*([^\r\n]*)", RegexOptions.Multiline)]
    private static partial Regex OptionLine();

    private sealed record Diagnostic(int Line, int Column, int Code)
    {
        public bool Claimed;
    }

    private sealed class CaseContext(UpstreamCorpus.Case testCase, SourceFile file, Dictionary<string, string> options, List<Diagnostic> errors)
    {
        public UpstreamCorpus.Case Case { get; } = testCase;
        public SourceFile File { get; } = file;
        public Dictionary<string, string> Options { get; } = options;
        public List<Diagnostic> Errors { get; } = errors;
        public int[] LineStarts { get; } = ComputeLineStarts(file.SourceText);

        private HashSet<int>? directiveLines;

        // Program.getDiagnosticsWithPrecedingDirectives: a diagnostic is dropped when a
        // `// @ts-ignore` or `// @ts-expect-error` comment is on a line above it with only
        // blank or comment lines between. Directives are recognized where a comment starts a
        // line (scanner.processCommentDirective for `//` and `/*` comments).
        public bool Suppressed(int offset)
        {
            directiveLines ??= ComputeDirectiveLines(File.SourceText, LineStarts);
            var (line, _) = Position(offset);
            for (var previous = line - 2; previous >= 0; previous--)
            {
                if (directiveLines.Contains(previous))
                    return true;
                if (!IsCommentOrBlankLine(File.SourceText, LineStarts[previous]))
                    return false;
            }
            return false;
        }

        public bool Flag(string name, bool fallback) =>
            Options.TryGetValue(name, out var value) ? value.Equals("true", StringComparison.OrdinalIgnoreCase) : fallback;

        public bool IsFalse(string name) => Options.TryGetValue(name, out var value) && value.Equals("false", StringComparison.OrdinalIgnoreCase);

        // GetStrictOptionValue: strict is on unless set false.
        public bool StrictNullChecks => Options.TryGetValue("strictnullchecks", out var value)
            ? value.Equals("true", StringComparison.OrdinalIgnoreCase)
            : !IsFalse("strict");

        public (int Line, int Column) Position(int offset)
        {
            var index = Array.BinarySearch(LineStarts, offset);
            if (index < 0)
                index = ~index - 1;
            return (index + 1, offset - LineStarts[index] + 1);
        }

        public string Where(int offset)
        {
            var (line, column) = Position(offset);
            return $"{Case.RelativePath}({line},{column})";
        }
    }

    public readonly ComparisonLedger Ledger = new();
    private List<Observation> observations = [];
    private Terminal state;
    private Counts Totals => new(Measures.Sum(MatchedTotal), Measures.Sum(MismatchedTotal), 0, 0, Measures.Sum(NotAttemptedTotal));

    public void Run(UpstreamCorpus.Case testCase)
    {
        Cases++;
        state = Terminal.Completed;
        observations = [];
        var before = Totals;
        try
        {
            RunCase(testCase);
        }
        catch (Exception error)
        {
            Skip("harness exception", testCase, error.ToString(), Terminal.Exception);
        }
        Ledger.Record(testCase, state, Totals - before, observations);
    }

    private void RunCase(UpstreamCorpus.Case testCase)
    {
        var diagnostics = new DiagnosticBag(errorLimit: 1000);
        var tree = SyntaxParser.Parse(new SourceId(1), testCase.Content, diagnostics);
        if (tree is null || diagnostics.HasErrors)
        {
            Skip("parse error in our grammar", testCase, diagnostics.Freeze().Items.FirstOrDefault()?.Message);
            return;
        }
        SourceFile file;
        try
        {
            file = AstBuilder.Build(testCase.UnitName, testCase.Content, tree);
        }
        catch (UnsupportedSyntaxException unsupported)
        {
            var detail = unsupported.Detail ?? "";
            Skip(detail.StartsWith("out of profile", StringComparison.Ordinal) || detail.StartsWith("deferred", StringComparison.Ordinal)
                ? detail
                : "adapter does not build " + unsupported.Rule, testCase, unsupported.Message);
            return;
        }
        catch (Exception error)
        {
            Skip("adapter failure: " + error.GetType().Name, testCase, error.Message, Terminal.Exception);
            return;
        }
        try
        {
            Binder.BindSourceFile(file);
        }
        catch (Exception error)
        {
            Skip("binder failure: " + error.GetType().Name, testCase, error.Message + " " + error.StackTrace?.Split('\n').FirstOrDefault()?.Trim(), Terminal.Exception);
            return;
        }
        var context = new CaseContext(testCase, file, ReadOptions(testCase), ReadErrors(testCase));
        try
        {
            var reachability = new FlowReachability(file, libAvailable: !context.Flag("nolib", false));
            if (context.IsFalse("allowunreachablecode"))
                CompareUnreachableCode(context, reachability);
            CompareGetters(context);
            CompareMissingReturns(context, reachability);
            if (context.Flag("nofallthroughcasesinswitch", false))
                CompareFallthrough(context, reachability);
            if (context.IsFalse("allowunusedlabels"))
                CompareUnusedLabels(context);
            Tally(reachability);
        }
        catch (Exception error)
        {
            Skip("measurement failure: " + error.GetType().Name, testCase, error.Message + " " + error.StackTrace?.Split('\n').FirstOrDefault()?.Trim(), Terminal.Exception);
            return;
        }
        Compared++;
    }

    public readonly Dictionary<string, int> UncertainCallees = new(StringComparer.Ordinal);

    private void Tally(FlowReachability reachability)
    {
        foreach (var (callee, count) in reachability.UncertainCallees)
            UncertainCallees[callee] = UncertainCallees.GetValueOrDefault(callee) + count;
    }

    // ---- TS7027 ----------------------------------------------------------------------

    private void CompareUnreachableCode(CaseContext context, FlowReachability reachability)
    {
        CasesMeasured[Unreachable]++;
        var preserveConstEnums = context.Flag("preserveconstenums", false);
        var optimistic = reachability.UnreachableCode(context.File, preserveConstEnums, pessimistic: false)
            .Where(r => !context.Suppressed(r.Start)).Select(r => context.Position(r.Start)).ToHashSet();
        var pessimistic = reachability.UnreachableCode(context.File, preserveConstEnums, pessimistic: true)
            .Where(r => !context.Suppressed(r.Start)).Select(r => context.Position(r.Start)).ToHashSet();
        var certain = optimistic.Intersect(pessimistic).ToHashSet();
        var uncertain = optimistic.Union(pessimistic).Except(certain).ToHashSet();
        var baseline = context.Errors.Where(static e => e.Code == 7027).ToList();
        foreach (var diagnostic in baseline)
        {
            var position = (diagnostic.Line, diagnostic.Column);
            if (!uncertain.Contains(position))
            {
                var offset = context.LineStarts[diagnostic.Line - 1] + diagnostic.Column - 1;
                observations.Add(new(offset, offset, "TS7027", certain.Contains(position)));
            }
            if (certain.Remove(position))
                Match(Unreachable, "reported by both");
            else if (uncertain.Remove(position))
                NotAttemptedOne(Unreachable, "depends on the checker (a call that may return never, or an exhaustive switch)", context, null);
            else
                MismatchOne(Unreachable, "baseline reports, ours reachable", context, $"({diagnostic.Line},{diagnostic.Column})");
        }
        foreach (var position in certain)
            MismatchOne(Unreachable, "ours reports, baseline does not", context, $"({position.Line},{position.Column})");
        foreach (var _ in uncertain)
            NotAttemptedOne(Unreachable, "depends on the checker (a call that may return never, or an exhaustive switch)", context, null);
    }

    // ---- TS2378 ----------------------------------------------------------------------

    private void CompareGetters(CaseContext context)
    {
        var getters = SymbolLocator.Preorder(context.File).Where(static n => n.Kind == Kind.GetAccessor && n.Body() is not null && (n.Flags & NodeFlags.Ambient) == 0).ToList();
        if (getters.Count == 0)
            return;
        CasesMeasured[Getter]++;
        foreach (var getter in getters)
        {
            var start = FlowReachability.SkipTrivia(context.File.SourceText, (getter.Name() ?? getter).Pos);
            var ours = (getter.Flags & NodeFlags.HasImplicitReturn) != 0 && (getter.Flags & NodeFlags.HasExplicitReturn) == 0 && !context.Suppressed(start);
            var theirs = Claim(context, start, 2378);
            observations.Add(new(start, getter.End, $"Getter: {theirs}", ours == theirs));
            if (ours == theirs)
                Match(Getter, ours ? "reported by both" : "no diagnostic, both");
            else
                MismatchOne(Getter, ours ? "ours reports, baseline does not" : "baseline reports, ours does not", context, context.Where(start));
        }
        UnclaimedBaseline(context, Getter, [2378]);
    }

    // ---- TS2355, TS2366, TS2534, TS7030 ----------------------------------------------

    // Void: void or any (exempt, also in a union); Undefined: exactly undefined (exempt alone);
    // AcceptsUndefined: undefined is assignable (unknown, or a union with undefined);
    // Requires: undefined is not assignable under strictNullChecks.
    private enum ReturnKind { None, Void, Undefined, Never, Requires, AcceptsUndefined, NeedsChecker }

    private void CompareMissingReturns(CaseContext context, FlowReachability reachability)
    {
        var functions = SymbolLocator.Preorder(context.File).Where(static n =>
            n.Kind is Kind.FunctionDeclaration or Kind.MethodDeclaration or Kind.FunctionExpression or Kind.ArrowFunction or Kind.GetAccessor &&
            n.Body() is { Kind: Kind.Block }).ToList();
        if (functions.Count == 0)
            return;
        CasesMeasured[MissingReturn]++;
        var resolver = new NameResolver { Globals = IsExternalOrCommonJSModule(context.File) ? new SymbolTable() : context.File.Locals() ?? new SymbolTable() };
        var libAvailable = !context.Flag("nolib", false);
        foreach (var function in functions)
        {
            var start = ErrorStart(context.File, function);
            var theirs = MissingReturnCodes.Where(code => Claim(context, start, code)).ToList();
            if (function.AsteriskTokenSlot is not null)
            {
                NotAttemptedOne(MissingReturn, "generator (the return type is the generator's)", context, null);
                continue;
            }
            if (function.Kind == Kind.GetAccessor && function.Type() is null)
            {
                NotAttemptedOne(MissingReturn, "get accessor without annotation (its type is inferred)", context, null);
                continue;
            }
            var kind = ClassifyReturn(function, resolver, libAvailable);
            var hasExplicitReturn = (function.Flags & NodeFlags.HasExplicitReturn) != 0;
            var (codeIfReachable, reason) = ExpectedCode(kind, hasExplicitReturn, context.StrictNullChecks, context.Flag("noimplicitreturns", false));
            if (codeIfReachable is null)
            {
                NotAttemptedOne(MissingReturn, "no diagnostic either way: " + reason, context, null);
                continue;
            }
            var verdict = reachability.EndIsReachable(function);
            if (verdict == Reachability.DependsOnChecker)
            {
                NotAttemptedOne(MissingReturn, "end reachability depends on the checker (a call that may return never, or an exhaustive switch)", context, null);
                continue;
            }
            int? ours = verdict == Reachability.Reachable && !context.Suppressed(start) ? codeIfReachable : null;
            int? baseline = theirs.Count > 0 ? theirs[0] : null;
            observations.Add(new(start, function.End, $"missing return: {baseline}", ours == baseline));
            if (ours == baseline)
                Match(MissingReturn, ours is { } code ? $"reported by both (TS{code})" : "no diagnostic, both (end unreachable)");
            else if (baseline is null)
                MismatchOne(MissingReturn, $"ours: end reachable (TS{ours}), baseline: none", context, context.Where(start));
            else if (ours is null)
                MismatchOne(MissingReturn, $"ours: end unreachable, baseline: TS{baseline}", context, context.Where(start));
            else
                MismatchOne(MissingReturn, $"code differs: ours TS{ours}, baseline TS{baseline}", context, context.Where(start));
        }
        // checkReturnStatement also reports TS7030, at a `return;` under noImplicitReturns:
        // a type check, not the end of the function.
        foreach (var statement in SymbolLocator.Preorder(context.File).Where(static n => n.Kind == Kind.ReturnStatement && n.Expression() is null))
        {
            if (Claim(context, FlowReachability.SkipTrivia(context.File.SourceText, statement.Pos), 7030))
                NotAttemptedOne(MissingReturn, "TS7030 at a return statement (checkReturnStatement's type check)", context, null);
        }
        UnclaimedBaseline(context, MissingReturn, MissingReturnCodes);
    }

    // checkAllCodePathsInNonVoidFunctionReturnOrThrow, as a function of whether the end is
    // reachable: the code it reports when the end is reachable, or null when it reports
    // nothing either way (with the reason).
    private static (int? Code, string Reason) ExpectedCode(ReturnKind kind, bool hasExplicitReturn, bool strictNullChecks, bool noImplicitReturns)
    {
        switch (kind)
        {
            case ReturnKind.NeedsChecker:
                return (null, "return type needs the checker");
            case ReturnKind.Void:
            case ReturnKind.Undefined:
                return (null, "return type is or includes void, any or undefined");
            case ReturnKind.Never:
                return (2534, "");
            case ReturnKind.None:
                if (!noImplicitReturns)
                    return (null, "no annotation, noImplicitReturns off");
                if (!hasExplicitReturn)
                    return (null, "no annotation, no return statement (inferred void)");
                return (null, "no annotation: the inferred return type needs the checker");
        }
        if (!hasExplicitReturn)
            return (2355, "");
        if (kind == ReturnKind.Requires && strictNullChecks)
            return (2366, "");
        if (noImplicitReturns)
            return (7030, "");
        return (null, "undefined is assignable to the return type and noImplicitReturns is off");
    }

    private static ReturnKind ClassifyReturn(Node function, NameResolver resolver, bool libAvailable)
    {
        if (function.Type() is not { } type)
            return ReturnKind.None;
        if (HasSyntacticModifier(function, ModifierFlags.Async))
        {
            // unwrapReturnType: the awaited type of Promise<T>.
            if (type is { Kind: Kind.TypeReference } reference && reference.Name() is { Kind: Kind.Identifier, Text: "Promise" } &&
                reference.TypeArguments() is [var promised] && resolver.Resolve(reference, "Promise", SymbolFlags.Type, isUse: true, excludeGlobals: false) is null)
            {
                var inner = Classify(promised, resolver, libAvailable, []);
                return promised is { Kind: Kind.TypeReference } nested && nested.Name()?.Text is "Promise" or "PromiseLike" ? ReturnKind.NeedsChecker : inner;
            }
            return ReturnKind.NeedsChecker;
        }
        return Classify(type, resolver, libAvailable, []);
    }

    private static ReturnKind Classify(Node type, NameResolver resolver, bool libAvailable, HashSet<Node> visiting)
    {
        switch (type.Kind)
        {
            case Kind.VoidKeyword:
            case Kind.AnyKeyword:
                return ReturnKind.Void;
            case Kind.UndefinedKeyword:
                return ReturnKind.Undefined;
            case Kind.NeverKeyword:
                return ReturnKind.Never;
            case Kind.UnknownKeyword:
                return ReturnKind.AcceptsUndefined;
            case Kind.NumberKeyword:
            case Kind.StringKeyword:
            case Kind.BooleanKeyword:
            case Kind.BigIntKeyword:
            case Kind.SymbolKeyword:
            case Kind.ObjectKeyword:
            case Kind.LiteralType:
            case Kind.ArrayType:
            case Kind.TupleType:
            case Kind.TypeLiteral:
            case Kind.FunctionType:
            case Kind.ConstructorType:
            case Kind.TemplateLiteralType:
            case Kind.ThisType:
                return ReturnKind.Requires;
            case Kind.TypePredicate:
                // `asserts x` returns void; `x is T` returns boolean.
                return type.Children.Any(static c => c.Kind == Kind.AssertsKeyword) ? ReturnKind.Void : ReturnKind.Requires;
            case Kind.ParenthesizedType:
                return Classify(type.Type()!, resolver, libAvailable, visiting);
            case Kind.UnionType:
            {
                // maybeTypeOfKind(void) or a union with any is exempt; never members vanish.
                var members = (type.TypesList ?? []).Select(member => Classify(member, resolver, libAvailable, visiting)).ToList();
                if (members.Contains(ReturnKind.Void))
                    return ReturnKind.Void;
                if (members.Contains(ReturnKind.NeedsChecker))
                    return ReturnKind.NeedsChecker;
                var rest = members.Where(static m => m != ReturnKind.Never).ToList();
                if (rest.Count == 0)
                    return ReturnKind.Never;
                if (rest.All(static m => m == ReturnKind.Undefined))
                    return ReturnKind.Undefined;
                return rest.Any(static m => m is ReturnKind.Undefined or ReturnKind.AcceptsUndefined) ? ReturnKind.AcceptsUndefined : ReturnKind.Requires;
            }
            case Kind.TypeReference:
            {
                if (type.Name() is not { Kind: Kind.Identifier } name)
                    return ReturnKind.NeedsChecker;
                var symbol = resolver.Resolve(type, name.Text, SymbolFlags.Type, isUse: true, excludeGlobals: false);
                if (symbol is null)
                    return libAvailable && LibObjectTypes.Contains(name.Text) ? ReturnKind.Requires : ReturnKind.NeedsChecker;
                if ((symbol.Flags & SymbolFlags.Alias) != 0)
                    return ReturnKind.NeedsChecker;
                if ((symbol.Flags & SymbolFlags.TypeAlias) != 0)
                {
                    if (symbol.Declarations is not [{ Kind: Kind.TypeAliasDeclaration } alias] || alias.TypeParameters().Count > 0 ||
                        type.TypeArguments().Count > 0 || !visiting.Add(alias))
                        return ReturnKind.NeedsChecker;
                    var result = Classify(alias.Type()!, resolver, libAvailable, visiting);
                    visiting.Remove(alias);
                    return result;
                }
                if ((symbol.Flags & (SymbolFlags.Class | SymbolFlags.Interface | SymbolFlags.Enum | SymbolFlags.TypeParameter)) != 0)
                {
                    // A generic reference with the wrong number of type arguments is the error
                    // type, which acts as any.
                    var parameters = (symbol.Declarations ?? []).FirstOrDefault(static d => d.TypeParameters().Count > 0)?.TypeParameters() ?? [];
                    var required = parameters.Count(static p => p.DefaultTypeSlot is null);
                    var count = type.TypeArguments().Count;
                    return count >= required && count <= parameters.Count ? ReturnKind.Requires : ReturnKind.NeedsChecker;
                }
                return ReturnKind.NeedsChecker;
            }
        }
        return ReturnKind.NeedsChecker;
    }

    // The start of checkAllCodePathsInNonVoidFunctionReturnOrThrow's error node: the return
    // type annotation, else the function (scanner.GetErrorRangeForNode).
    private static int ErrorStart(SourceFile file, Node function)
    {
        if (function.Type() is { } type)
            return FlowReachability.SkipTrivia(file.SourceText, type.Pos);
        if (function.Kind != Kind.ArrowFunction && GetNameOfDeclaration(function) is { } name)
            return FlowReachability.SkipTrivia(file.SourceText, name.Pos);
        return FlowReachability.SkipTrivia(file.SourceText, function.Pos);
    }

    // ---- TS7029 ----------------------------------------------------------------------

    private void CompareFallthrough(CaseContext context, FlowReachability reachability)
    {
        CasesMeasured[Fallthrough]++;
        foreach (var clause in SymbolLocator.Preorder(context.File).Where(static n => n.Kind is Kind.CaseClause or Kind.DefaultClause))
        {
            var start = FlowReachability.SkipTrivia(context.File.SourceText, clause.Pos);
            var theirs = Claim(context, start, 7029);
            var verdict = clause.FallthroughFlowNode is { } flow ? reachability.IsReachable(flow) : Reachability.Unreachable;
            if (verdict == Reachability.DependsOnChecker)
            {
                NotAttemptedOne(Fallthrough, "depends on the checker (a call that may return never, or an exhaustive switch)", context, null);
                continue;
            }
            var ours = verdict == Reachability.Reachable && !context.Suppressed(start);
            observations.Add(new(start, clause.End, $"Fallthrough: {theirs}", ours == theirs));
            if (ours == theirs)
                Match(Fallthrough, ours ? "reported by both" : "no diagnostic, both");
            else
                MismatchOne(Fallthrough, ours ? "ours reports, baseline does not" : "baseline reports, ours does not", context, context.Where(start));
        }
        UnclaimedBaseline(context, Fallthrough, [7029]);
    }

    // ---- TS7028 ----------------------------------------------------------------------

    private void CompareUnusedLabels(CaseContext context)
    {
        CasesMeasured[UnusedLabel]++;
        foreach (var statement in SymbolLocator.Preorder(context.File).Where(static n => n.Kind == Kind.LabeledStatement))
        {
            var label = statement.LabelSlot!;
            var start = FlowReachability.SkipTrivia(context.File.SourceText, label.Pos);
            var theirs = Claim(context, start, 7028);
            var ours = (label.Flags & NodeFlags.Unreachable) != 0 && !context.Suppressed(start);
            observations.Add(new(start, label.End, $"UnusedLabel: {theirs}", ours == theirs));
            if (ours == theirs)
                Match(UnusedLabel, ours ? "reported by both" : "no diagnostic, both");
            else
                MismatchOne(UnusedLabel, ours ? "ours reports, baseline does not" : "baseline reports, ours does not", context, context.Where(start));
        }
        UnclaimedBaseline(context, UnusedLabel, [7028]);
    }

    // ---- baselines ---------------------------------------------------------------------

    // The case's options with their values. A configuration variant's values (the baseline
    // name's `(option=value,...)` suffix) take precedence over the source's value lists.
    private static Dictionary<string, string> ReadOptions(UpstreamCorpus.Case testCase)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        var source = File.ReadAllText(Path.Combine(UpstreamCorpus.TestData, testCase.RelativePath));
        foreach (Match match in OptionLine().Matches(source))
            options[match.Groups[1].Value.ToLowerInvariant()] = match.Groups[2].Value.Split(',')[0].Trim();
        var name = Path.GetFileNameWithoutExtension(testCase.BaselinePath);
        var open = name.LastIndexOf('(');
        if (open >= 0 && name.EndsWith(')'))
        {
            foreach (var pair in name[(open + 1)..^1].Split(','))
            {
                var equals = pair.IndexOf('=', StringComparison.Ordinal);
                if (equals > 0)
                    options[pair[..equals].Trim().ToLowerInvariant()] = pair[(equals + 1)..].Trim();
            }
        }
        return options;
    }

    internal static IEnumerable<(string?, int, int, int)> Decisions(IEnumerable<ErrorBaselineCase.Entry> entries) =>
        entries.Where(e => e.Category == "error" && (e.Code is 7027 or 2378 or 7029 or 7028 || MissingReturnCodes.Contains(e.Code)))
            .Select(e => (e.File, e.Line, e.Column, e.Code));

    private static List<Diagnostic> ReadErrors(UpstreamCorpus.Case testCase) =>
        [.. ErrorBaselineCase.From(testCase).Read().Where(e => e.File == testCase.UnitName && e.Category == "error")
            .Select(e => new Diagnostic(e.Line, e.Column, e.Code))];

    // Takes an unclaimed baseline diagnostic with this code at this position, if there is one.
    private static bool Claim(CaseContext context, int offset, int code)
    {
        var (line, column) = context.Position(offset);
        var found = context.Errors.FirstOrDefault(e => !e.Claimed && e.Code == code && e.Line == line && e.Column == column);
        if (found is null)
            return false;
        found.Claimed = true;
        return true;
    }

    private void UnclaimedBaseline(CaseContext context, string measure, int[] codes)
    {
        foreach (var diagnostic in context.Errors.Where(e => !e.Claimed && codes.Contains(e.Code)))
        {
            diagnostic.Claimed = true;
            MismatchOne(measure, $"baseline TS{diagnostic.Code} at no position of ours", context, $"({diagnostic.Line},{diagnostic.Column})");
        }
    }

    [GeneratedRegex(@"^[ \t]*(//+|/[/*]*)[ \t]*@ts-(expect-error|ignore)")]
    private static partial Regex DirectiveComment();

    private static HashSet<int> ComputeDirectiveLines(string text, int[] lineStarts)
    {
        var lines = new HashSet<int>();
        for (var line = 0; line < lineStarts.Length; line++)
        {
            var end = line + 1 < lineStarts.Length ? lineStarts[line + 1] : text.Length;
            if (DirectiveComment().IsMatch(text[lineStarts[line]..end]))
                lines.Add(line);
        }
        return lines;
    }

    private static bool IsCommentOrBlankLine(string text, int pos)
    {
        while (pos < text.Length && text[pos] is ' ' or '\t')
            pos++;
        return pos == text.Length || text[pos] is '\r' or '\n' || pos + 1 < text.Length && text[pos] == '/' && text[pos + 1] == '/';
    }

    private static int[] ComputeLineStarts(string text)
    {
        var starts = new List<int> { 0 };
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] == '\n')
                starts.Add(index + 1);
        }
        return [.. starts];
    }

    // ---- tallies -------------------------------------------------------------------------

    private void Skip(string category, UpstreamCorpus.Case testCase, string? detail, Terminal result = Terminal.Refused)
    {
        state = result;
        Skipped[category] = Skipped.GetValueOrDefault(category) + 1;
        AddExample("skip " + category, $"{testCase.RelativePath}: {detail}");
    }

    private void Match(string measure, string category) => Matched[measure][category] = Matched[measure].GetValueOrDefault(category) + 1;

    private void MismatchOne(string measure, string category, CaseContext context, string? where)
    {
        Mismatched[measure][category] = Mismatched[measure].GetValueOrDefault(category) + 1;
        AddExample($"{measure}: mismatch {category}", where is null ? context.Case.RelativePath : where.StartsWith('(') ? context.Case.RelativePath + where : where);
    }

    private void NotAttemptedOne(string measure, string category, CaseContext context, string? where)
    {
        NotAttempted[measure][category] = NotAttempted[measure].GetValueOrDefault(category) + 1;
        AddExample($"{measure}: not attempted {category}", where ?? context.Case.RelativePath);
    }

    private void AddExample(string category, string example)
    {
        if (!Examples.TryGetValue(category, out var list))
            Examples[category] = list = [];
        if (list.Count < ExamplesPerCategory && !list.Contains(example))
            list.Add(example);
    }

    public string Report(UpstreamCorpus.Selection selection, int sampleSize)
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Recomputed decisions from binder facts against upstream {UpstreamCorpus.Revision[..7]} diagnostics. No graph baseline or enforcement check.");
        text.AppendLine(CultureInfo.InvariantCulture, $"Eligible by the selection rule: {selection.Eligible.Count}; sample: {sampleSize}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Cases run: {Cases}; measured: {Compared}; skipped: {Skipped.Values.Sum()}");
        Ledger.Summarize(text);
        foreach (var (reason, count) in Skipped.OrderByDescending(static pair => pair.Value))
            text.AppendLine(CultureInfo.InvariantCulture, $"  skipped: {count,6}  {reason}");
        foreach (var measure in Measures)
        {
            var matched = MatchedTotal(measure);
            var mismatched = MismatchedTotal(measure);
            var attempted = matched + mismatched;
            text.AppendLine(CultureInfo.InvariantCulture, $"{measure} (cases measured: {CasesMeasured[measure]})");
            text.AppendLine(CultureInfo.InvariantCulture, $"  matched:       {matched,7}{Percent(matched, attempted)} of attempted");
            foreach (var (reason, count) in Matched[measure].OrderByDescending(static pair => pair.Value))
                text.AppendLine(CultureInfo.InvariantCulture, $"      {count,7}  {reason}");
            text.AppendLine(CultureInfo.InvariantCulture, $"  mismatched:    {mismatched,7}{Percent(mismatched, attempted)} of attempted");
            foreach (var (reason, count) in Mismatched[measure].OrderByDescending(static pair => pair.Value))
                text.AppendLine(CultureInfo.InvariantCulture, $"      {count,7}  {reason}");
            text.AppendLine(CultureInfo.InvariantCulture, $"  not attempted: {NotAttemptedTotal(measure),7}");
            foreach (var (reason, count) in NotAttempted[measure].OrderByDescending(static pair => pair.Value))
                text.AppendLine(CultureInfo.InvariantCulture, $"      {count,7}  {reason}");
        }
        text.AppendLine("Calls whose effects depend on the checker (callee as written, most frequent):");
        foreach (var (callee, count) in UncertainCallees.OrderByDescending(static pair => pair.Value).ThenBy(static pair => pair.Key, StringComparer.Ordinal).Take(15))
            text.AppendLine(CultureInfo.InvariantCulture, $"  {count,6}  {callee}");
        text.AppendLine("Examples:");
        foreach (var (category, examples) in Examples.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            text.AppendLine("  " + category);
            foreach (var example in examples)
                text.AppendLine("    " + example);
        }
        return text.ToString();
    }

    private static string Percent(int part, int whole) => whole == 0 ? "" : string.Create(CultureInfo.InvariantCulture, $" ({100.0 * part / whole:F1}%)");
}
