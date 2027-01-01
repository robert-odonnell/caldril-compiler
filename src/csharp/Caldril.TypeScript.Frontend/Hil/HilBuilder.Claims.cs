using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

// What the program says of a value with `as` and `!`, and what it would take to find out whether that is so.
internal sealed partial class HilBuilder
{
    private Operand Claimed(Node node) => Claimed(node, Value(node.ExpressionSlot!));

    // What `o.m!` or `(o.m as F)` says of the value that inner has.
    private Operand Claims(Node written, Node inner, Operand value) => written == inner ? value : Claims(written.ExpressionSlot!, inner, value) is var said && written.Kind is Kind.AsExpression or Kind.TypeAssertionExpression or Kind.NonNullExpression ? Claimed(written, said) : said;

    // spec: CMP-HIL-004(2)
    private Operand Claimed(Node node, Operand value)
    {
        if (IsConstAssertion(node))
            return value;
        // In a chain the type of `o?.m!` also has the undefined of the whole chain, and m was still said to be there.
        var (held, wanted) = (TypeAt(node.ExpressionSlot!), IsOptionalChain(node) ? checker.GetNonNullableType(TypeAt(node)) : TypeAt(node));
        // `x as T` where every x is a T says nothing new.
        if (held == wanted) return value;
        if ((held.Flags & TypeFlags.Any) == 0 && checker.IsTypeAssignableTo(held, wanted))
            // `(x as Wide).a` only reads it by that name, there and then.
            return SkipOuter(node).Parent is { Kind: Kind.PropertyAccessExpression or Kind.ElementAccessExpression } access && !IsTarget(access) ? value : Placed(node.ExpressionSlot!, value, wanted);
        return Emit(new Op(OpKind.Claim) { Operands = [value], From = T(held), Detail = node.Kind == Kind.NonNullExpression ? "!" : ToldBy(held, wanted), Relies = Relies.ClaimHolds, At = At(node) }, T(wanted));
    }

    // Whether one test of an object tells that it is what the program says: of what kind of value it is, of the class that
    // made it, or of a member that has another value in each of the types it can have.
    private string ToldBy(Type held, Type wanted)
    {
        const string nothing = "as";
        const Kinds objects = Kinds.Object | Kinds.Array | Kinds.Function;
        if ((T(wanted).Kinds & objects) == 0 || T(wanted).IsOpen) return nothing;
        var (all, asked) = (ArmsOf(held), ArmsOf(wanted));
        var inside = all.Where(arm => (arm.Flags & TypeFlags.Any) == 0 && checker.IsTypeAssignableTo(arm, wanted)).ToList();
        // What it can be otherwise, as far as it is the same kind of value.
        if (asked.TrueForAll(one => T(one).Only(Kinds.Primitive) || inside.Exists(arm => arm == one || checker.IsTypeAssignableTo(one, arm))))
        {
            var kinds = inside.Aggregate(Kinds.None, (kinds, arm) => kinds | T(arm).Kinds) & objects;
            var (same, others) = (inside.Where(arm => (T(arm).Kinds & objects) != 0).ToList(), all.Where(arm => !inside.Contains(arm) && (T(arm).IsOpen || (T(arm).Kinds & kinds) != 0)).ToList());
            if (others.Count == 0) return "as, which its kind tells";
            if (same.TrueForAll(IsMadeByClass) || others.TrueForAll(IsMadeByClass)) return "as, which its class tells";
            return checker.GetPropertiesOf(same[0]).Any(member => ValuesOf(same, member.Name) is { } here && ValuesOf(others, member.Name) is { } there && !here.Overlaps(there)) ? "as, which a tag tells" : nothing;
        }
        var made = asked.Where(one => !T(one).Only(Kinds.Primitive)).ToList();
        if (made.TrueForAll(IsMadeByClass)) return "as, which its class tells";
        return made.TrueForAll(one => checker.GetPropertiesOf(one).Any(member => ValuesOf([one], member.Name) is { } here && all.TrueForAll(arm => checker.GetPropertyOfType(arm, member.Name) is { } wide && ValuesOf([arm], member.Name) is var there && (there is null || there.IsProperSupersetOf(here)))))
            ? "as, with a tag that others may have" : nothing;
    }

    private List<Type> ArmsOf(Type type)
    {
        if ((type.Flags & TypeFlags.Instantiable) != 0) type = checker.GetBaseConstraintOfType(type) ?? type;
        return (type.Flags & TypeFlags.Union) != 0 ? [.. type.Types()] : [type];
    }

    // Classes and host interfaces have runtime identities. A generic
    // instance does not say which type arguments its class had.
    private bool IsMadeByClass(Type type) => type.Symbol is { } symbol && (Projects.NativeInterface.Is(symbol) ||
        (symbol.Flags & SymbolFlags.Class) != 0 || IsLibrary(symbol) && (symbol.Flags & SymbolFlags.Variable) != 0) &&
        (type is not TypeReference { TargetType: not null } || checker.GetTypeArguments(type).Count == 0) && T(type).Only(Kinds.Object);

    // The values that a member has in every one of these, where each says which.
    private HashSet<object>? ValuesOf(List<Type> types, string name)
    {
        HashSet<object> values = [];
        foreach (var type in types)
        {
            if (checker.GetPropertyOfType(type, name) is not { } member || (member.Flags & SymbolFlags.Optional) != 0) return null;
            foreach (var arm in ArmsOf(checker.GetTypeOfSymbol(member)))
                if (arm is LiteralType { Value: { } value }) values.Add(value);
                else return null;
        }
        return values;
    }
}
