using Caldril.Shapes;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

// TypeScript takes `{ go(e: Click): void }` where `{ go(e: Event): void }` is wanted, and a map of texts for one of texts and
// numbers: what a method takes is compared both ways. Who has the object there can give it what it does not take.
internal sealed partial class HilShapes
{
    private const string TakesLess = "takes less than its place gives", IsGiven = "is given what it does not take";
    // `any[]` is taken for `string[]`, and nobody has looked at the items.
    private const string HasAny = "is an `any` where its place says what it is";

    // `join(first: string)` is taken for `join(...parts: string[])`, which can be called with nothing.
    internal const string NeedsMore = "needs more than its place gives";

    // `{ run() { return this.n; } }` is taken for `{ run: () => number }`, and who reads it there can call it by itself.
    private const string LosesObject = "is a method that uses its object, where its place shows a function";

    // The calls of members in the program, by name.
    private readonly Dictionary<string, List<Node>> calls = new(StringComparer.Ordinal);
    private readonly Dictionary<(Type, Type), (string, string?)?> takes = [];
    private readonly Dictionary<(string, Type, Type), bool> given = [];
    // Pairs with nothing in doubt, whatever leads to them.
    private readonly HashSet<(Type, Type)> alike = [];
    // How many members deep an object is followed, and how many pairs of types in all. TypeScript itself takes a type that keeps
    // coming back in another form for one that fits.
    private const int Deepest = 3, MostPairs = 1000;

    internal void Calls(string name, Node call) => (calls.TryGetValue(name, out var known) ? known : calls[name] = []).Add(call);

    // The method that is in doubt: one that is given such a value somewhere, or else one that could be. What an object
    // literal has under its names is asked about where it is written, so there only its own methods matter.
    internal (string Reason, string? Path)? Takes(Type source, Type target, bool isLiteral)
    {
        if (!isLiteral && takes.TryGetValue((source, target), out var known)) return known;
        HashSet<(Type, Type)> seen = [];
        (string, string?)? found = null;
        Walk(source, target, "", 0);
        if (found is null && !isLiteral) alike.UnionWith(seen);
        return isLiteral ? found : takes[(source, target)] = found;

        // True where a call was found, and there is no more to look for.
        bool Walk(Type from, Type to, string path, int depth)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if ((from.Flags & TypeFlags.Instantiable) != 0) from = checker.GetBaseConstraintOfType(from) ?? from;
            if ((to.Flags & TypeFlags.Instantiable) != 0) to = checker.GetBaseConstraintOfType(to) ?? to;
            if (depth > 0 && (from.Flags & TypeFlags.Any) != 0 && (to.Flags & TypeFlags.AnyOrUnknown) == 0)
            {
                found = (HasAny, path.Length == 0 ? null : path);
                return true;
            }
            if (from == to || ((from.Flags | to.Flags) & (TypeFlags.AnyOrUnknown | TypeFlags.Never)) != 0 || (from.Flags & TypeFlags.Primitive) != 0 || alike.Contains((from, to)) || !seen.Add((from, to))) return false;
            if (seen.Count > MostPairs) throw new Pause(Pending.Budget, "The types keep growing.");
            if ((from.Flags & TypeFlags.Union) != 0) return from.Types().Any(arm => Walk(arm, to, path, depth));
            if ((to.Flags & TypeFlags.Union) != 0) return !to.Types().Contains(from) && to.Types().FirstOrDefault(arm => (arm.Flags & TypeFlags.Primitive) == 0 && checker.IsTypeAssignableTo(from, arm)) is { } home && Walk(from, home, path, depth);
            if (checker.IsArrayOrTupleType(from) && checker.IsArrayOrTupleType(to))
                return !isLiteral && checker.GetTypeArguments(to) is [var each] && checker.GetTypeArguments(from).Any(item => Walk(item, each, path + "[]", depth + 1));
            if (from is TypeReference { TargetType: not null } && to is TypeReference { TargetType: not null } && from.Symbol is { } own && to.Symbol is { } wanted && isLibrary(own) && isLibrary(wanted))
            {
                var (has, says) = (checker.GetTypeArguments(from), checker.GetTypeArguments(to));
                // spec: CMP-HIL-006(12). The third argument flows into the generator.
                // next takes a union of tuples, so compare the sent value directly.
                if (own.Name is "Generator" or "AsyncGenerator" &&
                    wanted.Name is "Generator" or "AsyncGenerator" or "Iterator" or "AsyncIterator" &&
                    has is [_, _, var input] && says is [_, _, var sent] &&
                    !checker.IsTypeAssignableTo(sent, input) && Found("next", from, to, path)) return true;
                // What is put into a map or a set. An array is one of the algebra's own.
                if (own == wanted && wanted.Name is "Map" or "Set" or "WeakMap" or "WeakSet" && !says.Zip(has).All(pair => checker.IsTypeAssignableTo(pair.First, pair.Second)) &&
                    Found(wanted.Name.EndsWith("Map", StringComparison.Ordinal) ? "set" : "add", from, to, path)) return true;
                return !isLiteral && depth < Deepest && has.Zip(says).Any(pair => checker.IsTypeAssignableTo(pair.First, pair.Second) && Walk(pair.First, pair.Second, path, depth + 1));
            }
            var isDeep = !isLiteral && depth < Deepest;
            if (!isLiteral && EntryOf(to) is { } entry && EntryOf(from) is { } kept && Walk(kept, entry, path + "[*]", depth + 1)) return true;
            foreach (var member in checker.GetPropertiesOf(to))
            {
                if (checker.GetPropertyOfType(from, member.Name) is not { } had || had == member || isLibrary(had) && isLibrary(member)) continue;
                var (held, shown) = (checker.GetTypeOfSymbol(had), checker.GetTypeOfSymbol(member));
                if (held == shown) continue;
                var at = path.Length == 0 ? member.Name : $"{path}.{member.Name}";
                var (taking, giving) = (SignaturesOf(had), SignaturesOf(member));
                if (taking.Count == 0 || giving.Count == 0)
                {
                    if (isDeep && Walk(held, shown, at, depth + 1)) return true;
                }
                else if ((member.Flags & SymbolFlags.Property) != 0 && (had.Flags & SymbolFlags.Method) != 0 && needsObject(had))
                {
                    found = (LosesObject, at);
                    return true;
                }
                else if (giving is [var place] && taking is [var needy] && Needs(needy, place))
                {
                    found = (NeedsMore, at);
                    return true;
                }
                else if (!giving.All(one => taking.Any(other => TakesAll(checker, other, one))))
                {
                    if (Found(member.Name, from, to, path)) return true;
                }
                else if (isDeep && taking.Count == 1 && giving.Count == 1 && IsPlain(taking[0]) && IsPlain(giving[0]) && Walk(checker.GetReturnTypeOfSignature(taking[0]), checker.GetReturnTypeOfSignature(giving[0]), at + "()", depth + 1)) return true;
            }
            return false;
        }

        bool Found(string name, Type from, Type to, string path)
        {
            var at = path.Length == 0 ? name : $"{path}.{name}";
            var isReal = IsCalledSo(name, from, to);
            if (isReal || found is null) found = (isReal ? IsGiven : TakesLess, at);
            return isReal;
        }
    }

    internal Type? EntryOf(Type type) => checker.GetIndexInfosOf(type).FirstOrDefault(static info => (info.KeyType.Flags & TypeFlags.StringLike) != 0)?.ValueType;

    private static bool IsPlain(Signature signature) => signature.TypeParameters is not { Count: > 0 };

    // Whether the first takes all that the second says can be given. One with type parameters of its own takes what it is asked to.
    internal static bool TakesAll(Checker checker, Signature takes, Signature says)
    {
        if (!IsPlain(takes) || !IsPlain(says)) return true;
        for (var at = 0; at < Math.Min(checker.GetParameterCount(takes), checker.GetParameterCount(says)); at++)
            if (!checker.IsTypeAssignableTo(checker.GetTypeAtPosition(says, at), checker.GetTypeAtPosition(takes, at))) return false;
        return true;
    }

    // Whether the first can be called through the second with fewer than it needs, which TypeScript allows where the second takes any number.
    // spec: CMP-HIL-006(12). A missing position gives undefined, which
    // an unknown parameter accepts along with every supplied rest element.
    private bool Needs(Signature takes, Signature says)
    {
        if (!checker.HasEffectiveRestParameter(says) || IsListOfAny(says) ||
            (checker.GetRestTypeOfSignature(says).Flags & TypeFlags.Any) != 0) return false;
        var required = checker.GetMinArgumentCount(takes);
        for (var i = Least(says); i < required; i++)
            if (checker.GetTypeAtPosition(takes, i).Flags != TypeFlags.Unknown ||
                checker.TryGetTypeAtPosition(says, i)?.Flags != TypeFlags.Unknown) return true;
        return false;
    }

    // `(...all: [a: string] | [a: string, b: number])` is given one at least.
    private int Least(Signature says) => says.Parameters.Count > 0 && checker.GetTypeOfSymbol(says.Parameters[^1]) is var list && ((list.Flags & TypeFlags.Union) != 0 ? list.Types() : [list]) is var arms && arms.All(Checker.IsTupleType)
        ? says.Parameters.Count - 1 + arms.Min(static arm => ((TupleType)arm.Target()!).MinLength) : checker.GetMinArgumentCount(says);

    private bool IsListOfAny(Signature says) => says.Parameters.Count > 0 && checker.GetTypeOfSymbol(says.Parameters[^1]) is var list && checker.IsArrayOrTupleType(list) && checker.GetTypeArguments(list) is [var item] && (item.Flags & TypeFlags.Any) != 0;

    // The same of two functions or classes that are values.
    internal bool NeedsMoreThan(Type source, Type target)
    {
        return Both(SignatureKind.Call) || Both(SignatureKind.Construct);

        bool Both(SignatureKind kind) => checker.GetSignaturesOfType(checker.GetNonNullableType(target), kind) is [var says] && checker.GetSignaturesOfType(checker.GetNonNullableType(source), kind) is [var takes] && Needs(takes, says);
    }

    // Whether the program calls the member through a type that the object can have there, with what it does not take.
    private bool IsCalledSo(string name, Type from, Type to)
    {
        if (given.TryGetValue((name, from, to), out var known)) return known;
        var taking = checker.GetPropertyOfType(from, name) is { } member ? SignaturesOf(member) : [];
        return given[(name, from, to)] = calls.TryGetValue(name, out var all) && all.Exists(call =>
        {
            var owner = checker.GetApparentType(checker.GetNonNullableType(typeAt(Utilities.SkipParentheses(call.ExpressionSlot!).ExpressionSlot!)));
            if (name == "next" && from.Symbol is { Name: "Generator" or "AsyncGenerator" } generator &&
                isLibrary(generator) && checker.GetTypeArguments(from) is [_, _, var input])
                return call.ArgumentsList is [var argument, ..] && Reaches(to, owner) &&
                    (argument.Kind == Kind.SpreadElement || !checker.IsTypeAssignableTo(typeAt(argument), input));
            var says = checker.GetPropertyOfType(owner, name) is { } called ? SignaturesOf(called) : [];
            return !taking.Any(one => !IsPlain(one) || TakesGiven(one, says.Count == 1 ? says[0] : null, call.ArgumentsList ?? [])) && Reaches(to, owner);
        });
    }

    private IReadOnlyList<Signature> SignaturesOf(Symbol member) => checker.GetSignaturesOfType(checker.GetNonNullableType(checker.GetTypeOfSymbol(member)), SignatureKind.Call);

    private bool TakesGiven(Signature takes, Signature? says, List<Node> given)
    {
        for (var at = 0; at < given.Count; at++)
        {
            // What a spread list has is not looked at one by one.
            if (given[at].Kind == Kind.SpreadElement) return false;
            if (at < checker.GetParameterCount(takes) && !(says is not null && at < checker.GetParameterCount(says) && IsOfItsClass(checker.GetTypeAtPosition(says, at))) &&
                typeAt(given[at]) is var type && (type.Flags & TypeFlags.Any) == 0 && !checker.IsTypeAssignableTo(type, checker.GetTypeAtPosition(takes, at))) return false;
        }
        return true;
    }
}
