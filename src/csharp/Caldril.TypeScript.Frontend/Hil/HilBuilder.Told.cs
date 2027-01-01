using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Projects;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilProject
{
    // A library's callback body is immutable. Checks required by the
    // current caller belong to this link only.
    internal HashSet<Variable> CheckedCallbacks { get; } = [];
}

// Where TypeScript takes the word of a signature, or of its own library, and nothing in the source shows it as `as` does.
internal sealed partial class HilBuilder
{
    private readonly Dictionary<Node, bool> tested = [], widened = [];
    private readonly HashSet<Node> checkedCalls = [];

    private bool UnprovedOverload(Node declared)
    {
        if (declared.Kind is not (Kind.FunctionDeclaration or Kind.MethodDeclaration or Kind.Constructor)) return false;
        if (Project?.FromContract(declared) == true)
            return (declared.Symbol()?.Declarations?.Count(d => d.Kind == declared.Kind) > 1 ||
                CompilerTags.Has(declared, CompilerTags.Overload)) && !CompilerTags.Has(declared, CompilerTags.ResultProved);
        return AstQueries.IsOverload(declared) && !Once(widened, declared, checker.GivesAsMuch);
    }

    // spec: CMP-HIL-004(4). A function type can erase the overload set
    // while retaining one of its narrower results. Preserve the check
    // on uses of that signature, including calls through a parameter.
    private void SurveyOverload(Node value, Symbol binding)
    {
        if (Project is not { IsRuntimeLibrary: false } project ||
            (binding.Flags & (SymbolFlags.Function | SymbolFlags.Method)) == 0 ||
            value.Parent?.ExpressionSlot == value && value.Parent.Kind is Kind.CallExpression or Kind.NewExpression ||
            binding.Declarations?.Any(UnprovedOverload) != true ||
            checker.GetContextualTypeOf(value) is not { } context) return;
        var source = TypeAt(value);
        if (source == context) return;
        var offers = checker.GetSignaturesOfType(source, SignatureKind.Call);
        var destination = checker.GetNonNullableType(context);
        foreach (var expected in checker.GetSignaturesOfType(destination, SignatureKind.Call))
        {
            if (expected.Declaration is not { } signature || offers.Any(o => o.Declaration == signature) ||
                (checker.GetReturnTypeOfSignature(expected).Flags & (TypeFlags.AnyOrUnknown | TypeFlags.Void)) != 0 ||
                !offers.Any(o => o.Declaration is { } d && UnprovedOverload(d) &&
                    checker.IsSignatureAssignableTo(o, expected, ignoreReturnTypes: false))) continue;
            // Retaining the complete overload set does not select a narrower
            // result. Check a call through its signatures when made, just as
            // for a call through the original function.
            if (project.Level4 && !checker.IsTypeIdenticalTo(source, destination))
            {
                project.ImplicitViews.Add(new(OpKind.View) { At = At(value), Relies = Relies.OverloadHolds });
                return;
            }
            checkedCalls.Add(signature);
            var outer = SkipOuter(value);
            if (outer.Parent is { Kind: Kind.CallExpression, ArgumentsList: { } arguments } call &&
                checker.GetResolvedSignatureAt(call)?.Declaration is { } declared && project.FromContract(declared) &&
                (ImportedMember(declared) ?? (declared.Symbol() is { } symbol &&
                    project.Definition(symbol) is Operand.Code code ? code.Function : null)) is { } linked)
                for (var i = 0; i < Math.Min(arguments.Count, linked.Parameters.Count); i++)
                    if (arguments[i] == outer) project.CheckedCallbacks.Add(linked.Parameters[i]);
        }
    }

    // spec: CMP-HIL-004(4). A signature can be shared by unrelated
    // functions. Follow fixed bindings when they identify a specific
    // implementation. A parameter or a mutable binding still needs the
    // check for every possible source.
    private bool HasProvedResult(Node expression)
    {
        var value = SkipParentheses(expression);
        while (value.Kind == Kind.Identifier && Named(value) is { } symbol && !changed.Contains(symbol))
        {
            if ((symbol.Flags & SymbolFlags.Function) != 0)
                return symbol.Declarations?.Any(UnprovedOverload) == false;
            if (!checker.IsFixedReceiver(symbol) ||
                symbol.ValueDeclaration is not { Kind: Kind.VariableDeclaration, InitializerSlot: { } initial } ||
                initial.Pos >= value.Pos) break;
            value = SkipParentheses(initial);
        }
        return false;
    }

    // What a call gives because its function says so: `x is T`, or an overload whose body gives something wider.
    // spec: CMP-HIL-004(4)
    private Relies ByItsWord(Node call, Target target, ref TypeRef returned)
    {
        if (checker.GetResolvedSignature(call, CheckMode.Normal) is not { Declaration: { } declared } signature) return Relies.None;
        if (checkedCalls.Contains(declared) && !HasProvedResult(call.ExpressionSlot!)) return Relies.OverloadHolds;
        // A synthesized signature (for example a decorator context)
        // has no source declaration whose contract the call could trust.
        if (FindAncestor(declared, static n => n is SourceFile) is not SourceFile file) return Relies.None;
        if (own.Contains(file))
        {
            var relies = checker.GetTypePredicateOfSignature(signature) is { Type: not null } &&
                !Once(tested, declared, checker.ShowsPredicate) ? Relies.PredicateHolds : Relies.None;
            return UnprovedOverload(declared)
                ? relies | Relies.OverloadHolds : relies;
        }
        if (Project?.IsLinked(file) != true) return Relies.None;

        // spec: CMP-HIL-004(4). Follow the resolved signature, including renames
        // and single overloads whose implementation is absent from the declarations.
        var outer = SkipOuter(call);
        var dropped = outer.Parent is { Kind: Kind.ExpressionStatement or Kind.VoidExpression } ||
            outer.Parent is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.CommaToken } comma && comma.LeftSlot == outer;
        var result = Relies.None;
        if (checker.GetTypePredicateOfSignature(signature) is { Type: not null } predicate &&
            !CompilerTags.Has(declared, CompilerTags.PredicateProved) &&
            (predicate.Kind is TypePredicateKind.AssertsThis or TypePredicateKind.AssertsIdentifier ||
                !dropped && !(outer.Parent is { Kind: Kind.CallExpression } consumer &&
                    checker.GetResolvedSignature(consumer, CheckMode.Normal) is { } callee &&
                    checker.GetTypePredicateOfSignature(callee) == null)))
            result |= Relies.PredicateHolds;
        if (UnprovedOverload(declared))
        {
            // spec: CMP-HIL-004(4). An observation of the whole value has no
            // use for a narrower overload. Carry the implementation's actual
            // result through storage as well as through the check.
            if (target is Target.One implementation && (dropped || ConsumesWholeResult(outer)))
                returned = implementation.Function.Result;
            else result |= Relies.OverloadHolds;
        }
        return result;
    }

    // An outer 'any' context can propagate through an operation such
    // as await. Only the immediate destination can take the raw result.
    private bool ConsumesWholeResult(Node outer)
    {
        if (outer.Parent?.Kind == Kind.TypeOfExpression) return true;
        var direct = outer.Parent switch
        {
            { Kind: Kind.VariableDeclaration or Kind.PropertyAssignment, InitializerSlot: { } value } => value == outer,
            { Kind: Kind.ReturnStatement or Kind.ArrowFunction } => true,
            { Kind: Kind.CallExpression or Kind.NewExpression, ArgumentsList: { } arguments } => arguments.Contains(outer),
            _ => false,
        };
        return direct && checker.GetContextualTypeOf(outer) is { Flags: var flags } && (flags & TypeFlags.AnyOrUnknown) != 0;
    }

    private static bool Once(Dictionary<Node, bool> asked, Node declared, Func<Node, bool> shows) => asked.TryGetValue(declared, out var known) ? known : asked[declared] = shows(declared);

    // Any number is taken for an enum of numbers, whether or not one of them has it.
    private bool IsAnyNumber(Type source, Type place) => IsNumbers(place, TypeFlags.EnumLike) && ArmsOf(source).Exists(static arm => (arm.Flags & TypeFlags.NumberLike) != 0 && (arm.Flags & (TypeFlags.EnumLike | TypeFlags.NumberLiteral)) == 0);

    private bool IsNumbers(Type type, TypeFlags of) => ArmsOf(type) is var arms && arms.Exists(arm => (arm.Flags & of) != 0) && arms.TrueForAll(arm => (arm.Flags & TypeFlags.NumberLike) == 0 || (arm.Flags & of) != 0);

    // The library gives the groups of a match as texts, and one that took no part is undefined.
    private static bool IsMatch(Type type) => type.Symbol is { Name: "RegExpMatchArray" or "RegExpExecArray" };

    // A tuple's length is in its type, and these change it all the same.
    private Relies KeepsLength(Target target, Node callee) => target is Target.Library { Name: "Array.push" or "Array.pop" or "Array.shift" or "Array.unshift" or "Array.splice" } called && IsFixed(checker.GetNonNullableType(TypeAt(callee.ExpressionSlot!)), called.Name == "Array.push") ? Relies.SameLength : Relies.None;

    private static bool IsFixed(Type list, bool atEnd) => Checker.IsTupleType(list) && list.Target() is TupleType tuple && !(atEnd && tuple.CombinedFlags.HasFlag(ElementFlags.Rest) && tuple.ElementInfos is [.., var last] && last.Flags.HasFlag(ElementFlags.Rest)) && tuple.ElementInfos.Count > 0;

    // An item that is written beyond the end leaves those between out, and so does a length that is made larger.
    private Relies LeavesNoneOut(Node access, Type list) => !T(list).Only(Kinds.Array) || checker.IsArrayOrTupleType(list) is false || Checker.IsTupleType(list) || !T(TypeAt(access.ArgumentExpression()!)).Only(Kinds.Number) ||
        Is(access.ArgumentExpression()!, SourceText(SkipParentheses(access.ExpressionSlot!)) + ".length") || IsInside(access, SkipParentheses(access.ExpressionSlot!), SkipParentheses(access.ArgumentExpression()!)) is not null ? Relies.None : Relies.NoHoles;

    private Relies KeepsItems(Node access, Type list, Node? length)
    {
        if (!T(list).Only(Kinds.Array) || !checker.IsArrayOrTupleType(list)) return Relies.None;
        if (Checker.IsTupleType(list)) return Relies.SameLength;
        var own = SourceText(SkipParentheses(access));
        return length is null || SkipParentheses(length) is not ({ Kind: Kind.NumericLiteral, Text: "0" } or { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.MinusToken }) || SkipParentheses(length) is { Kind: Kind.BinaryExpression } less && !Is(less.LeftSlot!, own) ? Relies.NoHoles : Relies.None;
    }

    // spec: CMP-HIL-009. A direct join of the unaliased string array
    // observes only separators. No other operation can inspect a slot.
    private bool JoinsEmptyStrings(Node made) => made.Kind == Kind.NewExpression &&
        SkipOuter(made).Parent is { Kind: Kind.PropertyAccessExpression, NameSlot.Text: "join",
            Parent: { Kind: Kind.CallExpression } call } access && call.ExpressionSlot == access &&
        SymbolOf(access) is { Parent.Name: "Array" } join && IsLibrary(join) &&
        checker.GetTypeArguments(TypeAt(made)) is [{ Flags: TypeFlags.String }];

    // Only an immediate full fill initializes every slot.
    private Relies HasItems(Node made) => made.ArgumentsList is [var count] && T(TypeAt(count)).Kinds.HasFlag(Kinds.Number) &&
        T(TypeAt(made)).Only(Kinds.Array) && !JoinsEmptyStrings(made) && SkipOuter(made).Parent is not
            { Kind: Kind.PropertyAccessExpression, NameSlot.Text: "fill", Parent: { Kind: Kind.CallExpression, ArgumentsList: [{ Kind: not Kind.SpreadElement }] } } &&
        SkipParentheses(made.ExpressionSlot!) is { Kind: Kind.Identifier, Text: "Array" } name && Named(name) is { } symbol && IsLibrary(symbol) ? Relies.NoHoles : Relies.None;

    // `JSON.stringify(undefined)` is undefined, and the library says that it is a text.
    private Relies ByTheLibrary(Target target, Node call) => (target, call.ArgumentsList) switch
    {
        (Target.Library { Name: "JSON.stringify" }, [var given, ..]) => T(TypeAt(given)).May(Kinds.Undefined | Kinds.Function | Kinds.Symbol) ? Relies.LibraryHolds : Relies.None,
        // A group that took no part is undefined between the pieces, and in what the function is given.
        (Target.Library { Name: "String.split" }, [var by, ..]) => MaySkipAGroup(by) ? Relies.LibraryHolds : Relies.None,
        (Target.Library { Name: "String.replace" or "String.replaceAll" }, [var by, { } with]) => MaySkipAGroup(by) && SkipParentheses(with) is { Kind: Kind.ArrowFunction or Kind.FunctionExpression } made && made.Parameters().Skip(1).Any(one => one.TypeSlot is not null && SaysItIsThere(TypeAt(one)) && T(TypeAt(one)).Only(Kinds.String)) ? Relies.LibraryHolds : Relies.None,
        _ => Relies.None,
    };

    private static bool MaySkipAGroup(Node by) => SkipParentheses(by) is { Kind: Kind.RegularExpressionLiteral } written && SourceText(written) is var text &&
        Enumerable.Range(0, text.Length).Any(at => text[at] == '(' && (at == 0 || text[at - 1] != '\\') && (at + 1 == text.Length || text[at + 1] != '?' || at + 3 < text.Length && text[at + 2] == '<' && text[at + 3] is not ('=' or '!'))) &&
        (text.Contains('|', StringComparison.Ordinal) || text.Contains(")?", StringComparison.Ordinal) || text.Contains(")*", StringComparison.Ordinal) || text.Contains("){0", StringComparison.Ordinal));

    // The values of an object are of the types that its type shows, where it has no other.
    private Relies ShowsItsEntries(Target target, Node call) => target is Target.Library { Name: "Object.values" or "Object.entries" } && call.ArgumentsList is [var given, ..] && !T(TypeAt(call)).IsOpen && !shapes.ShowsAll(TypeAt(given)) ? Relies.AllShown : Relies.None;

    // A tuple that is written through the type of an array.
    // spec: CMP-HIL-006(12). A writable rest can also change a fixed tuple's length.
    private bool IsLoosened(Type source, Type place, Node node)
    {
        var held = ArmsOf(source);
        if (!held.Exists(Checker.IsTupleType)) return false;
        var arms = ArmsOf(place);
        if (!arms.Exists(Checker.IsTupleType))
            return arms.Exists(static arm => arm.Symbol is { Name: "Array" }) && !IsOnlyRead(node);
        return held.Exists(t => Checker.IsTupleType(t) && t.Target() is TupleType tuple &&
            (tuple.CombinedFlags & ElementFlags.Variable) == 0 && !arms.Contains(t) &&
            arms.Exists(a => Checker.IsTupleType(a) && a.Target() is TupleType { Readonly: false } rest &&
                (rest.CombinedFlags & ElementFlags.Rest) != 0 && checker.IsTypeAssignableTo(t, a))) && !IsOnlyRead(node);
    }

}
