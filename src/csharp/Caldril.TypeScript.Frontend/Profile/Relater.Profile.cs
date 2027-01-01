// The profile's assignability relation, ProfileAssignable (phase-3/03-profile.md section 3;
// 14-owner-decisions-2026-11-26.md item 12; 21-profile-assignable.md). Our own code over the
// translated relater. Variances are measured by getVariancesWorker in Checking/Relater.cs
// (microsoft/TypeScript revision 502a981, tsc/internal/checker/relater.go) under each profile
// relation. Copyright (c) Microsoft Corporation for that function. Licensed under the
// Apache License, Version 2.0. Modified: translated to C# with relation-specific state.
//
// ProfileAssignable is upstream's assignable relation with these rules more, each of which refuses
// a conversion TypeScript accepts:
// - MethodParameters: a method's parameters relate contravariantly, as a function type's do; no
//   bivariance for MethodDeclaration, MethodSignature or Constructor targets (strictVariance in
//   compareSignaturesRelated). The callback rule (SignatureCheckMode.Callback) is unchanged.
// - WritableArrays: Array<T> is invariant in T, and a tuple relates to no writable array.
//   ReadonlyArray<T> stays covariant.
// - WritableTuples: a writable tuple's elements relate invariantly. Readonly tuples stay covariant.
// - NumericEnums: `number` is not assignable to a numeric enum or its members; an enum is a closed
//   set of named constants (14, item 57; phase-3/28-enums-statics-accessors.md). A numeric literal
//   whose value is a member's stays assignable to it, as upstream relates it.
// - AnyValues: a value of `any` is known to be nothing, as a value of `unknown` is: `any` relates to
//   the two of them alone. One that enters a typed place by itself is tested there instead
//   (Profiling/TypedPlaces.cs); nothing can test it where it is inside another type.
// - NativeInterfaces: an interface the host implements is nominal (section 8.9).
//
// Polymorphic `this` is exempt (14, item 21): a method parameter whose declared type names `this`
// (`same(other: this)`) relates as upstream relates it, bivariantly, so a subclass with such a
// method, or with fluent methods, stays assignable to its base. Each other parameter of the method
// is still related strictly.
//
// One exception keeps array literals usable: a fresh array or tuple literal (ObjectFlags.ArrayLiteral)
// has no other reference to it, so it relates covariantly, as upstream's relation does, to a
// writable array or tuple: `const shapes: Shape[] = [new Circle()]` holds. A variable holding the
// literal has the widened, regular type, so `const shapes: Shape[] = circles` does not.
//
// The relation is separate from upstream's five, so the checker's own types (inference, overload
// choice, subtype reduction) stay upstream's: the profile stage's detector relates again, under
// this relation, what the checker related as assignable (Profiling/Detectors/ProfileRelationDetector.cs). Each
// rule supplies only the comparison policies it changes.
//
//
// A relation exists per set of rules: ProfileRules.All is the profile's; a relation of one rule
// names the rule that refuses a conversion. Each has its own cache, and its
// own variances: a type parameter used in a method parameter is covariant under upstream's
// relation (bivariant parameters) and contravariant or invariant under the profile's.

using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Projects;

namespace Caldril.TypeScript.Frontend.Checking;

[Flags]
internal enum ProfileRules : uint
{
    None = 0,
    MethodParameters = 1 << 0,
    WritableArrays = 1 << 1,
    WritableTuples = 1 << 2,
    NumericEnums = 1 << 3,
    WritableMembers = 1 << 4, // Annotation proofs also check writes through fields and index signatures.
    NativeInterfaces = 1 << 5,
    HeldLiterals = 1 << 6, // No exception for a literal's array: something else may hold it by now.
    AnyValues = 1 << 7,
    ReadonlyDictionaries = 1 << 8,
    All = ReadonlyDictionaries | AnyValues | MethodParameters | WritableArrays | WritableTuples | NumericEnums | NativeInterfaces,
}

internal sealed partial class Checker
{
    private readonly List<VarianceFlags> invariantArrayVariances = [VarianceFlags.Invariant];
    private readonly Dictionary<ProfileRules, Relation> profileRelations = [];

    // Only the profile requests this relation. Keep each rule set's cached
    // answers and variance measurements separate from ordinary assignability.
    private Relation ProfileRelation(ProfileRules rules)
    {
        if (!profileRelations.TryGetValue(rules, out var relation))
        {
            var tuples = (rules & ProfileRules.WritableTuples) != 0;
            relation = new Relation(RelationKind.Assignable)
            {
                AllowNumberToEnum = (rules & ProfileRules.NumericEnums) == 0,
                AllowAnySource = (rules & ProfileRules.AnyValues) == 0,
                SameIdentity = (rules & ProfileRules.NativeInterfaces) != 0 ? KeepsNativeIdentity : null,
                KeepsFreshness = target => target.Distributed().Any(member => IsNativeInterfaceType(member) && TakesEntries(member)),
                SameValues = AreProfileJsonValues,
                CheckWrites = (rules & ProfileRules.WritableMembers) != 0,
                StrictParameter = (rules & ProfileRules.MethodParameters) != 0 ? StrictMethodParameter : null,
                AliasVariances = GetAliasVariances,
                Variances = (type, owner) => GetProfileVariances(type, owner, rules),
                RelateArrayLiteral = (rules & ProfileRules.HeldLiterals) == 0 ? ProfileFreshArrayLiteralRelatedTo : null,
                RelateArray = (rules & ProfileRules.WritableArrays) != 0 ? ProfileWritableArrayRelatedTo : null,
                RelateDictionary = (rules & ProfileRules.ReadonlyDictionaries) != 0 ? DictionaryRelatedTo : null,
                CompatibleTupleShape = tuples ? CompatibleWritableTupleShape : null,
                CheckTupleWrites = tuples ? IsProfileWritableTupleType : null,
                Stored = StoredType,
            };
            profileRelations[rules] = relation;
        }
        return relation;
    }

    internal Type StoredType(Type type) =>
        IsAwaitedTypeInstantiation(type) && StoredType(UnwrapAwaitedType(type)) is TypeParameter own ?
            GetConstraintOfTypeParameter(own) is { } bound && GetPromisedTypeOfPromise(bound) is not null && GetAwaitedTypeNoAlias(bound) is { } settled ? StoredType(settled) : own :
        (type.Flags & TypeFlags.UnionOrIntersection) == 0 || !type.Types().Any(member => StoredType(member) != member) ? type :
        (type.Flags & TypeFlags.Union) != 0 ? GetUnionType([.. type.Types().Select(StoredType)]) :
        GetIntersectionType([.. type.Types().Select(StoredType)]);

    // Section 8.9. A native interface is nominal: only a handle of the interface, or of one that
    // extends it, is a value of it, and a handle is viewed as no other object type except the empty one.
    // An interface with a string index signature alone also takes an object literal, which is copied into
    // it; a dictionary only at a native call (NativeEntriesGiven).
    private bool KeepsNativeIdentity(Type source, Type target) =>
        source.Symbol == target.Symbol && source.Symbol is not null || IsNativeInterfaceType(source) && ExtendsNative(source, target) ||
        IsNativeInterfaceType(target) && !IsNativeInterfaceType(source) && TakesEntries(target) &&
            (source.ObjectFlags & ObjectFlags.FreshLiteral) != 0 ||
        !IsNativeInterfaceType(target) &&
        (!IsNativeInterfaceType(source) || IsEmptyObjectType(target));

    // TypeScript has every value but an absent one for a subtype of an interface without members, so the union of a
    // handle of such a native interface with a string would be the interface alone. The host's object is neither.
    private bool IsApartFromMemberless(Type source, Type target) => IsNativeInterfaceType(target) && IsEmptyObjectType(target) && !KeepsNativeIdentity(source, target);

    // TypeScript has an object type for a subtype of a class with the same members, so that `z ?? instance` would be the class.
    // What z holds need not be an instance of it: the instance is one of z's type instead, or the union has both.
    // spec: TS-ASSIGN-016(5), TS-SYNTAX-014(13)
    private bool IsNoInstance(Type source, Type target) => (source.Flags & TypeFlags.Object) != 0 && (source.ObjectFlags & ObjectFlags.Mapped) == 0 &&
        (GetTargetType(source).ObjectFlags & ObjectFlags.Class) == 0 && (GetTargetType(target).ObjectFlags & ObjectFlags.Class) != 0 && !IsProfileDate(source);

    // An instance of a class of another project beside an object with some of its members: the project's module does not list
    // the object's type for the class, so the union keeps both, and each is read as what it is.
    // spec: TS-ASSIGN-016(5)
    private bool IsLinkedInstance(Type source, Type target) => (target.Flags & TypeFlags.Object) != 0 && (target.ObjectFlags & ObjectFlags.Mapped) == 0 &&
        (GetTargetType(source).ObjectFlags & ObjectFlags.Class) != 0 && (GetTargetType(target).ObjectFlags & ObjectFlags.Class) == 0 && !IsEmptyObjectType(target) &&
        source.Symbol?.ValueDeclaration is { } declaration && Ast.Utilities.GetSourceFileOfNode(declaration) is { IsDeclarationFile: true } file && file != Library.ProfileLibrary.Instance.File &&
        !Lists(source, target);

    private bool Lists(Type @class, Type target) =>
        @class.Symbol?.ValueDeclaration is { } declaration && Checker.GetImplementsHeritageClauseElements(declaration).Any(listed => HasBaseType(GetTypeFromTypeNode(listed), GetTargetType(target))) ||
        GetBaseTypes(GetTargetType(@class)).Any(parent => Lists(parent, target));

    // A malformed declaration can extend itself; the checker reports it and gives it no such base.
    internal bool ExtendsNative(Type source, Type target) => IsNativeInterfaceType(target) &&
        GetBaseTypesOf(source).Any(@base => @base.Symbol == target.Symbol || ExtendsNative(@base, target));

    // Whether the interface's one member is an index signature with string keys.
    private bool HoldsEntries(Type native) => GetPropertiesOfType(native).Count == 0 &&
        GetIndexInfosOfType(native) is [{ KeyType: var key }] && key == StringType;

    // Whether such an interface also declares how the host makes it from an object's entries:
    // 'fromEntries(entries: readonly (readonly [string, V])[]): Name' among its static members.
    internal bool TakesEntries(Type native) => HoldsEntries(native) && NativeStatics.FromEntries(native.Symbol) is { } method &&
        GetSignatureFromDeclaration(method) is var signature && signature.Parameters is [var entries] && !signature.HasRestParameter() &&
        (method.Parameters()[0].QuestionTokenSlot is null) && GetTypeOfSymbol(entries) is var list && IsArrayType(list) &&
        GetTypeArguments(list)[0] is var entry && IsTupleType(entry) && entry.TargetTupleType().CombinedFlags == ElementFlags.Required &&
        GetTypeArguments(entry) is [var key, var value] && key == StringType && IsTypeIdenticalTo(value, EntryValue(native)) &&
        IsTypeIdenticalTo(GetReturnTypeOfSignature(signature), native);

    private Type EntryValue(Type native) => GetNonNullableType(GetIndexInfosOfType(native)[0].ValueType);

    // The declaration that would let the object be converted, where only that is missing.
    internal string? MissingFromEntries(Type source, Type target)
    {
        var native = target.Distributed().FirstOrDefault(member => IsNativeInterfaceType(member) && HoldsEntries(member) && !TakesEntries(member));
        if (native is null || !source.Distributed().Any(member => (member.ObjectFlags & ObjectFlags.ObjectLiteral) != 0 || GetDictionaryIndex(member) is not null))
            return null;
        var name = native.Symbol!.Name;
        return $"To make a '{name}' from an object literal, declare its conversion beside the interface, with the same tags: " +
            $"'export declare const {name}: {{ fromEntries(entries: readonly (readonly [string, {TypeToString(EntryValue(native))}])[]): {name}; }};'.";
    }

    // A dictionary passed by itself to a native method is copied at the call (CheckerTypes.NativeEntries.cs):
    // the argument's type with the interface that takes its entries in the dictionary's place.
    internal Type NativeEntriesGiven(Node argument, Type source, Type target)
    {
        var native = target.Distributed().FirstOrDefault(member => IsNativeInterfaceType(member) && TakesEntries(member));
        if (native is null || !IsNativeArgument(argument))
            return source;
        return GetUnionType([.. source.Distributed().Select(member =>
            !IsNativeInterfaceType(member) && GetDictionaryIndex(member) is { } index && IsTypeProfileAssignableTo(index.ValueType, Entry(native)) ? native : member)]);

        Type Entry(Type type) => GetOptionalType(GetIndexInfosOfType(type)[0].ValueType, isProperty: false);
    }

    // Whether an expression is one argument, by itself, of a call of a native interface's method or static,
    // for a parameter of its own: the arguments of a rest parameter are one array.
    internal bool IsNativeArgument(Node expression)
    {
        while (expression.Parent is { Kind: Kind.ParenthesizedExpression } outer)
            expression = outer;
        return expression.Parent is { Kind: Kind.CallExpression } call && call.ArgumentsList is { } arguments && arguments.Contains(expression) &&
            arguments.All(static argument => argument.Kind != Kind.SpreadElement) &&
            GetResolvedSignatureAt(call).Declaration is { Kind: Kind.MethodSignature, Parent: { } owner } method &&
            arguments.TakeWhile(argument => argument != expression).Count() < method.Parameters().Count(static parameter => parameter.DotDotDotTokenSlot is null) &&
            (owner.Kind == Kind.InterfaceDeclaration ? NativeInterface.Is(owner.Symbol()) : NativeStatics.IsOwner(owner));
    }

    private static bool IsNativeInterfaceType(Type type) =>
        (type.Flags & TypeFlags.Object) != 0 && Projects.NativeInterface.Is(type.Symbol);

    // Section 4. Mutable aliases must agree about positions which may be
    // omitted or repeated. Fixed arity and readonly targets use the usual checks.
    private static bool CompatibleWritableTupleShape(Type source, Type target) =>
        target.TargetTupleType().Readonly ||
        !IsVariablePositionTuple(source) && !IsVariablePositionTuple(target) ||
        IsTupleType(source) && source.TargetTupleType().ElementInfos.Select(info => info.Flags)
            .SequenceEqual(target.TargetTupleType().ElementInfos.Select(info => info.Flags));

    // ProfileAssignable.
    internal bool IsTypeProfileAssignableTo(Type source, Type target, ProfileRules rules = ProfileRules.All) => IsTypeRelatedTo(source, target, ProfileRelation(rules));

    // Exempt parameters declared with polymorphic `this` on either side.
    // The receiver itself is strict, as are all other method parameters.
    private static bool StrictMethodParameter(Signature source, Signature target, int? position) =>
        !IsFunctionMember(target) && (position is not int i || !DeclaresThisType(source, i) && !DeclaresThisType(target, i));

    // No program calls a function's own members (Wording.FunctionMember), so they relate as TypeScript relates them.
    private static bool IsFunctionMember(Signature signature) =>
        signature.Declaration?.Symbol() is { } member && Library.RuntimeSymbols.Instance.IsFunctionMember(member);

    private static bool DeclaresThisType(Signature signature, int position)
    {
        var parameters = signature.Parameters;
        if (parameters.Count == 0 || position >= parameters.Count && !signature.HasRestParameter())
            return false;
        return parameters[Math.Min(position, parameters.Count - 1)].ValueDeclaration?.Type() is { } type && NamesThisType(type);
    }

    private static bool NamesThisType(Node typeNode)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return typeNode.Kind == Kind.ThisType || typeNode.Children.Any(NamesThisType);
    }

    // A reference to the global Array type, which the profile treats as writable. Without a
    // ReadonlyArray declaration the checker uses Array for readonly arrays too (globalReadonlyArrayType
    // is globalArrayType), and the profile then has no readonly array: every array is invariant.
    internal bool IsProfileWritableArrayType(Type t) => (t.ObjectFlags & ObjectFlags.Reference) != 0 && t.Target() == globalArrayType;

    private static bool IsProfileWritableTupleType(Type t) => IsTupleType(t) && !t.TargetTupleType().Readonly;

    // getVariances under a profile relation: arrays and tuples are known, as upstream's are, but a
    // writable array or tuple is invariant under its rule.
    private List<VarianceFlags> GetProfileVariances(Type t, Relation relation, ProfileRules rules)
    {
        if (t == globalArrayType)
            return (rules & ProfileRules.WritableArrays) != 0 ? invariantArrayVariances : arrayVariances;
        if (t == globalReadonlyArrayType)
            return arrayVariances;
        if ((t.ObjectFlags & ObjectFlags.Tuple) != 0)
            return (rules & ProfileRules.WritableTuples) != 0 && !t.AsTupleType().Readonly ? invariantArrayVariances : arrayVariances;
        return GetVariancesWorker(t.Symbol!, t.AsInterfaceType()!.TypeParameters(), relation);
    }

    // The fresh-literal exception, in isRelatedTo before the structured comparison: a fresh,
    // writable array or tuple literal relates to a writable array or tuple covariantly, as under
    // upstream's relation. A failure falls through to the profile's comparison, which fails too
    // (it is stricter) and reports the error in the source's own terms. Nothing is cached for the
    // literal: an array target relates element types, a tuple target the readonly forms of both
    // tuples, whose cache entries mean the same under any source.
    private Ternary ProfileFreshArrayLiteralRelatedTo(Relater relater, Type source, Type target)
    {
        if (!IsProfileWritableArrayType(source) && !IsProfileWritableTupleType(source))
            return Ternary.False;
        if (IsProfileWritableArrayType(target))
            return relater.IsRelatedTo(ProfileElementTypeOf(source), GetTypeArguments(target)[0], RecursionFlags.Both, false);
        if (IsProfileWritableTupleType(target) && IsTupleType(source))
            return relater.IsRelatedTo(ReadonlyTupleOf(source), ReadonlyTupleOf(target), RecursionFlags.Both, false);
        return Ternary.False;
    }

    // structuredTypeRelatedTo's branch for a tuple (or, without ReadonlyArray, any array or tuple)
    // related to an array, when the target is a writable array: element types relate both ways.
    // In the invariant case upstream compares covariantly first, so that the error elaborates the
    // covariant check when that is the one failing; this does the same.
    private Ternary? ProfileWritableArrayRelatedTo(Relater relater, Type source, Type target, bool reportErrors)
    {
        if (!IsProfileWritableArrayType(target))
            return null;
        // TS-PATTERN-019(26): through a writable array a tuple could change its length, or
        // hold an element at a position of another type.
        if (IsTupleType(source))
            return Ternary.False;
        var sourceElement = ProfileElementTypeOf(source);
        var targetElement = GetTypeArguments(target)[0];
        var result = relater.IsRelatedTo(sourceElement, targetElement, RecursionFlags.Both, reportErrors);
        if (result != Ternary.False && !AreProfileJsonValues(sourceElement, targetElement))
            result &= relater.IsRelatedTo(targetElement, sourceElement, RecursionFlags.Both, reportErrors);
        return result;
    }

    // The element type of an array, or of a tuple as its base array type has it (upstream's
    // resolveTupleTypeMembers): the union of its elements, a variadic element by its own elements.
    // Not the number index type, which the profile's library may not declare. A union (which
    // structuredTypeRelatedTo's array branch admits) has its constituents' element types; anything
    // else, which that branch does not admit, has `unknown`, which no element type is invariant with.
    private Type ProfileElementTypeOf(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.Union) != 0)
            return GetUnionType([.. t.Types().Select(ProfileElementTypeOf)]);
        if (IsArrayType(t))
            return GetTypeArguments(t)[0];
        if (!IsTupleType(t))
            return UnknownType;
        var infos = t.TargetTupleType().ElementInfos;
        var elements = GetElementTypes(t);
        var types = new List<Type>(elements.Count);
        for (var i = 0; i < elements.Count; i++)
            types.Add((infos[i].Flags & ElementFlags.Variadic) != 0 ? GetIndexedAccessType(elements[i], NumberType) : elements[i]);
        return GetUnionType(types);
    }

    internal static bool IsVariablePositionTuple(Type type) => IsTupleType(type) &&
        (type.TargetTupleType().CombinedFlags & ElementFlags.NonRequired) != 0;

    private Type ReadonlyTupleOf(Type t) =>
        t.TargetTupleType().Readonly ? t : CreateTupleTypeEx([.. GetElementTypes(t)], [.. t.TargetTupleType().ElementInfos], true);
}
