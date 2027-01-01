// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// the TypeFacts and IterationUse constants, getTypeFacts, hasTypeFacts, getTypeFactsWorker,
// getIntersectionTypeFacts, isZeroBigInt, isFunctionObjectType, getTypeWithFacts,
// getAdjustedTypeWithFacts, removeNullableByIntersection, recombineUnknownType,
// getGlobalNonNullableTypeInstantiation.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The narrowing functions that consume type facts (flow.go)
// are wave 2's.

#pragma warning disable CA1069 // Upstream defines aliases with equal values on purpose.

namespace Caldril.TypeScript.Frontend.Checking;

[Flags]
internal enum TypeFacts : uint
{
    None = 0,
    TypeofEQString = 1 << 0,
    TypeofEQNumber = 1 << 1,
    TypeofEQBigInt = 1 << 2,
    TypeofEQBoolean = 1 << 3,
    TypeofEQSymbol = 1 << 4,
    TypeofEQObject = 1 << 5,
    TypeofEQFunction = 1 << 6,
    TypeofEQHostObject = 1 << 7,
    TypeofNEString = 1 << 8,
    TypeofNENumber = 1 << 9,
    TypeofNEBigInt = 1 << 10,
    TypeofNEBoolean = 1 << 11,
    TypeofNESymbol = 1 << 12,
    TypeofNEObject = 1 << 13,
    TypeofNEFunction = 1 << 14,
    TypeofNEHostObject = 1 << 15,
    EQUndefined = 1 << 16,
    EQNull = 1 << 17,
    EQUndefinedOrNull = 1 << 18,
    NEUndefined = 1 << 19,
    NENull = 1 << 20,
    NEUndefinedOrNull = 1 << 21,
    Truthy = 1 << 22,
    Falsy = 1 << 23,
    IsUndefined = 1 << 24,
    IsNull = 1 << 25,
    IsUndefinedOrNull = IsUndefined | IsNull,
    All = (1 << 27) - 1,
    BaseStringStrictFacts = TypeofEQString | TypeofNENumber | TypeofNEBigInt | TypeofNEBoolean | TypeofNESymbol | TypeofNEObject | TypeofNEFunction | TypeofNEHostObject | NEUndefined | NENull | NEUndefinedOrNull,
    BaseStringFacts = BaseStringStrictFacts | EQUndefined | EQNull | EQUndefinedOrNull | Falsy,
    StringStrictFacts = BaseStringStrictFacts | Truthy | Falsy,
    StringFacts = BaseStringFacts | Truthy,
    EmptyStringStrictFacts = BaseStringStrictFacts | Falsy,
    EmptyStringFacts = BaseStringFacts,
    NonEmptyStringStrictFacts = BaseStringStrictFacts | Truthy,
    NonEmptyStringFacts = BaseStringFacts | Truthy,
    BaseNumberStrictFacts = TypeofEQNumber | TypeofNEString | TypeofNEBigInt | TypeofNEBoolean | TypeofNESymbol | TypeofNEObject | TypeofNEFunction | TypeofNEHostObject | NEUndefined | NENull | NEUndefinedOrNull,
    BaseNumberFacts = BaseNumberStrictFacts | EQUndefined | EQNull | EQUndefinedOrNull | Falsy,
    NumberStrictFacts = BaseNumberStrictFacts | Truthy | Falsy,
    NumberFacts = BaseNumberFacts | Truthy,
    ZeroNumberStrictFacts = BaseNumberStrictFacts | Falsy,
    ZeroNumberFacts = BaseNumberFacts,
    NonZeroNumberStrictFacts = BaseNumberStrictFacts | Truthy,
    NonZeroNumberFacts = BaseNumberFacts | Truthy,
    BaseBigIntStrictFacts = TypeofEQBigInt | TypeofNEString | TypeofNENumber | TypeofNEBoolean | TypeofNESymbol | TypeofNEObject | TypeofNEFunction | TypeofNEHostObject | NEUndefined | NENull | NEUndefinedOrNull,
    BaseBigIntFacts = BaseBigIntStrictFacts | EQUndefined | EQNull | EQUndefinedOrNull | Falsy,
    BigIntStrictFacts = BaseBigIntStrictFacts | Truthy | Falsy,
    BigIntFacts = BaseBigIntFacts | Truthy,
    ZeroBigIntStrictFacts = BaseBigIntStrictFacts | Falsy,
    ZeroBigIntFacts = BaseBigIntFacts,
    NonZeroBigIntStrictFacts = BaseBigIntStrictFacts | Truthy,
    NonZeroBigIntFacts = BaseBigIntFacts | Truthy,
    BaseBooleanStrictFacts = TypeofEQBoolean | TypeofNEString | TypeofNENumber | TypeofNEBigInt | TypeofNESymbol | TypeofNEObject | TypeofNEFunction | TypeofNEHostObject | NEUndefined | NENull | NEUndefinedOrNull,
    BaseBooleanFacts = BaseBooleanStrictFacts | EQUndefined | EQNull | EQUndefinedOrNull | Falsy,
    BooleanStrictFacts = BaseBooleanStrictFacts | Truthy | Falsy,
    BooleanFacts = BaseBooleanFacts | Truthy,
    FalseStrictFacts = BaseBooleanStrictFacts | Falsy,
    FalseFacts = BaseBooleanFacts,
    TrueStrictFacts = BaseBooleanStrictFacts | Truthy,
    TrueFacts = BaseBooleanFacts | Truthy,
    SymbolStrictFacts = TypeofEQSymbol | TypeofNEString | TypeofNENumber | TypeofNEBigInt | TypeofNEBoolean | TypeofNEObject | TypeofNEFunction | TypeofNEHostObject | NEUndefined | NENull | NEUndefinedOrNull | Truthy,
    SymbolFacts = SymbolStrictFacts | EQUndefined | EQNull | EQUndefinedOrNull | Falsy,
    ObjectStrictFacts = TypeofEQObject | TypeofEQHostObject | TypeofNEString | TypeofNENumber | TypeofNEBigInt | TypeofNEBoolean | TypeofNESymbol | TypeofNEFunction | NEUndefined | NENull | NEUndefinedOrNull | Truthy,
    ObjectFacts = ObjectStrictFacts | EQUndefined | EQNull | EQUndefinedOrNull | Falsy,
    FunctionStrictFacts = TypeofEQFunction | TypeofEQHostObject | TypeofNEString | TypeofNENumber | TypeofNEBigInt | TypeofNEBoolean | TypeofNESymbol | TypeofNEObject | NEUndefined | NENull | NEUndefinedOrNull | Truthy,
    FunctionFacts = FunctionStrictFacts | EQUndefined | EQNull | EQUndefinedOrNull | Falsy,
    VoidFacts = TypeofNEString | TypeofNENumber | TypeofNEBigInt | TypeofNEBoolean | TypeofNESymbol | TypeofNEObject | TypeofNEFunction | TypeofNEHostObject | EQUndefined | EQUndefinedOrNull | NENull | Falsy,
    UndefinedFacts = TypeofNEString | TypeofNENumber | TypeofNEBigInt | TypeofNEBoolean | TypeofNESymbol | TypeofNEObject | TypeofNEFunction | TypeofNEHostObject | EQUndefined | EQUndefinedOrNull | NENull | Falsy | IsUndefined,
    NullFacts = TypeofEQObject | TypeofNEString | TypeofNENumber | TypeofNEBigInt | TypeofNEBoolean | TypeofNESymbol | TypeofNEFunction | TypeofNEHostObject | EQNull | EQUndefinedOrNull | NEUndefined | Falsy | IsNull,
    EmptyObjectStrictFacts = All & ~(EQUndefined | EQNull | EQUndefinedOrNull | IsUndefinedOrNull),
    EmptyObjectFacts = All & ~IsUndefinedOrNull,
    UnknownFacts = All & ~IsUndefinedOrNull,
    AllTypeofNE = TypeofNEString | TypeofNENumber | TypeofNEBigInt | TypeofNEBoolean | TypeofNESymbol | TypeofNEObject | TypeofNEFunction | NEUndefined,
    OrFactsMask = TypeofEQFunction | TypeofNEObject,
    AndFactsMask = All & ~OrFactsMask,
}
[Flags]
internal enum IterationUse : uint
{
    AllowsSyncIterablesFlag = 1 << 0,
    AllowsAsyncIterablesFlag = 1 << 1,
    AllowsStringInputFlag = 1 << 2,
    ForOfFlag = 1 << 3,
    YieldStarFlag = 1 << 4,
    SpreadFlag = 1 << 5,
    DestructuringFlag = 1 << 6,
    PossiblyOutOfBounds = 1 << 7,
    Element = AllowsSyncIterablesFlag,
    Spread = AllowsSyncIterablesFlag | SpreadFlag,
    Destructuring = AllowsSyncIterablesFlag | DestructuringFlag,
    ForOf = AllowsSyncIterablesFlag | AllowsStringInputFlag | ForOfFlag,
    ForAwaitOf = AllowsSyncIterablesFlag | AllowsAsyncIterablesFlag | AllowsStringInputFlag | ForOfFlag,
    YieldStar = AllowsSyncIterablesFlag | YieldStarFlag,
    AsyncYieldStar = AllowsSyncIterablesFlag | AllowsAsyncIterablesFlag | YieldStarFlag,
    GeneratorReturnType = AllowsSyncIterablesFlag,
    AsyncGeneratorReturnType = AllowsAsyncIterablesFlag,
    CacheFlags = AllowsSyncIterablesFlag | AllowsAsyncIterablesFlag | ForOfFlag,
}

internal sealed partial class Checker
{
    internal TypeFacts GetTypeFacts(Type t, TypeFacts mask) => GetTypeFactsWorker(t, mask) & mask;

    internal bool HasTypeFacts(Type t, TypeFacts mask) => GetTypeFacts(t, mask) != 0;

    private TypeFacts GetTypeFactsWorker(Type t, TypeFacts callerOnlyNeeds)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & (TypeFlags.Intersection | TypeFlags.Instantiable)) != 0)
            t = GetBaseConstraintOfType(t) ?? UnknownType;
        var flags = t.Flags;
        if ((flags & (TypeFlags.String | TypeFlags.StringMapping)) != 0)
            return strictNullChecks ? TypeFacts.StringStrictFacts : TypeFacts.StringFacts;
        if ((flags & (TypeFlags.StringLiteral | TypeFlags.TemplateLiteral)) != 0)
        {
            var isEmpty = (flags & TypeFlags.StringLiteral) != 0 && GetStringLiteralValue(t) == "";
            if (strictNullChecks)
                return isEmpty ? TypeFacts.EmptyStringStrictFacts : TypeFacts.NonEmptyStringStrictFacts;
            return isEmpty ? TypeFacts.EmptyStringFacts : TypeFacts.NonEmptyStringFacts;
        }
        if ((flags & (TypeFlags.Number | TypeFlags.Enum)) != 0)
            return strictNullChecks ? TypeFacts.NumberStrictFacts : TypeFacts.NumberFacts;
        if ((flags & TypeFlags.NumberLiteral) != 0)
        {
            var isZero = GetNumberLiteralValue(t) == 0;
            if (strictNullChecks)
                return isZero ? TypeFacts.ZeroNumberStrictFacts : TypeFacts.NonZeroNumberStrictFacts;
            return isZero ? TypeFacts.ZeroNumberFacts : TypeFacts.NonZeroNumberFacts;
        }
        if ((flags & TypeFlags.BigInt) != 0)
            return strictNullChecks ? TypeFacts.BigIntStrictFacts : TypeFacts.BigIntFacts;
        if ((flags & TypeFlags.BigIntLiteral) != 0)
        {
            var isZero = IsZeroBigInt(t);
            if (strictNullChecks)
                return isZero ? TypeFacts.ZeroBigIntStrictFacts : TypeFacts.NonZeroBigIntStrictFacts;
            return isZero ? TypeFacts.ZeroBigIntFacts : TypeFacts.NonZeroBigIntFacts;
        }
        if ((flags & TypeFlags.Boolean) != 0)
            return strictNullChecks ? TypeFacts.BooleanStrictFacts : TypeFacts.BooleanFacts;
        if ((flags & TypeFlags.BooleanLike) != 0)
        {
            var isFalse = t == falseType || t == regularFalseType;
            if (strictNullChecks)
                return isFalse ? TypeFacts.FalseStrictFacts : TypeFacts.TrueStrictFacts;
            return isFalse ? TypeFacts.FalseFacts : TypeFacts.TrueFacts;
        }
        if ((flags & TypeFlags.Object) != 0)
        {
            var possibleFacts = strictNullChecks
                ? TypeFacts.EmptyObjectStrictFacts | TypeFacts.FunctionStrictFacts | TypeFacts.ObjectStrictFacts
                : TypeFacts.EmptyObjectFacts | TypeFacts.FunctionFacts | TypeFacts.ObjectFacts;
            if ((callerOnlyNeeds & possibleFacts) == 0)
                return TypeFacts.None;
            if ((t.ObjectFlags & ObjectFlags.Anonymous) != 0 && IsEmptyObjectType(t))
                return strictNullChecks ? TypeFacts.EmptyObjectStrictFacts : TypeFacts.EmptyObjectFacts;
            if (IsFunctionObjectType(t))
                return strictNullChecks ? TypeFacts.FunctionStrictFacts : TypeFacts.FunctionFacts;
            return strictNullChecks ? TypeFacts.ObjectStrictFacts : TypeFacts.ObjectFacts;
        }
        if ((flags & TypeFlags.Void) != 0)
            return TypeFacts.VoidFacts;
        if ((flags & TypeFlags.Undefined) != 0)
            return TypeFacts.UndefinedFacts;
        if ((flags & TypeFlags.Null) != 0)
            return TypeFacts.NullFacts;
        if ((flags & TypeFlags.ESSymbolLike) != 0)
            return strictNullChecks ? TypeFacts.SymbolStrictFacts : TypeFacts.SymbolFacts;
        if ((flags & TypeFlags.NonPrimitive) != 0)
            return strictNullChecks ? TypeFacts.ObjectStrictFacts : TypeFacts.ObjectFacts;
        if ((flags & TypeFlags.Never) != 0)
            return TypeFacts.None;
        if ((flags & TypeFlags.Union) != 0)
        {
            var facts = TypeFacts.None;
            foreach (var u in t.Types())
                facts |= GetTypeFactsWorker(u, callerOnlyNeeds);
            return facts;
        }
        if ((flags & TypeFlags.Intersection) != 0)
            return GetIntersectionTypeFacts(t, callerOnlyNeeds);
        return TypeFacts.UnknownFacts;
    }

    private TypeFacts GetIntersectionTypeFacts(Type t, TypeFacts callerOnlyNeeds)
    {
        var ignoreObjects = MaybeTypeOfKind(t, TypeFlags.Primitive);
        var oredFacts = TypeFacts.None;
        var andedFacts = TypeFacts.All;
        foreach (var u in t.Types())
        {
            if (!(ignoreObjects && (u.Flags & TypeFlags.Object) != 0))
            {
                var f = GetTypeFactsWorker(u, callerOnlyNeeds);
                oredFacts |= f;
                andedFacts &= f;
            }
        }
        return oredFacts & TypeFacts.OrFactsMask | andedFacts & TypeFacts.AndFactsMask;
    }

    private bool IsFunctionObjectType(Type t)
    {
        if ((t.ObjectFlags & ObjectFlags.EvolvingArray) != 0)
            return false;
        var resolved = ResolveStructuredTypeMembers(t);
        return resolved.Signatures is { Count: > 0 } || resolved.Members?.Get("bind") is not null && IsTypeSubtypeOf(t, globalFunctionType);
    }

    internal Type GetTypeWithFacts(Type t, TypeFacts include) => FilterType(t, u => HasTypeFacts(u, include));

    internal Type GetAdjustedTypeWithFacts(Type t, TypeFacts facts)
    {
        var reduced = RecombineUnknownType(GetTypeWithFacts(strictNullChecks && (t.Flags & TypeFlags.Unknown) != 0 ? unknownUnionType : t, facts));
        if (strictNullChecks)
        {
            switch (facts)
            {
                case TypeFacts.NEUndefined:
                    return RemoveNullableByIntersection(reduced, TypeFacts.EQUndefined, TypeFacts.EQNull, TypeFacts.IsNull, NullType);
                case TypeFacts.NENull:
                    return RemoveNullableByIntersection(reduced, TypeFacts.EQNull, TypeFacts.EQUndefined, TypeFacts.IsUndefined, UndefinedType);
                case TypeFacts.NEUndefinedOrNull:
                case TypeFacts.Truthy:
                    return MapType(reduced, u => HasTypeFacts(u, TypeFacts.EQUndefinedOrNull) ? GetGlobalNonNullableTypeInstantiation(u) : u)!;
            }
        }
        return reduced;
    }

    private Type RemoveNullableByIntersection(Type t, TypeFacts targetFacts, TypeFacts otherFacts, TypeFacts otherIncludesFacts, Type otherType)
    {
        var facts = GetTypeFacts(t, TypeFacts.EQUndefined | TypeFacts.EQNull | TypeFacts.IsUndefined | TypeFacts.IsNull);
        if ((facts & targetFacts) == 0)
            return t;
        var emptyAndOtherUnion = GetUnionType([emptyObjectType, otherType]);
        return MapType(t, u =>
        {
            if (HasTypeFacts(u, targetFacts))
            {
                if ((facts & otherIncludesFacts) == 0 && HasTypeFacts(u, otherFacts))
                    return GetIntersectionType([u, emptyAndOtherUnion]);
                return GetIntersectionType([u, emptyObjectType]);
            }
            return u;
        })!;
    }

    private Type RecombineUnknownType(Type t) => t == unknownUnionType ? UnknownType : t;

    internal Type GetGlobalNonNullableTypeInstantiation(Type t)
    {
        var alias = getGlobalNonNullableTypeAliasOrNil();
        if (alias is not null)
            return GetTypeAliasInstantiation(alias, [t], null);
        return GetIntersectionType([t, emptyObjectType]);
    }
}
