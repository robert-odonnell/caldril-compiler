// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go: CheckMode,
// TypeSystemPropertyName, TypeResolution, ContextualInfo, WideningKind, CachedTypeKind,
// UnionReduction, IntersectionFlags, IntrinsicTypeKind, MappedTypeModifiers,
// MappedTypeNameTypeKind, the Checker fields, NewChecker, createFileIndexMap,
// getGlobalTypeResolver, getGlobalTypeAliasResolver, getGlobalValueSymbolResolver,
// getGlobalTypeSymbolResolver, getGlobalTypeAliasSymbol, getGlobalType, getGlobalTypeDeclaration,
// getGlobalSymbol, initializeClosures, containsMissingType, initializeChecker,
// mergeGlobalSymbol, addUndefinedToGlobalsOrErrorOnRedeclaration, createNameResolver,
// GetTypeAtLocation, getTypeOfNode (part), GetSymbolAtLocation (part), getGlobalStrictFunctionType.
// From core/compileroptions.go: GetStrictOptionValue.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The checker owns its link tables (per-checker dictionaries
// keyed by node or symbol), as upstream does, so bound files (the lib files in particular) can
// be shared by many checkers. The host resolves modules in the supplied program.
// The host has no TypeScript emit resolver or tracer.

using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

[Flags]
internal enum CheckMode : uint
{
    Normal = 0, // Normal type checking
    Contextual = 1 << 0, // Explicitly assigned contextual type, therefore not cacheable
    Inferential = 1 << 1, // Inferential typing
    SkipContextSensitive = 1 << 2, // Skip context sensitive function expressions
    SkipGenericFunctions = 1 << 3, // Skip single signature generic functions
    IsForSignatureHelp = 1 << 4, // Call resolution for purposes of signature help
    RestBindingElement = 1 << 5, // Checking a type that is going to be used to determine the type of a rest binding element
    TypeOnly = 1 << 6, // Called from getTypeOfExpression, diagnostics may be omitted
    ForceTuple = 1 << 7,
}

internal enum TypeSystemPropertyName
{
    Type,
    ResolvedBaseConstructorType,
    DeclaredType,
    ResolvedReturnType,
    ResolvedBaseConstraint,
    ResolvedTypeArguments,
    ResolvedBaseTypes,
    WriteType,
    InitializerIsUndefined,
    AliasTarget,
}

internal struct TypeResolution(object target, TypeSystemPropertyName propertyName)
{
    public object Target = target;
    public TypeSystemPropertyName PropertyName = propertyName;
    public bool Result;
}

internal struct ContextualInfo(Node node, Type? type, bool isCache)
{
    public Node Node = node;
    public Type? Type = type;
    public bool IsCache = isCache;
}

internal enum WideningKind
{
    Normal,
    FunctionReturn,
    GeneratorNext,
    GeneratorYield,
}

internal enum CachedTypeKind
{
    LiteralUnionBaseType,
    IndexType,
    StringIndexType,
    EquivalentBaseType,
    ApparentType,
    AwaitedType,
    EvolvingArrayType,
    ArrayLiteralType,
    PermissiveInstantiation,
    RestrictiveInstantiation,
    RestrictiveTypeParameter,
    IndexedAccessForReading,
    IndexedAccessForWriting,
    Widened,
    RegularObjectLiteral,
    PromisedTypeOfPromise,
    DefaultOnlyType,
    SyntheticType,
    DecoratorContext,
    DecoratorContextStatic,
    DecoratorContextPrivate,
    DecoratorContextPrivateStatic,
    NonDistributedConditionalType,
    SimplifiedConditionalTypeForReading,
    SimplifiedConditionalTypeForWriting,
}

internal enum UnionReduction
{
    None,
    Literal,
    Subtype,
}

[Flags]
internal enum IntersectionFlags : uint
{
    None = 0,
    NoSupertypeReduction = 1 << 0,
    NoConstraintReduction = 1 << 1,
}

internal enum IntrinsicTypeKind
{
    Unknown,
    Uppercase,
    Lowercase,
    Capitalize,
    Uncapitalize,
    NoInfer,
}

[Flags]
internal enum MappedTypeModifiers : uint
{
    IncludeReadonly = 1 << 0,
    ExcludeReadonly = 1 << 1,
    IncludeOptional = 1 << 2,
    ExcludeOptional = 1 << 3,
}

internal enum MappedTypeNameTypeKind
{
    None,
    Filtering,
    Remapping,
}

// The compiler options the checker reads (core/compileroptions.go). Unset (null) tristates
// follow upstream's defaults: the strict family is on unless `Strict` is false.
public sealed partial record CompilerOptions
{
    public bool? Strict { get; init; }
    public bool? StrictNullChecks { get; init; }
    public bool? StrictFunctionTypes { get; init; }
    public bool? StrictBindCallApply { get; init; }
    public bool? StrictPropertyInitialization { get; init; }
    public bool? StrictBuiltinIteratorReturn { get; init; }
    public bool? NoImplicitAny { get; init; }
    public bool? NoImplicitThis { get; init; }
    public bool? UseUnknownInCatchVariables { get; init; }
    public bool ExactOptionalPropertyTypes { get; init; }
    public bool NoUncheckedIndexedAccess { get; init; }
    public bool NoPropertyAccessFromIndexSignature { get; init; }
    public bool NoErrorTruncation { get; init; }
    public string? ModuleDetection { get; init; }

    // GetStrictOptionValue
    public bool GetStrictOptionValue(bool? value) => value ?? Strict != false;

    // CompileProject and the native safety comparison share these settings. Spell out
    // the module kind and target so neither depends on changes to upstream defaults.
    // The strict family, including useUnknownInCatchVariables, uses GetStrictOptionValue.
    public static CompilerOptions Profile { get; } = new()
    {
        Module = "ESNext",
        ModuleDetection = "force",
        NoEmit = true,
        AllowImportingTsExtensions = true, // Exact manifest paths include .ts.
        Target = nameof(ScriptTarget.ES2026),
        Strict = true,
        NoImplicitOverride = true,
        NoImplicitReturns = true,
        NoFallthroughCasesInSwitch = true,
        AllowUnreachableCode = false,
        AllowUnusedLabels = false,
        UseDefineForClassFields = true,
    };
}

internal sealed partial class Checker
{
    private static int nextCheckerId;

    private readonly int id;
    private readonly CompilerOptions compilerOptions;
    private readonly ModuleHost? host;
    private readonly IReadOnlyList<SourceFile> files;
    private readonly Dictionary<SourceFile, int> fileIndexMap;

    public int TypeCount;
    public int SymbolCount;
    public int SignatureCount;
    public int TotalInstantiationCount;
    private int instantiationCount;
    private readonly List<Type> instantiationStack = [];
    private Node? currentNode;

    private readonly bool strictNullChecks;
    private readonly bool strictFunctionTypes;
    private readonly bool strictBindCallApply;
    private readonly bool strictPropertyInitialization;
    private readonly bool strictBuiltinIteratorReturn;
    private readonly bool noImplicitAny;
    private readonly bool noImplicitThis;
    private readonly bool useUnknownInCatchVariables;
    private readonly bool exactOptionalPropertyTypes;

    private readonly SymbolTable globals;
    private readonly Dictionary<string, Type> stringLiteralTypes = new(StringComparer.Ordinal);
    private readonly Dictionary<double, Type> numberLiteralTypes = [];
    private Type? nanType;
    private readonly Dictionary<PseudoBigInt, Type> bigintLiteralTypes = [];
    private readonly Dictionary<(Symbol, object), Type> enumLiteralTypes = [];
    private readonly Dictionary<Symbol, Type> enumNaNLiteralTypes = [];
    private readonly TypeKeyTable<Type> indexedAccessTypes = new();
    private readonly Dictionary<TemplateLiteralKey, Type> templateLiteralTypes = new(TemplateLiteralKeyComparer.Instance);
    private readonly Dictionary<(Symbol, Type), Type> stringMappingTypes = [];
    private readonly Dictionary<Symbol, Type> uniqueESSymbolTypes = [];
    private readonly Dictionary<SourceFile, Dictionary<Node, int>> esSymbolDeclarationOrdinals = [];
    private readonly Dictionary<string, List<Type>?> subtypeReductionCache = new(StringComparer.Ordinal);
    private readonly TypeCache cachedTypes = new();
    private readonly Dictionary<(Signature, string), Signature> cachedSignatures = [];
    private readonly Dictionary<Symbol, Symbol> undefinedProperties = [];
    private readonly Dictionary<(int, int), Type> substitutionTypes = [];
    private readonly HashSet<Symbol> resolvingExplicitTypeOfSymbol = [];
    private readonly Symbol undefinedSymbol;
    private readonly Symbol argumentsSymbol;
    private readonly Symbol requireSymbol;
    private readonly Symbol unknownSymbol;
    private readonly Dictionary<string, Symbol> unresolvedSymbols = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Type> errorTypes = new(StringComparer.Ordinal);
    private readonly Symbol globalThisSymbol;
    private readonly NameResolver nameResolver;
    private readonly Dictionary<string, Type> tupleTypes = new(StringComparer.Ordinal);
    private readonly TypeKeyTable<Type> unionTypes = new();
    private readonly Dictionary<(int, int, UnionReduction, string), Type> unionOfUnionTypes = [];
    private readonly TypeKeyTable<Type> intersectionTypes = new();
    private readonly Dictionary<(int, TypeFlags, bool), Type> propertiesTypes = [];
    private readonly DiagnosticsCollection diagnostics = new();

    // Links (per checker, keyed by node or symbol)
    private readonly Dictionary<Symbol, Symbol> mergedSymbols = [];
    private readonly Dictionary<Symbol, CheckFlags> checkFlags = [];
    private readonly LinkTable<NodeLinks> nodeLinks = new();
    private readonly LinkTable<Signature> resolvedSignatures = new(), decoratorSignatures = new(), effectsSignatures = new();
    private readonly LinkTable<Symbol> resolvedSymbols = new();
    private readonly LinkTable<Type> resolvedTypes = new();
    private readonly LinkTable<List<Type>> outerParameters = new();
    private readonly Dictionary<Node, EnumMemberLinks> enumMemberLinks = [];
    private readonly Dictionary<Node, AssertionLinks> assertionLinks = [];
    private readonly Dictionary<Node, ArrayLiteralLinks> arrayLiteralLinks = [];
    private readonly LinkTable<ValueSymbolLinks> valueSymbolLinks = new();
    private readonly Dictionary<Symbol, MappedSymbolLinks> mappedSymbolLinks = [];
    private readonly Dictionary<Symbol, DeferredSymbolLinks> deferredSymbolLinks = [];
    private readonly Dictionary<Symbol, AliasSymbolLinks> aliasSymbolLinks = [];
    private readonly Dictionary<Symbol, ModuleSymbolLinks> moduleSymbolLinks = [];
    private readonly Dictionary<Symbol, LateBoundLinks> lateBoundLinks = [];
    private readonly Dictionary<Symbol, SymbolTable?[]> membersAndExportsLinks = [];
    private readonly Dictionary<Symbol, TypeAliasLinks> typeAliasLinks = [];
    private readonly LinkTable<DeclaredTypeLinks> declaredTypeLinks = new();
    private readonly Dictionary<Symbol, SpreadLinks> spreadLinks = [];
    private readonly Dictionary<Symbol, ReverseMappedSymbolLinks> reverseMappedSymbolLinks = [];
    private readonly Dictionary<Symbol, MarkedAssignmentSymbolLinks> markedAssignmentSymbolLinks = [];
    private readonly Dictionary<Node, Type> contextFreeTypes = [];

    // Intrinsic and special types (in upstream's creation order; the order fixes their ids)
    public readonly Type AnyType;
    private readonly Type autoType;
    private readonly Type wildcardType;
    private readonly Type blockedStringType;
    public readonly Type ErrorType;
    private readonly Type unresolvedType;
    private readonly Type nonInferrableAnyType;
    private readonly Type intrinsicMarkerType;
    public readonly Type UnknownType;
    internal Type NonPrimitiveType => nonPrimitiveType;
    public readonly Type UndefinedType;
    private readonly Type undefinedWideningType;
    private readonly Type missingType;
    private readonly Type undefinedOrMissingType;
    private readonly Type optionalType;
    public readonly Type NullType;
    private readonly Type nullWideningType;
    public readonly Type StringType;
    public readonly Type NumberType;
    public readonly Type BigintType;
    private readonly Type regularFalseType;
    private readonly Type falseType;
    private readonly Type regularTrueType;
    private readonly Type trueType;
    public readonly Type BooleanType;
    public readonly Type EsSymbolType;
    public readonly Type VoidType;
    public readonly Type NeverType;
    private readonly Type silentNeverType;
    private readonly Type implicitNeverType;
    private readonly Type unreachableNeverType;
    private readonly Type nonPrimitiveType;
    private readonly Type stringOrNumberType;
    private readonly Type stringNumberSymbolType;
    private readonly Type numberOrBigIntType;
    private readonly Type numericStringType;
    private readonly Type templateConstraintType;
    private readonly Type uniqueLiteralType;
    private readonly TypeMapper uniqueLiteralMapper;
    private readonly TypeMapper restrictiveMapper;
    private readonly TypeMapper permissiveMapper;
    private readonly Type emptyObjectType;
    private readonly Type emptyJsxObjectType;
    private readonly Type emptyFreshJsxObjectType;
    private readonly Type emptyTypeLiteralType;
    private readonly Type unknownEmptyObjectType;
    private readonly Type unknownUnionType;
    private readonly Type emptyGenericType;
    private readonly Type anyFunctionType;
    private readonly Type noConstraintType;
    private readonly Type circularConstraintType;
    private readonly Type resolvingDefaultType;
    private readonly Type markerSuperType;
    private readonly Type markerSubType;
    private readonly Type markerOtherType;
    private readonly Type markerSuperTypeForCheck;
    private readonly Type markerSubTypeForCheck;
    private readonly TypePredicate noTypePredicate;
    private readonly Signature anySignature;
    private readonly Signature unknownSignature;
    private readonly Signature resolvingSignature;
    private readonly Signature silentNeverSignature;
    private readonly IndexInfo enumNumberIndexInfo;
    private readonly IndexInfo anyBaseTypeIndexInfo;
    private readonly Type emptyStringType;
    private readonly Type zeroType;
    private readonly Type zeroBigIntType;
    private readonly Type typeofType;

    private Type globalObjectType = null!;
    private Type globalFunctionType = null!;
    private Type globalCallableFunctionType = null!;
    private Type globalNewableFunctionType = null!;
    private Type globalArrayType = null!;
    private Type globalReadonlyArrayType = null!;
    private Type globalStringType = null!;
    private Type globalNumberType = null!;
    private Type globalBooleanType = null!;
    private Type globalRegExpType = null!;
    private Type globalThisType = null!;
    private Type anyArrayType = null!;
    private Type autoArrayType = null!;
    private Type anyReadonlyArrayType = null!;

    private readonly List<TypeResolution> typeResolutions = [];
    private int resolutionStart;
    private readonly List<ContextualInfo> contextualInfos = [];
    private readonly List<Node> callResolutionStack = [];
    private readonly List<Type> awaitedTypeStack = [];

    // Memoized global type resolvers
    private readonly Func<Type> getGlobalESSymbolType;
    private readonly Func<Type> getGlobalBigIntType;
    private readonly Func<Symbol?> getGlobalNonNullableTypeAliasOrNil;
    private readonly Func<Symbol?> getGlobalExtractSymbol;
    private readonly Func<Symbol?> getGlobalAwaitedSymbol;
    private readonly Func<Symbol?> getGlobalAwaitedSymbolOrNil;
    private readonly Func<Symbol?> getGlobalRecordSymbol;
    private readonly Func<Type> getGlobalTemplateStringsArrayType;
    private readonly Func<Symbol?> getGlobalESSymbolConstructorSymbolOrNil;
    private readonly Func<Type> getGlobalPromiseType;
    private readonly Func<Type> getGlobalPromiseTypeChecked;
    private readonly Func<Type> getGlobalPromiseLikeType;
    private readonly Func<Symbol?> getGlobalPromiseConstructorSymbolOrNil;
    private readonly Func<Symbol?> getGlobalOmitSymbol;
    private readonly Func<Symbol?> getGlobalNoInferSymbolOrNil;
    private readonly Func<Type> getGlobalIterableType;
    private readonly Func<Type> getGlobalIterableIteratorType;
    private readonly Func<Type> getGlobalIteratorObjectType;
    private readonly Func<Type> getGlobalGeneratorType;
    private readonly Func<Type> getGlobalTypedPropertyDescriptorType;

    private readonly Func<Type, bool> isPrimitiveOrObjectOrEmptyType;

    public Checker(IReadOnlyList<SourceFile> files, CompilerOptions options, ModuleHost? moduleHost = null)
    {
        id = Interlocked.Increment(ref nextCheckerId);
        compilerOptions = options;
        host = moduleHost;
        this.files = files;
        // A missing global type can trigger spelling suggestions over script
        // aliases during InitializeChecker. Resolving one before installing the
        // host would cache an unknown target for the lifetime of this program.
        if (moduleHost is not null)
        {
            ModuleResolver = moduleHost.Resolve;
            PackageJsonType = moduleHost.PackageJsonType;
            PackageSpecifier = moduleHost.PackageSpecifier;
            UncheckedJavaScriptResolver = moduleHost.UncheckedJavaScriptResolver;
            relativeFileExists = moduleHost.RelativeFileExists;
            resolvesTypeReference = moduleHost.ResolvesTypeReference;
        }
        fileIndexMap = CreateFileIndexMap(files);
        strictNullChecks = options.GetStrictOptionValue(options.StrictNullChecks);
        strictFunctionTypes = options.GetStrictOptionValue(options.StrictFunctionTypes);
        strictBindCallApply = options.GetStrictOptionValue(options.StrictBindCallApply);
        strictPropertyInitialization = options.GetStrictOptionValue(options.StrictPropertyInitialization);
        strictBuiltinIteratorReturn = options.GetStrictOptionValue(options.StrictBuiltinIteratorReturn);
        noImplicitAny = options.GetStrictOptionValue(options.NoImplicitAny);
        noImplicitThis = options.GetStrictOptionValue(options.NoImplicitThis);
        useUnknownInCatchVariables = options.GetStrictOptionValue(options.UseUnknownInCatchVariables);
        exactOptionalPropertyTypes = options.ExactOptionalPropertyTypes;
        globals = new SymbolTable();
        undefinedSymbol = NewSymbol(SymbolFlags.Property, "undefined");
        argumentsSymbol = NewSymbol(SymbolFlags.Property, "arguments");
        requireSymbol = NewSymbol(SymbolFlags.Property, "require");
        unknownSymbol = NewSymbol(SymbolFlags.Property, "unknown");
        globalThisSymbol = NewSymbolEx(SymbolFlags.Module, "globalThis", CheckFlags.Readonly);
        globalThisSymbol.Exports = globals;
        globals.Set(globalThisSymbol.Name, globalThisSymbol);
        nameResolver = CreateNameResolver();
        AnyType = NewIntrinsicType(TypeFlags.Any, "any");
        autoType = NewIntrinsicTypeEx(TypeFlags.Any, "any", ObjectFlags.NonInferrableType);
        wildcardType = NewIntrinsicType(TypeFlags.Any, "any");
        blockedStringType = NewIntrinsicType(TypeFlags.Any, "any");
        ErrorType = NewIntrinsicType(TypeFlags.Any, "error");
        unresolvedType = NewIntrinsicType(TypeFlags.Any, "unresolved");
        nonInferrableAnyType = NewIntrinsicTypeEx(TypeFlags.Any, "any", ObjectFlags.ContainsWideningType);
        intrinsicMarkerType = NewIntrinsicType(TypeFlags.Any, "intrinsic");
        UnknownType = NewIntrinsicType(TypeFlags.Unknown, "unknown");
        UndefinedType = NewIntrinsicType(TypeFlags.Undefined, "undefined");
        undefinedWideningType = CreateWideningType(UndefinedType);
        missingType = NewIntrinsicType(TypeFlags.Undefined, "undefined");
        undefinedOrMissingType = exactOptionalPropertyTypes ? missingType : UndefinedType;
        optionalType = NewIntrinsicType(TypeFlags.Undefined, "undefined");
        NullType = NewIntrinsicType(TypeFlags.Null, "null");
        nullWideningType = CreateWideningType(NullType);
        StringType = NewIntrinsicType(TypeFlags.String, "string");
        NumberType = NewIntrinsicType(TypeFlags.Number, "number");
        BigintType = NewIntrinsicType(TypeFlags.BigInt, "bigint");
        regularFalseType = NewLiteralType(TypeFlags.BooleanLiteral, false, null);
        falseType = NewLiteralType(TypeFlags.BooleanLiteral, false, regularFalseType);
        regularFalseType.AsLiteralType().FreshType = falseType;
        falseType.AsLiteralType().FreshType = falseType;
        regularTrueType = NewLiteralType(TypeFlags.BooleanLiteral, true, null);
        trueType = NewLiteralType(TypeFlags.BooleanLiteral, true, regularTrueType);
        regularTrueType.AsLiteralType().FreshType = trueType;
        trueType.AsLiteralType().FreshType = trueType;
        BooleanType = GetUnionType([regularFalseType, regularTrueType]);
        EsSymbolType = NewIntrinsicType(TypeFlags.ESSymbol, "symbol");
        VoidType = NewIntrinsicType(TypeFlags.Void, "void");
        NeverType = NewIntrinsicType(TypeFlags.Never, "never");
        silentNeverType = NewIntrinsicTypeEx(TypeFlags.Never, "never", ObjectFlags.NonInferrableType);
        implicitNeverType = NewIntrinsicType(TypeFlags.Never, "never");
        unreachableNeverType = NewIntrinsicType(TypeFlags.Never, "never");
        nonPrimitiveType = NewIntrinsicType(TypeFlags.NonPrimitive, "object");
        stringOrNumberType = GetUnionType([StringType, NumberType]);
        stringNumberSymbolType = GetUnionType([StringType, NumberType, EsSymbolType]);
        numberOrBigIntType = GetUnionType([NumberType, BigintType]);
        numericStringType = GetTemplateLiteralType(["", ""], [NumberType]); // The `${number}` type
        templateConstraintType = GetUnionType([StringType, NumberType, BooleanType, BigintType, NullType, UndefinedType]);
        uniqueLiteralType = NewIntrinsicType(TypeFlags.Never, "never"); // Special `never` flagged by union reduction to behave as a literal
        uniqueLiteralMapper = new FunctionTypeMapper(GetUniqueLiteralTypeForTypeParameter);
        restrictiveMapper = new FunctionTypeMapper(RestrictiveMapperWorker);
        permissiveMapper = new FunctionTypeMapper(PermissiveMapperWorker);
        emptyObjectType = NewAnonymousType(null, null, null, null, null);
        emptyJsxObjectType = NewAnonymousType(null, null, null, null, null);
        emptyFreshJsxObjectType = NewAnonymousType(null, null, null, null, null);
        emptyTypeLiteralType = NewAnonymousType(NewSymbol(SymbolFlags.TypeLiteral, InternalSymbolName.Type), null, null, null, null);
        unknownEmptyObjectType = NewAnonymousType(null, null, null, null, null);
        unknownUnionType = CreateUnknownUnionType();
        emptyGenericType = NewAnonymousType(null, null, null, null, null);
        ((ObjectType)emptyGenericType).Instantiations = new Dictionary<string, Type>(StringComparer.Ordinal);
        anyFunctionType = NewAnonymousType(null, null, null, null, null);
        anyFunctionType.ObjectFlags |= ObjectFlags.NonInferrableType;
        noConstraintType = NewAnonymousType(null, null, null, null, null);
        circularConstraintType = NewAnonymousType(null, null, null, null, null);
        resolvingDefaultType = NewAnonymousType(null, null, null, null, null);
        markerSuperType = NewTypeParameter(null);
        markerSubType = NewTypeParameter(null);
        markerSubType.AsTypeParameter().Constraint = markerSuperType;
        markerOtherType = NewTypeParameter(null);
        markerSuperTypeForCheck = NewTypeParameter(null);
        markerSubTypeForCheck = NewTypeParameter(null);
        markerSubTypeForCheck.AsTypeParameter().Constraint = markerSuperTypeForCheck;
        noTypePredicate = new TypePredicate(TypePredicateKind.Identifier, "<<unresolved>>", 0, AnyType);
        anySignature = NewSignature(SignatureFlags.None, null, null, null, null, AnyType, null, 0);
        unknownSignature = NewSignature(SignatureFlags.None, null, null, null, null, ErrorType, null, 0);
        resolvingSignature = NewSignature(SignatureFlags.None, null, null, null, null, AnyType, null, 0);
        silentNeverSignature = NewSignature(SignatureFlags.None, null, null, null, null, silentNeverType, null, 0);
        enumNumberIndexInfo = new IndexInfo(NumberType, StringType, true, null);
        anyBaseTypeIndexInfo = new IndexInfo(StringType, AnyType, false, null);
        emptyStringType = GetStringLiteralType("");
        zeroType = GetNumberLiteralType(0);
        zeroBigIntType = GetBigIntLiteralType(new PseudoBigInt(false, ""));
        typeofType = GetUnionType([.. TypeofNEFacts.Keys.Order(StringComparer.Ordinal).Select(GetStringLiteralType)]);
        getGlobalESSymbolType = Memoize(() => GetGlobalType("Symbol", 0, false));
        getGlobalBigIntType = Memoize(() => GetGlobalType("BigInt", 0, false));
        getGlobalNonNullableTypeAliasOrNil = MemoizeSymbol(() => GetGlobalTypeAliasSymbol("NonNullable", 1, false));
        getGlobalExtractSymbol = MemoizeSymbol(() => GetGlobalTypeAliasSymbol("Extract", 2, true));
        getGlobalAwaitedSymbol = MemoizeSymbol(() => GetGlobalTypeAliasSymbol("Awaited", 1, true));
        getGlobalAwaitedSymbolOrNil = MemoizeSymbol(() => GetGlobalTypeAliasSymbol("Awaited", 1, false));
        getGlobalRecordSymbol = MemoizeSymbol(() => GetGlobalTypeAliasSymbol("Record", 2, true));
        getGlobalTemplateStringsArrayType = Memoize(() => GetGlobalType("TemplateStringsArray", 0, true));
        getGlobalESSymbolConstructorSymbolOrNil = MemoizeSymbol(() => GetGlobalSymbol("Symbol", SymbolFlags.Value));
        getGlobalPromiseType = Memoize(() => GetGlobalType("Promise", 1, false));
        getGlobalPromiseTypeChecked = Memoize(() => GetGlobalType("Promise", 1, true));
        getGlobalPromiseLikeType = Memoize(() => GetGlobalType("PromiseLike", 1, true));
        getGlobalPromiseConstructorSymbolOrNil = MemoizeSymbol(() => GetGlobalSymbol("Promise", SymbolFlags.Value));
        getGlobalOmitSymbol = MemoizeSymbol(() => GetGlobalTypeAliasSymbol("Omit", 2, true));
        getGlobalNoInferSymbolOrNil = MemoizeSymbol(() => GetGlobalTypeAliasSymbol("NoInfer", 1, false));
        getGlobalIterableType = Memoize(() => GetGlobalType("Iterable", 3, false));
        getGlobalIterableIteratorType = Memoize(() => GetGlobalType("IterableIterator", 3, false));
        getGlobalIteratorObjectType = Memoize(() => GetGlobalType("IteratorObject", 3, false));
        getGlobalGeneratorType = Memoize(() => GetGlobalType("Generator", 3, false));
        getGlobalTypedPropertyDescriptorType = Memoize(() => GetGlobalType("TypedPropertyDescriptor", 1, true));
        isPrimitiveOrObjectOrEmptyType = t => (t.Flags & (TypeFlags.Primitive | TypeFlags.NonPrimitive)) != 0 || IsEmptyAnonymousObjectType(t);
        InitializeChecker();
    }

    public IReadOnlyList<CheckerDiagnostic> Diagnostics => diagnostics.GetDiagnostics();
    internal bool TypeLimitReached => diagnostics.TypeLimitReached;

    public IReadOnlyList<SourceFile> Files => files;

    private static Dictionary<SourceFile, int> CreateFileIndexMap(IReadOnlyList<SourceFile> files)
    {
        var result = new Dictionary<SourceFile, int>(files.Count);
        for (var i = 0; i < files.Count; i++)
            result[files[i]] = i;
        return result;
    }

    private static Func<Type> Memoize(Func<Type> f)
    {
        Type? value = null;
        return () => value ??= f();
    }

    private static Func<Symbol?> MemoizeSymbol(Func<Symbol?> f)
    {
        var computed = false;
        Symbol? value = null;
        return () =>
        {
            if (!computed)
            {
                value = f();
                computed = true;
            }
            return value;
        };
    }

    // ---- links ---------------------------------------------------------------------

    private static TValue GetLinks<TKey, TValue>(Dictionary<TKey, TValue> store, TKey key) where TKey : notnull where TValue : class, new()
    {
        if (!store.TryGetValue(key, out var links))
            store[key] = links = new TValue();
        return links;
    }

    // A symbol made by this checker belongs to it alone. Keeping its links here lets both go
    // when nothing needs the symbol. A bound symbol can be shared by several checkers.
    private sealed class TransientSymbol(SymbolFlags flags, string name, int? id = null) : Symbol(flags | SymbolFlags.Transient, name, id ?? ReserveIds(1)), IValueSymbolLinks
    {
        internal TransientSymbol(Symbol source, int? id = null) : this(source.Flags, source.Name, id) => ShareData(source);

        internal CheckFlags CheckFlags;
        public Type? ResolvedType { get; set; }
        public Symbol? Target { get; set; }
        public TypeMapper? Mapper { get; set; }
        public Type? WriteType { get; set; }
        public Type? NameType { get; set; }
        public Type? ContainingType { get; set; }
    }

    internal IValueSymbolLinks ValueSymbolLinksOf(Symbol symbol) =>
        symbol is TransientSymbol own ? own : valueSymbolLinks.GetOrCreate(symbol.Id);

    private IValueSymbolLinks? ValueSymbolLinksOfOrNull(Symbol symbol) =>
        symbol is TransientSymbol own ? own : valueSymbolLinks.Get(symbol.Id);

    // The pages hold the answers themselves. Look up the id on each access
    // because resolving another node can grow the page in between.
    internal readonly struct SymbolNodeLinks(Checker owner, int id)
    {
        public Symbol? ResolvedSymbol { get => owner.resolvedSymbols.Get(id); set => owner.resolvedSymbols.Set(id, value); }
    }

    internal readonly struct TypeNodeLinks(Checker owner, int id)
    {
        public Type? ResolvedType { get => owner.resolvedTypes.Get(id); set => owner.resolvedTypes.Set(id, value); }
        public List<Type>? OuterTypeParameters { get => owner.outerParameters.Get(id); set => owner.outerParameters.Set(id, value); }
    }

    internal readonly record struct SignatureLinks(Checker Owner, int Id)
    {
        public Signature? ResolvedSignature { get => Owner.resolvedSignatures.Get(Id); set => Owner.resolvedSignatures.Set(Id, value); }
        public Signature? DecoratorSignature { get => Owner.decoratorSignatures.Get(Id); set => Owner.decoratorSignatures.Set(Id, value); }
        public Signature? EffectsSignature { get => Owner.effectsSignatures.Get(Id); set => Owner.effectsSignatures.Set(Id, value); }
    }

    internal TypeNodeLinks TypeNodeLinksOf(Node node) => new(this, node.Id);
    internal SymbolNodeLinks SymbolNodeLinksOf(Node node) => new(this, node.Id);
    internal SignatureLinks SignatureLinksOf(Node node) => new(this, node.Id);
    internal NodeLinks NodeLinksOf(Node node) => nodeLinks.GetOrCreate(node.Id);
    internal DeclaredTypeLinks DeclaredTypeLinksOf(Symbol symbol) => declaredTypeLinks.GetOrCreate(symbol.Id);
    internal TypeAliasLinks TypeAliasLinksOf(Symbol symbol) => GetLinks(typeAliasLinks, symbol);
    internal MappedSymbolLinks MappedSymbolLinksOf(Symbol symbol) => GetLinks(mappedSymbolLinks, symbol);
    internal DeferredSymbolLinks DeferredSymbolLinksOf(Symbol symbol) => GetLinks(deferredSymbolLinks, symbol);
    internal AliasSymbolLinks AliasSymbolLinksOf(Symbol symbol) => GetLinks(aliasSymbolLinks, symbol);
    internal ModuleSymbolLinks ModuleSymbolLinksOf(Symbol symbol) => GetLinks(moduleSymbolLinks, symbol);
    internal LateBoundLinks LateBoundLinksOf(Symbol symbol) => GetLinks(lateBoundLinks, symbol);
    internal SpreadLinks SpreadLinksOf(Symbol symbol) => GetLinks(spreadLinks, symbol);
    internal EnumMemberLinks EnumMemberLinksOf(Node node) => GetLinks(enumMemberLinks, node);
    internal AssertionLinks AssertionLinksOf(Node node) => GetLinks(assertionLinks, node);
    internal ArrayLiteralLinks ArrayLiteralLinksOf(Node node) => GetLinks(arrayLiteralLinks, node);
    internal ReverseMappedSymbolLinks ReverseMappedSymbolLinksOf(Symbol symbol) => GetLinks(reverseMappedSymbolLinks, symbol);

    internal CheckFlags GetCheckFlags(Symbol symbol) =>
        symbol is TransientSymbol own ? own.CheckFlags :
        (symbol.Flags & SymbolFlags.Transient) != 0 ? checkFlags.GetValueOrDefault(symbol) : CheckFlags.None;

    internal void SetCheckFlags(Symbol symbol, CheckFlags flags)
    {
        if (symbol is TransientSymbol own) own.CheckFlags = flags;
        else checkFlags[symbol] = flags;
    }

    // ---- diagnostics ---------------------------------------------------------------

    internal CheckerDiagnostic Error(Node? location, Diagnostic message, params object?[] args) =>
        AddDiagnostic(NewDiagnosticForNode(location, message, args));

    // addDiagnostic: discard diagnostics created while at the maximum number of recursive
    // TypeToString invocations (Checker.SourceFile.cs).
    internal bool StopOnTypeLimit { get; init; }

    internal CheckerDiagnostic AddDiagnostic(CheckerDiagnostic diagnostic)
    {
        // A compilation cannot use the error type produced by these limits.
        // Stop further guesses and report the checker diagnostic at its site.
        if (StopOnTypeLimit && Diagnostic.IsTypeLimit(diagnostic.Code))
            throw new CheckerTypeLimitException(diagnostic);
        return IsBelowMaxSerializationLevel() ? diagnostics.Add(diagnostic) : diagnostic;
    }

    // ---- construction ----------------------------------------------------------------

    private void InitializeChecker()
    {
        var ambientModules = InitializeGlobalSymbols();
        // Merge each augmentation symbol once, after ordinary globals
        // and before resolving any global types. Reopened blocks share a binder symbol.
        var augmentations = new HashSet<Symbol>();
        foreach (var statement in GetGlobalAugmentations())
        {
            if (statement.Symbol() is { Exports: { } exports } augmentation && augmentations.Add(augmentation))
                MergeSymbolTable(globals, exports, false, null);
        }
        AddUndefinedToGlobalsOrErrorOnRedeclaration();
        ValueSymbolLinksOf(undefinedSymbol).ResolvedType = undefinedWideningType;
        ValueSymbolLinksOf(argumentsSymbol).ResolvedType = GetGlobalType("IArguments", 0, true);
        ValueSymbolLinksOf(unknownSymbol).ResolvedType = ErrorType;
        ValueSymbolLinksOf(globalThisSymbol).ResolvedType = NewObjectType(ObjectFlags.Anonymous, globalThisSymbol);
        // Initialize special types
        globalArrayType = GetGlobalType("Array", 1, true);
        globalObjectType = GetGlobalType("Object", 0, true);
        globalFunctionType = GetGlobalType("Function", 0, true);
        globalCallableFunctionType = GetGlobalStrictFunctionType("CallableFunction");
        globalNewableFunctionType = GetGlobalStrictFunctionType("NewableFunction");
        globalStringType = GetGlobalType("String", 0, true);
        globalNumberType = GetGlobalType("Number", 0, true);
        globalBooleanType = GetGlobalType("Boolean", 0, true);
        globalRegExpType = GetGlobalType("RegExp", 0, true);
        anyArrayType = CreateArrayType(AnyType);
        autoArrayType = CreateArrayType(autoType);
        if (autoArrayType == emptyObjectType)
        {
            // autoArrayType is used as a marker, so even if global Array type is not defined, it needs to be a unique type
            autoArrayType = NewAnonymousType(null, null, null, null, null);
        }
        globalReadonlyArrayType = GetGlobalType("ReadonlyArray", 1, false);
        if (globalReadonlyArrayType == emptyGenericType)
            globalReadonlyArrayType = globalArrayType;
        anyReadonlyArrayType = CreateTypeFromGenericGlobalType(globalReadonlyArrayType, [AnyType]);
        globalThisType = GetGlobalType("ThisType", 1, false);
        // initializeChecker at 502a981 defers ambient modules until global types
        // exist (tsc#2953). Merging earlier also changes how an imported base
        // of a global interface resolves during initialization.
        foreach (var symbol in ambientModules)
            MergeGlobalSymbol(symbol);
    }

    private void MergeGlobalSymbol(Symbol symbol)
    {
        var globalSymbol = globals.Get(symbol.Name);
        var merged = globalSymbol is not null ? MergeSymbol(globalSymbol, symbol, false) : GetMergedSymbol(symbol)!;
        globals.Set(symbol.Name, merged);
    }

    private void AddUndefinedToGlobalsOrErrorOnRedeclaration()
    {
        var name = undefinedSymbol.Name;
        var targetSymbol = globals.Get(name);
        if (targetSymbol is not null)
        {
            foreach (var declaration in targetSymbol.Declarations ?? [])
            {
                if (!IsTypeDeclaration(declaration))
                    Error(declaration, Diagnostic.Declaration_name_conflicts_with_built_in_global_identifier_0, name);
            }
        }
        else
        {
            globals.Set(name, undefinedSymbol);
        }
    }

    private NameResolver CreateNameResolver(bool forSuggestion = false) => new()
    {
        GetSymbolOfDeclarationHook = GetSymbolOfDeclaration,
        DownlevelClassFields = !EmitStandardClassFields,
        DownlevelOptionalChainsAndCoalescing = compilerOptions.GetEmitScriptTarget() < ScriptTarget.ES2020,
        DownlevelObjectRestInParameters = compilerOptions.GetEmitScriptTarget() < ScriptTarget.ES2017,
        Globals = globals,
        ArgumentsSymbol = argumentsSymbol,
        Lookup = forSuggestion ? GetSuggestionForSymbolNameLookup : GetSymbol,
        SymbolReferenced = SymbolReferenced,
    };

    // c.resolveName: the ported binder's NameResolver with the checker's merged-symbol lookup,
    // and the checker's callbacks when a message is given (Checker.NameResolution.cs).
    internal Symbol? ResolveName(Node? location, string name, SymbolFlags meaning, Diagnostic? nameNotFoundMessage, bool isUse, bool excludeGlobals)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var result = nameResolver.Resolve(location, name, meaning, isUse, excludeGlobals);
        if (nameNotFoundMessage is not null)
        {
            if (nameResolver.PropertyWithInvalidInitializer is { } property)
            {
                ReportInvalidInitializer(location, name, property, result);
                return null;
            }
            if (result is null && nameResolver.StaticMemberReferencesTypeParameter)
                Error(location, Diagnostic.Static_members_cannot_reference_class_type_parameters);
            else if (result is null)
                OnFailedToResolveSymbol(location, name, meaning, nameNotFoundMessage);
            else
                OnSuccessfullyResolvedSymbol(location, result, meaning, nameResolver.LastLocation, nameResolver.AssociatedDeclarationForContainingInitializerOrBindingName, nameResolver.WithinDeferredContext);
        }
        return result;
    }

    // Resolve to the global class or interface by the given name and arity, or emptyObjectType/emptyGenericType otherwise
    private Symbol? GetGlobalTypeAliasSymbol(string name, int arity, bool reportErrors)
    {
        var symbol = GetGlobalSymbol(name, SymbolFlags.TypeAlias);
        if (symbol is null)
            return null;
        // Resolve the declared type of the symbol. This resolves type parameters for the type alias so that we can check arity.
        GetDeclaredTypeOfSymbol(symbol);
        if ((TypeAliasLinksOf(symbol).TypeParameters?.Count ?? 0) != arity)
            return null;
        return symbol;
    }

    internal IReadOnlyList<Type>? GetTypeAliasTypeParameters(Symbol symbol)
    {
        GetDeclaredTypeOfSymbol(symbol);
        return TypeAliasLinksOf(symbol).TypeParameters;
    }

    private Type GetGlobalType(string name, int arity, bool reportErrors)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var symbol = ResolveName(null, name, SymbolFlags.Type, reportErrors ? Diagnostic.Cannot_find_global_type_0 : null, false, false);
        if (symbol is not null)
        {
            if ((symbol.Flags & (SymbolFlags.Class | SymbolFlags.Interface)) != 0)
            {
                var t = GetDeclaredTypeOfSymbol(symbol);
                if (t.AsInterfaceType()!.TypeParameters().Count == arity)
                    return t;
                if (reportErrors)
                    Error(GetGlobalTypeDeclaration(symbol), Diagnostic.Global_type_0_must_have_1_type_parameter_s, symbol.Name, arity);
            }
            else if (reportErrors)
            {
                Error(GetGlobalTypeDeclaration(symbol), Diagnostic.Global_type_0_must_be_a_class_or_interface_type, symbol.Name);
            }
        }
        return arity != 0 ? emptyGenericType : emptyObjectType;
    }

    private static Node? GetGlobalTypeDeclaration(Symbol symbol) =>
        symbol.Declarations?.FirstOrDefault(static declaration =>
            declaration.Kind is Kind.ClassDeclaration or Kind.InterfaceDeclaration or Kind.EnumDeclaration or Kind.TypeAliasDeclaration);

    private Symbol? GetGlobalSymbol(string name, SymbolFlags meaning) =>
        // Don't track references for global symbols anyway, so value if `isReference` is arbitrary
        ResolveName(null, name, meaning, null, false, false);

    private bool ContainsMissingType(Type t) =>
        t == missingType || (t.Flags & TypeFlags.Union) != 0 && t.Types()[0] == missingType;

    private Type GetGlobalStrictFunctionType(string name)
    {
        if (strictBindCallApply)
            return GetGlobalType(name, 0, true);
        return globalFunctionType;
    }

    private Type CreateTypeFromGenericGlobalType(Type genericGlobalType, IReadOnlyList<Type> typeArguments) =>
        genericGlobalType != emptyGenericType ? CreateTypeReference(genericGlobalType, [.. typeArguments]) : emptyObjectType;

    // ---- public entry points -----------------------------------------------------------

    // GetTypeAtLocation: the type of an expression, declaration name or type node, as the
    // baselines and the language service ask for it.
    public Type GetTypeAtLocation(Node node) => GetTypeOfNode(node);

    public Type GetTypeOfExpressionAt(Node expression) => GetTypeOfExpression(expression);

    public Signature GetResolvedSignatureAt(Node node) => GetResolvedSignature(node, CheckMode.Normal);

    public Symbol? GetSymbolAtLocationOf(Node node) => GetSymbolAtLocation(node, true);

    public string TypeToString(Type t) => TypeToStringEx(t, null, TypeFormatFlags.AllowUniqueESSymbolType | TypeFormatFlags.UseAliasDefinedOutsideCurrentScope);

    public string TypeToString(Type t, Node? enclosingDeclaration, TypeFormatFlags flags) => TypeToStringEx(t, enclosingDeclaration, flags);

    public static bool IsTypeAny(Type? t) => t is not null && (t.Flags & TypeFlags.Any) != 0;

    // Cooperative cancellation (ours, not upstream's): a host that gives a check a time limit
    // sets it, and the checker stops with OperationCanceledException at its next instantiation,
    // expression or relation step.
    private volatile bool cancellationRequested;

    public void RequestCancellation() => cancellationRequested = true;

    internal void ThrowIfCancellationRequested()
    {
        Caldril.Core.CompilationBudget.Checkpoint();
        if (cancellationRequested)
            throw new OperationCanceledException("The check was cancelled.");
    }

    public bool IsErrorTypeOf(Type t) => IsErrorType(t);
}
