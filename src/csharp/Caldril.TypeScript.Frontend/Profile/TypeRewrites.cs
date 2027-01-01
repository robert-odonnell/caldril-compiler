using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Library;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

// Profile queries over checked TypeScript types. These need the type engine's
// private marker types, relation caches and error elaboration.
internal sealed partial class Checker
{
    // What an array declared by `[]` alone makes of the place where the value goes
    // (Profiling/HeldArrays.cs): TypeScript gives such a place no type. Only StorageContextOf reads it.
    internal Func<Node, Type?>? PlaceInHeldArray { get; set; }

    // The type that chooses the storage of a value: its contextual type, except inside an
    // object literal whose own context is a union with a dictionary. The checker's contextual
    // type of an entry then also has the members of the union's other arms (JsonValue's array
    // arm declares methods named keys, values and entries, and primitive arms have their
    // wrappers' members). A literal is stored as the dictionary, so its entries take their
    // storage from the object arms alone. This is a query for lowering: no checked type
    // depends on it.
    internal Type? StorageContextOf(Node expression)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (IsPatternDefault(expression) && DefaultPlace(expression) is { } taken && (expression.Parent!.Kind == Kind.BindingElement || !IsArrayType(GetNonNullableType(taken))))
            return taken;
        // The context TypeScript gives the right side of `({ l: [, y] } = o)` is the type of the pattern's
        // targets, [undefined, number]. The value is what it is: the pattern takes it apart. So is a value chosen from
        // several: in `({ k, s } = v ?? make())`, v is an object of its own type, which need not be the targets'.
        if (AssignedPattern(expression) is { } pattern && (HasArrayPattern(pattern) || pattern.Kind == Kind.ObjectLiteralExpression && IsChosen(expression)))
            return null;
        if (IsInReplacedMember(expression))
            return null;
        if (expression.Kind == Kind.ObjectLiteralExpression && SpreadStorage(expression) is { } copied)
            return copied;
        if (PlaceInHeldArray?.Invoke(expression) is { } place)
            return place;
        if (PlaceInEvolving(expression) is { } evolving)
            return evolving;   // Checker.EvolvingLets.cs
        if (PlaceInDestinationCall(expression) is { } slot)
            return ReturnedBy(expression) is null ? slot : WithoutPromiseLike(slot);
        var context = OfferedType(expression);
        // An async function's return offers T | PromiseLike<T>, and so does that of a promise's handler. A literal is no promise: it is built as the T.
        if (context is not null && FreshResult(expression, allowAbsent: true) && ReturnedBy(expression) is not null)
            return WithoutPromiseLike(context);
        if (ResolvedLiteralStorage(expression) is { } resolved)
            return resolved;
        if (context is null && DefaultPlace(expression) is { } part)
            return part;
        if (context is null || EntryHolding(expression) is not { Parent: { } literal } entry ||
            GetSymbolOfDeclaration(entry) is not { } symbol || !HasBindableName(entry) ||
            StorageContextOf(literal) is not { } target || (target.Flags & TypeFlags.Union) == 0 ||
            !target.Types().Any(t => GetDictionaryIndex(t) is not null) ||
            MapTypeEx(target, t => (t.Flags & TypeFlags.Primitive) != 0 || IsArrayType(t) || IsTupleType(t) ? null : t, true) is not { } objects)
            return context;
        return GetTypeOfPropertyOfContextualTypeEx(objects, symbol.Name, ValueSymbolLinksOf(symbol).NameType) ?? context;
    }

    // spec: TS-PATTERN-022(1)
    // `for (const { tags = [] } of rows)` and `({ tags = [] } = row)`: TypeScript gives such a default no context. The value is
    // stored where the part of the source is, or in the variable that the assignment names.
    private Type? DefaultPlace(Node expression)
    {
        var value = expression;
        while (value.Parent is { Kind: Kind.ParenthesizedExpression } outer)
            value = outer;
        return value.Parent switch
        {
            { Kind: Kind.BindingElement } part when part.Initializer() == value =>
                GetTypeForBindingElementParent(part.Parent!.Parent!, CheckMode.Normal) is { } source ? GetContextualTypeForPart(part, GetNonNullableType(source)) : null,
            { Kind: Kind.ShorthandPropertyAssignment } part when part.ObjectAssignmentInitializerSlot == value =>
                GetTypeOfExpression(part.Name()!),
            { Kind: Kind.BinaryExpression } part when IsAssignedPatternDefault(part, value) => TakenByPart(part),
            _ => null,
        };
    }

    // `for (const { size: { width = 1 } = {} } of rows)` and `({ size: { width = 1 } = {} } = row)`: what TypeScript offers
    // this default is the type of the pattern.
    private static bool IsPatternDefault(Node expression)
    {
        if (IsAssignedPatternDefault(expression.Parent, expression))
            return true;
        if (expression.Parent is not { Kind: Kind.BindingElement } part || !IsBindingPattern(part.Name()))
            return false;
        while (part.Parent?.Parent is { Kind: Kind.BindingElement } outer)
            part = outer;
        return part.Parent?.Parent is { Kind: Kind.VariableDeclaration, TypeSlot: null };
    }

    // The `{}` of `{ width: w = 1 } = {}` in an assignment pattern.
    private static bool IsAssignedPatternDefault(Node? assignment, Node value) =>
        assignment is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken } && assignment.RightSlot == value &&
        Utilities.SkipParentheses(assignment.LeftSlot!).Kind is Kind.ObjectLiteralExpression or Kind.ArrayLiteralExpression && EnclosingPattern(assignment) is { } pattern && IsAssignmentTarget(pattern);

    private static Node? EnclosingPattern(Node part) => part.Parent switch
    {
        { Kind: Kind.ArrayLiteralExpression } pattern => pattern,
        { Kind: Kind.PropertyAssignment } property when property.Initializer() == part => property.Parent,
        _ => null,
    };

    // What a part of an assignment pattern takes of the source, without the defaults on the way: getAssignedType adds
    // those, and nothing is a member of both `{ width?: number }` and `{}`.
    internal Type? TakenByPart(Node part)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return EnclosingPattern(part) is not { } pattern || SourceOfPattern(pattern) is not { } source ? null : pattern.Kind == Kind.ArrayLiteralExpression
            ? GetTypeOfDestructuredArrayElement(GetNonNullableType(source), (pattern.ElementsList ?? []).IndexOf(part))
            : GetTypeOfDestructuredProperty(GetNonNullableType(source), part.Parent!.Name()!);
    }

    // What an assignment pattern, or one inside it, takes apart. Its own type names only what it reads.
    internal Type? SourceOfPattern(Node pattern)
    {
        var whole = pattern;
        while (whole.Parent is { Kind: Kind.ParenthesizedExpression } outer)
            whole = outer;
        return whole.Parent is { Kind: Kind.BinaryExpression } assignment
            ? EnclosingPattern(assignment) is null ? GetTypeOfExpression(assignment.RightSlot!) : TakenByPart(assignment)
            : EnclosingPattern(whole) is null ? GetAssignedType(whole) : TakenByPart(whole);
    }

    private Type? OfferedType(Node expression) => IsSatisfied(expression) ? SatisfiedPlace(expression) : GetContextualTypeOf(expression);   // SatisfiedStorage.cs

    // Whether an expression is what an async function returns, or an arm of it.
    private static bool IsReturnedByAsync(Node expression) => ReturnedBy(expression) is { } function && (GetFunctionFlags(function) & FunctionFlags.Async) != 0;

    private static Node? ReturnedBy(Node expression)
    {
        for (var value = expression; value.Parent is { } parent; value = parent)
        {
            if (parent.Kind is Kind.ReturnStatement or Kind.ArrowFunction)
                return parent.Kind == Kind.ArrowFunction ? parent.Body() == value ? parent : null : GetContainingFunction(parent);
            if (!PassesContext(parent, value))
                return null;
        }
        return null;
    }

    // The value an async function returns, out of the T | PromiseLike<T> that its return offers.
    internal Type WithoutPromiseLike(Type offered) => FilterType(offered, t => !IsReferenceToType(t, getGlobalPromiseLikeType()));

    // The object literal's entry whose value an expression is, through the operators that
    // pass their context on to it.
    private static Node? EntryHolding(Node expression)
    {
        for (var value = expression; value.Parent is { } parent; value = parent)
        {
            if (parent.Kind is Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment)
                return parent.Parent?.Kind == Kind.ObjectLiteralExpression && (parent.Initializer() ?? parent.Name()) == value ? parent : null;
            if (!PassesContext(parent, value))
                return null;
        }
        return null;
    }

    // The target that an assignment pattern has for an expression of its right side; null for none.
    private static Node? AssignedPattern(Node value)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (value.Parent is not { } parent)
            return null;
        if (parent.Kind == Kind.BinaryExpression && parent.OperatorTokenSlot!.Kind == Kind.EqualsToken)
            return parent.RightSlot == value ? Utilities.SkipParentheses(parent.LeftSlot!) : null;
        if (parent.Kind == Kind.PropertyAssignment)
            return parent.Initializer() == value && AssignedPattern(parent.Parent!) is { Kind: Kind.ObjectLiteralExpression } outer &&
                outer.PropertiesList!.FirstOrDefault(property => property.Kind == Kind.PropertyAssignment && property.Name()?.Text == parent.Name()?.Text)
                    ?.Initializer() is { } target ? WithoutDefault(target) : null;
        if (parent.Kind == Kind.ArrayLiteralExpression)
            return AssignedPattern(parent) is { Kind: Kind.ArrayLiteralExpression, ElementsList: { } targets } &&
                parent.ElementsList!.ToList().IndexOf(value) is var position && position < targets.Count ? WithoutDefault(targets[position]) : null;
        return PassesContext(parent, value) ? AssignedPattern(parent) : null;

        static Node WithoutDefault(Node target) =>
            Utilities.SkipParentheses(target is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken } ? target.LeftSlot! : target);
    }

    // Whether an expression of an assignment's right side is a choice, `a ?? b` or `c ? a : b`, or in one.
    private static bool IsChosen(Node value)
    {
        for (var node = value; node.Kind != Kind.BinaryExpression || node.OperatorTokenSlot!.Kind != Kind.EqualsToken; node = node.Parent!)
            if (node.Kind == Kind.ConditionalExpression || node.Kind == Kind.BinaryExpression &&
                node.OperatorTokenSlot!.Kind is Kind.QuestionQuestionToken or Kind.BarBarToken or Kind.AmpersandAmpersandToken)
                return true;
        return false;
    }

    private static bool HasArrayPattern(Node target)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        target = Utilities.SkipParentheses(target is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken } ? target.LeftSlot! : target);
        return target.Kind == Kind.ArrayLiteralExpression || target.Kind == Kind.ObjectLiteralExpression &&
            target.PropertiesList!.Any(property => property.Kind == Kind.PropertyAssignment && property.Initializer() is { } inner && HasArrayPattern(inner));
    }

    // Whether an operator gives its context to an operand.
    private static bool PassesContext(Node parent, Node value) => parent.Kind switch
    {
        Kind.ParenthesizedExpression or Kind.NonNullExpression or Kind.SatisfiesExpression => true,
        Kind.ConditionalExpression => value != parent.ConditionSlot,
        Kind.BinaryExpression => parent.OperatorTokenSlot!.Kind switch
        {
            Kind.QuestionQuestionToken or Kind.BarBarToken => true,
            Kind.AmpersandAmpersandToken or Kind.CommaToken => value == parent.RightSlot,
            _ => false,
        },
        _ => IsConstAssertion(parent),
    };

    // spec: TS-PATTERN-010(10)
    // What `...rest` takes from a dictionary is a dictionary, and keeps the index signatures of its source.
    private bool IsDictionaryRest(Type type) => (type.ObjectFlags & ObjectFlags.ObjectRestType) != 0 &&
        GetIndexInfosOf(type).Any(static index => (index.KeyType.Flags & (TypeFlags.String | TypeFlags.TemplateLiteral | TypeFlags.StringMapping)) != 0);

    // spec: TS-RECORD-001(43)
    // The type that TypeScript gives `{ ...d }` and `{ [key]: v }` where nothing declares one.
    private bool IsLiteralDictionary(Type type) => (type.Flags & TypeFlags.Object) != 0 && (type.ObjectFlags & ObjectFlags.Anonymous) != 0 &&
        type.Symbol is { ValueDeclaration.Kind: Kind.ObjectLiteralExpression } &&
        GetIndexInfosOf(type) is [var only] && only.KeyType == StringType;

    internal bool HasDeclaredIndexSignature(Type type) => IsDictionaryRest(type) || IsLiteralDictionary(type) ||
        ((type.ObjectFlags & ObjectFlags.Reference) != 0 ? type.Target() : type)?.Symbol is { } symbol &&
        ((symbol.Flags & (SymbolFlags.Class | SymbolFlags.Interface)) == SymbolFlags.Interface ||
            symbol.Declarations is [{ Kind: Kind.TypeLiteral }]) &&
        symbol.Declarations is { Count: > 0 } declarations &&
        (GetSourceFileOfNode(declarations[0]) != Library.ProfileLibrary.Instance.File ||
            Library.RuntimeSymbols.Instance.IsJsonObject(symbol) ||
            type.Alias?.Symbol == Library.RuntimeSymbols.Instance.RegExpGroups) &&
        GetIndexInfosOf(type).Count != 0;

    private bool FreshResult(Node node, bool allowAbsent = false)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var value = SkipPassing(node);
        // An absent arm needs no task adoption. The literal in the other
        // arm must still be built directly into the declared readonly view.
        return value.Kind is Kind.ObjectLiteralExpression or Kind.ArrayLiteralExpression ||
            value.Kind == Kind.ConditionalExpression && Direct(value.WhenTrueSlot!) && Direct(value.WhenFalseSlot!);

        bool Direct(Node arm) => allowAbsent && IsNullOrUndefined(arm) || FreshResult(arm, allowAbsent);
    }
}
