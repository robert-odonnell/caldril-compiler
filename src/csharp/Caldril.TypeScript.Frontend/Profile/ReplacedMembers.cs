using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

// `{ ...{ b: "r" }, b: 1 }` (profile section 4). TypeScript offers the literal after `...` the type of the object
// around it, where b is the 1 that replaces "r". The "r" goes to no such place: it is evaluated, and not copied.
internal sealed partial class Checker
{
    private readonly Dictionary<Node, Type?> spreadStorages = [];

    // The type of the literal after `...`: what the object around it offers, with each member that is
    // replaced there, and does not fit, as it is written. Null where every member fits.
    private Type? SpreadStorage(Node literal)
    {
        if (spreadStorages.TryGetValue(literal, out var known))
            return known;
        spreadStorages[literal] = null;
        if (!IsCopied(literal, out var around) || IsAssignmentTarget(around!) || OfferedType(literal) is not { } context ||
            GetNonNullableType(context) is var offered && ((offered.Flags & TypeFlags.Object) == 0 || GetIndexInfosOfType(offered).Count != 0))
            return null;
        var own = GetTypeOfExpression(literal);
        var members = new SymbolTable();
        foreach (var member in GetPropertiesOfType(offered))
            members.Set(member.Name, member);
        var changed = false;
        foreach (var property in literal.PropertiesList ?? [])
            if (property.Kind is Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment && property.Symbol() is { } symbol &&
                GetTypeOfPropertyOfType(offered, symbol.Name) is { } wanted && GetPropertyOfType(own, symbol.Name) is { } written &&
                GetWidenedLiteralType(GetTypeOfSymbol(written)) is var type && !IsTypeAssignableTo(type, wanted) && IsReplaced(literal, symbol.Name))
            {
                members.Set(symbol.Name, CreateSymbolWithType(written, type));
                changed = true;
            }
        return spreadStorages[literal] = changed ? NewAnonymousType(own.Symbol, members, [], [], []) : null;
    }

    // Whether the value is, or is part of, a member that SpreadStorage keeps as it is written.
    private bool IsInReplacedMember(Node expression)
    {
        for (var value = expression; value.Parent is { } parent; value = parent)
        {
            if (parent.Kind is Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment && parent.Parent is { Kind: Kind.ObjectLiteralExpression } literal)
            {
                if (parent.Symbol() is { } symbol && SpreadStorage(literal) is { } storage && GetPropertyOfType(storage, symbol.Name) is { } held &&
                    OfferedType(literal) is { } context && GetPropertyOfType(GetNonNullableType(context), symbol.Name) != held)
                    return true;
                parent = literal;
            }
            else if (parent.Kind != Kind.ArrayLiteralExpression && !PassesContext(parent, value))
                return false;
        }
        return false;
    }

    private static bool IsCopied(Node literal, out Node? around)
    {
        while (literal.Parent is { } parent && (PassesOn(parent) || IsConstAssertion(parent)))
            literal = parent;
        return IsSpreadIntoObject(literal, out around);
    }

    // Whether a later member of an object that the literal is copied into always has the name.
    private bool IsReplaced(Node literal, string name)
    {
        while (IsCopied(literal, out var around))
        {
            var spread = literal;
            while (spread.Parent != around)
                spread = spread.Parent!;
            if (around!.PropertiesList!.SkipWhile(property => property != spread).Skip(1).Any(property => property.Kind != Kind.SpreadAssignment ? property.Symbol()?.Name == name :
                GetTypeOfExpression(property.Expression()!) is var copied && copied.Distributed().All(type => (type.Flags & TypeFlags.Object) != 0 &&
                    GetPropertyOfType(type, name) is { } member && (member.Flags & (SymbolFlags.Optional | SymbolFlags.Method)) == 0)))
                return true;
            literal = around;
        }
        return false;
    }
}
