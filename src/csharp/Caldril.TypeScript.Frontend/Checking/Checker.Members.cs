// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// getPropertiesOfType, getPropertiesOfObjectType, getPropertiesOfUnionOrIntersectionType,
// getPropertyOfType, getPropertyOfTypeEx, getDeclaredPropertyOfResolvingType,
// propagateResolvedDeclaredMembers, getValueMemberOfResolvedObjectType,
// getTypeOfPropertyOfType, getSignaturesOfType, getSignaturesOfStructuredType,
// getIndexInfosOfType, getIndexInfosOfStructuredType, getIndexInfoOfType, getIndexTypeOfType,
// getIndexTypeOfTypeEx, getApplicableIndexInfo, getApplicableIndexInfoForName,
// findApplicableIndexInfo, isApplicableIndexType, resolveStructuredTypeMembers,
// resolveObjectTypeMembers, createMemberLayout (as the member order of resolveObjectTypeMembers),
// resolveAnonymousTypeMembers, createInstantiatedSymbolTable, instantiateSymbol,
// resolveMappedTypeMembers, getTypeOfMappedSymbol, getLowerBoundOfKeyType,
// resolveUnionTypeMembers, getArrayMemberCallSignatures, isArrayOrTupleSymbol,
// isReadonlyArraySymbol, getUnionSignatures, combineUnionOrIntersectionMemberSignatures,
// combineUnionOrIntersectionParameters, combineUnionOrIntersectionThisParam,
// resolveIntersectionTypeMembers, appendSignatures, appendIndexInfo, findMixins,
// includeMixinType, getPropertyOfObjectType, getPropertyOfUnionOrIntersectionType,
// getUnionOrIntersectionProperty, createUnionOrIntersectionProperty, getTargetSymbol,
// isPrototypeProperty, hasCommonDeclaration, createSymbolWithType, getApparentType,
// getApparentTypeWorker, getApparentTypeOfMappedType, getResolvedApparentTypeOfMappedType,
// getApparentTypeOfIntersectionType, getReducedType, getReducedTypeWorker,
// isMappingOfSameObjectType, somePropertyReducesToNever, getReducedUnionType,
// isNeverReducedProperty, getReducedApparentType, isDiscriminantWithNeverType,
// isConflictingPrivateProperty, getTypeArguments, getEffectiveTypeArguments,
// getMinTypeArgumentCount, hasTypeParameterDefault, fillMissingTypeArguments,
// getDefaultTypeArgumentType, getDefaultFromTypeParameter, getResolvedTypeParameterDefault,
// getDefaultOrUnknownFromTypeParameter, getNamedMembers, isNamedMember, symbolIsValue,
// symbolIsValueEx.
// From tsc/internal/checker/utilities.go: sortSymbols, isReservedMemberName,
// getDeclarationModifierFlagsFromSymbol, getDeclarationModifierFlagsFromSymbolEx.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The eager member table doubles as the cache of
// declared members available during base instantiation.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    internal IReadOnlyList<Symbol> GetPropertiesOfType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        t = GetReducedApparentType(t);
        if ((t.Flags & TypeFlags.UnionOrIntersection) != 0)
            return GetPropertiesOfUnionOrIntersectionType(t);
        return GetPropertiesOfObjectType(t);
    }

    internal IReadOnlyList<Symbol> GetPropertiesOfObjectType(Type t)
    {
        if ((t.Flags & TypeFlags.Object) != 0)
            return ResolveStructuredTypeMembers(t).GetProperties();
        return [];
    }

    private List<Symbol> GetPropertiesOfUnionOrIntersectionType(Type t)
    {
        var d = (UnionOrIntersectionType)t;
        if (d.ResolvedProperties is null)
        {
            var check = new HashSet<string>(StringComparer.Ordinal);
            var props = new List<Symbol>();
            IReadOnlyList<Type> types = d.TypeList;
            if ((t.Flags & TypeFlags.Union) != 0)
            {
                Type? smallestType = null;
                var smallestPropertyCount = 0;
                foreach (var current in d.TypeList)
                {
                    if (GetIndexInfosOfType(current).Count == 0)
                    {
                        var count = GetPropertiesOfType(current).Count;
                        if (smallestType is null || count < smallestPropertyCount)
                        {
                            smallestType = current;
                            smallestPropertyCount = count;
                            if (count == 0)
                                break;
                        }
                    }
                }
                if (smallestType is not null)
                    types = [smallestType];
            }
            foreach (var current in types)
            {
                foreach (var prop in GetPropertiesOfType(current))
                {
                    if (check.Add(prop.Name))
                    {
                        var combinedProp = GetPropertyOfUnionOrIntersectionType(t, prop.Name, (t.Flags & TypeFlags.Intersection) != 0);
                        if (combinedProp is not null)
                            props.Add(combinedProp);
                    }
                }
            }
            d.ResolvedProperties = props;
        }
        return d.ResolvedProperties;
    }

    public Symbol? GetPropertyOfType(Type t, string name) => GetPropertyOfTypeEx(t, name, false, false);

    // Return the symbol for the property with the given name in the given type. Creates synthetic union properties when
    // necessary, maps primitive types and type parameters are to their apparent types, and augments with properties from
    // Object and Function as appropriate.
    internal Symbol? GetPropertyOfTypeEx(Type t, string name, bool skipObjectFunctionPropertyAugment, bool includeTypeOnlyMembers)
    {
        t = GetReducedApparentType(t);
        if ((t.Flags & TypeFlags.Object) != 0)
        {
            if ((t.ObjectFlags & ObjectFlags.MembersResolved) == 0 && resolvingObjectTypeStack.Count != 0 &&
                GetDeclaredPropertyOfResolvingType(t, name) is { } early)
                return early;
            var resolved = ResolveStructuredTypeMembers(t);
            var symbol = resolved.Members?.Get(name);
            // A module's members may point straight through an export type *.
            // A qualified type query may still refer to that declaration.
            if (symbol is not null && !includeTypeOnlyMembers && t.Symbol is { } module &&
                (module.Flags & SymbolFlags.ValueModule) != 0 &&
                ModuleSymbolLinksOf(module).TypeOnlyExportStarMap?.ContainsKey(name) == true)
                return null;
            if (symbol is not null && SymbolIsValueEx(symbol, includeTypeOnlyMembers))
                return symbol;
            if (skipObjectFunctionPropertyAugment)
                return null;
            Type? functionType = null;
            if (t == anyFunctionType)
                functionType = globalFunctionType;
            else if (resolved.CallSignatures().Count != 0)
                functionType = globalCallableFunctionType;
            else if (resolved.ConstructSignatures().Count != 0)
                functionType = globalNewableFunctionType;
            if (functionType is not null)
            {
                symbol = GetPropertyOfObjectType(functionType, name);
                if (symbol is not null)
                    return symbol;
            }
            return GetPropertyOfObjectType(globalObjectType, name);
        }
        if ((t.Flags & TypeFlags.Intersection) != 0)
        {
            var prop = GetPropertyOfUnionOrIntersectionType(t, name, true);
            if (prop is not null)
                return prop;
            if (!skipObjectFunctionPropertyAugment)
                return GetPropertyOfUnionOrIntersectionType(t, name, skipObjectFunctionPropertyAugment);
            return null;
        }
        if ((t.Flags & TypeFlags.Union) != 0)
            return GetPropertyOfUnionOrIntersectionType(t, name, skipObjectFunctionPropertyAugment);
        return null;
    }

    private static (Symbol? Symbol, bool Ok) GetValueMemberOfResolvedObjectType(Type t, string name, bool skipObjectFunctionPropertyAugment)
    {
        if (t.Flags != TypeFlags.Object || (t.ObjectFlags & (ObjectFlags.Mapped | ObjectFlags.MembersResolved)) != ObjectFlags.MembersResolved ||
            t.Symbol is not null && (t.Symbol.Flags & SymbolFlags.ValueModule) != 0)
            return (null, false);
        var prop = ((StructuredType)t).Members?.Get(name);
        if (prop is null)
            return (null, skipObjectFunctionPropertyAugment);
        return (prop, (prop.Flags & SymbolFlags.Value) != 0);
    }

    internal Type? GetTypeOfPropertyOfType(Type t, string name) =>
        GetPropertyOfType(t, name) is { } prop ? GetTypeOfSymbol(prop) : null;

    public IReadOnlyList<Signature> GetSignaturesOfType(Type t, SignatureKind kind) => GetSignaturesOfStructuredType(GetReducedApparentType(t), kind);

    private IReadOnlyList<Signature> GetSignaturesOfStructuredType(Type t, SignatureKind kind)
    {
        if ((t.Flags & TypeFlags.StructuredType) == 0 || (t.ObjectFlags & (ObjectFlags.Mapped | ObjectFlags.ReverseMapped)) != 0)
            return [];
        var resolved = ResolveStructuredTypeMembers(t);
        if (resolved.Signatures is null)
            return [];
        return kind == SignatureKind.Call ? resolved.CallSignatures() : resolved.ConstructSignatures();
    }

    internal IReadOnlyList<IndexInfo> GetIndexInfosOfType(Type t) => GetIndexInfosOfStructuredType(GetReducedApparentType(t));

    private IReadOnlyList<IndexInfo> GetIndexInfosOfStructuredType(Type t) =>
        (t.Flags & TypeFlags.StructuredType) != 0 ? ResolveStructuredTypeMembers(t).GetIndexInfos() : [];

    internal IndexInfo? GetIndexInfoOfType(Type t, Type keyType) => FindIndexInfo(GetIndexInfosOfType(t), keyType);

    internal Type? GetIndexTypeOfType(Type t, Type keyType) => GetIndexInfoOfType(t, keyType)?.ValueType;

    internal Type GetIndexTypeOfTypeEx(Type t, Type keyType, Type defaultType) => GetIndexTypeOfType(t, keyType) ?? defaultType;

    internal IndexInfo? GetApplicableIndexInfo(Type t, Type keyType) => FindApplicableIndexInfo(GetIndexInfosOfType(t), keyType);

    internal IndexInfo? GetApplicableIndexInfoForName(Type t, string name)
    {
        var indexInfos = GetIndexInfosOfType(t);
        if (indexInfos.Count == 0)
            return null;
        if (IsLateBoundName(name))
            return FindApplicableIndexInfo(indexInfos, EsSymbolType);
        return FindApplicableIndexInfo(indexInfos, GetStringLiteralType(name));
    }

    internal static bool IsLateBoundName(string name) => name.Length >= 2 && name.StartsWith(InternalSymbolName.Prefix + "@", StringComparison.Ordinal);

    private IndexInfo? FindApplicableIndexInfo(IReadOnlyList<IndexInfo> indexInfos, Type keyType)
    {
        IndexInfo? stringIndexInfo = null;
        IndexInfo? applicableInfo = null;
        List<Type>? applicableTypes = null;
        var isReadonly = true;
        foreach (var info in indexInfos)
        {
            if (info.KeyType == StringType)
            {
                stringIndexInfo = info;
            }
            else if (IsApplicableIndexType(keyType, info.KeyType))
            {
                if (applicableInfo is null)
                    applicableInfo = info;
                else
                    (applicableTypes ??= [applicableInfo.ValueType]).Add(info.ValueType);
                if (!info.IsReadonly)
                    isReadonly = false;
            }
        }
        if (applicableInfo is null)
            return stringIndexInfo is not null && IsApplicableIndexType(keyType, StringType) ? stringIndexInfo : null;
        if (applicableTypes is null)
            return applicableInfo;
        return NewIndexInfo(UnknownType, GetIntersectionType(applicableTypes), isReadonly, null, null);
    }

    private bool IsApplicableIndexType(Type source, Type target) =>
        IsTypeAssignableTo(source, target) ||
        target == StringType && IsTypeAssignableTo(source, NumberType) ||
        target == NumberType && (source == numericStringType || (source.Flags & TypeFlags.StringLiteral) != 0 && JsNumber.IsNumericLiteralName(GetStringLiteralValue(source)));

    internal StructuredType ResolveStructuredTypeMembers(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        ThrowIfCancellationRequested();
        if ((t.ObjectFlags & ObjectFlags.MembersResolved) == 0)
        {
            if ((t.Flags & TypeFlags.Object) != 0)
            {
                if ((t.ObjectFlags & (ObjectFlags.ClassOrInterface | ObjectFlags.Reference)) != 0)
                    ResolveObjectTypeMembers(t);
                else if ((t.ObjectFlags & ObjectFlags.ReverseMapped) != 0)
                    ResolveReverseMappedTypeMembers(t);
                else if ((t.ObjectFlags & ObjectFlags.Anonymous) != 0)
                    ResolveAnonymousTypeMembers(t);
                else if ((t.ObjectFlags & ObjectFlags.Mapped) != 0)
                    ResolveMappedTypeMembers(t);
                else
                    throw new InvalidOperationException("Unhandled case in resolveStructuredTypeMembers");
            }
            else if ((t.Flags & TypeFlags.Union) != 0)
            {
                ResolveUnionTypeMembers(t);
            }
            else if ((t.Flags & TypeFlags.Intersection) != 0)
            {
                ResolveIntersectionTypeMembers(t);
            }
            else
            {
                throw new InvalidOperationException("Unhandled case in resolveStructuredTypeMembers");
            }
        }
        return t.AsStructuredType()!;
    }

    private sealed class ResolvingObjectType(Type type, SymbolTable members)
    {
        internal Type Type { get; } = type;
        internal SymbolTable Members { get; } = members;
        internal IReadOnlyList<Type> BaseTypes { get; set; } = [];
    }

    private readonly Stack<ResolvingObjectType> resolvingObjectTypeStack = new();

    // A base can read a declared property of the derived type through a type
    // argument or a polymorphic 'this'. Re-entering full member resolution here
    // would turn a valid recursive reference into a spurious circularity.
    private Symbol? GetDeclaredPropertyOfResolvingType(Type t, string name)
    {
        foreach (var frame in resolvingObjectTypeStack)
        {
            if (frame.Type != t)
                continue;
            if (frame.Members.Get(name) is { } declared)
                return declared;
            foreach (var baseType in frame.BaseTypes)
                if (GetPropertyOfTypeEx(baseType, name, true, false) is { } inherited && !IsStaticPrivateIdentifierProperty(inherited))
                    return inherited;
            break;
        }
        return null;
    }

    // Instantiations of one type usually have the same names in the same order. Share the
    // index into their property lists. A base type can contribute different names.
    private sealed class MemberTable(OrderedDictionary<string, int>? initial) : SymbolTable, IReadOnlyList<Symbol>
    {
        private OrderedDictionary<string, int>? layout = initial;
        private readonly List<object> entries = new(initial?.Count ?? 0);
        private TypeMapper? mapper;
        private int[]? positions;

        public override int Count => layout is null ? base.Count : entries.Count;
        int IReadOnlyCollection<Symbol>.Count => entries.Count;

        public override Symbol? Get(string name) => layout is null ? base.Get(name) :
            layout.TryGetValue(name, out var index) && index < entries.Count ? this[index] : null;

        // A declared property keeps its source and the id of its copy until
        // it is read. An inherited one uses the same copy as its base.
        public Symbol this[int index]
        {
            get
            {
                var entry = entries[index];
                if (positions is null || positions[index] == 0) return (Symbol)entry;
                var position = positions[index];
                var member = entry is MemberTable parent
                    ? parent[position - 1]
                    : new TransientSymbol((Symbol)entry, position)
                    {
                        CheckFlags = CheckFlags.Instantiated,
                        Target = (Symbol)entry,
                        Mapper = mapper,
                    };
                entries[index] = member;
                positions[index] = 0;
                return member;
            }
        }

        private bool Next(string name) => layout is not null && entries.Count < layout.Count && layout.GetAt(entries.Count).Key == name;

        internal void Add(Symbol symbol)
        {
            if (!Next(symbol.Name)) Set(symbol.Name, symbol);
            entries.Add(symbol);
        }

        internal void AddDeclared(Checker checker, Symbol source, TypeMapper? mapping)
        {
            if (mapping is null || !checker.NeedsInstantiation(source, mapping))
                Add(source);
            else if (Next(source.Name) && (source.Flags & SymbolFlags.Transient) == 0 && checker.ValueSymbolLinksOf(source).NameType is null)
            {
                // The bound declaration stays fixed. A checker-made symbol can change.
                mapper = mapping;
                checker.SymbolCount++;
                var id = Symbol.ReserveIds(1);
                if (id == 0) id = Symbol.ReserveIds(1); // Zero marks a member already made.
                (positions ??= new int[layout!.Count])[entries.Count] = id;
                entries.Add(source);
            }
            else Add(checker.InstantiateMember(source, mapping));
        }

        internal void Inherit(IReadOnlyList<Symbol> inherited, SymbolTable all)
        {
            for (var i = 0; i < inherited.Count; i++)
            {
                if (inherited is MemberTable { positions: not null, layout: not null } parent && parent.positions[i] != 0)
                {
                    var name = parent.layout.GetAt(i).Key;
                    if (all.Get(name) is not null) continue;
                    if (Next(name))
                    {
                        if (IsStaticPrivateIdentifierProperty(parent.Declaration(i))) continue;
                        (positions ??= new int[layout!.Count])[entries.Count] = i + 1;
                        entries.Add(parent);
                        continue;
                    }
                }
                var symbol = inherited[i];
                if (!IsStaticPrivateIdentifierProperty(symbol) && all.Get(symbol.Name) is null)
                    Add(symbol);
            }
        }

        private Symbol Declaration(int index) => entries[index] is MemberTable parent
            ? parent.Declaration(positions![index] - 1) : (Symbol)entries[index];

        public override void Set(string name, Symbol symbol)
        {
            if (layout is not null)
            {
                for (var i = 0; i < entries.Count; i++)
                    base.Set(layout.GetAt(i).Key, this[i]);
                layout = null;
                positions = null;
            }
            base.Set(name, symbol);
        }

        public override IEnumerable<KeyValuePair<string, Symbol>> All() => layout is { } names
            ? this.Select((symbol, i) => new KeyValuePair<string, Symbol>(names.GetAt(i).Key, symbol))
            : base.All();

        public IEnumerator<Symbol> GetEnumerator()
        {
            for (var i = 0; i < entries.Count; i++) yield return this[i];
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private void ResolveObjectTypeMembers(Type t)
    {
        TypeMapper? mapper = null;
        List<Type> typeParameters = [];
        List<Type> typeArguments = [];
        List<Signature>? callSignatures;
        List<Signature>? constructSignatures;
        List<IndexInfo>? indexInfos;
        var source = GetTargetType(t);
        if ((t.ObjectFlags & ObjectFlags.Reference) != 0)
        {
            typeParameters = source.AsInterfaceType()!.AllTypeParameters ?? [];
            typeArguments = [.. GetTypeArguments(t)];
            if (typeArguments.Count == typeParameters.Count - 1)
                typeArguments.Add(t);
        }
        var resolved = ResolveDeclaredMembers(source);
        var identity = typeParameters.Count == typeArguments.Count && typeParameters.SequenceEqual(typeArguments);
        if (identity)
        {
            callSignatures = resolved.DeclaredCallSignatures;
            constructSignatures = resolved.DeclaredConstructSignatures;
            indexInfos = resolved.DeclaredIndexInfos;
        }
        else
        {
            mapper = TypeMapper.NewTypeMapper(typeParameters, typeArguments);
            callSignatures = InstantiateSignatures(resolved.DeclaredCallSignatures, mapper);
            constructSignatures = InstantiateSignatures(resolved.DeclaredConstructSignatures, mapper);
            indexInfos = InstantiateIndexInfos(resolved.DeclaredIndexInfos, mapper);
        }
        var baseTypes = GetBaseTypes(source);
        // The member layout: the declared named members in declaration order, then the members of
        // each base type not already present (createMemberLayout).
        var members = new MemberTable(resolved.MemberLayout);
        var tuple = resolved.DeclaredMembers as TupleMembers;
        var indexed = tuple?.ForReference(this, members, mapper);
        SymbolTable all = indexed is null ? members : indexed;
        foreach (var (id, symbol) in (tuple?.Named ?? resolved.DeclaredMembers ?? EmptySymbols).All())
        {
            if (IsNamedMember(symbol, id) && all.Get(symbol.Name) is null)
                members.AddDeclared(this, symbol, mapper);
        }
        // Publish only the named members to recursive lookups. The completed
        // layout keeps these same symbols, in declaration order.
        var frame = new ResolvingObjectType(t, all);
        resolvingObjectTypeStack.Push(frame);
        try
        {
            IReadOnlyList<Type> instantiatedBaseTypes = baseTypes;
            var thisArgument = typeArguments.Count > 0 ? typeArguments[^1] : null;
            if (baseTypes.Count != 0 && thisArgument is not null)
                instantiatedBaseTypes = [.. baseTypes.Select(baseType => GetTypeWithThisArgument(InstantiateType(baseType, mapper)!, thisArgument, false))];
            frame.BaseTypes = instantiatedBaseTypes;
            foreach (var baseType in instantiatedBaseTypes)
                members.Inherit(GetPropertiesOfType(baseType), all);
            foreach (var instantiatedBaseType in instantiatedBaseTypes)
            {
                callSignatures = [.. callSignatures ?? [], .. GetSignaturesOfType(instantiatedBaseType, SignatureKind.Call)];
                constructSignatures = [.. constructSignatures ?? [], .. GetSignaturesOfType(instantiatedBaseType, SignatureKind.Construct)];
                var inheritedIndexInfos = instantiatedBaseType != AnyType ? GetIndexInfosOfType(instantiatedBaseType) : [anyBaseTypeIndexInfo];
                var current = indexInfos;
                indexInfos = [.. indexInfos ?? [], .. inheritedIndexInfos.Where(info => FindIndexInfo(current, info.KeyType) is null)];
            }
            t.ObjectFlags |= ObjectFlags.MembersResolved;
            var data = t.AsStructuredType()!;
            data.Members = all;
            data.Properties = indexed is null ? members : indexed;
            if (!identity && resolved.MemberLayout is null && members.Count > 1)
            {
                var layout = new OrderedDictionary<string, int>(members.Count, StringComparer.Ordinal);
                foreach (var (name, _) in members.All())
                    layout.Add(name, layout.Count);
                resolved.MemberLayout = layout;
            }
            SetStructuredTypeSignatures(data, callSignatures, constructSignatures, indexInfos);
        }
        finally
        {
            resolvingObjectTypeStack.Pop();
        }
    }

    private void ResolveAnonymousTypeMembers(Type t)
    {
        var d = (ObjectType)t;
        if (d.TargetType is not null)
        {
            SetStructuredTypeMembers(t, null, null, null, null);
            var members = CreateInstantiatedSymbolTable(GetPropertiesOfObjectType(d.TargetType), d.MapperField!);
            var callSignatures = InstantiateSignatures(GetSignaturesOfType(d.TargetType, SignatureKind.Call), d.MapperField!);
            var constructSignatures = InstantiateSignatures(GetSignaturesOfType(d.TargetType, SignatureKind.Construct), d.MapperField!);
            var indexInfos = InstantiateIndexInfos(GetIndexInfosOfType(d.TargetType), d.MapperField!);
            SetStructuredTypeMembers(t, members, callSignatures, constructSignatures, indexInfos);
            return;
        }
        var symbol = GetMergedSymbol(t.Symbol)!;
        if ((symbol.Flags & SymbolFlags.TypeLiteral) != 0)
        {
            SetStructuredTypeMembers(t, null, null, null, null);
            var members = GetMembersOfSymbol(symbol);
            var callSignatures = GetSignaturesOfSymbol(members.Get(InternalSymbolName.Call));
            var constructSignatures = GetSignaturesOfSymbol(members.Get(InternalSymbolName.New));
            var indexInfos = GetIndexInfosOfSymbol(symbol);
            SetStructuredTypeMembers(t, members, callSignatures, constructSignatures, indexInfos);
            return;
        }
        var exports = GetExportsOfSymbol(symbol);
        if (symbol == globalThisSymbol)
        {
            // The profile's library declares Error and its subclasses as classes, where
            // TypeScript's declares an interface and a `var`, which is a member.
            var varsOnly = new SymbolTable();
            foreach (var (_, p) in exports.All())
            {
                if (((p.Flags & SymbolFlags.BlockScoped) == 0 || Library.ProfileLibrary.Instance.IsErrorClass(p)) &&
                    !((p.Flags & SymbolFlags.ValueModule) != 0 && p.Declarations is { Count: > 0 } ds && ds.All(IsAmbientModule)))
                    varsOnly.Set(p.Name, p);
            }
            exports = varsOnly;
        }
        IndexInfo? baseConstructorIndexInfo = null;
        if ((symbol.Flags & SymbolFlags.Class) != 0)
        {
            var classType = GetDeclaredTypeOfClassOrInterface(symbol);
            var baseConstructorType = GetBaseConstructorTypeOfClass(classType);
            if ((baseConstructorType.Flags & (TypeFlags.Object | TypeFlags.Intersection | TypeFlags.TypeVariable)) != 0)
            {
                var baseProps = GetPropertiesOfType(baseConstructorType);
                var current = exports;
                var i = baseProps.ToList().FindIndex(b => IsInheritedMember(current, b));
                if (i >= 0)
                {
                    exports = Clone(exports)!;
                    AddInheritedMembers(exports, [.. baseProps.Skip(i)]);
                }
            }
            else if (baseConstructorType == AnyType)
            {
                baseConstructorIndexInfo = anyBaseTypeIndexInfo;
            }
        }
        SetStructuredTypeMembers(t, exports, null, null, null);
        var infos = new List<IndexInfo>();
        if (exports.Get(InternalSymbolName.Index) is { } indexSymbol)
        {
            infos = GetIndexInfosOfIndexSymbol(indexSymbol, [.. exports.All().Select(static pair => pair.Value)]);
        }
        else
        {
            if (baseConstructorIndexInfo is not null)
                infos.Add(baseConstructorIndexInfo);
            if ((symbol.Flags & SymbolFlags.Enum) != 0 && ((GetDeclaredTypeOfSymbol(symbol).Flags & TypeFlags.Enum) != 0 ||
                d.GetProperties().Any(prop => (GetTypeOfSymbol(prop).Flags & TypeFlags.NumberLike) != 0)))
                infos.Add(enumNumberIndexInfo);
        }
        if (infos.Count != 0)
            d.IndexInfos = infos;
        if ((symbol.Flags & (SymbolFlags.Function | SymbolFlags.Method)) != 0)
        {
            var signatures = GetSignaturesOfSymbol(symbol);
            if (signatures.Count != 0)
            {
                d.Signatures = signatures;
                d.CallSignatureCount = signatures.Count;
            }
        }
        if ((symbol.Flags & SymbolFlags.Class) != 0)
        {
            var classType = GetDeclaredTypeOfClassOrInterface(symbol);
            var constructSignatures = GetSignaturesOfSymbol(symbol.Members?.Get(InternalSymbolName.Constructor));
            if (constructSignatures.Count == 0)
                constructSignatures = GetDefaultConstructSignatures(classType);
            if (constructSignatures.Count != 0)
                d.Signatures = [.. d.Signatures ?? [], .. constructSignatures];
        }
    }

    private SymbolTable? CreateInstantiatedSymbolTable(IReadOnlyList<Symbol> symbols, TypeMapper m)
    {
        if (symbols.Count == 0)
            return null;
        var result = new SymbolTable();
        foreach (var symbol in symbols)
            result.Set(symbol.Name, InstantiateSymbol(symbol, m)!);
        return result;
    }

    internal Symbol? InstantiateSymbol(Symbol? symbol, TypeMapper? m) =>
        symbol is not null && m is not null && NeedsInstantiation(symbol, m) ? InstantiateMember(symbol, m) : symbol;

    private bool NeedsInstantiation(Symbol symbol, TypeMapper m)
    {
        var links = ValueSymbolLinksOf(symbol);
        if (m.MapsThisOnly() && IsThisless(symbol))
            return false;
        return links.ResolvedType is null || CouldContainTypeVariables(links.ResolvedType) ||
            (symbol.Flags & SymbolFlags.SetAccessor) != 0 && (links.WriteType is null || CouldContainTypeVariables(links.WriteType));
    }

    private TransientSymbol InstantiateMember(Symbol symbol, TypeMapper? m)
    {
        var links = ValueSymbolLinksOf(symbol);
        if ((GetCheckFlags(symbol) & CheckFlags.Instantiated) != 0)
        {
            symbol = links.Target!;
            m = CombineTypeMappers(links.Mapper, m);
        }
        var result = NewSharedDataSymbol(symbol);
        SetCheckFlags(result, CheckFlags.Instantiated | GetCheckFlags(symbol) & (CheckFlags.Readonly | CheckFlags.Late | CheckFlags.OptionalParameter | CheckFlags.RestParameter));
        var resultLinks = ValueSymbolLinksOf(result);
        resultLinks.Target = symbol;
        resultLinks.Mapper = m;
        resultLinks.NameType = ValueSymbolLinksOf(symbol).NameType;
        return result;
    }

    // newSharedDataSymbol: a transient symbol that shares the source's declarations, parent and tables.
    private TransientSymbol NewSharedDataSymbol(Symbol symbol)
    {
        SymbolCount++;
        return new TransientSymbol(symbol);
    }

    private void ResolveMappedTypeMembers(Type t)
    {
        var members = new SymbolTable();
        List<IndexInfo>? indexInfos = null;
        SetStructuredTypeMembers(t, null, null, null, null);
        var typeParameter = GetTypeParameterFromMappedType(t);
        var constraintType = GetConstraintTypeFromMappedType(t);
        var mappedType = t.AsMappedType().TargetType ?? t;
        var nameType = GetNameTypeFromMappedType(mappedType);
        var shouldLinkPropDeclarations = GetMappedTypeNameTypeKind(mappedType) != MappedTypeNameTypeKind.Remapping;
        var templateType = GetTemplateTypeFromMappedType(mappedType);
        var modifiersType = GetApparentType(GetModifiersTypeFromMappedType(t));
        var templateModifiers = GetMappedTypeModifiers(t);
        var include = TypeFlags.StringOrNumberLiteralOrUnique;
        void AddMemberForKeyTypeWorker(Type keyType, Type propNameType)
        {
            if (IsTypeUsableAsPropertyName(propNameType))
            {
                var propName = GetPropertyNameFromType(propNameType);
                var existingProp = members.Get(propName);
                if (existingProp is not null)
                {
                    var valueLinks = ValueSymbolLinksOf(existingProp);
                    valueLinks.NameType = GetUnionType([valueLinks.NameType!, propNameType]);
                    var mappedLinks = MappedSymbolLinksOf(existingProp);
                    mappedLinks.KeyType = GetUnionType([mappedLinks.KeyType!, keyType]);
                }
                else
                {
                    var modifiersProp = IsTypeUsableAsPropertyName(keyType) ? GetPropertyOfType(modifiersType, GetPropertyNameFromType(keyType)) : null;
                    var isOptional = (templateModifiers & MappedTypeModifiers.IncludeOptional) != 0 ||
                        (templateModifiers & MappedTypeModifiers.ExcludeOptional) == 0 && modifiersProp is not null && (modifiersProp.Flags & SymbolFlags.Optional) != 0;
                    var isReadonly = (templateModifiers & MappedTypeModifiers.IncludeReadonly) != 0 ||
                        (templateModifiers & MappedTypeModifiers.ExcludeReadonly) == 0 && modifiersProp is not null && IsReadonlySymbol(modifiersProp);
                    var stripOptional = strictNullChecks && !isOptional && modifiersProp is not null && (modifiersProp.Flags & SymbolFlags.Optional) != 0;
                    var lateFlag = modifiersProp is not null ? GetCheckFlags(modifiersProp) & CheckFlags.Late : CheckFlags.None;
                    var prop = NewSymbol(SymbolFlags.Property | (isOptional ? SymbolFlags.Optional : 0), propName);
                    SetCheckFlags(prop, lateFlag | CheckFlags.Mapped | (isReadonly ? CheckFlags.Readonly : 0) | (stripOptional ? CheckFlags.StripOptional : 0));
                    var valueLinks = ValueSymbolLinksOf(prop);
                    valueLinks.ContainingType = t;
                    valueLinks.NameType = propNameType;
                    var mappedLinks = MappedSymbolLinksOf(prop);
                    mappedLinks.KeyType = keyType;
                    if (modifiersProp is not null)
                    {
                        mappedLinks.SyntheticOrigin = modifiersProp;
                        if (shouldLinkPropDeclarations)
                            prop.Declarations = modifiersProp.Declarations;
                    }
                    members.Set(propName, prop);
                }
            }
            else if (IsValidIndexKeyType(propNameType) || (propNameType.Flags & (TypeFlags.Any | TypeFlags.Enum)) != 0)
            {
                var indexKeyType = propNameType;
                if ((propNameType.Flags & (TypeFlags.Any | TypeFlags.String)) != 0)
                    indexKeyType = StringType;
                else if ((propNameType.Flags & (TypeFlags.Number | TypeFlags.Enum)) != 0)
                    indexKeyType = NumberType;
                var propType = InstantiateType(templateType, TypeMapper.AppendTypeMapping(t.AsMappedType().MapperField, typeParameter, keyType))!;
                var modifiersIndexInfo = GetApplicableIndexInfo(modifiersType, propNameType);
                var isReadonly = (templateModifiers & MappedTypeModifiers.IncludeReadonly) != 0 ||
                    (templateModifiers & MappedTypeModifiers.ExcludeReadonly) == 0 && modifiersIndexInfo is not null && modifiersIndexInfo.IsReadonly;
                var indexInfo = NewIndexInfo(indexKeyType, propType, isReadonly, null, null);
                indexInfos = AppendIndexInfo(indexInfos, indexInfo, true);
            }
        }
        void AddMemberForKeyType(Type keyType)
        {
            var propNameType = nameType is not null ? InstantiateType(nameType, TypeMapper.AppendTypeMapping(t.AsMappedType().MapperField, typeParameter, keyType))! : keyType;
            ForEachType(propNameType, n => AddMemberForKeyTypeWorker(keyType, n));
        }
        if (IsMappedTypeWithKeyofConstraintDeclaration(t))
            ForEachMappedTypePropertyKeyTypeAndIndexSignatureKeyType(modifiersType, include, false, AddMemberForKeyType);
        else
            ForEachType(GetLowerBoundOfKeyType(constraintType), AddMemberForKeyType);
        SetStructuredTypeMembers(t, members, null, null, indexInfos);
    }

    private Type GetTypeOfMappedSymbol(Symbol symbol)
    {
        var links = ValueSymbolLinksOf(symbol);
        if (links.ResolvedType is null)
        {
            var mappedType = links.ContainingType!;
            if (!PushTypeResolution(symbol, TypeSystemPropertyName.Type))
            {
                mappedType.AsMappedType().ContainsError = true;
                return ErrorType;
            }
            var templateType = GetTemplateTypeFromMappedType(mappedType.AsMappedType().TargetType ?? mappedType);
            var mapper = TypeMapper.AppendTypeMapping(mappedType.AsMappedType().MapperField, GetTypeParameterFromMappedType(mappedType), MappedSymbolLinksOf(symbol).KeyType!);
            var propType = InstantiateType(templateType, mapper)!;
            if (strictNullChecks && (symbol.Flags & SymbolFlags.Optional) != 0 && !MaybeTypeOfKind(propType, TypeFlags.Undefined | TypeFlags.Void))
                propType = GetOptionalType(propType, true);
            else if ((GetCheckFlags(symbol) & CheckFlags.StripOptional) != 0)
                propType = RemoveMissingOrUndefinedType(propType);
            if (PopTypeResolution())
                links.ResolvedType ??= propType;
            else
            {
                // Cache the error before printing the mapped type. Its template
                // can request the same property while the diagnostic is built.
                links.ResolvedType ??= ErrorType;
                RecordCircularTypeFailure(currentNode, $"mapped property '{symbol.Name}'");
                Error(currentNode, Diagnostic.Type_of_property_0_circularly_references_itself_in_mapped_type_1,
                    SymbolToString(symbol), TypeToString(mappedType));
            }
        }
        return links.ResolvedType;
    }

    private Type GetLowerBoundOfKeyType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.Index) != 0)
        {
            var target = GetApparentType(t.AsIndexType().TargetType);
            if (IsGenericTupleType(target))
                return GetKnownKeysOfTupleType(target);
            return GetIndexType(target);
        }
        if ((t.Flags & TypeFlags.Conditional) != 0)
        {
            var conditional = t.AsConditionalType();
            if (conditional.Root.IsDistributive)
            {
                var checkType = conditional.CheckType;
                var constraint = GetLowerBoundOfKeyType(checkType);
                if (constraint != checkType)
                    return GetConditionalTypeInstantiation(t, TypeMapper.PrependTypeMapping(conditional.Root.CheckType, constraint, conditional.MapperField), false, null);
            }
            return t;
        }
        if ((t.Flags & TypeFlags.Union) != 0)
            return MapTypeEx(t, GetLowerBoundOfKeyType, true)!;
        if ((t.Flags & TypeFlags.Intersection) != 0)
        {
            var types = t.Types();
            if (types.Count == 2 && (types[0].Flags & (TypeFlags.String | TypeFlags.Number | TypeFlags.BigInt)) != 0 && types[1] == emptyTypeLiteralType)
                return t;
            return GetIntersectionType(SameMap(t.Types(), GetLowerBoundOfKeyType));
        }
        return t;
    }

    private Type GetKnownKeysOfTupleType(Type t)
    {
        var fixedLength = t.TargetTupleType().FixedLength;
        var keys = new List<Type>(fixedLength + 1);
        for (var i = 0; i < fixedLength; i++)
            keys.Add(GetStringLiteralType(i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        keys.Add(GetIndexType(t.TargetTupleType().Readonly ? globalReadonlyArrayType : globalArrayType));
        return GetUnionType(keys);
    }

    private void ResolveUnionTypeMembers(Type t)
    {
        var callSignatures = GetUnionSignatures([.. t.Types().Select(u => u == globalFunctionType ? [unknownSignature] : GetSignaturesOfType(u, SignatureKind.Call))]);
        if (callSignatures is not { Count: > 0 })
            callSignatures = GetArrayMemberCallSignatures(t);
        var constructSignatures = GetUnionSignatures([.. t.Types().Select(u => GetSignaturesOfType(u, SignatureKind.Construct))]);
        var indexInfos = GetUnionIndexInfos(t.Types());
        SetStructuredTypeMembers(t, null, callSignatures, constructSignatures, indexInfos);
    }

    private List<Signature>? GetArrayMemberCallSignatures(Type t)
    {
        var memberName = "";
        var types = t.Types();
        for (var i = 0; i < types.Count; i++)
        {
            var u = types[i];
            if ((u.ObjectFlags & ObjectFlags.Instantiated) == 0 || u.Symbol?.Parent is null || !IsArrayOrTupleSymbol(u.Symbol.Parent))
                return null;
            if (i == 0)
                memberName = u.Symbol.Name;
            else if (memberName != u.Symbol.Name)
                return null;
        }
        var arrayArg = MapType(t, u => TypeMapper.GetMappedType(
            (IsReadonlyArraySymbol(u.Symbol!.Parent) ? globalReadonlyArrayType : globalArrayType).AsInterfaceType()!.TypeParameters()[0], u.Mapper()!))!;
        var arrayType = CreateArrayTypeEx(arrayArg, SomeType(t, u => IsReadonlyArraySymbol(u.Symbol!.Parent)));
        return [.. GetSignaturesOfType(GetTypeOfPropertyOfType(arrayType, memberName)!, SignatureKind.Call)];
    }

    private bool IsArrayOrTupleSymbol(Symbol? symbol)
    {
        if (symbol is null || globalArrayType.Symbol is null || globalReadonlyArrayType.Symbol is null)
            return false;
        return GetSymbolIfSameReference(symbol, globalArrayType.Symbol) is not null || GetSymbolIfSameReference(symbol, globalReadonlyArrayType.Symbol) is not null;
    }

    private bool IsReadonlyArraySymbol(Symbol? symbol)
    {
        if (symbol is null || globalReadonlyArrayType.Symbol is null)
            return false;
        return GetSymbolIfSameReference(symbol, globalReadonlyArrayType.Symbol) is not null;
    }

    private Symbol? GetSymbolIfSameReference(Symbol s1, Symbol s2) => GetResolvedTarget(s1) == GetResolvedTarget(s2) ? s1 : null;

    private List<Signature>? GetUnionSignatures(List<IReadOnlyList<Signature>> signatureLists)
    {
        List<Signature>? result = null;
        var indexWithLengthOverOne = 0;
        var countLengthOverOne = 0;
        for (var i = 0; i < signatureLists.Count; i++)
        {
            if (signatureLists[i].Count == 0)
                return null;
            if (signatureLists[i].Count > 1)
            {
                indexWithLengthOverOne = i;
                countLengthOverOne++;
            }
            foreach (var signature in signatureLists[i])
            {
                if (result is null || FindMatchingSignature(result, signature, false, false, true) is null)
                {
                    var unionSignatures = FindMatchingSignatures(signatureLists, signature, i);
                    if (unionSignatures is not null)
                    {
                        var s = signature;
                        if (unionSignatures.Count > 1)
                        {
                            var thisParameter = signature.ThisParameter;
                            var firstThisParameterOfUnionSignatures = unionSignatures.Select(static sig => sig.ThisParameter).FirstOrDefault(static p => p is not null);
                            if (firstThisParameterOfUnionSignatures is not null)
                            {
                                var thisType = GetIntersectionType([.. unionSignatures.Where(static sig => sig.ThisParameter is not null).Select(sig => GetTypeOfSymbol(sig.ThisParameter!))]);
                                thisParameter = CreateSymbolWithType(firstThisParameterOfUnionSignatures, thisType);
                            }
                            s = CreateUnionSignature(signature, unionSignatures);
                            s.ThisParameter = thisParameter;
                        }
                        (result ??= []).Add(s);
                    }
                }
            }
        }
        if ((result is null || result.Count == 0) && countLengthOverOne <= 1)
        {
            var masterList = signatureLists[indexWithLengthOverOne];
            List<Signature>? results = [.. masterList];
            foreach (var signatures in signatureLists)
            {
                if (!ReferenceEquals(signatures, masterList))
                {
                    var signature = signatures[0];
                    if (signature.TypeParameters is { Count: > 0 } && results.Any(s => s.TypeParameters is { Count: > 0 } && !CompareTypeParametersIdentical(signature.TypeParameters, s.TypeParameters)))
                        results = null;
                    else
                        results = [.. results.Select(sig => CombineUnionOrIntersectionMemberSignatures(sig, signature, true))];
                    if (results is null)
                        break;
                }
            }
            result = results;
        }
        return result;
    }

    private Signature CreateUnionSignature(Signature signature, List<Signature> unionSignatures)
    {
        var result = CloneSignature(signature);
        result.Composite = new CompositeSignature(true, unionSignatures);
        result.Target = null;
        result.Mapper = null;
        return result;
    }

    private Signature CombineUnionOrIntersectionMemberSignatures(Signature left, Signature right, bool isUnion)
    {
        var typeParams = left.TypeParameters is { Count: > 0 } ? left.TypeParameters : right.TypeParameters;
        TypeMapper? paramMapper = null;
        if (left.TypeParameters is { Count: > 0 } && right.TypeParameters is { Count: > 0 })
            paramMapper = TypeMapper.NewTypeMapper(right.TypeParameters, left.TypeParameters);
        var flags = (left.Flags | right.Flags) & (SignatureFlags.PropagatingFlags & ~SignatureFlags.HasRestParameter);
        var declaration = left.Declaration;
        var parameters = CombineUnionOrIntersectionParameters(left, right, paramMapper, isUnion);
        var lastParam = parameters.Count > 0 ? parameters[^1] : null;
        if (lastParam is not null && (GetCheckFlags(lastParam) & CheckFlags.RestParameter) != 0)
            flags |= SignatureFlags.HasRestParameter;
        var thisParam = CombineUnionOrIntersectionThisParam(left.ThisParameter, right.ThisParameter, paramMapper, isUnion);
        var minArgCount = Math.Max(left.MinArgumentCount, right.MinArgumentCount);
        var result = NewSignature(flags, declaration, typeParams, thisParam, parameters, null, null, minArgCount);
        var leftSignatures = left.Composite is { IsUnion: true } ? left.Composite.Signatures : [left];
        result.Composite = new CompositeSignature(isUnion, [.. leftSignatures, right]);
        if (paramMapper is not null)
            result.Mapper = left.Composite is not null && left.Composite.IsUnion == isUnion && left.Mapper is not null ? CombineTypeMappers(left.Mapper, paramMapper) : paramMapper;
        else if (left.Composite is not null && left.Composite.IsUnion == isUnion)
            result.Mapper = left.Mapper;
        return result;
    }

    private List<Symbol> CombineUnionOrIntersectionParameters(Signature left, Signature right, TypeMapper? mapper, bool isUnion)
    {
        var leftCount = GetParameterCount(left);
        var rightCount = GetParameterCount(right);
        var (longestCount, longest, shorter) = leftCount >= rightCount ? (leftCount, left, right) : (rightCount, right, left);
        var eitherHasEffectiveRest = HasEffectiveRestParameter(left) || HasEffectiveRestParameter(right);
        var needsExtraRestElement = eitherHasEffectiveRest && !HasEffectiveRestParameter(longest);
        var parameters = new List<Symbol>(longestCount + (needsExtraRestElement ? 1 : 0));
        for (var i = 0; i < longestCount; i++)
        {
            var longestParamType = TryGetTypeAtPosition(longest, i)!;
            if (longest == right)
                longestParamType = InstantiateType(longestParamType, mapper)!;
            var shorterParamType = TryGetTypeAtPosition(shorter, i) ?? UnknownType;
            if (shorter == right)
                shorterParamType = InstantiateType(shorterParamType, mapper)!;
            var combinedParamType = GetUnionOrIntersectionType([longestParamType, shorterParamType], !isUnion, UnionReduction.Literal);
            var isRestParam = eitherHasEffectiveRest && !needsExtraRestElement && i == longestCount - 1;
            var isOptional = i >= GetMinArgumentCount(longest) && i >= GetMinArgumentCount(shorter);
            var leftName = i < leftCount ? GetParameterNameAtPosition(left, i) : "";
            var rightName = i < rightCount ? GetParameterNameAtPosition(right, i) : "";
            var paramName = leftName == rightName ? leftName : leftName == "" ? rightName : rightName == "" ? leftName : "";
            if (paramName == "")
                paramName = "arg" + i;
            var paramSymbol = NewSymbolEx(SymbolFlags.FunctionScopedVariable | (isOptional && !isRestParam ? SymbolFlags.Optional : 0), paramName,
                isRestParam ? CheckFlags.RestParameter : isOptional ? CheckFlags.OptionalParameter : 0);
            ValueSymbolLinksOf(paramSymbol).ResolvedType = isRestParam ? CreateArrayType(combinedParamType) : combinedParamType;
            parameters.Add(paramSymbol);
        }
        if (needsExtraRestElement)
        {
            var restParamSymbol = NewSymbolEx(SymbolFlags.FunctionScopedVariable, "args", CheckFlags.RestParameter);
            var links = ValueSymbolLinksOf(restParamSymbol);
            links.ResolvedType = CreateArrayType(GetTypeAtPosition(shorter, longestCount));
            if (shorter == right)
                links.ResolvedType = InstantiateType(links.ResolvedType, mapper);
            parameters.Add(restParamSymbol);
        }
        return parameters;
    }

    private Symbol? CombineUnionOrIntersectionThisParam(Symbol? left, Symbol? right, TypeMapper? mapper, bool isUnion)
    {
        if (left is null)
            return right;
        if (right is null)
            return left;
        var thisType = GetUnionOrIntersectionType([GetTypeOfSymbol(left), InstantiateType(GetTypeOfSymbol(right), mapper)!], !isUnion, UnionReduction.Literal);
        return CreateSymbolWithType(left, thisType);
    }

    private void ResolveIntersectionTypeMembers(Type t)
    {
        List<Signature>? callSignatures = null;
        List<Signature>? constructSignatures = null;
        List<IndexInfo>? indexInfos = null;
        var types = t.Types();
        var (mixinFlags, mixinCount) = FindMixins(types);
        for (var i = 0; i < types.Count; i++)
        {
            var u = types[i];
            if (!mixinFlags[i])
            {
                var signatures = GetSignaturesOfType(u, SignatureKind.Construct);
                if (signatures.Count != 0 && mixinCount > 0)
                {
                    var index = i;
                    signatures = [.. signatures.Select(s =>
                    {
                        var clone = CloneSignature(s);
                        clone.ResolvedReturnType = IncludeMixinType(GetReturnTypeOfSignature(s), types, mixinFlags, index);
                        return clone;
                    })];
                }
                constructSignatures = AppendSignatures(constructSignatures, signatures);
            }
            callSignatures = AppendSignatures(callSignatures, GetSignaturesOfType(u, SignatureKind.Call));
            foreach (var info in GetIndexInfosOfType(u))
                indexInfos = AppendIndexInfo(indexInfos, info, false);
        }
        SetStructuredTypeMembers(t, null, callSignatures, constructSignatures, indexInfos);
    }

    private List<Signature> AppendSignatures(List<Signature>? signatures, IReadOnlyList<Signature> newSignatures)
    {
        signatures ??= [];
        foreach (var sig in newSignatures)
        {
            if (signatures.Count == 0 || signatures.All(s => CompareSignaturesIdentical(s, sig, false, false, false, CompareTypesIdentical) == Ternary.False))
                signatures.Add(sig);
        }
        return signatures;
    }

    private List<IndexInfo> AppendIndexInfo(List<IndexInfo>? indexInfos, IndexInfo newInfo, bool union)
    {
        indexInfos ??= [];
        for (var i = 0; i < indexInfos.Count; i++)
        {
            var info = indexInfos[i];
            if (info.KeyType == newInfo.KeyType)
            {
                Type valueType;
                bool isReadonly;
                if (union)
                {
                    valueType = GetUnionType([info.ValueType, newInfo.ValueType]);
                    isReadonly = info.IsReadonly || newInfo.IsReadonly;
                }
                else
                {
                    valueType = GetIntersectionType([info.ValueType, newInfo.ValueType]);
                    isReadonly = info.IsReadonly && newInfo.IsReadonly;
                }
                indexInfos[i] = NewIndexInfo(info.KeyType, valueType, isReadonly, null, null);
                return indexInfos;
            }
        }
        indexInfos.Add(newInfo);
        return indexInfos;
    }

    private (bool[] MixinFlags, int MixinCount) FindMixins(IReadOnlyList<Type> types)
    {
        var mixinFlags = types.Select(IsMixinConstructorType).ToArray();
        var constructorTypeCount = 0;
        var mixinCount = 0;
        var firstMixinIndex = -1;
        for (var i = 0; i < types.Count; i++)
        {
            if (GetSignaturesOfType(types[i], SignatureKind.Construct).Count > 0)
                constructorTypeCount++;
            if (mixinFlags[i])
            {
                if (firstMixinIndex < 0)
                    firstMixinIndex = i;
                mixinCount++;
            }
        }
        if (constructorTypeCount > 0 && constructorTypeCount == mixinCount)
        {
            mixinFlags[firstMixinIndex] = false;
            mixinCount--;
        }
        return (mixinFlags, mixinCount);
    }

    private Type IncludeMixinType(Type t, IReadOnlyList<Type> types, bool[] mixinFlags, int index)
    {
        var mixedTypes = new List<Type>();
        for (var i = 0; i < types.Count; i++)
        {
            if (i == index)
                mixedTypes.Add(t);
            else if (mixinFlags[i])
                mixedTypes.Add(GetReturnTypeOfSignature(GetSignaturesOfType(types[i], SignatureKind.Construct)[0]));
        }
        return GetIntersectionType(mixedTypes);
    }

    // If the given type is an object type and that type has a property by the given name,
    // return the symbol for that property. Otherwise return undefined.
    internal Symbol? GetPropertyOfObjectType(Type t, string name)
    {
        if ((t.Flags & TypeFlags.Object) != 0)
        {
            var resolved = ResolveStructuredTypeMembers(t);
            var symbol = resolved.Members?.Get(name);
            if (symbol is not null && SymbolIsValue(symbol))
                return symbol;
        }
        return null;
    }

    private Symbol? GetPropertyOfUnionOrIntersectionType(Type t, string name, bool skipObjectFunctionPropertyAugment)
    {
        var prop = GetUnionOrIntersectionProperty(t, name, skipObjectFunctionPropertyAugment);
        if (prop is not null && (GetCheckFlags(prop) & CheckFlags.ReadPartial) != 0)
            return null;
        return prop;
    }

    internal Symbol? GetUnionOrIntersectionProperty(Type t, string name, bool skipObjectFunctionPropertyAugment)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var data = (UnionOrIntersectionType)t;
        if (skipObjectFunctionPropertyAugment)
        {
            if (data.PropertyCacheWithoutFunctionPropertyAugment?.Get(name) is { } cached)
                return cached;
        }
        else
        {
            if (data.PropertyCache?.Get(name) is { } cached)
                return cached;
            if (data.PropertyCacheWithoutFunctionPropertyAugment?.Get(name) is { } other && (GetCheckFlags(other) & CheckFlags.Partial) == 0)
                return other;
        }
        var prop = CreateUnionOrIntersectionProperty(t, name, skipObjectFunctionPropertyAugment);
        if (prop is not null)
        {
            if (skipObjectFunctionPropertyAugment)
                (data.PropertyCacheWithoutFunctionPropertyAugment ??= new SymbolTable()).Set(name, prop);
            else
                (data.PropertyCache ??= new SymbolTable()).Set(name, prop);
        }
        return prop;
    }

    private Symbol? CreateUnionOrIntersectionProperty(Type containingType, string name, bool skipObjectFunctionPropertyAugment)
    {
        var propFlags = SymbolFlags.None;
        Symbol? singleProp = null;
        // In the order they were added. A union can have as many as it has types.
        var propSet = new List<Symbol>();
        var added = new HashSet<Symbol>();
        var indexTypes = new List<Type>();
        var isUnion = (containingType.Flags & TypeFlags.Union) != 0;
        var checkFlags = isUnion ? CheckFlags.None : CheckFlags.Readonly;
        var optionalFlag = isUnion ? SymbolFlags.None : SymbolFlags.Optional;
        var syntheticFlag = CheckFlags.SyntheticMethod;
        var mergedInstantiations = false;
        foreach (var current in containingType.Types())
        {
            var t = current;
            Symbol? prop;
            var (member, ok) = GetValueMemberOfResolvedObjectType(current, name, skipObjectFunctionPropertyAugment);
            if (ok)
            {
                prop = member;
            }
            else
            {
                t = GetApparentType(current);
                if (IsErrorType(t) || (t.Flags & TypeFlags.Never) != 0)
                    continue;
                prop = GetPropertyOfTypeEx(t, name, skipObjectFunctionPropertyAugment, false);
            }
            if (prop is not null)
            {
                var modifiers = GetDeclarationModifierFlagsFromSymbol(prop);
                var writeModifiers = GetDeclarationModifierFlagsFromSymbolEx(prop, true);
                if ((prop.Flags & SymbolFlags.ClassMember) != 0)
                {
                    if (isUnion)
                        optionalFlag |= prop.Flags & SymbolFlags.Optional;
                    else
                        optionalFlag &= prop.Flags;
                }
                if (singleProp is null)
                {
                    singleProp = prop;
                    propFlags = prop.Flags & SymbolFlags.Accessor;
                    if (propFlags == 0)
                        propFlags = SymbolFlags.Property;
                }
                else if (prop != singleProp)
                {
                    var isInstantiation = GetTargetSymbol(prop) == GetTargetSymbol(singleProp);
                    if (isInstantiation && CompareProperties(singleProp, prop, CompareTypesEqual) == Ternary.True)
                    {
                        mergedInstantiations = singleProp.Parent is not null && (GetLocalTypeParametersOfClassOrInterfaceOrTypeAlias(singleProp.Parent)?.Count ?? 0) != 0;
                    }
                    else
                    {
                        if (propSet.Count == 0 && added.Add(singleProp))
                            propSet.Add(singleProp);
                        if (added.Add(prop))
                            propSet.Add(prop);
                    }
                    if ((propFlags & SymbolFlags.Accessor) != 0 && (prop.Flags & SymbolFlags.Accessor) != (propFlags & SymbolFlags.Accessor))
                        propFlags = (propFlags & ~SymbolFlags.Accessor) | SymbolFlags.Property;
                }
                if (isUnion && IsReadonlySymbol(prop))
                    checkFlags |= CheckFlags.Readonly;
                else if (!isUnion && !IsReadonlySymbol(prop))
                    checkFlags &= ~CheckFlags.Readonly;
                if ((modifiers & ModifierFlags.Protected) != 0 && (modifiers & ModifierFlags.Public) == 0)
                    checkFlags |= CheckFlags.ContainsProtected;
                else if ((modifiers & ModifierFlags.Private) != 0 && (modifiers & ModifierFlags.Public) == 0)
                    checkFlags |= CheckFlags.ContainsPrivate;
                else
                    checkFlags |= CheckFlags.ContainsPublic;
                if ((writeModifiers & ModifierFlags.Protected) != 0 && (writeModifiers & ModifierFlags.Public) == 0)
                    checkFlags |= CheckFlags.ContainsWriteProtected;
                else if ((writeModifiers & ModifierFlags.Private) != 0 && (writeModifiers & ModifierFlags.Public) == 0)
                    checkFlags |= CheckFlags.ContainsWritePrivate;
                else
                    checkFlags |= CheckFlags.ContainsWritePublic;
                if ((modifiers & ModifierFlags.Static) != 0)
                    checkFlags |= CheckFlags.ContainsStatic;
                if (!IsPrototypeProperty(prop))
                    syntheticFlag = CheckFlags.SyntheticProperty;
            }
            else if (isUnion)
            {
                var indexInfo = !IsLateBoundName(name) ? GetApplicableIndexInfoForName(t, name) : null;
                if (indexInfo is not null)
                {
                    propFlags = (propFlags & ~SymbolFlags.Accessor) | SymbolFlags.Property;
                    checkFlags |= CheckFlags.WritePartial | (indexInfo.IsReadonly ? CheckFlags.Readonly : 0);
                    indexTypes.Add(IsTupleType(t) ? GetRestTypeOfTupleType(t) ?? UndefinedType : indexInfo.ValueType);
                }
                else if (IsObjectLiteralType(t) && (t.ObjectFlags & ObjectFlags.ContainsSpread) == 0)
                {
                    checkFlags |= CheckFlags.WritePartial;
                    indexTypes.Add(UndefinedType);
                }
                else
                {
                    checkFlags |= CheckFlags.ReadPartial;
                }
            }
        }
        if (singleProp is null)
            return null;
        if (isUnion && (propSet.Count != 0 || (checkFlags & CheckFlags.Partial) != 0) &&
            (checkFlags & (CheckFlags.ContainsPrivate | CheckFlags.ContainsProtected | CheckFlags.ContainsWritePrivate | CheckFlags.ContainsWriteProtected)) != 0 &&
            !(propSet.Count != 0 && HasCommonDeclaration(propSet)))
        {
            if ((checkFlags & (CheckFlags.ContainsPrivate | CheckFlags.ContainsProtected)) != 0)
                return null;
            if ((checkFlags & CheckFlags.ContainsWritePrivate) != 0)
                checkFlags &= ~(CheckFlags.ContainsWritePublic | CheckFlags.ContainsWriteProtected);
            else if ((checkFlags & CheckFlags.ContainsWriteProtected) != 0)
                checkFlags &= ~CheckFlags.ContainsWritePublic;
        }
        if (propSet.Count == 0 && (checkFlags & CheckFlags.ReadPartial) == 0 && indexTypes.Count == 0)
        {
            if (!mergedInstantiations)
                return singleProp;
            Type? singlePropType = null;
            TypeMapper? singlePropMapper = null;
            if ((singleProp.Flags & SymbolFlags.Transient) != 0)
            {
                var singleLinks = ValueSymbolLinksOf(singleProp);
                singlePropType = singleLinks.ResolvedType;
                singlePropMapper = singleLinks.Mapper;
            }
            var clone = CreateSymbolWithType(singleProp, singlePropType);
            if (singleProp.ValueDeclaration is not null)
                clone.Parent = singleProp.ValueDeclaration.Symbol()?.Parent;
            var cloneLinks = ValueSymbolLinksOf(clone);
            cloneLinks.ContainingType = containingType;
            cloneLinks.Mapper = singlePropMapper;
            cloneLinks.WriteType = GetWriteTypeOfSymbol(singleProp);
            return clone;
        }
        if (propSet.Count == 0)
            propSet.Add(singleProp);
        var declarations = new List<Node>();
        Type? firstType = null;
        Type? nameType = null;
        var propTypes = new List<Type>();
        List<Type>? writeTypes = null;
        Node? firstValueDeclaration = null;
        var hasNonUniformValueDeclaration = false;
        foreach (var prop in propSet)
        {
            if (firstValueDeclaration is null)
                firstValueDeclaration = prop.ValueDeclaration;
            else if (prop.ValueDeclaration is not null && prop.ValueDeclaration != firstValueDeclaration)
                hasNonUniformValueDeclaration = true;
            foreach (var declaration in prop.Declarations ?? [])
            {
                if (!declarations.Contains(declaration))
                    declarations.Add(declaration);
            }
            var t = GetTypeOfSymbol(prop);
            if (firstType is null)
            {
                firstType = t;
                nameType = ValueSymbolLinksOf(prop).NameType;
            }
            var writeType = GetWriteTypeOfSymbol(prop);
            if (writeTypes is not null || writeType != t)
            {
                writeTypes ??= [.. propTypes];
                writeTypes.Add(writeType);
            }
            if (t != firstType)
                checkFlags |= CheckFlags.HasNonUniformType;
            if (IsLiteralType(t) || IsPatternLiteralType(t))
                checkFlags |= CheckFlags.HasLiteralType;
            if ((t.Flags & TypeFlags.Never) != 0 && t != uniqueLiteralType)
                checkFlags |= CheckFlags.HasNeverType;
            propTypes.Add(t);
        }
        propTypes.AddRange(indexTypes);
        var result = NewSymbolEx(propFlags | optionalFlag, name, checkFlags | syntheticFlag);
        result.Declarations = declarations;
        if (!hasNonUniformValueDeclaration && firstValueDeclaration is not null)
        {
            result.ValueDeclaration = firstValueDeclaration;
            result.Parent = firstValueDeclaration.Symbol()?.Parent;
        }
        var links = ValueSymbolLinksOf(result);
        links.ContainingType = containingType;
        links.NameType = nameType;
        if (propTypes.Count > 2)
        {
            SetCheckFlags(result, GetCheckFlags(result) | CheckFlags.DeferredType);
            var deferred = DeferredSymbolLinksOf(result);
            deferred.Parent = containingType;
            deferred.Constituents = propTypes;
            deferred.WriteConstituents = writeTypes;
            return result;
        }
        links.ResolvedType = isUnion ? GetUnionType(propTypes) : GetIntersectionType(propTypes);
        if (writeTypes is not null)
            links.WriteType = isUnion ? GetUnionType(writeTypes) : GetIntersectionType(writeTypes);
        return result;
    }

    internal Symbol? GetTargetSymbol(Symbol? s) =>
        s is not null && (GetCheckFlags(s) & CheckFlags.Instantiated) != 0 ? ValueSymbolLinksOf(s).Target : s;

    // Return whether this symbol is a member of a prototype somewhere
    // Note that this is not tracked well within the compiler, so the answer may be incorrect.
    private bool IsPrototypeProperty(Symbol symbol) =>
        (symbol.Flags & SymbolFlags.Method) != 0 || (GetCheckFlags(symbol) & CheckFlags.SyntheticMethod) != 0;

    private static bool HasCommonDeclaration(List<Symbol> symbols)
    {
        HashSet<Node>? commonDeclarations = null;
        foreach (var symbol in symbols)
        {
            if (symbol.Declarations is not { Count: > 0 } declarations)
                return false;
            if (commonDeclarations is null)
            {
                commonDeclarations = [.. declarations];
                continue;
            }
            commonDeclarations.IntersectWith(declarations);
            if (commonDeclarations.Count == 0)
                return false;
        }
        return commonDeclarations is { Count: > 0 };
    }

    internal Symbol CreateSymbolWithType(Symbol source, Type? t)
    {
        var symbol = NewSymbolEx(source.Flags, source.Name, GetCheckFlags(source) & CheckFlags.Readonly);
        symbol.Declarations = source.Declarations;
        symbol.Parent = source.Parent;
        symbol.ValueDeclaration = source.ValueDeclaration;
        var links = ValueSymbolLinksOf(symbol);
        links.ResolvedType = t;
        links.Target = source;
        links.NameType = ValueSymbolLinksOf(source).NameType;
        return symbol;
    }

    // For a type parameter, return the base constraint of the type parameter. For the string, number,
    // boolean, and symbol primitive types, return the corresponding object types. Otherwise return the
    // type itself.
    internal Type GetApparentType(Type t)
    {
        if ((t.Flags & TypeFlags.Object) != 0 && (t.ObjectFlags & ObjectFlags.Mapped) == 0)
            return t;
        return GetApparentTypeWorker(t);
    }

    private Type GetApparentTypeWorker(Type t)
    {
        var originalType = t;
        if ((t.Flags & TypeFlags.Instantiable) != 0)
            t = GetBaseConstraintOfType(t) ?? UnknownType;
        if ((t.ObjectFlags & ObjectFlags.Mapped) != 0)
            return GetApparentTypeOfMappedType(t);
        if ((t.ObjectFlags & ObjectFlags.Reference) != 0 && t != originalType)
            return GetTypeWithThisArgument(t, originalType, false);
        if ((t.Flags & TypeFlags.Intersection) != 0)
            return GetApparentTypeOfIntersectionType(t, originalType);
        if ((t.Flags & TypeFlags.StringLike) != 0)
            return globalStringType;
        if ((t.Flags & TypeFlags.NumberLike) != 0)
            return globalNumberType;
        if ((t.Flags & TypeFlags.BigIntLike) != 0)
            return getGlobalBigIntType();
        if ((t.Flags & TypeFlags.BooleanLike) != 0)
            return globalBooleanType;
        if ((t.Flags & TypeFlags.ESSymbolLike) != 0)
            return getGlobalESSymbolType();
        if ((t.Flags & TypeFlags.NonPrimitive) != 0)
            return emptyObjectType;
        if ((t.Flags & TypeFlags.Index) != 0)
            return stringNumberSymbolType;
        if ((t.Flags & TypeFlags.Unknown) != 0 && !strictNullChecks)
            return emptyObjectType;
        return t;
    }

    private Type GetApparentTypeOfMappedType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var m = t.AsMappedType();
        return m.ResolvedApparentType ??= GetResolvedApparentTypeOfMappedType(t);
    }

    private Type GetResolvedApparentTypeOfMappedType(Type t)
    {
        var target = t.AsMappedType().TargetType ?? t;
        var typeVariable = GetHomomorphicTypeVariable(target);
        if (typeVariable is not null && target.AsMappedType().Declaration.NameTypeSlot is null)
        {
            var modifiersType = GetModifiersTypeFromMappedType(t);
            var baseConstraint = IsGenericMappedType(modifiersType) ? GetApparentTypeOfMappedType(modifiersType) : GetBaseConstraintOfType(modifiersType);
            if (baseConstraint is not null && EveryType(baseConstraint, u => IsArrayOrTupleType(u) || IsArrayOrTupleOrIntersection(u)))
                return InstantiateType(target, TypeMapper.PrependTypeMapping(typeVariable, baseConstraint, t.AsMappedType().MapperField))!;
        }
        return t;
    }

    private Type GetApparentTypeOfIntersectionType(Type t, Type thisArgument)
    {
        if (t == thisArgument)
        {
            var d = t.AsIntersectionType();
            return d.ResolvedApparentType ??= GetTypeWithThisArgument(t, thisArgument, true);
        }
        var key = (CachedTypeKind.ApparentType, thisArgument.Id);
        if (!cachedTypes.TryGetValue(key, out var result))
        {
            result = GetTypeWithThisArgument(t, thisArgument, true);
            cachedTypes[key] = result;
        }
        return result;
    }

    // Return the reduced form of the given type. For a union type, it is a union of the normalized constituent types.
    // For an intersection of types containing one or more mututally exclusive discriminant properties, it is 'never'.
    // For all other types, it is simply the type itself. Discriminant properties are considered mutually exclusive when
    // no constituent property has type 'never', but the intersection of the constituent property types is 'never'.
    internal Type GetReducedType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & (TypeFlags.Union | TypeFlags.Intersection)) == 0)
            return t;
        return GetReducedTypeWorker(t);
    }

    private Type GetReducedTypeWorker(Type t)
    {
        if ((t.Flags & TypeFlags.Union) != 0)
        {
            if ((t.ObjectFlags & ObjectFlags.ContainsIntersections) != 0)
            {
                var u = t.AsUnionType();
                return u.ResolvedReducedType ??= GetReducedUnionType(t);
            }
        }
        else if ((t.Flags & TypeFlags.Intersection) != 0)
        {
            if ((t.ObjectFlags & ObjectFlags.IsNeverIntersectionComputed) == 0)
            {
                t.ObjectFlags |= ObjectFlags.IsNeverIntersectionComputed;
                if (!IsMappingOfSameObjectType(t.Types()) && SomePropertyReducesToNever(t))
                    t.ObjectFlags |= ObjectFlags.IsNeverIntersection;
            }
            if ((t.ObjectFlags & ObjectFlags.IsNeverIntersection) != 0)
                return NeverType;
        }
        return t;
    }

    private bool IsMappingOfSameObjectType(IReadOnlyList<Type> types)
    {
        if (types.Count != 0 && (types[0].ObjectFlags & ObjectFlags.Mapped) != 0)
        {
            var firstType = GetModifiersTypeFromMappedType(types[0]);
            if ((firstType.Flags & TypeFlags.Object) != 0)
            {
                for (var i = 1; i < types.Count; i++)
                {
                    if ((types[i].ObjectFlags & ObjectFlags.Mapped) == 0 || GetModifiersTypeFromMappedType(types[i]) != firstType)
                        return false;
                }
                return true;
            }
        }
        return false;
    }

    private bool SomePropertyReducesToNever(Type t)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var order = new List<string>();
        foreach (var u in t.Types())
        {
            foreach (var prop in GetPropertiesOfType(u))
            {
                if (counts.TryGetValue(prop.Name, out var count))
                {
                    counts[prop.Name] = count + 1;
                }
                else
                {
                    counts[prop.Name] = 1;
                    order.Add(prop.Name);
                }
            }
        }
        foreach (var name in order)
        {
            if (counts[name] > 1 && GetPropertyOfUnionOrIntersectionType(t, name, true) is { } prop && IsNeverReducedProperty(prop))
                return true;
        }
        return false;
    }

    private Type GetReducedUnionType(Type unionType)
    {
        var reducedTypes = SameMap(unionType.Types(), GetReducedType);
        if (ReferenceEquals(reducedTypes, unionType.Types()))
            return unionType;
        var reduced = GetUnionType(reducedTypes);
        if ((reduced.Flags & TypeFlags.Union) != 0)
            reduced.AsUnionType().ResolvedReducedType = reduced;
        return reduced;
    }

    private bool IsNeverReducedProperty(Symbol prop) => IsDiscriminantWithNeverType(prop) || IsConflictingPrivateProperty(prop);

    internal Type GetReducedApparentType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.Object) != 0 && (t.ObjectFlags & ObjectFlags.Mapped) == 0)
            return t;
        return GetReducedType(GetApparentType(GetReducedType(t)));
    }

    private bool IsDiscriminantWithNeverType(Symbol prop) =>
        (prop.Flags & SymbolFlags.Optional) == 0 &&
        (GetCheckFlags(prop) & (CheckFlags.NonUniformAndLiteral | CheckFlags.HasNeverType)) == CheckFlags.NonUniformAndLiteral &&
        (GetTypeOfSymbol(prop).Flags & TypeFlags.Never) != 0;

    private bool IsConflictingPrivateProperty(Symbol prop) =>
        prop.ValueDeclaration is null && (GetCheckFlags(prop) & CheckFlags.ContainsPrivate) != 0;

    internal IReadOnlyList<Type> GetTypeArguments(Type t)
    {
        var d = t.AsTypeReference()!;
        if (d.ResolvedTypeArguments is null)
        {
            var n = d.TargetType!.AsInterfaceType()!;
            if (!PushTypeResolution(t, TypeSystemPropertyName.ResolvedTypeArguments))
                return [.. Enumerable.Repeat(ErrorType, n.TypeParameters().Count)];
            List<Type> typeArguments = [];
            var node = d.Node;
            if (node is not null)
            {
                switch (node.Kind)
                {
                    case Kind.TypeReference:
                        typeArguments = [.. n.OuterTypeParameters(), .. GetEffectiveTypeArguments(node, n.LocalTypeParameters())];
                        break;
                    case Kind.ArrayType:
                        typeArguments = [GetTypeFromTypeNode(node.Type()!)];
                        break;
                    case Kind.TupleType:
                        typeArguments = [.. (node.ElementsList ?? []).Select(GetTypeFromTypeNode)];
                        break;
                    default:
                        throw new InvalidOperationException("Unhandled case in getTypeArguments");
                }
            }
            if (PopTypeResolution())
                d.ResolvedTypeArguments ??= InstantiateTypes(typeArguments, d.MapperField);
            else
            {
                d.ResolvedTypeArguments ??= [.. Enumerable.Repeat(ErrorType, n.TypeParameters().Count)];
                var errorNode = node ?? currentNode;
                RecordCircularTypeFailure(errorNode, n.Symbol is null ? "tuple type arguments" : $"type arguments for '{n.Symbol.Name}'");
                if (n.Symbol is { } symbol)
                    Error(errorNode, Diagnostic.Type_arguments_for_0_circularly_reference_themselves, SymbolToString(symbol));
                else
                    Error(errorNode, Diagnostic.Tuple_type_arguments_circularly_reference_themselves);
            }
        }
        return d.ResolvedTypeArguments!;
    }

    private List<Type> GetEffectiveTypeArguments(Node node, IReadOnlyList<Type> typeParameters) =>
        GetEffectiveTypeArguments(node.TypeArguments(), typeParameters);

    private List<Type> GetEffectiveTypeArguments(IReadOnlyList<Node> nodes, IReadOnlyList<Type> typeParameters) =>
        FillMissingTypeArguments(GetTypeArgumentsFromNodes(nodes), typeParameters, false);

    // Inference and comparison both expand the two sides of the same alias
    // in source order. Each caller chooses when to measure its variances.
    private (List<Type> Source, List<Type> Target) GetAliasArgumentPair(TypeAlias source, TypeAlias target)
    {
        var parameters = TypeAliasLinksOf(source.Symbol).TypeParameters;
        return (FillMissingTypeArguments([.. source.TypeArguments ?? []], parameters, false),
            FillMissingTypeArguments([.. target.TypeArguments ?? []], parameters, false));
    }

    internal readonly record struct TypeArgumentArity(int Minimum, int Maximum)
    {
        public bool Accepts(int count) => count >= Minimum && count <= Maximum;

        public Diagnostic ReferenceError => Minimum < Maximum
            ? Diagnostic.Generic_type_0_requires_between_1_and_2_type_arguments
            : Diagnostic.Generic_type_0_requires_1_type_argument_s;
    }

    // Arity is a property of the declarations. Checking it must not instantiate
    // defaults, and filling defaults during recovery does not require an arity check.
    internal static TypeArgumentArity GetTypeArgumentArity(IReadOnlyList<Type>? typeParameters)
    {
        if (typeParameters is null)
            return default;
        var required = 0;
        for (var i = 0; i < typeParameters.Count; i++)
        {
            if (!HasTypeParameterDefault(typeParameters[i]))
                required = i + 1;
        }
        return new(required, typeParameters.Count);
    }

    private static bool HasTypeParameterDefault(Type t) =>
        t.Symbol is not null && (t.Symbol.Declarations ?? []).Any(static d => d.Kind == Kind.TypeParameter && d.DefaultTypeSlot is not null);

    internal List<Type> FillMissingTypeArguments(List<Type>? typeArguments, IReadOnlyList<Type>? typeParameters, bool isJavaScriptImplicitAny)
    {
        var numTypeParameters = typeParameters?.Count ?? 0;
        if (numTypeParameters == 0)
            return [];
        typeArguments ??= [];
        var numTypeArguments = typeArguments.Count;
        if (isJavaScriptImplicitAny || numTypeArguments < numTypeParameters)
        {
            var result = new List<Type>(typeArguments);
            for (var i = numTypeArguments; i < numTypeParameters; i++)
                result.Add(ErrorType);
            var baseDefaultType = isJavaScriptImplicitAny ? AnyType : UnknownType;
            for (var i = numTypeArguments; i < numTypeParameters; i++)
            {
                var defaultType = GetDefaultFromTypeParameter(typeParameters![i]);
                result[i] = defaultType is not null ? InstantiateType(defaultType, TypeMapper.NewTypeMapper(typeParameters, result))! : baseDefaultType;
            }
            return result;
        }
        return typeArguments;
    }

    internal Type? GetDefaultFromTypeParameter(Type t)
    {
        if ((t.Flags & TypeFlags.TypeParameter) == 0)
            return null;
        var defaultType = GetResolvedTypeParameterDefault(t);
        return defaultType != noConstraintType && defaultType != circularConstraintType ? defaultType : null;
    }

    private Type GetResolvedTypeParameterDefault(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var d = t.AsTypeParameter();
        if (d.ResolvedDefaultType is null)
        {
            if (d.TargetType is not null)
            {
                var targetDefault = GetResolvedTypeParameterDefault(d.TargetType);
                d.ResolvedDefaultType = targetDefault is not null ? InstantiateType(targetDefault, d.MapperField) : noConstraintType;
            }
            else
            {
                d.ResolvedDefaultType = resolvingDefaultType;
                var defaultType = noConstraintType;
                var defaultDeclaration = t.Symbol?.Declarations?.Where(static decl => decl.Kind == Kind.TypeParameter).Select(static decl => decl.DefaultTypeSlot).FirstOrDefault(static n => n is not null);
                if (defaultDeclaration is not null)
                    defaultType = GetTypeFromTypeNode(defaultDeclaration);
                if (d.ResolvedDefaultType == resolvingDefaultType)
                    d.ResolvedDefaultType = defaultType;
            }
        }
        else if (d.ResolvedDefaultType == resolvingDefaultType)
        {
            d.ResolvedDefaultType = circularConstraintType;
            RecordCircularTypeFailure(t.Symbol?.Declarations?.FirstOrDefault()?.DefaultTypeSlot, $"type parameter default for '{t.Symbol?.Name}'");
        }
        return d.ResolvedDefaultType!;
    }

    internal Type GetDefaultOrUnknownFromTypeParameter(Type t) => GetDefaultFromTypeParameter(t) ?? UnknownType;

    internal List<Symbol>? GetNamedMembers(SymbolTable? members)
    {
        if (members is null || members.Count == 0)
            return null;
        var result = new List<Symbol>(members.Count);
        foreach (var (id, symbol) in members.All())
        {
            if (IsNamedMember(symbol, id))
                result.Add(symbol);
        }
        SortSymbols(result);
        return result;
    }

    // slices.SortFunc is not stable, but compareSymbols orders by declaration, then name, then id,
    // so equal elements do not occur.
    internal void SortSymbols(List<Symbol> symbols) => symbols.Sort(CompareSymbols);

    private bool IsNamedMember(Symbol symbol, string id) => !IsReservedMemberName(id) && SymbolIsValue(symbol);

    internal static bool IsReservedMemberName(string name) =>
        name.Length >= 2 && name[0] == InternalSymbolName.Prefix[0] && name[1] != '@' && name[1] != '#';

    internal bool SymbolIsValue(Symbol symbol) => SymbolIsValueEx(symbol, false);

    private bool SymbolIsValueEx(Symbol symbol, bool includeTypeOnlyMembers) =>
        (symbol.Flags & SymbolFlags.Value) != 0 ||
        (symbol.Flags & SymbolFlags.Alias) != 0 && (GetSymbolFlagsEx(symbol, !includeTypeOnlyMembers, false) & SymbolFlags.Value) != 0;

    internal ModifierFlags GetDeclarationModifierFlagsFromSymbol(Symbol s) => GetDeclarationModifierFlagsFromSymbolEx(s, false);

    internal ModifierFlags GetDeclarationModifierFlagsFromSymbolEx(Symbol s, bool isWrite)
    {
        var checkFlags = GetCheckFlags(s);
        if ((checkFlags & CheckFlags.Synthetic) != 0)
        {
            ModifierFlags accessModifier = 0;
            if (!isWrite && (checkFlags & CheckFlags.ContainsPublic) != 0 || isWrite && (checkFlags & CheckFlags.ContainsWritePublic) != 0)
                accessModifier = ModifierFlags.Public;
            else if (!isWrite && (checkFlags & CheckFlags.ContainsProtected) != 0 || isWrite && (checkFlags & CheckFlags.ContainsWriteProtected) != 0)
                accessModifier = ModifierFlags.Protected;
            else if (!isWrite && (checkFlags & CheckFlags.ContainsPrivate) != 0 || isWrite && (checkFlags & CheckFlags.ContainsWritePrivate) != 0)
                accessModifier = ModifierFlags.Private;
            if ((checkFlags & CheckFlags.ContainsStatic) != 0)
                return accessModifier | ModifierFlags.Static;
            return accessModifier;
        }
        if (s.ValueDeclaration is not null)
        {
            Node? declaration = null;
            if (isWrite)
                declaration = s.Declarations?.FirstOrDefault(static d => d.Kind == Kind.SetAccessor);
            if (declaration is null && (s.Flags & SymbolFlags.GetAccessor) != 0)
                declaration = s.Declarations?.FirstOrDefault(static d => d.Kind == Kind.GetAccessor);
            declaration ??= s.ValueDeclaration;
            var flags = GetCombinedModifierFlags(declaration);
            if (s.Parent is not null && (s.Parent.Flags & SymbolFlags.Class) != 0)
                return flags;
            return flags & ~ModifierFlags.AccessibilityModifier;
        }
        if ((s.Flags & SymbolFlags.Prototype) != 0)
            return ModifierFlags.Public | ModifierFlags.Static;
        return 0;
    }
}
