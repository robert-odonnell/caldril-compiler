using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Library;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using CheckerType = Caldril.TypeScript.Frontend.Checking.Type;

namespace UpgradeCheck;

internal enum FindingKind { Test, Comparison, Default, Text, TypeOf, Key, SetOrder, JsonOrder, NegativeZero }

// Reached: a given project uses the code with the absent value that changes the answer, or the code is not
// generic. Otherwise it is generic code that could be used so.
internal sealed record Finding(FindingKind Kind, Node At, string Reason, string Correction, bool Reached)
{
    internal string Path => GetSourceFileOfNode(At).FileName;
    internal List<Node> Also { get; } = [];
}

// The install line had one absent value at run time. Its compiler refused the operations whose types showed
// that the answer depends on which of the two it is, and let through what its types did not show
// (ProfileCheck.AbsenceGate.cs there): type parameters, two values that may both be either, the text of such a
// value, and the text of `typeof`. These are the operations found here, with what main's types say of them.
internal sealed class Findings(CheckedInputs program)
{
    private readonly Checker checker = program.Checker;
    private readonly TypeParameters parameters = new(program.Checker, program.Files);
    private readonly List<Finding> found = [];
    private readonly Dictionary<(Symbol, Node), Finding> keyed = [];

    // Places whose type is missing, because the program has an error there.
    internal int Untyped { get; private set; }

    internal IReadOnlyList<Finding> Collect()
    {
        foreach (var file in program.Files)
        {
            var pending = new Stack<Node>([file]);
            while (pending.TryPop(out var node))
            {
                Look(node);
                for (var i = node.Children.Count - 1; i >= 0; i--)
                    pending.Push(node.Children[i]);
            }
        }
        return found;
    }

    private void Look(Node node)
    {
        switch (node.Kind)
        {
            case Kind.BinaryExpression when IsEquality(node):
                Compare(node, node.LeftSlot!, node.RightSlot!);
                break;
            case Kind.CaseClause when node.Expression() is { } tested && node.Parent?.Parent is { Kind: Kind.SwitchStatement } statement:
                Compare(tested, statement.Expression()!, tested);
                break;
            case Kind.TypeOfExpression:
                TypeOf(node);
                break;
            case Kind.TemplateSpan when node.Expression() is { } substitution && node.Parent?.Parent?.Kind != Kind.TaggedTemplateExpression:
                Text(substitution);
                break;
            case Kind.BinaryExpression when node.OperatorTokenSlot!.Kind is Kind.PlusToken or Kind.PlusEqualsToken:
                if (IsText(node.LeftSlot!))
                    Text(node.RightSlot!);
                else if (IsText(node.RightSlot!))
                    Text(node.LeftSlot!);
                break;
            case Kind.Identifier when node.Text == "String" && IsLibrary(node) && node.Parent is { } user && user.Expression() != node && IsExpressionNode(node) &&
                checker.GetContextualTypeOf(node) is { } context && checker.GetSignaturesOfType(checker.GetNonNullableType(context), SignatureKind.Call) is [{ Parameters: [var first, ..] }, ..]:
                TextOf(node, checker.GetTypeOfSymbol(first), "what 'String' is called with");
                break;
            case Kind.CallExpression or Kind.NewExpression:
                Call(node);
                break;
            case Kind.Parameter or Kind.BindingElement when node.Initializer() is { } fallback:
                Default(node, node.Kind == Kind.Parameter ? checker.GetTypeAtLocation(node) : Slot(node), fallback);
                break;
            case Kind.ShorthandPropertyAssignment when node.ObjectAssignmentInitializerSlot is { } fallback:
                Default(node, Slot(node), fallback);
                break;
            case Kind.BinaryExpression when node.OperatorTokenSlot!.Kind == Kind.EqualsToken && IsPatternElement(node):
                Default(node, Slot(node), node.RightSlot!);
                break;
        }
    }

    // ---- one operation of each kind ------------------------------------------------------------

    private void Compare(Node at, Node left, Node right)
    {
        (left, right) = (SkipParentheses(left), SkipParentheses(right));
        var literal = AbsentLiteral(right) ?? AbsentLiteral(left);
        var value = AbsentLiteral(right) is not null ? left : right;
        if (literal is null || AbsentLiteral(value) is not null)
        {
            if (TypeAt(left) is not { } a || TypeAt(right) is not { } b)
                return;
            Report(FindingKind.Comparison, at, [a, b], held => Clash(parameters.In(a, held), parameters.In(b, held)), Absent.None,
                $"'{Source(left)}' and '{Source(right)}' may be null and undefined, which were equal and are not now",
                $"If the two should be equal: {Source(left)} === {Source(right)} || ({Source(left)} == null && {Source(right)} == null)");
            return;
        }
        if (value.Kind == Kind.TypeOfExpression || TypeAt(value) is not { } type || AsksForBoth(at, value, literal.Value))
            return;
        // `xs[i] === undefined` on an array whose elements may be null asked for the position there too.
        if (literal == Absent.Undefined && value.Kind == Kind.ElementAccessExpression && IsNullAlone(type))
            return;
        var other = Absent.Both & ~literal.Value;
        Report(FindingKind.Test, at, [type], held => parameters.In(type, held).HasFlag(other), other,
            $"'{Source(value)}' may be {Name(other)}, and this test for {Name(literal.Value)} was true for it",
            at.Kind == Kind.BinaryExpression
                ? $"If {Name(other)} should count too: {Source(value)} {(IsNegated(at) ? "!=" : "==")} null, or ?? for a default. For a Map entry, ask has()"
                : $"If {Name(other)} should count too, add 'case {Name(other)}:'");
    }

    private void TypeOf(Node typeOf)
    {
        var value = typeOf.Expression()!;
        if (TypeAt(value) is not { } type || IsNullAlone(type))
            return;
        var outer = Outside(typeOf);
        if (outer.Parent is { Kind: Kind.BinaryExpression } comparison && IsEquality(comparison) &&
            SkipParentheses(comparison.LeftSlot == outer ? comparison.RightSlot! : comparison.LeftSlot!) is var kind && IsStringLiteralLike(kind))
        {
            if (kind.Text is not ("undefined" or "object") || kind.Text == "undefined" && AsksForBoth(comparison, value, Absent.Undefined) || kind.Text == "object" && ExcludesNull(comparison, value))
                return;
            Report(FindingKind.TypeOf, comparison, [type], held => parameters.In(type, held).HasFlag(Absent.Null), Absent.Null,
                $"'{Source(value)}' may be null, whose typeof was \"undefined\" and is \"object\" now",
                kind.Text == "undefined" ? $"If null should count too: {Source(value)} {(IsNegated(comparison) ? "!=" : "==")} null" : $"Test {Source(value)} != null as well");
        }
        else if (!AsksForOtherKinds(outer))
        {
            Report(FindingKind.TypeOf, typeOf, [type], held => parameters.In(type, held).HasFlag(Absent.Null), Absent.Null,
                $"'{Source(value)}' may be null, whose typeof was \"undefined\" and is \"object\" now",
                $"To name null yourself: {Source(value)} === null ? \"null\" : typeof {Source(value)}");
        }
    }

    private void Default(Node at, CheckerType? slot, Node fallback)
    {
        if (slot is null || AbsentLiteral(fallback) is not null || (checker.GetTypeAtLocation(fallback).Flags & TypeFlags.Null) != 0)
            return;
        Report(FindingKind.Default, at, [slot], held => parameters.In(slot, held).HasFlag(Absent.Null), Absent.Null,
            "the value may be null, which took this default and is kept now",
            $"If null should take it too, use ?? {Source(fallback)} where the value is read");
    }

    private void Text(Node value)
    {
        if (value.Kind == Kind.SpreadElement)
        {
            if (checker.GetIndexTypeOfType(checker.GetTypeAtLocation(value.Expression()!), checker.NumberType) is { } element)
                TextOf(value, element, "an element");
        }
        else if (TypeAt(value) is { } type)
            TextOf(value, type, $"'{Source(value)}'");
    }

    private void TextOf(Node at, CheckerType type, string value)
    {
        if (IsNumber(type))
            Zero(at);
        // With null as its only absent value, the install line wrote "null" too.
        if (!IsNullAlone(type))
            Report(FindingKind.Text, at, [type], held => parameters.In(type, held).HasFlag(Absent.Null), Absent.Null,
                $"{value} may be null, whose text was \"undefined\" and is \"null\" now",
                "Choose the text yourself: ?? \"…\"");
    }

    private void Call(Node call)
    {
        var arguments = call.ArgumentsList ?? [];
        var callee = SkipParentheses(call.Expression()!);
        if (call.Kind == Kind.NewExpression)
        {
            var built = checker.GetTypeAtLocation(call);
            if (arguments.Count != 0 && KeyOf(built) is { } key)
                Key(call, call, key, key);
            return;
        }
        if (callee is { Kind: Kind.Identifier, Text: "String" } && IsLibrary(callee))
        {
            if (arguments is [var converted])
                Text(converted);
            return;
        }
        if (callee.Kind != Kind.PropertyAccessExpression)
            return;
        var holder = SkipParentheses(callee.Expression()!);
        var name = callee.Name()!.Text;
        if (holder is { Kind: Kind.Identifier, Text: "console" } && IsLibrary(holder))
        {
            foreach (var argument in arguments)
                Text(argument);
            return;
        }
        if (name == "stringify" && holder is { Kind: Kind.Identifier, Text: "JSON" } && IsLibrary(holder))
        {
            if (arguments is [var written, ..] && Dictionary(written) is { } dictionary)
                found.Add(new(FindingKind.JsonOrder, call, $"keys that are whole numbers came first, in ascending order, and stay where they were added now: '{Source(dictionary)}' can have any key",
                    "Nothing to change, unless the text is stored, hashed or compared", Reached: true));
            return;
        }
        if (name == "groupBy" && holder is { Kind: Kind.Identifier, Text: "Map" } && KeyOf(checker.GetTypeAtLocation(call)) is { } group)
        {
            Key(call, holder, group, group);
            return;
        }
        var receiver = checker.GetNonNullableType(checker.GetBaseConstraintOrType(checker.GetTypeAtLocation(holder)));
        if (name is "toString" or "toFixed" or "toPrecision" or "toExponential" && IsNumber(receiver))
            Zero(holder);
        if (arguments is not [var first, ..])
        {
            if (name == "join" && checker.IsArrayOrTupleType(receiver) && checker.GetIndexTypeOfType(receiver, checker.NumberType) is { } joined && IsNumber(joined))
                Zero(call);
            return;
        }
        if (checker.IsArrayOrTupleType(receiver) && checker.GetIndexTypeOfType(receiver, checker.NumberType) is { } element)
        {
            if (name is "includes" or "indexOf" or "lastIndexOf" && TypeAt(first) is { } sought)
                Key(call, holder, element, sought);
            else if (name == "join" && IsNumber(element))
                Zero(call);
        }
        else if (KeyOf(receiver) is { } key)
        {
            if (name is "get" or "has" or "set" or "add" or "delete" && TypeAt(first) is { } given)
                Key(call, holder, key, given);
            else if (name is "union" or "intersection" or "difference" or "symmetricDifference" or "isSubsetOf" or "isSupersetOf" or "isDisjointFrom" &&
                KeyOf(checker.GetTypeAtLocation(first)) is { } other)
            {
                Key(call, holder, key, other);
                if (name == "intersection")
                    found.Add(new(FindingKind.SetOrder, call, "the elements came in the order of the set before the dot, and come in the order of the smaller set now",
                        "Sort the result where its order matters", Reached: true));
            }
        }
    }

    // A key or element that is null, among ones that may be undefined. One finding for each collection in a
    // function, with its other uses.
    private void Key(Node call, Node collection, CheckerType stored, CheckerType given)
    {
        var before = found.Count;
        Report(FindingKind.Key, call, [stored, given], held => Clash(parameters.In(stored, held), parameters.In(given, held)), Absent.None,
            "null and undefined were one key or element here, and are two now", "If they should be one, choose it before the call: ?? null");
        if (found.Count == before || checker.GetSymbolAtLocationOf(collection.Kind == Kind.PropertyAccessExpression ? collection.Name()! : collection) is not { } symbol)
            return;
        var scope = FindAncestor(call, static node => node.Kind is Kind.SourceFile or Kind.ClassDeclaration or Kind.ClassExpression ||
            IsFunctionLike(node) && FindAncestor(node.Parent, static outer => outer.Kind is Kind.ClassDeclaration or Kind.ClassExpression) is null)!;
        if (!keyed.TryAdd((symbol, scope), found[^1]))
        {
            keyed[(symbol, scope)].Also.Add(call);
            found.RemoveAt(found.Count - 1);
        }
    }

    // The first part of what is written whose type has a dictionary somewhere in it. The keys of any other object are
    // its declared members, which are not numbers, except where a literal has one.
    private Node? Dictionary(Node written)
    {
        written = SkipParentheses(written);
        if (written.Kind == Kind.ObjectLiteralExpression)
        {
            foreach (var member in written.PropertiesList ?? [])
            {
                if (member.Name() is { Kind: Kind.NumericLiteral or Kind.StringLiteral } name && uint.TryParse(name.Text, out _))
                    return written;
                var value = member.Kind == Kind.PropertyAssignment ? member.Initializer() : member.Kind == Kind.SpreadAssignment ? member.Expression() : member.Name();
                if (value is not null && Dictionary(value) is { } inner)
                    return inner;
            }
            return null;
        }
        return TypeAt(written) is { } type && HasDictionary(type, []) ? written : null;
    }

    private bool HasDictionary(CheckerType type, HashSet<CheckerType> seen)
    {
        type = checker.GetBaseConstraintOrType(type);
        if (!seen.Add(type))
            return false;
        if ((type.Flags & TypeFlags.AnyOrUnknown) != 0)
            return true;
        if ((type.Flags & TypeFlags.UnionOrIntersection) != 0)
            return type.Types().Any(member => HasDictionary(member, seen));
        if ((type.Flags & TypeFlags.Object) == 0)
            return false;
        if (checker.IsArrayOrTupleType(type))
            return checker.GetTypeArguments(type).Any(element => HasDictionary(element, seen));
        return checker.GetIndexInfosOfType(type).Count != 0 ||
            checker.GetPropertiesOfType(type).Any(member => HasDictionary(checker.GetTypeOfSymbol(member), seen));
    }

    // -0 as text. No type says which numbers can be -0, so these are only counted unless they are asked for.
    private void Zero(Node value) => found.Add(new(FindingKind.NegativeZero, value, "a negative zero was \"-0\" and is \"0\" now",
        "Nothing to change, unless the text \"-0\" was wanted", Reached: false));

    // ---- whether the types let it happen ---------------------------------------------------------

    private void Report(FindingKind kind, Node at, CheckerType[] types, Func<Dictionary<Symbol, Absent>, bool> changes, Absent because, string reason, string correction)
    {
        if (parameters.Environments(types, unused: false).Any(changes))
        {
            var cause = parameters.Reason(types, because, node => CheckedInputs.Place(program.Spans, node));
            found.Add(new(kind, at, cause is null ? reason : $"{reason}: {cause}", correction, Reached: true));
        }
        else if (parameters.Environments(types, unused: true).Any(changes))
            found.Add(new(kind, at, reason, correction, Reached: false));
    }

    private static bool Clash(Absent a, Absent b) => a.HasFlag(Absent.Null) && b.HasFlag(Absent.Undefined) || a.HasFlag(Absent.Undefined) && b.HasFlag(Absent.Null);

    private CheckerType? TypeAt(Node node)
    {
        var type = checker.GetTypeAtLocation(node);
        if (!checker.IsErrorType(type))
            return type;
        Untyped++;
        return null;
    }

    // Whether the type has null and says that it cannot have undefined.
    private bool IsNullAlone(CheckerType type) => parameters.In(type, []) == Absent.Null &&
        !(type.Flags.HasFlag(TypeFlags.Union) ? type.Types() : [type]).Any(static member => (member.Flags & TypeFlags.Instantiable) != 0);

    private bool IsNumber(CheckerType type) => (checker.GetNonNullableType(checker.GetBaseConstraintOrType(type)) is var present && (present.Flags & TypeFlags.Union) != 0
        ? present.Types() : [present]).Any(static member => (member.Flags & TypeFlags.Number) != 0);

    private bool IsText(Node expression) => (checker.GetBaseConstraintOrType(checker.GetTypeAtLocation(expression)).Flags & TypeFlags.StringLike) != 0 ||
        checker.GetTypeAtLocation(expression) is var type && (type.Flags & TypeFlags.Union) != 0 && type.Types().All(static member => (member.Flags & TypeFlags.StringLike) != 0);

    private bool IsLibrary(Node name) => checker.GetSymbolAtLocationOf(name) is { } symbol && RuntimeSymbols.Instance.IsLibraryGlobal(symbol);

    private CheckerType? KeyOf(CheckerType collection) => (collection.ObjectFlags & ObjectFlags.Reference) != 0 &&
        collection.Target()?.Symbol is { } symbol && CollectionSymbols.Instance.RuntimeClass(symbol) is not null && checker.GetTypeArguments(collection) is [var key, ..] ? key : null;

    // ---- the slot that a pattern's default stands for ----------------------------------------------

    private static bool IsPatternElement(Node assignment)
    {
        var element = assignment.Parent?.Kind == Kind.PropertyAssignment && assignment.Parent.Initializer() == assignment ? assignment.Parent : assignment;
        return element.Parent is { Kind: Kind.ObjectLiteralExpression or Kind.ArrayLiteralExpression } pattern && IsAssignmentTarget(pattern);
    }

    private CheckerType? Slot(Node node)
    {
        var element = node.Kind == Kind.BinaryExpression && node.Parent!.Kind == Kind.PropertyAssignment ? node.Parent : node;
        var pattern = element.Parent!;
        if (Input(pattern) is not { } input)
            return null;
        input = checker.GetNonNullableType(checker.GetBaseConstraintOrType(input));
        if (pattern.Kind is Kind.ObjectBindingPattern or Kind.ObjectLiteralExpression)
        {
            var name = (element.Kind == Kind.BindingElement ? element.PropertyName() ?? element.Name() : element.Name())!;
            return checker.GetTypeOfPropertyOfType(input, name.Text) ?? checker.GetDictionaryIndex(input)?.ValueType;
        }
        var index = (pattern.ElementsList ?? []).TakeWhile(item => item != element).Count();
        return Checker.IsTupleType(input) && index < checker.GetTypeArguments(input).Count ? checker.GetTypeArguments(input)[index]
            : checker.GetIndexTypeOfType(input, checker.NumberType);
    }

    // What a pattern takes apart.
    private CheckerType? Input(Node pattern)
    {
        var owner = pattern.Parent!;
        switch (owner.Kind)
        {
            case Kind.VariableDeclaration:
                return owner.Type() is { } declared ? checker.GetTypeFromTypeNode(declared)
                    : owner.Initializer() is { } value ? checker.GetTypeAtLocation(value) : checker.GetTypeAtLocation(owner);
            case Kind.Parameter:
                return checker.GetTypeAtLocation(owner);
            case Kind.BindingElement:
                return Slot(owner);
            case Kind.BinaryExpression when owner.LeftSlot == pattern && !IsPatternElement(owner):
                return checker.GetTypeAtLocation(owner.RightSlot!);
            case Kind.BinaryExpression when owner.LeftSlot == pattern:
                return Slot(owner);
            case Kind.PropertyAssignment:
                return Input(owner.Parent!) is { } outer ? checker.GetTypeOfPropertyOfType(checker.GetNonNullableType(outer), owner.Name()!.Text) : null;
            case Kind.ArrayLiteralExpression:
                return Input(owner) is { } list ? checker.GetIndexTypeOfType(checker.GetNonNullableType(list), checker.NumberType) : null;
            case Kind.ParenthesizedExpression:
                return Input(owner);
            case Kind.ForOfStatement:
                return checker.GetIndexTypeOfType(checker.GetTypeAtLocation(owner.Expression()!), checker.NumberType);
            default:
                return null;
        }
    }

    // ---- forms that ask for both, or whose answer null does not change (as the install line knew them) ----

    // `x === null || x === undefined` in either order, and its negation.
    private bool AsksForBoth(Node comparison, Node value, Absent asked)
    {
        if (comparison.Kind != Kind.BinaryExpression)
            return comparison.Parent?.Parent is { Kind: Kind.CaseBlock } block && CaseOfBoth(block, comparison.Parent, asked);
        var join = IsNegated(comparison) ? Kind.AmpersandAmpersandToken : Kind.BarBarToken;
        var top = Outside(comparison);
        while (top.Parent is { Kind: Kind.BinaryExpression } parent && parent.OperatorTokenSlot!.Kind == join)
            top = Outside(parent);
        var operands = new List<Node>();
        Flatten(top);
        var index = operands.IndexOf(comparison);
        return index > 0 && AsksOther(operands[index - 1]) || index >= 0 && index + 1 < operands.Count && AsksOther(operands[index + 1]);

        void Flatten(Node operand)
        {
            operand = SkipParentheses(operand);
            if (operand.Kind == Kind.BinaryExpression && operand.OperatorTokenSlot!.Kind == join)
            {
                Flatten(operand.LeftSlot!);
                Flatten(operand.RightSlot!);
            }
            else
                operands.Add(operand);
        }

        bool AsksOther(Node operand)
        {
            if (!IsEquality(operand) || IsNegated(operand) != IsNegated(comparison))
                return false;
            var (left, right) = (SkipParentheses(operand.LeftSlot!), SkipParentheses(operand.RightSlot!));
            if (left.Kind == Kind.TypeOfExpression)
                return IsStringLiteralLike(right) && right.Text == "undefined" && asked == Absent.Null && Source(left.Expression()!) == Source(value);
            return (AbsentLiteral(right) ?? AbsentLiteral(left)) is { } other && other != asked && Source(AbsentLiteral(right) is not null ? left : right) == Source(value);
        }
    }

    // `case null: case undefined:` with one body.
    private static bool CaseOfBoth(Node block, Node clause, Absent asked)
    {
        var clauses = block.ClausesList ?? [];
        var index = clauses.IndexOf(clause);
        return IsOther(index - 1, index - 1) || IsOther(index + 1, index);

        bool IsOther(int at, int empty) => at >= 0 && at < clauses.Count && clauses[empty].StatementsList is null or { Count: 0 } &&
            clauses[at].Expression() is { } test && AbsentLiteral(test) is { } other && other != asked;
    }

    // `typeof x === "object" && x !== null`, and its negation with ||.
    private bool ExcludesNull(Node comparison, Node value)
    {
        var join = IsNegated(comparison) ? Kind.BarBarToken : Kind.AmpersandAmpersandToken;
        var top = Outside(comparison);
        while (top.Parent is { Kind: Kind.BinaryExpression } parent && parent.OperatorTokenSlot!.Kind == join)
            top = Outside(parent);
        return Any(top);

        bool Any(Node operand)
        {
            operand = SkipParentheses(operand);
            if (operand.Kind == Kind.BinaryExpression && operand.OperatorTokenSlot!.Kind == join)
                return Any(operand.LeftSlot!) || Any(operand.RightSlot!);
            if (operand == value || Source(operand) == Source(value))
                return !IsNegated(comparison);   // `x && typeof x === "object"`
            return operand.Kind == Kind.BinaryExpression && operand.OperatorTokenSlot!.Kind is var op &&
                (IsNegated(comparison) ? op is Kind.EqualsEqualsEqualsToken or Kind.EqualsEqualsToken : op is Kind.ExclamationEqualsEqualsToken or Kind.ExclamationEqualsToken) &&
                (AbsentLiteral(operand.RightSlot!) is { } literal && (literal == Absent.Null || op is Kind.EqualsEqualsToken or Kind.ExclamationEqualsToken)) &&
                Source(operand.LeftSlot!) == Source(value);
        }
    }

    // A kind that is only compared with kinds other than "object" and "undefined".
    private bool AsksForOtherKinds(Node kind)
    {
        var outer = Outside(kind);
        switch (outer.Parent)
        {
            case { Kind: Kind.BinaryExpression } comparison when IsEquality(comparison):
                return IsOtherKind(comparison.LeftSlot == outer ? comparison.RightSlot! : comparison.LeftSlot!);
            case { Kind: Kind.SwitchStatement } selection when selection.Expression() == outer:
                return (selection.Body()!.ClausesList ?? []).All(clause => clause.Expression() is not { } test || IsOtherKind(test));
            case { Kind: Kind.VariableDeclaration } binding when binding.Initializer() == outer && binding.Name() is { Kind: Kind.Identifier } name &&
                checker.GetSymbolAtLocationOf(name) is { } symbol && binding.Parent?.Parent?.Parent is { } scope:
                return Uses(scope).All(AsksForOtherKinds);

                IEnumerable<Node> Uses(Node within) => within.Kind == Kind.Identifier
                    ? within != name && within.Text == name.Text && checker.GetSymbolAtLocationOf(within) == symbol ? [within] : []
                    : within.Children.SelectMany(Uses);
            default:
                return false;
        }

        static bool IsOtherKind(Node test) => SkipParentheses(test) is var literal && IsStringLiteralLike(literal) && literal.Text is not ("object" or "undefined");
    }

    private static bool IsEquality(Node node) => node.Kind == Kind.BinaryExpression &&
        node.OperatorTokenSlot!.Kind is Kind.EqualsEqualsEqualsToken or Kind.ExclamationEqualsEqualsToken;

    private static bool IsNegated(Node comparison) => comparison.OperatorTokenSlot!.Kind == Kind.ExclamationEqualsEqualsToken;

    private static Node Outside(Node node)
    {
        while (node.Parent is { Kind: Kind.ParenthesizedExpression } parent)
            node = parent;
        return node;
    }

    private static Absent? AbsentLiteral(Node node) => SkipParentheses(node) switch
    {
        { Kind: Kind.NullKeyword } => Absent.Null,
        { Kind: Kind.Identifier, Text: "undefined" } or { Kind: Kind.VoidExpression } => Absent.Undefined,
        _ => null,
    };

    private static string Name(Absent absent) => absent == Absent.Null ? "null" : "undefined";

    private string Source(Node node) => program.Spans.Text(SkipParentheses(node)).ReplaceLineEndings(" ") is var text && text.Length > 60 ? text[..57] + "…" : text;
}
