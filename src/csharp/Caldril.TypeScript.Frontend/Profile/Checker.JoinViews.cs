using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

// The type of `c ? dog : { name: "x" }` and `dog ?? { name: "x" }`. TypeScript gives them the class where the
// literal is a subtype of it, though the value can be the literal, which is no instance: a class type is
// nominal here. The join then has the members of the class as an object type of its own.
// spec: TS-SYNTAX-014(13)
internal sealed partial class Checker
{
    private readonly Dictionary<Type, Type> joinViews = [];
    private readonly Dictionary<Type, Type> joinedClasses = [];   // the class of each view

    // spec: CMP-HIL-006(4). Subtyping ignores readonly. Do not let it
    // erase the write restrictions on a shared member of a literal.
    private bool LosesReadonlyChild(Type source, Type other)
    {
        if (!IsObjectLiteralsType(source) || (other.Flags & (TypeFlags.Object | TypeFlags.Union)) == 0)
            return false;
        foreach (var arm in other.Distributed())
        {
            if (arm == source || (arm.Flags & TypeFlags.Object) == 0) continue;
            foreach (var field in GetPropertiesOfType(source))
            {
                var child = GetTypeOfSymbol(field);
                if ((child.Flags & TypeFlags.Object) == 0 ||
                    GetTypeOfPropertyOfType(arm, field.Name) is not { } target || child == target ||
                    (target.Flags & TypeFlags.Object) == 0) continue;
                if (GetPropertiesOfType(child).Any(p => IsReadonlySymbol(p) &&
                    GetPropertyOfType(target, p.Name) is { } dest && !IsReadonlySymbol(dest)) &&
                    IsTypeSubtypeOf(source, arm)) return true;
            }
        }
        return false;
    }

    private Type JoinType(Type left, Type right)
    {
        if (LosesReadonlyChild(left, right) || LosesReadonlyChild(right, left))
            return GetUnionType([left, right]);
        Type[] sides = [.. Members(left), .. Members(right)];
        var viewed = new HashSet<Type>();
        var literals = new HashSet<Type>();
        foreach (var literal in sides.Where(side => IsObjectLiteralsType(side) || joinedClasses.ContainsKey(side)))
        foreach (var @class in sides.Where(side => IsProgramClass(side) && IsTypeStrictSubtypeOf(literal, side)))
        {
            viewed.Add(@class);
            literals.Add(literal);
        }
        return viewed.Count == 0
            ? GetUnionTypeEx([left, right], UnionReduction.Subtype, null, null)
            : GetUnionTypeEx([.. sides.Where(side => !literals.Contains(side)).Select(side => viewed.Contains(side) ? JoinView(side) : side)], UnionReduction.Subtype, null, null);

        static IReadOnlyList<Type> Members(Type type) => (type.Flags & TypeFlags.Union) != 0 ? type.Types() : [type];
    }

    // The type of an object literal, also of one that a variable without a type holds.
    internal static bool IsObjectLiteralsType(Type type) =>
        (type.Flags & TypeFlags.Object) != 0 && ((type.ObjectFlags & ObjectFlags.ObjectLiteral) != 0 || ((type.Symbol?.Flags ?? 0) & SymbolFlags.ObjectLiteral) != 0);

    private bool IsProgramClass(Type type) =>
        (type.Flags & TypeFlags.Object) != 0 && (GetTargetType(type).ObjectFlags & ObjectFlags.Class) != 0 &&
        type.Symbol?.ValueDeclaration is { } declaration && !GetSourceFileOfNode(declaration)!.IsDeclarationFile &&
        GetIndexInfosOfType(type).Count == 0;

    private Type JoinView(Type @class)
    {
        if (joinViews.TryGetValue(@class, out var known))
            return known;
        var members = new SymbolTable();
        foreach (var property in GetPropertiesOfType(@class))
        {
            var kind = (property.Flags & SymbolFlags.Method) != 0 ? SymbolFlags.Method : SymbolFlags.Property;
            var member = NewSymbolEx(kind | property.Flags & SymbolFlags.Optional, property.Name,
                GetCheckFlags(property) & CheckFlags.Late | (IsReadonlySymbol(property) ? CheckFlags.Readonly : 0));
            var links = ValueSymbolLinksOf(member);
            links.ResolvedType = GetTypeOfSymbol(property);
            links.NameType = ValueSymbolLinksOf(property).NameType;
            member.Declarations = property.Declarations;
            member.ValueDeclaration = property.ValueDeclaration;
            members.Set(property.Name, member);
        }
        var view = NewAnonymousType(null, members, null, null, null);
        joinedClasses.Add(view, @class);
        // At other type arguments it is the view of the class at those (InstantiateTypeWorker).
        view.ObjectFlags |= ObjectFlags.CouldContainTypeVariablesComputed | (CouldContainTypeVariables(@class) ? ObjectFlags.CouldContainTypeVariables : 0);
        return joinViews[@class] = view;
    }
}
