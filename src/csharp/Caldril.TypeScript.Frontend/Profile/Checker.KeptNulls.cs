using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

// What a null or undefined stands for, where TypeScript takes a changing place for it although a function may have
// written something else there since: `let n: number | null = null; xs.forEach(x => n = x); const o = { n }`.
internal sealed class KeptNull
{
    // All that the place may hold.
    internal required Type Declared;
    // The reads that this one stands for, where two came together in one union.
    internal Type[] Parts = [];
    // Whether the program relies on it being null. The place is then checked where it is read.
    internal bool IsNeeded;
}

// Such a read has a null type of its own. To TypeScript it is null in every way, and it is printed as null. It goes
// with the value through literals, type arguments and inferred declarations, and the compiler gives each of those the
// declared type of the place (Stored). Nothing is checked then, as no use asks for null. Where one does, which is
// where a relation, a filter or an operator takes the value for null and would not take all that the place may hold,
// the null is needed, and the read itself is checked, as is every read that has narrowed.
internal sealed partial class Checker
{
    // Whether a compilation asks for it.
    internal bool KeepsNulls { get; set; }

    // Only the program's own check, and the declarations it publishes, say what is needed. The questions that the
    // profile and the lowering ask later change nothing.
    internal bool SettledNulls { get; set; }

    private readonly Dictionary<(Node Read, Type Declared), Type> keptNulls = [];
    private readonly Dictionary<(Type, Type), Type> joinedNulls = [];
    private bool narrowsReference;

    internal static bool IsKept(Type type) => type is IntrinsicType { Kept.IsNeeded: false };

    // The type at which a value of this type is stored.
    internal static Type Stored(Type type)
    {
        while (type is IntrinsicType { Kept: { IsNeeded: false } kept })
            type = kept.Declared;
        return type;
    }

    // The type of a read, given what TypeScript narrowed it to.
    // spec: CMP-HIL-005(3,4)
    private Type KeepNull(Node read, Type declared, Type narrowed)
    {
        if (!KeepsNulls || !strictNullChecks || (narrowed.Flags & TypeFlags.Nullable) == 0 || narrowed == declared || narrowed == missingType || narrowed == optionalType ||
            (declared.Flags & TypeFlags.Union) == 0 || IsPartOfTypeQuery(read))
            return narrowed;
        if (!keptNulls.TryGetValue((read, declared), out var kept))
            keptNulls[(read, declared)] = kept = NewKept(narrowed.Flags, new() { Declared = declared });
        return kept;
    }

    private IntrinsicType NewKept(TypeFlags flags, KeptNull kept)
    {
        var type = NewIntrinsicType(flags & TypeFlags.Nullable, (flags & TypeFlags.Null) != 0 ? "null" : "undefined");
        type.Kept = kept;
        return type;
    }

    private void NeedNull(Type type)
    {
        if (SettledNulls || type is not IntrinsicType { Kept: { IsNeeded: false } kept }) return;
        kept.IsNeeded = true;
        foreach (var part in kept.Parts)
            NeedNull(part);
    }

    // The same for each arm of a union.
    private void NeedNulls(Type type)
    {
        if ((type.Flags & TypeFlags.Union) == 0) NeedNull(type);
        else foreach (var arm in type.Types()) NeedNull(arm);
    }

    // Whether a relation holds because the target takes all that the place may hold. Where it only takes null, the
    // relation goes on as for null, and the read is checked.
    private bool TakesKept(Type source, Type target, Relation relation)
    {
        if (target is IntrinsicType { Kept.IsNeeded: false } && (source.Flags & target.Flags & TypeFlags.Nullable) != 0)
        {
            if (IsKept(source) || relation.Kind == RelationKind.Identity) NeedNull(target);
        }
        if (source is not IntrinsicType { Kept: { IsNeeded: false } kept }) return false;
        if (relation.Kind != RelationKind.Identity && !IsKept(target) && (target.Flags & TypeFlags.Never) == 0 &&
            IsTypeRelatedTo(kept.Declared, target, assignableRelation))
            return true;
        if ((target.Flags & (TypeFlags.Nullable | TypeFlags.Void)) != 0) NeedNull(source);
        return false;
    }

    // A union has one null. Where any arm may hold more, all of it may.
    private Type JoinKept(Type first, Type second)
    {
        if (!IsKept(second)) return first;
        if (!IsKept(first)) return second;
        if (!joinedNulls.TryGetValue((first, second), out var joined))
            joinedNulls[(first, second)] = joinedNulls[(second, first)] = joined =
                NewKept(first.Flags, new() { Declared = GetUnionType([Stored(first), Stored(second)]), Parts = [first, second] });
        return joined;
    }

    // An intersection compares null by identity.
    private Type PlainNull(Type type)
    {
        if ((type.Flags & TypeFlags.Union) != 0)
            return type.Types().Any(IsKept) ? MapType(type, PlainNull)! : type;
        if (!IsKept(type)) return type;
        if (!narrowsReference) NeedNull(type);
        return (type.Flags & TypeFlags.Null) != 0 ? NullType : UndefinedType;
    }

    // What a read at this type may give beyond what TypeScript says.
    internal static bool MayKeep(Type type) =>
        (type.Flags & TypeFlags.Union) != 0 ? type.Types().Any(IsKept) : IsKept(type);

    private Type NarrowReference(Func<Type> narrow)
    {
        var outer = narrowsReference;
        narrowsReference = true;
        try { return narrow(); }
        finally { narrowsReference = outer; }
    }
}
