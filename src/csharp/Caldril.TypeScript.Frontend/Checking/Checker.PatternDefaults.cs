using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    // spec: TS-COLLECTION-001(44)
    // `const { n = 3 } = d["q"] ?? {}`: the type of an item says that it is always there, so TypeScript gives the whole the
    // item's type, at which the literal would need an `n`. A pattern that gives a default to each member that it takes and
    // the literal lacks says what holds without it, and takes either of the two as it is. A parameter takes its type from its
    // default, which its callers give too, so its literal must have the members.
    internal bool TakesPartialDefault(Node join, Type leftType, Node right)
    {
        var whole = join;
        while (whole.Parent is { Kind: Kind.ParenthesizedExpression } outer)
            whole = outer;
        var pattern = whole.Parent switch
        {
            { Kind: Kind.VariableDeclaration or Kind.BindingElement } declaration when declaration.Initializer() == whole => declaration.Name(),
            { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken } assignment when assignment.RightSlot == whole => SkipParentheses(assignment.LeftSlot!),
            { Kind: Kind.ArrayLiteralExpression } list => PatternOverElements(list),
            _ => null,
        };
        return pattern is not null && (leftType.Flags & (TypeFlags.Object | TypeFlags.Union | TypeFlags.Intersection)) != 0 && !IsCollection(leftType) && LacksOnlyDefaults(pattern, leftType, SkipParentheses(right)) == true;
    }

    // A Map or a Set, which no test tells from an object literal.
    private bool IsCollection(Type type) => !IsArrayType(type) && !IsTupleType(type) && GetPropertyNameForKnownSymbolName("iterator") is { } key && GetPropertyOfType(type, key) is not null;

    // The pattern of `for (const { n = 3 } of [d["q"] ?? {}])`. The elements of a longer list have one type between them.
    private static Node? PatternOverElements(Node list)
    {
        var whole = list;
        while (whole.Parent is { Kind: Kind.ParenthesizedExpression } outer)
            whole = outer;
        if (list.ElementsList is not { Count: 1 } || whole.Parent is not { Kind: Kind.ForOfStatement } loop || loop.Expression() != whole)
            return null;
        var target = loop.Initializer()!;
        return target.Kind == Kind.VariableDeclarationList ? target.DeclarationsList![0].Name() : SkipParentheses(target);
    }

    // Whether the literal lacks members of the type, each of which the pattern gives a default or does not take; null where it lacks
    // one that the pattern takes without a default, or where that cannot be seen here.
    private bool? LacksOnlyDefaults(Node pattern, Type type, Node literal)
    {
        if (literal.Kind != Kind.ObjectLiteralExpression || pattern.Kind is not (Kind.ObjectBindingPattern or Kind.ObjectLiteralExpression))
            return false;
        var written = new Dictionary<string, Node?>(StringComparer.Ordinal);
        foreach (var property in literal.PropertiesList ?? [])
        {
            if (property.Kind == Kind.SpreadAssignment || property.Name() is not { } name || TryGetTextOfPropertyName(name) is not { } text)
                return null;
            written[text] = property.Kind == Kind.PropertyAssignment ? SkipParentheses(property.Initializer()!) : null;
        }
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var lacks = false;
        var hasRest = false;
        foreach (var element in (pattern.Kind == Kind.ObjectBindingPattern ? pattern.ElementsList : pattern.PropertiesList) ?? [])
        {
            if (element.Kind == Kind.SpreadAssignment || element.Kind == Kind.BindingElement && element.DotDotDotTokenSlot is not null)
            {
                hasRest = true;
                continue;
            }
            if ((element.Kind == Kind.BindingElement ? element.PropertyName() ?? element.Name() : element.Name()) is not { } name || TryGetTextOfPropertyName(name) is not { } text)
                return null;
            taken.Add(text);
            var (target, hasDefault) = element.Kind switch
            {
                Kind.BindingElement => (element.Name(), element.Initializer() is not null),
                Kind.ShorthandPropertyAssignment => (null, element.ObjectAssignmentInitializerSlot is not null),
                _ => SkipParentheses(element.Initializer()!) is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken } assignment ? (assignment.LeftSlot, true) : (SkipParentheses(element.Initializer()!), false),
            };
            if (GetPropertyOfType(type, text) is not { } member)
                continue;
            if (!written.TryGetValue(text, out var value))
            {
                if (!hasDefault && (member.Flags & SymbolFlags.Optional) == 0)
                    return null;
                lacks = true;
            }
            else if (target is not null && value is not null)
            {
                if (LacksOnlyDefaults(target, GetTypeOfSymbol(member), value) is not { } inner)
                    return null;
                lacks |= inner;
            }
        }
        if (hasRest && lacks)
            return null;
        foreach (var member in GetPropertiesOfType(type))
        {
            if ((member.Flags & SymbolFlags.Optional) != 0 || written.ContainsKey(member.Name) || taken.Contains(member.Name))
                continue;
            if (hasRest)
                return null;
            lacks = true;
        }
        return lacks;
    }
}
