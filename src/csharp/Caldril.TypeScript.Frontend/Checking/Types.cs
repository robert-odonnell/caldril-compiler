// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/types.go: SignatureKind,
// IndexKind, ContextFlags, TypeFormatFlags, SymbolFormatFlags, the symbol and node link structs
// (ValueSymbolLinks, MappedSymbolLinks, DeferredSymbolLinks, AliasSymbolLinks, ModuleSymbolLinks,
// ReverseMappedSymbolLinks, LateBoundLinks, TypeAliasLinks, DeclaredTypeLinks, ArrayLiteralLinks,
// SpreadLinks, VarianceLinks, MarkedAssignmentSymbolLinks, NodeLinks, SymbolNodeLinks,
// TypeNodeLinks, EnumMemberLinks, AssertionLinks, SignatureLinks), AccessFlags, NodeCheckFlags,
// TypeFlags, ObjectFlags, VarianceFlags, TypeAlias, Type and its kinds (IntrinsicType,
// LiteralType, UniqueESSymbolType, ConstrainedType, StructuredType, ObjectType, TypeReference,
// InterfaceType, TupleType, InstantiationExpressionType, MappedType, ReverseMappedType,
// EvolvingArrayType, UnionOrIntersectionType, UnionType, IntersectionType, TypeParameter,
// IndexType, IndexedAccessType, TemplateLiteralType, StringMappingType, SubstitutionType,
// ConditionalRoot, ConditionalType), ElementFlags, TupleElementInfo, IndexFlags, SignatureFlags,
// Signature, CompositeSignature, TypePredicateKind, TypePredicate, IndexInfo, Ternary.
// From tsc/internal/ast/symbol.go and checkflags.go: CheckFlags.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Go's struct embedding with unsafe casts becomes a C# class
// hierarchy with the same shape, and the As* casts become checked casts. The arenas are
// ordinary allocation. Upstream's lazy member layout for type references (LazyState,
// MemberLayout) is not translated: type references resolve their members eagerly, as
// TypeScript 5 does, which yields the same members in the same order. The evaluator's Result
// for enum member values is an object (string, double or null).

using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Checking;

#pragma warning disable CA1069 // Upstream defines aliases with equal values on purpose.
#pragma warning disable CA1008 // Upstream's flag enums have no None member in some cases.

internal enum SignatureKind
{
    Call,
    Construct,
}

internal enum IndexKind
{
    String,
    Number,
}

[Flags]
internal enum ContextFlags : uint
{
    None = 0,
    Signature = 1 << 0, // Obtaining contextual signature
    NoConstraints = 1 << 1, // Don't obtain type variable constraints
    IgnoreNodeInferences = 1 << 2, // Ignore inference to current node and parent nodes out to the containing call for, for example, completions
    SkipBindingPatterns = 1 << 3, // Ignore contextual types applied by binding patterns
}

[Flags]
internal enum TypeFormatFlags : uint
{
    None = 0,
    NoTruncation = 1 << 0, // Don't truncate typeToString result
    WriteArrayAsGenericType = 1 << 1, // Write Array<T> instead T[]
    GenerateNamesForShadowedTypeParams = 1 << 2, // When a type parameter T is shadowing another T, generate a name for it so it can still be referenced
    UseStructuralFallback = 1 << 3, // When an alias cannot be named by its symbol, rather than report an error, fallback to a structural printout if possible
    WriteTypeArgumentsOfSignature = 1 << 5, // Write the type arguments instead of type parameters of the signature
    UseFullyQualifiedType = 1 << 6, // Write out the fully qualified type name (eg. Module.Type, instead of Type)
    SuppressAnyReturnType = 1 << 8, // If the return type is any-like, don't offer a return type.
    MultilineObjectLiterals = 1 << 10, // Always print object literals across multiple lines (only used to map into node builder flags)
    WriteClassExpressionAsTypeLiteral = 1 << 11, // Write a type literal instead of (Anonymous class)
    UseTypeOfFunction = 1 << 12, // Write typeof instead of function type literal
    OmitParameterModifiers = 1 << 13, // Omit modifiers on parameters
    UseAliasDefinedOutsideCurrentScope = 1 << 14, // For a `type T = ... ` defined in a different file, write `T` instead of its value, even though `T` can't be accessed in the current scope.
    UseSingleQuotesForStringLiteralType = 1 << 28, // Use single quotes for string literal type
    NoTypeReduction = 1 << 29, // Don't call getReducedType
    UseInstantiationExpressions = 1 << 30, // Use instantiation expressions for qualified instantiated names like Foo<string>.Bar
    OmitThisParameter = 1 << 25,
    WriteCallStyleSignature = 1 << 27, // Write construct signatures as call style signatures
    // Error Handling
    AllowUniqueESSymbolType = 1 << 20, // This is bit 20 to align with the same bit in `NodeBuilderFlags`
    // TypeFormatFlags exclusive
    AddUndefined = 1 << 17, // Add undefined to types of initialized, non-optional parameters
    WriteArrowStyleSignature = 1 << 18, // Write arrow style signature
    // State
    InArrayType = 1 << 19, // Writing an array element type
    InElementType = 1 << 21, // Writing an array or union element type
    InFirstTypeArgument = 1 << 22, // Writing first type argument of the instantiated type
    InTypeAlias = 1 << 23, // Writing type in type alias declaration

    NodeBuilderFlagsMask = NoTruncation | WriteArrayAsGenericType | GenerateNamesForShadowedTypeParams | UseStructuralFallback | WriteTypeArgumentsOfSignature |
        UseFullyQualifiedType | SuppressAnyReturnType | MultilineObjectLiterals | WriteClassExpressionAsTypeLiteral |
        UseTypeOfFunction | OmitParameterModifiers | UseAliasDefinedOutsideCurrentScope | AllowUniqueESSymbolType | InTypeAlias |
        UseInstantiationExpressions | UseSingleQuotesForStringLiteralType | NoTypeReduction | OmitThisParameter,
}

[Flags]
internal enum SymbolFormatFlags : uint
{
    None = 0,
    WriteTypeParametersOrArguments = 1 << 0,
    UseOnlyExternalAliasing = 1 << 1,
    AllowAnyNodeKind = 1 << 2,
    UseAliasDefinedOutsideCurrentScope = 1 << 3,
    WriteComputedProps = 1 << 4,
    DoNotIncludeSymbolChain = 1 << 5,
}

// ast/checkflags.go
[Flags]
internal enum CheckFlags : uint
{
    None = 0,
    Instantiated = 1 << 0, // Instantiated symbol
    SyntheticProperty = 1 << 1, // Property in union or intersection type
    SyntheticMethod = 1 << 2, // Method in union or intersection type
    Readonly = 1 << 3, // Readonly transient symbol
    ReadPartial = 1 << 4, // Synthetic property present in some but not all constituents
    WritePartial = 1 << 5, // Synthetic property present in some but only satisfied by an index signature in others
    HasNonUniformType = 1 << 6, // Synthetic property with non-uniform type in constituents
    HasLiteralType = 1 << 7, // Synthetic property with at least one literal type in constituents
    ContainsPublic = 1 << 8, // Synthetic property with public constituent(s)
    ContainsProtected = 1 << 9, // Synthetic property with protected constituent(s)
    ContainsPrivate = 1 << 10, // Synthetic property with private constituent(s)
    ContainsWritePublic = 1 << 11, // Synthetic property with public set accessors(s)
    ContainsWriteProtected = 1 << 12, // Synthetic property with protected set accessors(s)
    ContainsWritePrivate = 1 << 13, // Synthetic property with private set accessors(s)
    ContainsStatic = 1 << 14, // Synthetic property with static constituent(s)
    Late = 1 << 15, // Late-bound symbol for a computed property with a dynamic name
    ReverseMapped = 1 << 16, // Property of reverse-inferred homomorphic mapped type
    OptionalParameter = 1 << 17, // Optional parameter
    RestParameter = 1 << 18, // Rest parameter
    DeferredType = 1 << 19, // Calculation of the type of this symbol is deferred due to processing costs, should be fetched with `getTypeOfSymbolWithDeferredType`
    HasNeverType = 1 << 20, // Synthetic property with at least one never type in constituents
    Mapped = 1 << 21, // Property of mapped type
    StripOptional = 1 << 22, // Strip optionality in mapped property
    Unresolved = 1 << 23, // Unresolved type alias symbol
    IsDiscriminantComputed = 1 << 24, // IsDiscriminant flags has been computed
    IsDiscriminant = 1 << 25, // Discriminant property
    IndexSymbol = 1 << 26, // Synthetic property created from index signature
    Synthetic = SyntheticProperty | SyntheticMethod,
    NonUniformAndLiteral = HasNonUniformType | HasLiteralType,
    Partial = ReadPartial | WritePartial,
}

// Links for value symbols

internal interface IValueSymbolLinks
{
    Type? ResolvedType { get; set; }
    Symbol? Target { get; set; }
    TypeMapper? Mapper { get; set; }
    Type? WriteType { get; set; }
    Type? NameType { get; set; }
    // The mapped type, union or intersection a synthetic property belongs to.
    Type? ContainingType { get; set; }
}

internal sealed class ValueSymbolLinks : IValueSymbolLinks
{
    public Type? ResolvedType { get; set; }

    // A bound name usually needs just its type.
    private sealed class More
    {
        internal Symbol? Target;
        internal TypeMapper? Mapper;
        internal Type? WriteType, NameType, ContainingType;
    }

    private More? more;
    public Symbol? Target { get => more?.Target; set => (more ??= new()).Target = value; }
    public TypeMapper? Mapper { get => more?.Mapper; set => (more ??= new()).Mapper = value; }
    public Type? WriteType { get => more?.WriteType; set => (more ??= new()).WriteType = value; }
    public Type? NameType { get => more?.NameType; set => (more ??= new()).NameType = value; }
    public Type? ContainingType { get => more?.ContainingType; set => (more ??= new()).ContainingType = value; }
}

// Additional links for mapped symbols
internal sealed class MappedSymbolLinks
{
    public Type? KeyType; // Key type for mapped type member
    public Symbol? SyntheticOrigin; // For a property on a mapped or spread type, points back to the original property
}

// Additional links for deferred type symbols
internal sealed class DeferredSymbolLinks
{
    public Type? Parent; // Source union/intersection of a deferred type
    public List<Type>? Constituents; // Calculated list of constituents for a deferred type
    public List<Type>? WriteConstituents; // Constituents of a deferred `writeType`
}

// Links for alias symbols
internal sealed class AliasSymbolLinks
{
    public Symbol? ImmediateTarget;
    public Symbol? AliasTarget; // Resolved (non-alias) target of an alias
    public bool Referenced;
    public Node? TypeOnlyDeclaration;
}

// Links for module symbols
internal sealed class ModuleSymbolLinks
{
    public SymbolTable? ResolvedExports;
    public Dictionary<string, Node>? TypeOnlyExportStarMap; // Set of symbols re-exported through `export type *`
    public bool ExportsChecked;
}

internal sealed class ReverseMappedSymbolLinks
{
    public Type? PropertyType;
    public Type? MappedType;
    public Type? ConstraintType;
}

// Links for late-bound symbols
internal sealed class LateBoundLinks
{
    public Symbol? LateSymbol;
}

// Links for type aliases
internal sealed class TypeAliasLinks
{
    public Type? DeclaredType;
    public List<Type>? TypeParameters; // Type parameters of type alias (null if non-generic)
    public Dictionary<string, Type>? Instantiations; // Instantiations of generic type alias (null if non-generic)
    public bool IsConstructorDeclaredProperty;
}

// Links for declared types (type parameters, class types, interface types, enums)
internal sealed class DeclaredTypeLinks
{
    public Type? DeclaredType;
    public bool InterfaceChecked;
    public bool IndexSignaturesChecked;
    public bool TypeParametersChecked;
    public bool EnumChecked;
}

internal sealed class ArrayLiteralLinks
{
    public bool IndicesComputed;
    public int FirstSpreadIndex; // Index of first spread expression (or -1 if none)
    public int LastSpreadIndex; // Index of last spread expression (or -1 if none)
}

internal enum MembersOrExportsResolutionKind
{
    ResolvedExports = 0,
    ResolvedMembers = 1,
}

// Links for synthetic spread properties
internal sealed class SpreadLinks
{
    public Symbol? LeftSpread;
    public Symbol? RightSpread;
}

internal sealed class VarianceLinks
{
    public List<VarianceFlags>? Variances;
}

[Flags]
internal enum VarianceFlags : uint
{
    Invariant = 0, // Neither covariant nor contravariant
    Covariant = 1 << 0, // Covariant
    Contravariant = 1 << 1, // Contravariant
    Bivariant = Covariant | Contravariant, // Both covariant and contravariant
    Independent = 1 << 2, // Unwitnessed type parameter
    VarianceMask = Invariant | Covariant | Contravariant | Independent, // Mask containing all measured variances without the unmeasurable flag
    Unmeasurable = 1 << 3, // Variance result is unusable - relationship relies on structural comparisons which are not reflected in generic relationships
    Unreliable = 1 << 4, // Variance result is unreliable - checking may produce false negatives, but not false positives
    AllowsStructuralFallback = Unmeasurable | Unreliable,
}

internal sealed class MarkedAssignmentSymbolLinks
{
    public int LastAssignmentPos;
    public bool HasDefiniteAssignment;
}

[Flags]
internal enum AccessFlags : uint
{
    None = 0,
    IncludeUndefined = 1 << 0,
    NoIndexSignatures = 1 << 1,
    Writing = 1 << 2,
    CacheSymbol = 1 << 3,
    AllowMissing = 1 << 4,
    ExpressionPosition = 1 << 5,
    ReportDeprecated = 1 << 6,
    SuppressNoImplicitAnyError = 1 << 7,
    Contextual = 1 << 8,
    Persistent = IncludeUndefined,
}

[Flags]
internal enum NodeCheckFlags : uint
{
    None = 0,
    TypeChecked = 1 << 0, // Node has been type checked
    ContextChecked = 1 << 6, // Contextual types have been assigned
    EnumValuesComputed = 1 << 10, // Values for enum members have been computed, and any errors have been reported for them.
    AssignmentsMarked = 1 << 17, // Parameter assignments have been marked
    ContainsClassWithPrivateIdentifiers = 1 << 20,
    ContainsSuperPropertyInStaticInitializer = 1 << 21,
    InCheckIdentifier = 1 << 22,
    InitializerIsUndefined = 1 << 24,
    InitializerIsUndefinedComputed = 1 << 25,
}

// Common links
internal sealed class NodeLinks
{
    public NodeCheckFlags Flags;
}

// Links for enum members
internal sealed class EnumMemberLinks
{
    public object? Value; // Constant value of enum member (string, double, or null when not constant)
    public bool HasValue;
    public bool IsSyntacticallyString;
    public bool ResolvedOtherFiles;
}

// Links for assertion expressions
internal sealed class AssertionLinks
{
    public Type? ExprType;
}

// Note that for types of different kinds, the numeric values of TypeFlags determine the order
// computed by the CompareTypes function and therefore the order of constituent types in union types.
// Since union type processing often bails out early when a result is known, it is important to order
// TypeFlags in increasing order of potential type complexity. In particular, indexed access and
// conditional types should sort last as those types are potentially recursive and possibly infinite.
[Flags]
internal enum TypeFlags : uint
{
    None = 0,
    Any = 1 << 0,
    Unknown = 1 << 1,
    Undefined = 1 << 2,
    Null = 1 << 3,
    Void = 1 << 4,
    String = 1 << 5,
    Number = 1 << 6,
    BigInt = 1 << 7,
    Boolean = 1 << 8,
    ESSymbol = 1 << 9, // Type of symbol primitive introduced in ES6
    StringLiteral = 1 << 10,
    NumberLiteral = 1 << 11,
    BigIntLiteral = 1 << 12,
    BooleanLiteral = 1 << 13,
    UniqueESSymbol = 1 << 14, // unique symbol
    EnumLiteral = 1 << 15, // Always combined with StringLiteral, NumberLiteral, or Union
    Enum = 1 << 16, // Numeric computed enum member value (must be right after EnumLiteral, see getSortOrderFlags)
    NonPrimitive = 1 << 17, // intrinsic object type
    Never = 1 << 18, // Never type
    TypeParameter = 1 << 19, // Type parameter
    Object = 1 << 20, // Object type
    Index = 1 << 21, // keyof T
    TemplateLiteral = 1 << 22, // Template literal type
    StringMapping = 1 << 23, // Uppercase/Lowercase type
    Substitution = 1 << 24, // Type parameter substitution
    IndexedAccess = 1 << 25, // T[K]
    Conditional = 1 << 26, // T extends U ? X : Y
    Union = 1 << 27, // Union (T | U)
    Intersection = 1 << 28, // Intersection (T & U)
    Reserved1 = 1 << 29, // Used by union/intersection type construction
    Reserved2 = 1 << 30, // Used by union/intersection type construction
    Reserved3 = 1u << 31,

    AnyOrUnknown = Any | Unknown,
    Nullable = Undefined | Null,
    Literal = StringLiteral | NumberLiteral | BigIntLiteral | BooleanLiteral,
    Unit = Enum | Literal | UniqueESSymbol | Nullable,
    Freshable = Enum | Literal,
    StringOrNumberLiteral = StringLiteral | NumberLiteral,
    StringOrNumberLiteralOrUnique = StringLiteral | NumberLiteral | UniqueESSymbol,
    DefinitelyFalsy = StringLiteral | NumberLiteral | BigIntLiteral | BooleanLiteral | Void | Undefined | Null,
    PossiblyFalsy = DefinitelyFalsy | String | Number | BigInt | Boolean,
    Intrinsic = Any | Unknown | String | Number | BigInt | ESSymbol | Void | Undefined | Null | Never | NonPrimitive,
    StringLike = String | StringLiteral | TemplateLiteral | StringMapping,
    NumberLike = Number | NumberLiteral | Enum,
    BigIntLike = BigInt | BigIntLiteral,
    BooleanLike = Boolean | BooleanLiteral,
    EnumLike = Enum | EnumLiteral,
    ESSymbolLike = ESSymbol | UniqueESSymbol,
    VoidLike = Void | Undefined,
    Primitive = StringLike | NumberLike | BigIntLike | BooleanLike | EnumLike | ESSymbolLike | VoidLike | Null,
    DefinitelyNonNullable = StringLike | NumberLike | BigIntLike | BooleanLike | EnumLike | ESSymbolLike | Object | NonPrimitive,
    DisjointDomains = NonPrimitive | StringLike | NumberLike | BigIntLike | BooleanLike | ESSymbolLike | VoidLike | Null,
    UnionOrIntersection = Union | Intersection,
    StructuredType = Object | Union | Intersection,
    TypeVariable = TypeParameter | IndexedAccess,
    InstantiableNonPrimitive = TypeVariable | Conditional | Substitution,
    InstantiablePrimitive = Index | TemplateLiteral | StringMapping,
    Instantiable = InstantiableNonPrimitive | InstantiablePrimitive,
    StructuredOrInstantiable = StructuredType | Instantiable,
    ObjectFlagsType = Any | Nullable | Never | Object | Union | Intersection,
    Simplifiable = IndexedAccess | Conditional | Index,
    Singleton = Any | Unknown | String | Number | Boolean | BigInt | ESSymbol | Void | Undefined | Null | Never | NonPrimitive,
    // 'Narrowable' types are types where narrowing actually narrows.
    // This *should* be every type other than null, undefined, void, and never
    Narrowable = Any | Unknown | StructuredOrInstantiable | StringLike | NumberLike | BigIntLike | BooleanLike | ESSymbol | UniqueESSymbol | NonPrimitive,
    // The following flags are aggregated during union and intersection type construction
    IncludesMask = Any | Unknown | Primitive | Never | Object | Union | Intersection | NonPrimitive | TemplateLiteral | StringMapping,
    // The following flags are used for different purposes during union and intersection type construction
    IncludesMissingType = TypeParameter,
    IncludesNonWideningType = Index,
    IncludesWildcard = IndexedAccess,
    IncludesEmptyObject = Conditional,
    IncludesInstantiable = Substitution,
    IncludesConstrainedTypeVariable = Reserved1,
    IncludesError = Reserved2,
    NotPrimitiveUnion = Any | Unknown | Void | Never | Object | Intersection | IncludesInstantiable,
}

// Types included in TypeFlags.ObjectFlagsType have an objectFlags property. Some ObjectFlags
// are specific to certain types and reuse the same bit position. Those ObjectFlags require a check
// for a certain TypeFlags value to determine their meaning.
[Flags]
internal enum ObjectFlags : uint
{
    None = 0,
    Class = 1 << 0, // Class
    Interface = 1 << 1, // Interface
    Reference = 1 << 2, // Generic type reference
    Tuple = 1 << 3, // Synthesized generic tuple type
    Anonymous = 1 << 4, // Anonymous
    Mapped = 1 << 5, // Mapped
    Instantiated = 1 << 6, // Instantiated anonymous or mapped type
    ObjectLiteral = 1 << 7, // Originates in an object literal
    EvolvingArray = 1 << 8, // Evolving array type
    ObjectLiteralPatternWithComputedProperties = 1 << 9, // Object literal pattern with computed properties
    ReverseMapped = 1 << 10, // Object contains a property from a reverse-mapped type
    JsxAttributes = 1 << 11, // Jsx attributes type
    JSLiteral = 1 << 12, // Object type declared in JS - disables errors on read/write of nonexisting members
    FreshLiteral = 1 << 13, // Fresh object literal
    ArrayLiteral = 1 << 14, // Originates in an array literal
    PrimitiveUnion = 1 << 15, // Union of only primitive types
    ContainsWideningType = 1 << 16, // Type is or contains undefined or null widening type
    ContainsObjectOrArrayLiteral = 1 << 17, // Type is or contains object literal type
    NonInferrableType = 1 << 18, // Type is or contains anyFunctionType or silentNeverType
    CouldContainTypeVariablesComputed = 1 << 19, // CouldContainTypeVariables flag has been computed
    CouldContainTypeVariables = 1 << 20, // Type could contain a type variable
    MembersResolved = 1 << 21, // Members have been resolved

    ClassOrInterface = Class | Interface,
    RequiresWidening = ContainsWideningType | ContainsObjectOrArrayLiteral,
    PropagatingFlags = ContainsWideningType | ContainsObjectOrArrayLiteral | NonInferrableType,
    InstantiatedMapped = Mapped | Instantiated,
    // Object flags that uniquely identify the kind of ObjectType
    ObjectTypeKindMask = ClassOrInterface | Reference | Tuple | Anonymous | Mapped | ReverseMapped | EvolvingArray | InstantiationExpressionType | SingleSignatureType,
    // Flags that require TypeFlags.Object
    ContainsSpread = 1 << 22, // Object literal contains spread operation
    ObjectRestType = 1 << 23, // Originates in object rest declaration
    InstantiationExpressionType = 1 << 24, // Originates in instantiation expression
    SingleSignatureType = 1 << 25, // A single signature type extracted from a potentially broader type
    IsClassInstanceClone = 1 << 26, // Type is a clone of a class instance type
    // Flags that require TypeFlags.Object and ObjectFlags.Reference
    IdenticalBaseTypeCalculated = 1 << 27, // has had `getSingleBaseForNonAugmentingSubtype` invoked on it already
    IdenticalBaseTypeExists = 1 << 28, // has a defined cachedEquivalentBaseType member
    FromTypeNode = 1 << 29, // Originates in resolution of AST type node
    // Flags that require TypeFlags.UnionOrIntersection or TypeFlags.Substitution
    IsGenericTypeComputed = 1 << 22, // IsGenericObjectType flag has been computed
    IsGenericObjectType = 1 << 23, // Union or intersection contains generic object type
    IsGenericIndexType = 1 << 24, // Union or intersection contains generic index type
    IsGenericType = IsGenericObjectType | IsGenericIndexType,
    // Flags that require TypeFlags.Union
    ContainsIntersections = 1 << 25, // Union contains intersections
    IsUnknownLikeUnionComputed = 1 << 26, // IsUnknownLikeUnion flag has been computed
    IsUnknownLikeUnion = 1 << 27, // Union of null, undefined, and empty object type
    IsUniformEnumComputed = 1 << 28, // IsUniformEnum flag has been computed
    IsUniformEnum = 1 << 29, // Union contains uniform literal types
    // Flags that require TypeFlags.Intersection
    IsNeverIntersectionComputed = 1 << 25, // IsNeverLike flag has been computed
    IsNeverIntersection = 1 << 26, // Intersection reduces to never
    IsConstrainedTypeVariable = 1 << 27, // T & C, where T's constraint and C are primitives, object, or {}
}

internal sealed class TypeAlias(Symbol symbol, IReadOnlyList<Type>? typeArguments)
{
    public Symbol Symbol { get; } = symbol;

    public IReadOnlyList<Type>? TypeArguments { get; } = typeArguments;
}

// Type: the header every concrete type has (flags, objectFlags, id, symbol, alias).
internal class Type
{
    public TypeFlags Flags;
    public ObjectFlags ObjectFlags;
    public int Id;
    public Symbol? Symbol;
    public TypeAlias? Alias;
    public Checker Checker = null!;

    public IntrinsicType AsIntrinsicType() => (IntrinsicType)this;
    public LiteralType AsLiteralType() => (LiteralType)this;
    public UniqueESSymbolType AsUniqueESSymbolType() => (UniqueESSymbolType)this;
    public TupleType AsTupleType() => (TupleType)this;
    public InstantiationExpressionType AsInstantiationExpressionType() => (InstantiationExpressionType)this;
    public MappedType AsMappedType() => (MappedType)this;
    public ReverseMappedType AsReverseMappedType() => (ReverseMappedType)this;
    public EvolvingArrayType AsEvolvingArrayType() => (EvolvingArrayType)this;
    public TypeParameter AsTypeParameter() => (TypeParameter)this;
    public UnionType AsUnionType() => (UnionType)this;
    public IntersectionType AsIntersectionType() => (IntersectionType)this;
    public IndexType AsIndexType() => (IndexType)this;
    public IndexedAccessType AsIndexedAccessType() => (IndexedAccessType)this;
    public TemplateLiteralType AsTemplateLiteralType() => (TemplateLiteralType)this;
    public StringMappingType AsStringMappingType() => (StringMappingType)this;
    public SubstitutionType AsSubstitutionType() => (SubstitutionType)this;
    public ConditionalType AsConditionalType() => (ConditionalType)this;

    // Casts for embedded struct types (null when the type is not of that family)
    public ConstrainedType? AsConstrainedType() => this as ConstrainedType;
    public StructuredType? AsStructuredType() => this as StructuredType;
    public ObjectType? AsObjectType() => this as ObjectType;
    public TypeReference? AsTypeReference() => this as TypeReference;
    public InterfaceType? AsInterfaceType() => this as InterfaceType;
    public UnionOrIntersectionType? AsUnionOrIntersectionType() => this as UnionOrIntersectionType;

    public IReadOnlyList<Type> Distributed()
    {
        if ((Flags & TypeFlags.Union) != 0)
            return AsUnionType().TypeList;
        if ((Flags & TypeFlags.Never) != 0)
            return [];
        return [this];
    }

    // Common accessors

    public Type? Target()
    {
        if ((Flags & TypeFlags.Object) != 0)
            return ((ObjectType)this).TargetType;
        if ((Flags & TypeFlags.TypeParameter) != 0)
            return AsTypeParameter().TargetType;
        if ((Flags & TypeFlags.Index) != 0)
            return AsIndexType().TargetType;
        if ((Flags & TypeFlags.StringMapping) != 0)
            return AsStringMappingType().TargetType;
        throw new InvalidOperationException("Unhandled case in Type.Target");
    }

    public TypeMapper? Mapper()
    {
        if ((Flags & TypeFlags.Object) != 0)
            return ((ObjectType)this).MapperField;
        if ((Flags & TypeFlags.TypeParameter) != 0)
            return AsTypeParameter().MapperField;
        if ((Flags & TypeFlags.Conditional) != 0)
            return AsConditionalType().MapperField;
        throw new InvalidOperationException("Unhandled case in Type.Mapper");
    }

    public IReadOnlyList<Type> Types()
    {
        if ((Flags & TypeFlags.UnionOrIntersection) != 0)
            return ((UnionOrIntersectionType)this).TypeList;
        if ((Flags & TypeFlags.TemplateLiteral) != 0)
            return AsTemplateLiteralType().TypeList;
        throw new InvalidOperationException("Unhandled case in Type.Types");
    }

    public InterfaceType TargetInterfaceType() => (InterfaceType)AsTypeReference()!.TargetType!;

    public TupleType TargetTupleType() => (TupleType)AsTypeReference()!.TargetType!;

    public bool IsUnion() => (Flags & TypeFlags.Union) != 0;
    public bool IsString() => (Flags & TypeFlags.String) != 0;
    public bool IsIntersection() => (Flags & TypeFlags.Intersection) != 0;
    public bool IsStringLiteral() => (Flags & TypeFlags.StringLiteral) != 0;
    public bool IsNumberLiteral() => (Flags & TypeFlags.NumberLiteral) != 0;
    public bool IsBigIntLiteral() => (Flags & TypeFlags.BigIntLiteral) != 0;
    public bool IsEnumLiteral() => (Flags & TypeFlags.EnumLiteral) != 0;
    public bool IsBooleanLike() => (Flags & TypeFlags.BooleanLike) != 0;
    public bool IsStringLike() => (Flags & TypeFlags.StringLike) != 0;
    public bool IsClass() => (ObjectFlags & ObjectFlags.Class) != 0;
    public bool IsTypeParameter() => (Flags & TypeFlags.TypeParameter) != 0;
    public bool IsIndex() => (Flags & TypeFlags.Index) != 0;

    public override string ToString() => $"#{Id} {Flags} {ObjectFlags}";

    public override int GetHashCode() => Id;
}

internal sealed class IntrinsicType : Type
{
    public string IntrinsicName = "";
    public KeptNull? Kept; // Caldril: Profile/Checker.KeptNulls.cs
}

internal sealed class LiteralType : Type
{
    public object? Value; // string | double | bool | PseudoBigInt | null (computed enum)
    public Type? FreshType; // Fresh version of type
    public Type? RegularType; // Regular version of type
}

internal sealed class UniqueESSymbolType : Type
{
    public string Name = "";
}

// ConstrainedType (type with computed base constraint)
internal class ConstrainedType : Type
{
    public Type? ResolvedBaseConstraint;
}

// StructuredType (base of all types with members)
internal class StructuredType : ConstrainedType
{
    public SymbolTable? Members;
    public IReadOnlyList<Symbol>? Properties;
    public List<Signature>? Signatures; // Signatures (call + construct)
    public int CallSignatureCount; // Count of call signatures
    public List<IndexInfo>? IndexInfos;
    public Type? ObjectTypeWithoutAbstractConstructSignatures;

    public IReadOnlyList<Signature> CallSignatures() => SignaturesFrom(0, CallSignatureCount);

    public IReadOnlyList<Signature> ConstructSignatures() => SignaturesFrom(CallSignatureCount, (Signatures?.Count ?? 0) - CallSignatureCount);

    // Nearly every type has signatures of one kind only, and then the list is not copied: it is replaced, never changed in place.
    private List<Signature> SignaturesFrom(int start, int count) =>
        Signatures is null || count == 0 ? [] : count == Signatures.Count ? Signatures : Signatures.GetRange(start, count);

    public IReadOnlyList<Symbol> GetProperties() => Properties ?? (IReadOnlyList<Symbol>)[];

    public IReadOnlyList<IndexInfo> GetIndexInfos() => IndexInfos ?? (IReadOnlyList<IndexInfo>)[];
}

// Except for tuple type references and reverse mapped types, all object types have an associated symbol.
//
// InterfaceType:
// ObjectFlags.Class: Originating non-generic class type
// ObjectFlags.Class|ObjectFlags.Reference: Originating generic class type
// ObjectFlags.Interface: Originating non-generic interface type
// ObjectFlags.Interface|ObjectFlags.Reference: Originating generic interface type
//
// TupleType:
// ObjectFlags.Reference|ObjectFlags.Tuple: Originating generic tuple type (synthesized)
//
// TypeReference
// ObjectFlags.Reference: Instantiated generic class, interface, or tuple type
//
// ObjectType:
// ObjectFlags.Anonymous: Originating anonymous object type
// ObjectFlags.Anonymous|ObjectFlags.Instantiated: Instantiated anonymous object type
//
// MappedType:
// ObjectFlags.Mapped: Originating mapped type
// ObjectFlags.Mapped|ObjectFlags.Instantiated: Instantiated mapped type
//
// InstantiationExpressionType:
// ObjectFlags.Anonymous|ObjectFlags.InstantiationExpression: Originating instantiation expression type
//
// ReverseMappedType:
// ObjectFlags.Anonymous|ObjectFlags.ReverseMapped: Reverse mapped type
//
// EvolvingArrayType:
// ObjectFlags.EvolvingArray: Evolving array type
internal class ObjectType : StructuredType
{
    public Type? TargetType; // Target of instantiated type
    public TypeMapper? MapperField; // Type mapper for instantiated type
    public Dictionary<string, Type>? Instantiations; // Map of type instantiations
}

// TypeReference (instantiation of an InterfaceType)
internal class TypeReference : ObjectType
{
    public Node? Node; // TypeReferenceNode | ArrayTypeNode | TupleTypeNode when deferred, else null
    public List<Type>? ResolvedTypeArguments;
}

// InterfaceType (when generic, serves as reference to instantiation of itself)
internal class InterfaceType : TypeReference
{
    // Type parameters (outer + local + thisType), set once and never changed in place
    public List<Type>? AllTypeParameters { get; set { field = value; typeParameters = null; } }
    private List<Type>? typeParameters; // The outer and local ones, asked for at every reference to the type
    public int OuterTypeParameterCount; // Count of outer type parameters
    public Type? ThisType; // The "this" type (null if none)
    public bool BaseTypesResolved;
    public bool DeclaredMembersResolved;
    public OrderedDictionary<string, int>? MemberLayout;
    public Type? ResolvedBaseConstructorType;
    public List<Type>? ResolvedBaseTypes;
    public SymbolTable? DeclaredMembers; // Declared members
    public List<Signature>? DeclaredCallSignatures; // Declared call signatures
    public List<Signature>? DeclaredConstructSignatures; // Declared construct signatures
    public List<IndexInfo>? DeclaredIndexInfos; // Declared index signatures

    public IReadOnlyList<Type> OuterTypeParameters() =>
        AllTypeParameters is not { Count: > 0 } all ? [] : all.GetRange(0, OuterTypeParameterCount);

    public IReadOnlyList<Type> LocalTypeParameters() =>
        AllTypeParameters is not { Count: > 0 } all ? [] : all.GetRange(OuterTypeParameterCount, all.Count - 1 - OuterTypeParameterCount);

    public IReadOnlyList<Type> TypeParameters() =>
        AllTypeParameters is not { Count: > 0 } all ? [] : typeParameters ??= all.GetRange(0, all.Count - 1);
}

[Flags]
internal enum ElementFlags : uint
{
    None = 0,
    Required = 1 << 0, // T
    Optional = 1 << 1, // T?
    Rest = 1 << 2, // ...T[]
    Variadic = 1 << 3, // ...T
    Fixed = Required | Optional,
    Variable = Rest | Variadic,
    NonRequired = Optional | Rest | Variadic,
    NonRest = Required | Optional | Variadic,
}

internal readonly record struct TupleElementInfo(ElementFlags Flags, Node? LabeledDeclaration);

internal sealed class TupleType : InterfaceType
{
    public List<TupleElementInfo> ElementInfos = [];
    public int MinLength; // Number of required or variadic elements
    public int FixedLength; // Number of initial required or optional elements
    public ElementFlags CombinedFlags;
    public bool Readonly;

    public List<ElementFlags> ElementFlagsList() => [.. ElementInfos.Select(static info => info.Flags)];
}

internal sealed class InstantiationExpressionType : ObjectType
{
    public Node? Node;
}

internal sealed class MappedType : ObjectType
{
    public Node Declaration = null!;
    public Type? TypeParameter;
    public Type? ConstraintType;
    public Type? NameType;
    public bool NameTypeResolved;
    public Type? TemplateType;
    public Type? ModifiersType;
    public Type? ResolvedApparentType;
    public bool ContainsError;
}

internal sealed class ReverseMappedType : ObjectType
{
    public Type Source = null!;
    public Type MappedType = null!;
    public Type ConstraintType = null!;
}

internal sealed class EvolvingArrayType : ObjectType
{
    public Type ElementType = null!;
    public Type? FinalArrayType;
}

internal class UnionOrIntersectionType : StructuredType
{
    public List<Type> TypeList = [];
    public SymbolTable? PropertyCache;
    public SymbolTable? PropertyCacheWithoutFunctionPropertyAugment;
    public List<Symbol>? ResolvedProperties;
}

internal sealed class UnionType : UnionOrIntersectionType
{
    public Type? ResolvedReducedType;
    public Type? RegularType;
    public Type? Origin; // Denormalized union, intersection, or index type in which union originates
    public string? KeyPropertyName; // Property with unique unit type that exists in every object/intersection in union type
    public Dictionary<Type, Type>? ConstituentMap; // Constituents keyed by unit type discriminants
}

internal sealed class IntersectionType : UnionOrIntersectionType
{
    public Type? ResolvedApparentType;
    public Type? UniqueLiteralFilledInstantiation; // Instantiation with type parameters mapped to never type
}

internal sealed class TypeParameter : ConstrainedType
{
    public Type? Constraint;
    public Type? TargetType;
    public TypeMapper? MapperField;
    public bool IsThisType;
    public bool IsDistributed;
    public Type? ResolvedDefaultType;
    public Type? DistributedType;
}

[Flags]
internal enum IndexFlags : uint
{
    None = 0,
    StringsOnly = 1 << 0,
    NoIndexSignatures = 1 << 1,
    NoReducibleCheck = 1 << 2,
}

internal sealed class IndexType : ConstrainedType
{
    public Type TargetType = null!;
    public IndexFlags IndexFlags;
}

internal sealed class IndexedAccessType : ConstrainedType
{
    public Type ObjectType = null!;
    public Type IndexType = null!;
    public AccessFlags AccessFlags; // Only includes AccessFlags.Persistent
}

internal sealed class TemplateLiteralType : ConstrainedType
{
    public int TextLength;
    public List<string> Texts = []; // Always one element longer than types
    public List<Type> TypeList = []; // Always at least one element
}

internal sealed class StringMappingType : ConstrainedType
{
    public Type TargetType = null!;
}

internal sealed class SubstitutionType : ConstrainedType
{
    public Type BaseType = null!; // Target type
    public Type SubstConstraint = null!; // Constraint that target type is known to satisfy
}

internal sealed class ConditionalRoot
{
    public Node Node = null!;
    public Type CheckType = null!;
    public Type ExtendsType = null!;
    public bool IsDistributive;
    public List<Type>? InferTypeParameters;
    public List<Type>? OuterTypeParameters;
    public Dictionary<string, Type>? Instantiations;
    public TypeAlias? Alias;
}

internal sealed class ConditionalType : ConstrainedType
{
    public ConditionalRoot Root = null!;
    public Type CheckType = null!;
    public Type ExtendsType = null!;
    public Type? ResolvedTrueType;
    public Type? ResolvedFalseType;
    public Type? ResolvedInferredTrueType; // The `trueType` instantiated with the `combinedMapper`, if present
    public Type? ResolvedDefaultConstraint;
    public Type? ResolvedConstraintOfDistributive;
    public bool ResolvedConstraintOfDistributiveComputed;
    public TypeMapper? MapperField;
    public TypeMapper? CombinedMapper;
}

[Flags]
internal enum SignatureFlags : uint
{
    None = 0,
    // Propagating flags
    HasRestParameter = 1 << 0, // Indicates last parameter is rest parameter
    HasLiteralTypes = 1 << 1, // Indicates signature is specialized
    Construct = 1 << 2, // Indicates signature is a construct signature
    Abstract = 1 << 3, // Indicates signature comes from an abstract class, abstract construct signature, or abstract constructor type
    // Non-propagating flags
    IsInnerCallChain = 1 << 4, // Indicates signature comes from a CallChain nested in an outer OptionalChain
    IsOuterCallChain = 1 << 5, // Indicates signature comes from a CallChain that is the outermost chain of an optional expression
    IsUntypedSignatureInJSFile = 1 << 6, // Indicates signature is from a js file and has no types
    IsNonInferrable = 1 << 7, // Indicates signature comes from a non-inferrable type
    IsSignatureCandidateForOverloadFailure = 1 << 8,
    // We do not propagate `IsInnerCallChain` or `IsOuterCallChain` to instantiated signatures, as that would result in us
    // attempting to add `| undefined` on each recursive call to `getReturnTypeOfSignature` when
    // instantiating the return type.
    PropagatingFlags = HasRestParameter | HasLiteralTypes | Construct | Abstract | IsUntypedSignatureInJSFile | IsSignatureCandidateForOverloadFailure,
    CallChainFlags = IsInnerCallChain | IsOuterCallChain,
}

internal sealed class Signature
{
    public int Id;
    public SignatureFlags Flags;
    public int MinArgumentCount;
    public int ResolvedMinArgumentCount = -1;
    public Node? Declaration;
    public List<Symbol> Parameters = [];
    public Type? ResolvedReturnType;
    public Signature? Target;
    public TypeMapper? Mapper;
    public List<Type>? TypeParameters;
    public Symbol? ThisParameter;
    public TypePredicate? ResolvedTypePredicate;
    public Type? IsolatedSignatureType;
    public CompositeSignature? Composite;

    public bool HasRestParameter() => (Flags & SignatureFlags.HasRestParameter) != 0;

    public override string ToString() => $"Signature#{Id} {Declaration}";
}

internal sealed class CompositeSignature(bool isUnion, List<Signature> signatures)
{
    public bool IsUnion { get; } = isUnion; // True for union, false for intersection
    public List<Signature> Signatures { get; } = signatures; // Individual signatures
}

internal enum TypePredicateKind
{
    This,
    Identifier,
    AssertsThis,
    AssertsIdentifier,
}

internal sealed class TypePredicate(TypePredicateKind kind, string parameterName, int parameterIndex, Type? type)
{
    public TypePredicateKind Kind { get; } = kind;
    public int ParameterIndex { get; } = parameterIndex;
    public string ParameterName { get; } = parameterName;
    public Type? Type { get; } = type;
}

internal sealed class IndexInfo(Type keyType, Type valueType, bool isReadonly, Node? declaration, List<Node>? components = null)
{
    public Type KeyType { get; } = keyType;
    public Type ValueType { get; } = valueType;
    public bool IsReadonly { get; } = isReadonly;
    public Node? Declaration { get; } = declaration; // IndexSignatureDeclaration
    public Symbol? IndexSymbol { get; set; } // Synthetic property symbol for this index signature
    public List<Node>? Components { get; } = components; // ElementWithComputedPropertyName
}

// Ternary values are defined such that
// x & y picks the lesser in the order False < Unknown < Maybe < True, and
// x | y picks the greater in the order False < Unknown < Maybe < True.
// Generally, Ternary.Maybe is used as the result of a relation that depends on itself, and
// Ternary.Unknown is used as the result of a variance check that depends on itself. We make
// a distinction because we don't want to cache circular variance check results.
internal enum Ternary : sbyte
{
    False = 0,
    Unknown = 1,
    Maybe = 3,
    True = -1,
}

// jsnum.PseudoBigInt: a bigint literal value as its decimal digits and sign.
internal readonly record struct PseudoBigInt(bool Negative, string Base10Value)
{
    // The value zero is represented as an empty string.
    public override string ToString() => Base10Value.Length == 0 ? "0" : (Negative ? "-" : "") + Base10Value;
}
