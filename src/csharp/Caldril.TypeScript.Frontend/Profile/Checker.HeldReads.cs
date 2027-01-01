using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

// How the profile types a read that TypeScript narrows although something may have written the
// storage since: at the narrowed type, at what may be held without the undefined or null that the
// narrowed type excludes, or at all that may be held.
internal enum HeldRead : byte { Narrowed, Present, Held }

// Profile section 3. TypeScript keeps a narrowing across a call. A variable a closure assigns, a
// field, a length or an element may hold another value by then, so its narrowed type proves
// nothing about it. The profile's view types such a read by what may be held where every operator
// around it, and the place that takes the result, works for that. Elsewhere it keeps the narrowed
// type, and lowering tests the value where it is read (Profiling/TypedPlaces.cs).
//
// The language checker decides, from its completed check, so the view's own answers never
// depend on each other. It changes no answer of the language checker.
internal sealed partial class Checker
{
    private readonly record struct NarrowedRead(Type Declared, Type Initial, Node? Container, Type Narrowed);

    // What flow analysis was asked about each read that it narrowed.
    private readonly Dictionary<Node, NarrowedRead> narrowedReads = [];
    private readonly Dictionary<Node, HeldRead> heldReads = [];

    // The names that something was found out about by a type guard of the program's.
    private readonly HashSet<Symbol> guardedNames = [];

    // The variables without a type of their own that take such a read: `const y = cur`. Each is stored at the type here, and every read of it is
    // again a read of what may be held. Decided by the language checker.
    private readonly Dictionary<Node, Type> heldCopies = [];
    // Of the second checker: the type that TypeScript infers for each.
    private readonly Dictionary<Node, Type> typesOfCopies = [];
    private bool readsAsNarrowed;

    // Of the language checker: what the reads are taken to give while the type of a literal that holds them is asked.
    private readonly Dictionary<Node, Type> supposedReads = [];

    // What a pattern reads for each of its parts, asked with a node made for the question.
    private readonly Dictionary<Node, Node> patternReads = [];

    // The completed language checker; set in the second checker alone (HeldView).
    private Checker? heldBy;

    // A second checker that types those reads by what may be held. It reuses the same bound files and
    // host, never the language checker's resolution stacks, diagnostics or cached types.
    internal Checker HeldView()
    {
        var view = new Checker(files, compilerOptions, host) { StopOnTypeLimit = StopOnTypeLimit, SymbolScope = SymbolScope, ChecksImportTypeArguments = ChecksImportTypeArguments, heldBy = this };
        view.MergeModuleAugmentations();
        return view;
    }

    // Asked of the completed language checker: whether any read is typed by what may be held.
    internal bool HasHeldReads()
    {
        // Deciding one may narrow, and so add, others.
        for (HashSet<Node> asked = []; ;)
        {
            var reads = narrowedReads.Keys.Where(asked.Add).ToArray();
            if (reads.Length == 0)
                return false;
            foreach (var read in reads)
            {
                var held = HeldReadOf(read);
                if (held != HeldRead.Narrowed)
                    return true;
            }
        }
    }

    // The type of a read whose narrowed type is given: getFlowTypeOfReference's last step.
    private Type HeldTypeOf(Node reference, Type declared, Type initial, Node? container, Type narrowed)
    {
        if (supposedReads.TryGetValue(reference, out var supposed))
            return supposed;
        if (heldBy?.CopyRead(reference) is { } copy)
            return HeldTypeOfCopy(copy, reference, declared, initial, container, narrowed);
        if (readsAsNarrowed || narrowed == declared || reference.Parent is null || IsInTypeQuery(reference) || declared == autoArrayType ||
            reference.Kind is not (Kind.Identifier or Kind.PropertyAccessExpression or Kind.ElementAccessExpression) ||
            declared == autoType && (narrowed == autoArrayType || EvolvingVariableOf(reference) is null))
            return narrowed;
        // `delete d[k]` evaluates d and k, but never reads the old value.
        // A narrower type for that value requires no runtime test.
        if (IsDeleteTarget(reference))
            return narrowed;
        narrowedReads[reference] = new(declared, initial, container, narrowed);
        if (PatternPart(reference) is { } part)
            patternReads[part] = reference;
        // Nothing but the assignments that TypeScript follows writes a variable without a type (Profile/Checker.EvolvingLets.cs).
        if (heldBy is null || declared == autoType)
            return narrowed;
        return heldBy.HeldReadOf(reference) switch
        {
            HeldRead.Held => IsFoundMissing(reference, declared, narrowed) ? declared : HeldType(heldBy, reference, declared, initial, container),
            HeldRead.Present => Present(HeldType(heldBy, reference, declared, initial, container), narrowed),
            _ => narrowed,
        };
    }

    // `typeof x` as a type reads nothing.
    private static bool IsInTypeQuery(Node name) => name.Parent!.Kind is Kind.TypeQuery or Kind.QualifiedName;

    // The same for a variable that holds such a read: narrowed is what the tests since leave of all it may hold.
    private Type HeldTypeOfCopy(Node copy, Node reference, Type declared, Type initial, Node? container, Type narrowed)
    {
        var typed = TypeOfCopy(copy);
        typed = HeldType(null, reference, typed, initial == declared ? typed : GetOptionalType(typed, false), container);
        if (readsAsNarrowed || IsInTypeQuery(reference))
            return typed;
        narrowedReads[reference] = new(declared, initial, container, typed);
        if (heldBy!.IsChangeable(reference))
            narrowed = HeldType(heldBy, reference, declared, initial, container);
        return heldBy.HeldReadOfCopy(copy, reference, container) switch
        {
            HeldRead.Held => narrowed,
            HeldRead.Present => Present(narrowed, typed),
            _ => typed,
        };
    }

    // The type that TypeScript infers for such a variable, whose initializer has been checked already.
    private Type TypeOfCopy(Node copy)
    {
        if (typesOfCopies.TryGetValue(copy, out var known))
            return known;
        var (outer, loops, cache) = (readsAsNarrowed, flowLoopStack, flowTypeCache);
        (readsAsNarrowed, flowLoopStack, flowTypeCache) = (true, [], null);
        try
        {
            return typesOfCopies[copy] = GetWidenedTypeForVariableLikeDeclaration(copy, false);
        }
        finally
        {
            (readsAsNarrowed, flowLoopStack, flowTypeCache) = (outer, loops, cache);
        }
    }

    // Asked of the language checker: the variable that a name reads, where it holds such a read.
    private Node? CopyRead(Node reference) => heldCopies.Count != 0 && reference.Kind == Kind.Identifier && reference.Parent is not null &&
        GetResolvedSymbol(reference).ValueDeclaration is { } declared && heldCopies.ContainsKey(declared) ? declared : null;

    private HeldRead HeldReadOfCopy(Node copy, Node read, Node? container)
    {
        if (!heldReads.TryGetValue(read, out var known))
        {
            var held = heldCopies[copy];
            narrowedReads[read] = new(held, held, container, GetTypeOfExpression(read));
            heldReads[read] = known = Decide(read, narrowedReads[read]);
        }
        return known;
    }

    // Takes what a variable without a type is given, or what a pattern reads for one. An exported variable
    // keeps the type that the module declares.
    private bool HoldsCopy(Node declaration, Type held)
    {
        if (carries || heldBy is not null || declaration.Name()!.Kind != Kind.Identifier || declaration.Type() is not null || !IsVariableDeclaration(GetRootDeclaration(declaration)) || IsExportedVariable(declaration))
            return false;
        if (declaration.Kind == Kind.BindingElement && declaration.Initializer() is { } absent)
            held = GetUnionType([GetTypeWithFacts(held, TypeFacts.NEUndefined), GetTypeOfExpression(absent)]);
        held = WidenTypeInferredFromInitializer(declaration, held);
        heldCopies[declaration] = heldCopies.TryGetValue(declaration, out var other) ? GetUnionType([other, held]) : held;
        return true;
    }

    // `const o = { x }`, `const l = [x ?? null]`: a variable that takes a literal with such a read in it holds the literal of what is
    // held. Nothing converts that literal later, so every use of the variable has to take it as it is; else the read is tested in the literal.
    // spec: TS-COLLECTION-001(73)
    private bool HoldsLiteral(Node element, Node read, Type held)
    {
        if (heldBy is not null || !takesInferredPlaces)
            return false;
        var literal = element;
        while (literal.Parent is { Kind: Kind.ParenthesizedExpression or Kind.ArrayLiteralExpression or Kind.ObjectLiteralExpression or Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment } outer)
            literal = outer;
        if (literal.Parent is not { Kind: Kind.VariableDeclaration } declaration || declaration.Name()!.Kind != Kind.Identifier || declaration.Type() is not null || IsExportedVariable(declaration))
            return false;
        var before = heldCopies.TryGetValue(declaration, out var other) ? other : null;
        supposedReads[read] = held;
        var holds = InferredWith(declaration);
        heldCopies[declaration] = holds;
        if (EveryUseTakes(declaration, holds))
            return true;
        supposedReads.Remove(read);
        if (before is null)
            heldCopies.Remove(declaration);
        else
            heldCopies[declaration] = before;
        return false;
    }

    // The type of a variable's initializer with what the reads in it are taken to give.
    private Type InferredWith(Node declaration)
    {
        var (outer, loops, cache) = (readsAsNarrowed, flowLoopStack, flowTypeCache);
        (readsAsNarrowed, flowLoopStack, flowTypeCache) = (true, [], null);   // asked anew, and not kept
        try
        {
            return GetWidenedTypeForVariableLikeDeclaration(declaration, false);
        }
        finally
        {
            (readsAsNarrowed, flowLoopStack, flowTypeCache) = (outer, loops, cache);
        }
    }

    private bool EveryUseTakes(Node declaration, Type holds)
    {
        var variable = GetSymbolOfDeclaration(declaration);
        var name = declaration.Name()!;
        return !Refuses(FindAncestor(declaration, IsFunctionOrSourceFile)!);

        bool Refuses(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            return node.Kind == Kind.Identifier ? node != name && node.Text == name.Text && IsUse(node) && GetResolvedSymbol(node) == variable && !Takes(node) : ForEachChildAny(node, Refuses);
        }

        static bool IsUse(Node node) => IsExpressionNode(node) || node.Parent is { Kind: Kind.ShorthandPropertyAssignment };

        bool Takes(Node use) => use.Parent!.Kind is not (Kind.VariableDeclaration or Kind.TypeQuery or Kind.QualifiedName) && Fits(use, holds, GetTypeOfExpression(use));
    }

    internal bool IsExportedVariable(Node declaration)
    {
        var variable = GetSymbolOfDeclaration(declaration);
        return (GetCombinedModifierFlags(declaration) & ModifierFlags.Export) != 0 ||
            GetSourceFileOfNode(declaration)?.Symbol()?.Exports?.All().Any(entry => entry.Value is var export && (export.Flags & SymbolFlags.Alias) != 0 && ResolveAlias(export) == variable) == true;
    }

    // The part of a pattern whose value a node made for the question reads.
    private static Node? PatternPart(Node read) =>
        read.Kind == Kind.ElementAccessExpression && read.ArgumentExpression() is { } name && name.Pos == read.Pos && read.Parent is { Kind: Kind.BindingElement } part ? part : null;

    // The part of a pattern that takes a value from the literal written for the pattern: `const [a, b] = [x, y]`.
    private static Node? PartTaking(Node value)
    {
        var entry = value.Parent!;
        var literal = entry.Kind == Kind.ArrayLiteralExpression ? entry : entry.Parent!;
        if (literal.Parent is not { Kind: Kind.VariableDeclaration } declaration || declaration.Initializer() != literal || declaration.Name()!.ElementsList is not { } parts)
            return null;
        if (entry == literal)
        {
            var position = literal.ElementsList!.IndexOf(value);
            return declaration.Name()!.Kind == Kind.ArrayBindingPattern && position < parts.Count && parts[position] is { Kind: Kind.BindingElement, DotDotDotTokenSlot: null } part &&
                !literal.ElementsList.Take(position).Any(static element => element.Kind == Kind.SpreadElement) ? part : null;
        }
        return declaration.Name()!.Kind == Kind.ObjectBindingPattern && entry.Name() is { Kind: Kind.Identifier or Kind.StringLiteral } key ?
            parts.FirstOrDefault(part => part.DotDotDotTokenSlot is null && (part.PropertyName() ?? part.Name()) is { Kind: Kind.Identifier or Kind.StringLiteral } name && name.Text == key.Text) : null;
    }

    // The type flow analysis gives when a test or an assignment counts only if nothing may have written the storage since.
    private Type HeldType(Checker? language, Node reference, Type declared, Type initial, Node? container,
        bool ignoresGuards = false, FlowNode? from = null, bool keepAll = false)
    {
        if ((from ?? GetFlowNodeOfNode(reference)) is not { } flow)
            return declared;
        var state = GetFlowState();
        (state.Reference, state.DeclaredType, state.InitialType, state.FlowContainer) = (reference, declared, initial, container);
        (state.Language, state.IgnoresGuards, state.Copy) = (language, ignoresGuards, CopyRead(reference));
        state.KeepsAll = keepAll;
        flowInvocationCount++;
        var held = FinalizeEvolvingArrayType(GetTypeAtFlowNode(state, flow).Type!);
        PutFlowState(state);
        return held == unreachableNeverType ? declared : held;
    }

    // What a read may hold as far as the program proves it: something may have written the storage since
    // the test that TypeScript goes by, a type guard of the program's is only its author's word, and the right
    // side of a `??` may not have run. Null where nothing of these is behind the type the read has.
    internal Type? UnprovenRead(Node read)
    {
        if (!narrowedReads.TryGetValue(read, out var asked))
            return null;
        var language = heldBy ?? this;
        var changeable = language.IsChangeable(read) ? language : null;
        var skipped = GetSourceFileOfNode(read)!.HasSkippedOperands ? SkippedPaths(read, asked.Container, read.FlowNodeData()?.EntryFlow, 0).Select(static path => path.Start).Distinct().ToList() : [];
        if (changeable is null && skipped.Count == 0 && language.CopyRead(read) is null && !(read.Kind == Kind.Identifier && guardedNames.Contains(GetResolvedSymbol(read))))
            return null;
        var held = Held(null);
        return skipped.Count == 0 ? held : GetUnionType([held, .. skipped.Select(Held)]);

        // Whether the variable is assigned at all is another question (Profile/SkippedOperands.cs).
        Type Held(FlowNode? from) => HeldType(changeable, read, asked.Declared, asked.Declared == autoType || MaybeTypeOfKind(asked.Declared, TypeFlags.Undefined) ? asked.Initial : asked.Declared, asked.Container, ignoresGuards: true, from);
    }

    // Whether nothing relies on the type a read has beyond what it is proven to hold: a comparison, or a place
    // that takes all of that. A place without a type of its own has been given the read's.
    internal bool SuitsItsUse(Node read, Type held)
    {
        takesInferredPlaces = false;
        try
        {
            return Fits(read, held, GetTypeOfExpression(read));
        }
        finally
        {
            takesInferredPlaces = true;
        }
    }

    private bool takesInferredPlaces = true;

    // Whether what a type guard says does not count here. TypeScript's own (`Array.isArray`) are true.
    private bool IsUntakenGuard(FlowState f, Signature guard)
    {
        if (guard.Declaration is not { } declared || IsSourceFileDefaultLibrary(GetSourceFileOfNode(declared)))
            return false;
        if (f.Reference!.Kind == Kind.Identifier)
            guardedNames.Add(GetResolvedSymbol(f.Reference));
        return f.IgnoresGuards;
    }

    // Whether a flow node lies behind something that may have written what the reference reads.
    private static bool IsStale(FlowState f, FlowNode flow) =>
        f.Language is { } language && flow.Node is { } node && (flow.Flags & (FlowFlags.Assignment | FlowFlags.Condition | FlowFlags.SwitchClause | FlowFlags.Call)) != 0 &&
        language.MayChangeBetween((flow.Flags & FlowFlags.SwitchClause) != 0 ? node.AsFlowSwitchClauseData().SwitchStatement.Expression()! :
            (flow.Flags & FlowFlags.Assignment) != 0 ? Assigning(node) : node, f.Reference!, flow);

    // An assignment stores after its right side has run. `x ??= y` tests x before that, which is a condition on x alone.
    private static Node Assigning(Node target) =>
        target.Parent is { Kind: Kind.BinaryExpression } assignment && assignment.LeftSlot == target && IsAssignmentExpression(assignment, false) ? assignment : target;

    private bool IsIndexed(Node read) => read.Kind != Kind.Identifier && (read.Name() ?? read.ArgumentExpression()) is { } key &&
        GetPropertyOfType(GetApparentType(GetNonNullableType(GetTypeOfExpression(read.Expression()!))), key.Text) is null;

    // A type without the undefined or null that the other lacks.
    private Type Present(Type held, Type narrowed)
    {
        foreach (var (flag, without) in new[] { (TypeFlags.Undefined, TypeFacts.NEUndefined), (TypeFlags.Null, TypeFacts.NENull) })
            if (MaybeTypeOfKind(held, flag) && !MaybeTypeOfKind(narrowed, flag))
                held = GetTypeWithFacts(held, without);
        return held;
    }

    // Decided by the language checker. How the view types a read.
    private HeldRead HeldReadOf(Node read)
    {
        if (heldReads.TryGetValue(read, out var known))
            return known;
        if (PatternPart(read) is { } part && patternReads.TryGetValue(part, out var own))
            read = own;
        if (!narrowedReads.TryGetValue(read, out var asked) || !IsChangeable(read))
            return heldReads[read] = HeldRead.Narrowed;
        return heldReads[read] = Decide(read, asked);
    }

    private HeldRead Decide(Node read, NarrowedRead asked)
    {
        var held = HeldType(IsChangeable(read) ? this : null, read, asked.Declared, asked.Initial, asked.Container);
        // Read again with a default, it is still missing, and the default is the value (TS-COLLECTION-001(73)).
        if (IsFoundMissing(read, asked.Declared, asked.Narrowed))
            return HasDefault(read) ? HeldRead.Held : HeldRead.Narrowed;
        var present = Present(held, asked.Narrowed);
        return held == asked.Narrowed ? HeldRead.Narrowed :
            FitsRead(held) ? HeldRead.Held :
            present != held && present != asked.Narrowed && FitsRead(present) ? HeldRead.Present : HeldRead.Narrowed;

        bool FitsRead(Type type)
        {
            var outer = deciding;
            deciding = (read, type);
            try
            {
                return Fits(read, type, asked.Narrowed);
            }
            finally
            {
                deciding = outer;
            }
        }
    }

    // The read that is decided, and the type that is asked about.
    private (Node Read, Type Held)? deciding;

    // An element or entry that a test found missing: its declared type does not say that it can be (Profiling/TestedReads.cs).
    private bool IsFoundMissing(Node read, Type declared, Type narrowed) =>
        (narrowed.Flags & TypeFlags.Never) != 0 && !MaybeTypeOfKind(declared, TypeFlags.Undefined | TypeFlags.Null) && IsIndexed(read);

    private static bool HasDefault(Node read)
    {
        while (read.Parent is { Kind: Kind.ParenthesizedExpression } outer)
            read = outer;
        return read.Parent is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.QuestionQuestionToken or Kind.BarBarToken } join && join.LeftSlot == read;
    }

    // ---- what may write the storage ---------------------------------------------------------

    // Whether code that runs in between, in another function, may write what the reference reads.
    private bool IsChangeable(Node reference)
    {
        if (reference.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression)
            return true;
        if (reference.Kind != Kind.Identifier)
            return false;
        var symbol = GetResolvedSymbol(reference);
        if ((symbol.Flags & SymbolFlags.Alias) != 0)
            symbol = ResolveAlias(symbol);
        if (IsConstantVariable(symbol) || (symbol.Flags & SymbolFlags.Variable) == 0)
            return false;
        if (!IsParameterOrMutableLocalVariable(symbol))
            return true;
        EnsureAssignmentsMarked(symbol);
        var last = MarkedAssignmentSymbolLinksOf(symbol).LastAssignmentPos;
        return last == int.MaxValue || last != 0 && FindAncestor(reference, IsFunctionOrSourceFile) != FindAncestor(symbol.ValueDeclaration, IsFunctionOrSourceFile);
    }

    // ---- where a value goes ------------------------------------------------------------------

    // Whether the operators around an expression, and the place that takes their result, work for a
    // value of the held type where the program was checked with the narrowed one.
    private bool Fits(Node node, Type held, Type narrowed)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (held == narrowed || IsTypeIdenticalTo(held, narrowed))
            return true;
        const TypeFlags absent = TypeFlags.Undefined | TypeFlags.Null | TypeFlags.Void;
        var parent = node.Parent!;
        if (IsSpreadIntoObject(node, out var literal))
        {
            if (FitsSpread(literal!, held, narrowed))
                return true;
            // `{ ...(value ?? other) }` copies the other where the value is absent.
            if (parent.Kind is not (Kind.ParenthesizedExpression or Kind.BinaryExpression))
                return false;
        }
        switch (parent.Kind)
        {
            case Kind.ParenthesizedExpression:
            case Kind.SatisfiesExpression:
                return Fits(parent, held, narrowed);
            case Kind.NonNullExpression:
                return Fits(parent, GetNonNullableType(held), GetTypeOfExpression(parent));
            case Kind.ExpressionStatement:
            case Kind.VoidExpression:
            case Kind.TypeOfExpression:
            case Kind.ThrowStatement:
                return true;
            case Kind.IfStatement:
            case Kind.WhileStatement:
            case Kind.DoStatement:
            case Kind.SwitchStatement:
            case Kind.ForStatement:
            case Kind.CaseClause:
                return true;
            case Kind.TemplateSpan:
                return parent.Parent!.Parent!.Kind == Kind.TaggedTemplateExpression ? InPlace(node, held, narrowed) : HasOnly(held, TypeFlags.Primitive);
            case Kind.PrefixUnaryExpression:
                return parent.OperatorKind == Kind.ExclamationToken || IsNumeric(held);
            case Kind.PostfixUnaryExpression:
                return IsNumeric(held);
            case Kind.ConditionalExpression:
                return parent.ConditionSlot == node ||
                    Fits(parent, GetUnionType([held, GetTypeOfExpression(parent.WhenTrueSlot == node ? parent.WhenFalseSlot! : parent.WhenTrueSlot!)]), GetTypeOfExpression(parent));
            case Kind.BinaryExpression:
                return FitsOperator(parent, node, held);
            case Kind.PropertyAccessExpression:
            {
                if (parent.Expression() != node || (parent.QuestionDotTokenSlot is null || (narrowed.Flags & TypeFlags.Never) != 0) && MaybeTypeOfKind(held, absent))
                    return false;
                return IsEmptyArray(narrowed) && EveryType(held, IsArrayType) || FitsMember(parent, parent.Name()!.Text, GetNonNullableType(held), MaybeTypeOfKind(held, absent));
            }
            case Kind.ElementAccessExpression:
            {
                if (parent.Expression() == node)
                    return FitsElement(parent, held, narrowed);
                var receiver = GetNonNullableType(GetTypeOfExpression(parent.Expression()!));
                return HasOnly(held, TypeFlags.NumberLike) && GetIndexTypeOfType(receiver, NumberType) is not null && !IsTupleType(receiver) ||
                    HasOnly(held, TypeFlags.StringLike) && GetIndexTypeOfType(receiver, StringType) is not null;
            }
            case Kind.VariableDeclaration:
                return parent.Name()!.Kind == Kind.Identifier && (HoldsCopy(parent, held) || InPlace(node, held, narrowed));
            case Kind.AsExpression:
            case Kind.TypeAssertionExpression:
                return !IsConstAssertion(parent) && IsTypeAssignableTo(held, GetTypeOfExpression(parent));
            case Kind.SpreadElement:
            case Kind.ForOfStatement:
                return parent.Kind == Kind.SpreadElement || parent.Expression() == node ? 
                    HasOnly(held, TypeFlags.StringLike) || (IsAbsentOnly(narrowed) || IsEmptyArray(narrowed)) && EveryType(held, IsArrayType) : InPlace(node, held, narrowed);
            case Kind.BindingElement when PatternPart(node) is not null:
                return HoldsCopy(parent, held) || InPlace(node, held, narrowed);
            case Kind.ArrayLiteralExpression or Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment when PartTaking(node) is { } taking:
                return HoldsCopy(taking, held) || InPlace(node, held, narrowed);
            case Kind.PropertyAssignment:
            case Kind.ShorthandPropertyAssignment:
            case Kind.ArrayLiteralExpression:
                return InPlace(node, held, narrowed) || deciding is { } asked && HoldsLiteral(node, asked.Read, asked.Held);
            case Kind.ReturnStatement:
            case Kind.ArrowFunction:
            case Kind.PropertyDeclaration:
            case Kind.Parameter:
            case Kind.BindingElement:
            case Kind.YieldExpression:
            case Kind.ExportAssignment:
                return InPlace(node, held, narrowed);
            case Kind.CallExpression:
            case Kind.NewExpression:
                return parent.Expression() != node ? InPlace(node, held, narrowed) :
                    parent.QuestionDotTokenSlot is not null && IsTypeIdenticalTo(GetNonNullableType(held), narrowed) && FitsLink(parent, GetTypeOfExpression(parent), true);
            default:
                return false;
        }
    }

    private bool FitsOperator(Node operation, Node operand, Type held)
    {
        var isLeft = operation.LeftSlot == operand;
        var other = isLeft ? operation.RightSlot! : operation.LeftSlot!;
        switch (operation.OperatorTokenSlot!.Kind)
        {
            case Kind.EqualsEqualsEqualsToken:
            case Kind.ExclamationEqualsEqualsToken:
            case Kind.EqualsEqualsToken:
            case Kind.ExclamationEqualsToken:
                return true;
            case Kind.CommaToken:
                return isLeft || Result(held);
            case Kind.QuestionQuestionEqualsToken or Kind.BarBarEqualsToken or Kind.AmpersandAmpersandEqualsToken when !isLeft && !InPlace(operand, held, GetTypeOfExpression(operand)):
                return false;
            case Kind.QuestionQuestionToken:
            case Kind.QuestionQuestionEqualsToken:
                return Result(isLeft && !MaybeTypeOfKind(held, TypeFlags.Undefined | TypeFlags.Null | TypeFlags.Void) ? held :
                    Joined([isLeft ? GetNonNullableType(held) : held, isLeft ? GetTypeOfExpression(other) : GetNonNullableType(GetTypeOfExpression(other))]));
            case Kind.BarBarToken:
            case Kind.BarBarEqualsToken:
                return Result(Joined([isLeft ? GetTypeWithFacts(held, TypeFacts.Truthy) : held, isLeft ? GetTypeOfExpression(other) : GetTypeWithFacts(GetTypeOfExpression(other), TypeFacts.Truthy)]));
            case Kind.AmpersandAmpersandToken:
            case Kind.AmpersandAmpersandEqualsToken:
                return Result(Joined([isLeft ? GetTypeWithFacts(held, TypeFacts.Falsy) : held, isLeft ? GetTypeOfExpression(other) : GetTypeWithFacts(GetTypeOfExpression(other), TypeFacts.Falsy)]));
            case Kind.EqualsToken:
                return !isLeft && InPlace(operand, held, GetTypeOfExpression(operand)) && Result(held);
            case Kind.PlusToken:
            case Kind.PlusEqualsToken:
                return HasOnly(held, TypeFlags.StringLike) || IsNumeric(held) || HasOnly(held, TypeFlags.Primitive) && HasOnly(GetTypeOfExpression(other), TypeFlags.StringLike);
            case Kind.LessThanToken:
            case Kind.LessThanEqualsToken:
            case Kind.GreaterThanToken:
            case Kind.GreaterThanEqualsToken:
                return HasOnly(held, TypeFlags.StringLike) || IsNumeric(held);
            case Kind.InKeyword:
            case Kind.InstanceOfKeyword:
                return false;
            default:
                return IsNumeric(held);
        }

        bool Result(Type value) => Fits(operation, value, GetTypeOfExpression(operation));
    }

    // A member that every value of the held type has.
    private bool FitsMember(Node access, string name, Type receiver, bool mayBeAbsent)
    {
        return MemberOf(receiver, name) is { } member && FitsLink(access, member, mayBeAbsent);
    }

    private Type? MemberOf(Type receiver, string name) =>
        // TypeScript reads a member that one of several object literals lacks as `undefined`.
        (receiver.Flags & TypeFlags.Never) != 0 || !EveryType(receiver, one => GetPropertyOfType(GetApparentType(one), name) is not null) ? null : GetTypeOfPropertyOfType(GetApparentType(receiver), name);

    // `v[k]` and `v?.[k]`
    private bool FitsElement(Node access, Type held, Type narrowed)
    {
        var mayBeAbsent = MaybeTypeOfKind(held, TypeFlags.Undefined | TypeFlags.Null | TypeFlags.Void);
        if (mayBeAbsent && access.QuestionDotTokenSlot is null)
            return false;
        var receiver = GetNonNullableType(held);
        return (mayBeAbsent && IsTypeIdenticalTo(receiver, narrowed) ? GetTypeOfExpression(access) : ElementOf(access, receiver)) is { } element && FitsLink(access, element, mayBeAbsent);
    }

    private Type? ElementOf(Node access, Type receiver)
    {
        var key = access.ArgumentExpression()!;
        return key.Kind is Kind.StringLiteral or Kind.NumericLiteral && MemberOf(receiver, key.Text) is { } member ? member :
            (receiver.Flags & TypeFlags.Never) == 0 && EveryType(receiver, IsArrayType) && HasOnly(GetTypeOfExpression(key), TypeFlags.NumberLike) ? GetIndexTypeOfType(receiver, NumberType) : null;
    }

    // A link of a chain gives `value`. Where a `?.` before it may have ended the chain, the links after it
    // do not run either, and the whole chain gives undefined.
    private bool FitsLink(Node link, Type value, bool mayHaveEnded)
    {
        var typed = GetTypeOfExpression(link);
        if (!mayHaveEnded)
            return Fits(link, value, typed);
        var orAbsent = GetUnionType([value, UndefinedType]);
        if (link.Parent is not { } next || !IsOptionalChain(next) || next.QuestionDotTokenSlot is not null || next.Expression() != link)
            return Fits(link, orAbsent, typed);
        if (IsTypeIdenticalTo(value, typed) || IsTypeIdenticalTo(orAbsent, typed))
            return FitsLink(next, GetTypeOfExpression(next), true);
        return !MaybeTypeOfKind(value, TypeFlags.Undefined | TypeFlags.Null | TypeFlags.Void) &&
            (next.Kind == Kind.PropertyAccessExpression ? MemberOf(value, next.Name()!.Text) : next.Kind == Kind.ElementAccessExpression ? ElementOf(next, value) : null) is { } after &&
            FitsLink(next, after, true);
    }

    // Whether the expression, or a join it is a side of, is what `...` copies into an object literal.
    private static bool IsSpreadIntoObject(Node node, out Node? literal)
    {
        while (node.Parent is { } parent && (parent.Kind == Kind.ParenthesizedExpression || parent.Kind == Kind.ConditionalExpression && parent.ConditionSlot != node ||
            parent.Kind == Kind.BinaryExpression && parent.OperatorTokenSlot!.Kind is Kind.QuestionQuestionToken or Kind.BarBarToken))
            node = parent;
        literal = node.Parent is { Kind: Kind.SpreadAssignment } spread ? spread.Parent : null;
        return literal is not null;
    }

    // What TypeScript took to copy nothing copies members that nothing has relied on: each has to fit
    // the place it goes to, or the member of that name written beside it.
    private bool FitsSpread(Node literal, Type held, Type narrowed)
    {
        var copied = GetNonNullableType(held);
        if (!IsAbsentOnly(narrowed) || IsAssignmentTarget(literal) || !EveryType(copied, static type => (type.Flags & TypeFlags.Object) != 0))
            return false;
        var place = GetContextualTypeOf(literal) is { } context && !IsTypeAny(context) ? context : GetTypeOfExpression(literal);
        return copied.Distributed().All(type => GetPropertiesOfType(type).All(member =>
            GetTypeOfPropertyOfType(place, member.Name) is not { } wanted || IsTypeAssignableTo((member.Flags & SymbolFlags.Optional) != 0 ? GetTypeWithFacts(GetTypeOfSymbol(member), TypeFacts.NEUndefined) : GetTypeOfSymbol(member), wanted)));
    }

    // Whether the place that stores the expression takes the held type. One whose type is inferred from
    // the value takes what the narrowed type did not already promise.
    private bool InPlace(Node node, Type held, Type narrowed)
    {
        if (GetContextualTypeOf(node) is { } place && !IsTypeAny(place))
        {
            if (IsTypeAssignableTo(held, place))
                return true;
            if (!IsInferredArgument(node))
                return false;
        }
        if (IsInOpenLiteral(node) || carries && IsTypeAny(GetContextualTypeOf(node)))
            return true;
        if (!takesInferredPlaces)
            return false;
        const TypeFlags absent = TypeFlags.Undefined | TypeFlags.Null;
        return IsAbsentOnly(narrowed) || HasOnly(held, TypeFlags.Primitive) &&
            (!MaybeTypeOfKind(held, TypeFlags.Undefined) || MaybeTypeOfKind(narrowed, TypeFlags.Undefined)) &&
            (!MaybeTypeOfKind(held, TypeFlags.Null) || MaybeTypeOfKind(narrowed, TypeFlags.Null)) && (held.Flags & absent) == 0;
    }

    // Whether the expression is written in a literal that goes to a place of any type: `console.log([x])`. Nothing there relies on the type.
    private bool IsInOpenLiteral(Node node)
    {
        for (var literal = node; literal.Parent is { Kind: Kind.ParenthesizedExpression or Kind.ArrayLiteralExpression or Kind.ObjectLiteralExpression or Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment } parent;)
        {
            literal = parent;
            if (literal.Kind is Kind.ArrayLiteralExpression or Kind.ObjectLiteralExpression && GetContextualTypeOf(literal) is { } place && (place.Flags & TypeFlags.AnyOrUnknown) != 0)
                return true;
        }
        return false;
    }

    // An argument that its call infers a type argument from.
    private bool IsInferredArgument(Node node)
    {
        while (node.Parent is { Kind: Kind.ParenthesizedExpression or Kind.ArrayLiteralExpression or Kind.ObjectLiteralExpression or Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment } parent)
            node = parent;
        return node.Parent is { Kind: Kind.CallExpression or Kind.NewExpression } call && call.Expression() != node &&
            call.TypeArgumentsList is null or [] && GetResolvedSignatureAt(call).Mapper is not null;
    }

    // As checkBinaryLikeExpression joins the two sides.
    private Type Joined(List<Type> types) => GetUnionTypeEx(types, UnionReduction.Subtype, null, null);

    private bool IsEmptyArray(Type type) => IsArrayType(type) && (GetTypeArguments(type)[0].Flags & TypeFlags.Never) != 0;

    private static bool IsAbsentOnly(Type type) => (type.Flags & TypeFlags.Never) != 0 || type.Distributed().All(static member => (member.Flags & (TypeFlags.Undefined | TypeFlags.Null)) != 0);

    private static bool HasOnly(Type type, TypeFlags kinds) => type.Distributed().All(member => (member.Flags & kinds) != 0);

    private static bool IsNumeric(Type type) => HasOnly(type, TypeFlags.NumberLike) || HasOnly(type, TypeFlags.BigIntLike);
}
