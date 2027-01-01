// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// IterationTypesKey, IterationTypes, IterationTypeKind, IterationTypesResolver,
// initializeIterationResolvers, the iteration global type resolvers (getGlobalIteratorType,
// getGlobalIterableTypeChecked, getGlobalIterableIteratorTypeChecked, getGlobalAsyncIteratorType,
// getGlobalAsyncIterableType, getGlobalAsyncIterableTypeChecked, getGlobalAsyncIterableIteratorType,
// getGlobalAsyncIterableIteratorTypeChecked, getGlobalAsyncIteratorObjectType,
// getGlobalAsyncGeneratorType, getGlobalIteratorYieldResultType, getGlobalIteratorReturnResultType),
// getGlobalTypesResolver, checkIteratedTypeOrElementType, getIteratedTypeOrElementType,
// getIterationTypeOfGeneratorFunctionReturnType, getIterationTypesOfGeneratorFunctionReturnType,
// getIterationTypeOfIterable, getIterationTypesOfIterable, getIterationTypesOfIterableWorker,
// getIterationTypesOfIterableFast, getResolvedIterationTypes, isReferenceToType,
// isReferenceToSomeType, getBuiltinIteratorReturnType (in Checker.DeclaredTypes.cs), hasTypes,
// getType, combineIterationTypes, getIterationTypeUnion, getAsyncFromSyncIterationTypes,
// getIterationTypesOfIterableSlow, getIterationTypesOfIterator, getIterationTypesOfIteratorWorker,
// getIterationTypesOfIteratorFast, getIterationTypesOfIteratorSlow, getIterationTypesOfMethod,
// getIterationTypesOfIteratorResult, isYieldIteratorResult, isReturnIteratorResult,
// isIteratorResult, reportTypeNotIterableError, getIterationDiagnosticDetails,
// isES2015OrLaterIterable; flow.go: includeUndefinedInIndexSignature.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The resolvers and the global type resolvers are created on first
// use rather than in the constructor. The not-iterable errors of unions and of the slow path are
// deferred, as upstream defers them, through AddDeferredDiagnostic (Checker.ReportingSupport.cs);
// a related diagnostic (the slow path's) is reported beside the error rather than attached to it.
// Not translated: the downlevel-iteration diagnostics depend on the target only through
// getIterationDiagnosticDetails, which is kept as upstream has it.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal enum IterationTypeKind
{
    Yield,
    Return,
    Next,
}

internal readonly record struct IterationTypes(Type? YieldType, Type? ReturnType, Type? NextType)
{
    public bool HasTypes() => YieldType is not null || ReturnType is not null || NextType is not null;

    public Type? GetType(IterationTypeKind typeKind) => typeKind switch
    {
        IterationTypeKind.Yield => YieldType,
        IterationTypeKind.Return => ReturnType,
        IterationTypeKind.Next => NextType,
        _ => throw new InvalidOperationException("Unhandled case in getType(IterationTypeKind)"),
    };
}

internal sealed class IterationTypesResolver
{
    public required string IteratorSymbolName;
    public required Func<Type> GetGlobalIteratorType;
    public required Func<Type> GetGlobalIterableType;
    public required Func<Type> GetGlobalIterableTypeChecked;
    public required Func<Type> GetGlobalIterableIteratorType;
    public required Func<Type> GetGlobalIterableIteratorTypeChecked;
    public required Func<Type> GetGlobalIteratorObjectType;
    public required Func<Type> GetGlobalGeneratorType;
    public required Func<IReadOnlyList<Type>> GetGlobalBuiltinIteratorTypes;
    public required Func<Type, Node?, Type?> ResolveIterationType;
    public required Diagnostic MustHaveANextMethodDiagnostic;
    public required Diagnostic MustBeAMethodDiagnostic;
    public required Diagnostic MustHaveAValueDiagnostic;

    // getResolvedIterationTypes
    public IterationTypes GetResolvedIterationTypes(Type yieldType, Type returnType, Type nextType) =>
        new(ResolveIterationType(yieldType, null) ?? yieldType, ResolveIterationType(returnType, null) ?? returnType, nextType);
}

internal sealed partial class Checker
{
    private readonly Dictionary<(int TypeId, IterationUse Use), IterationTypes> iterationTypesCache = [];

    private Func<Type> getGlobalIteratorType => field ??= Memoize(() => GetGlobalType("Iterator", 3, false));
    private Func<Type> getGlobalIterableTypeChecked => field ??= Memoize(() => GetGlobalType("Iterable", 3, true));
    private Func<Type> getGlobalIterableIteratorTypeChecked => field ??= Memoize(() => GetGlobalType("IterableIterator", 3, true));
    private Func<Type> getGlobalAsyncIteratorType => field ??= Memoize(() => GetGlobalType("AsyncIterator", 3, false));
    private Func<Type> getGlobalAsyncIterableType => field ??= Memoize(() => GetGlobalType("AsyncIterable", 3, false));
    private Func<Type> getGlobalAsyncIterableTypeChecked => field ??= Memoize(() => GetGlobalType("AsyncIterable", 3, true));
    private Func<Type> getGlobalAsyncIterableIteratorType => field ??= Memoize(() => GetGlobalType("AsyncIterableIterator", 3, false));
    private Func<Type> getGlobalAsyncIterableIteratorTypeChecked => field ??= Memoize(() => GetGlobalType("AsyncIterableIterator", 3, true));
    private Func<Type> getGlobalAsyncIteratorObjectType => field ??= Memoize(() => GetGlobalType("AsyncIteratorObject", 3, false));
    private Func<Type> getGlobalAsyncGeneratorType => field ??= Memoize(() => GetGlobalType("AsyncGenerator", 3, false));
    private Func<Type> getGlobalIteratorYieldResultType => field ??= Memoize(() => GetGlobalType("IteratorYieldResult", 1, false));
    private Func<Type> getGlobalIteratorReturnResultType => field ??= Memoize(() => GetGlobalType("IteratorReturnResult", 1, false));

    // initializeIterationResolvers
    private IterationTypesResolver syncIterationTypesResolver => field ??= new IterationTypesResolver
    {
        IteratorSymbolName = "iterator",
        GetGlobalIteratorType = getGlobalIteratorType,
        GetGlobalIterableType = getGlobalIterableType,
        GetGlobalIterableTypeChecked = getGlobalIterableTypeChecked,
        GetGlobalIterableIteratorType = getGlobalIterableIteratorType,
        GetGlobalIterableIteratorTypeChecked = getGlobalIterableIteratorTypeChecked,
        GetGlobalIteratorObjectType = getGlobalIteratorObjectType,
        GetGlobalGeneratorType = getGlobalGeneratorType,
        GetGlobalBuiltinIteratorTypes = GetGlobalTypesResolver(["ArrayIterator", "MapIterator", "SetIterator", "StringIterator"], 1, false),
        ResolveIterationType = static (t, errorNode) => t,
        MustHaveANextMethodDiagnostic = Diagnostic.An_iterator_must_have_a_next_method,
        MustBeAMethodDiagnostic = Diagnostic.The_0_property_of_an_iterator_must_be_a_method,
        MustHaveAValueDiagnostic = Diagnostic.The_type_returned_by_the_0_method_of_an_iterator_must_have_a_value_property,
    };

    private IterationTypesResolver asyncIterationTypesResolver => field ??= new IterationTypesResolver
    {
        IteratorSymbolName = "asyncIterator",
        GetGlobalIteratorType = getGlobalAsyncIteratorType,
        GetGlobalIterableType = getGlobalAsyncIterableType,
        GetGlobalIterableTypeChecked = getGlobalAsyncIterableTypeChecked,
        GetGlobalIterableIteratorType = getGlobalAsyncIterableIteratorType,
        GetGlobalIterableIteratorTypeChecked = getGlobalAsyncIterableIteratorTypeChecked,
        GetGlobalIteratorObjectType = getGlobalAsyncIteratorObjectType,
        GetGlobalGeneratorType = getGlobalAsyncGeneratorType,
        GetGlobalBuiltinIteratorTypes = GetGlobalTypesResolver(["ReadableStreamAsyncIterator"], 1, false),
        ResolveIterationType = (t, errorNode) => GetAwaitedTypeEx(t, errorNode, Diagnostic.Type_of_await_operand_must_either_be_a_valid_promise_or_must_not_contain_a_callable_then_member),
        MustHaveANextMethodDiagnostic = Diagnostic.An_async_iterator_must_have_a_next_method,
        MustBeAMethodDiagnostic = Diagnostic.The_0_property_of_an_async_iterator_must_be_a_method,
        MustHaveAValueDiagnostic = Diagnostic.The_type_returned_by_the_0_method_of_an_async_iterator_must_be_a_promise_for_a_type_with_a_value_property,
    };

    private Func<IReadOnlyList<Type>> GetGlobalTypesResolver(string[] names, int arity, bool reportErrors)
    {
        IReadOnlyList<Type>? value = null;
        return () => value ??= [.. names.Select(name => GetGlobalType(name, arity, reportErrors))];
    }

    internal Type CheckIteratedTypeOrElementType(IterationUse use, Type inputType, Type sentType, Node? errorNode)
    {
        if (IsTypeAny(inputType))
            return inputType;
        // Upstream gives any. After its error the elements are the error type, which prints as any and is accepted where any
        // is, so that the profile does not refuse them as a value of any.
        return GetIteratedTypeOrElementType(use, inputType, sentType, errorNode, true) ?? (errorNode is null ? AnyType : ErrorType);
    }

    internal Type? GetIteratedTypeOrElementType(IterationUse use, Type inputType, Type sentType, Node? errorNode, bool checkAssignability)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var allowAsyncIterables = (use & IterationUse.AllowsAsyncIterablesFlag) != 0;
        if (inputType == NeverType)
        {
            if (errorNode is not null)
                ReportTypeNotIterableError(errorNode, inputType, allowAsyncIterables);
            return null;
        }
        var iterableExists = getGlobalIterableType() != emptyGenericType;
        var possibleOutOfBounds = compilerOptions.NoUncheckedIndexedAccess && (use & IterationUse.PossiblyOutOfBounds) != 0;
        if (iterableExists || allowAsyncIterables)
        {
            var iterationTypes = GetIterationTypesOfIterable(inputType, use, iterableExists ? errorNode : null);
            if (checkAssignability)
            {
                if (iterationTypes.NextType is not null)
                {
                    Diagnostic? diagnostic = null;
                    if ((use & IterationUse.ForOfFlag) != 0)
                        diagnostic = Diagnostic.Cannot_iterate_value_because_the_next_method_of_its_iterator_expects_type_1_but_for_of_will_always_send_0;
                    else if ((use & IterationUse.SpreadFlag) != 0)
                        diagnostic = Diagnostic.Cannot_iterate_value_because_the_next_method_of_its_iterator_expects_type_1_but_array_spread_will_always_send_0;
                    else if ((use & IterationUse.DestructuringFlag) != 0)
                        diagnostic = Diagnostic.Cannot_iterate_value_because_the_next_method_of_its_iterator_expects_type_1_but_array_destructuring_will_always_send_0;
                    else if ((use & IterationUse.YieldStarFlag) != 0)
                        diagnostic = Diagnostic.Cannot_delegate_iteration_to_value_because_the_next_method_of_its_iterator_expects_type_1_but_the_containing_generator_will_always_send_0;
                    if (diagnostic is not null)
                        CheckTypeAssignableTo(sentType, iterationTypes.NextType, errorNode, diagnostic);
                }
            }
            if (iterationTypes.YieldType is not null || iterableExists)
            {
                if (iterationTypes.YieldType is null)
                    return null;
                if (possibleOutOfBounds)
                    return IncludeUndefinedInIndexSignature(iterationTypes.YieldType);
                return iterationTypes.YieldType;
            }
        }
        var arrayType = inputType;
        var hasStringConstituent = false;
        // If strings are permitted, remove any string-like constituents from the array type.
        // This allows us to find other non-string element types from an array unioned with
        // a string.
        if ((use & IterationUse.AllowsStringInputFlag) != 0)
        {
            if ((arrayType.Flags & TypeFlags.Union) != 0)
            {
                // After we remove all types that are StringLike, we will know if there was a string constituent
                // based on whether the result of filter is a new array.
                var arrayTypes = inputType.Types();
                var filteredTypes = arrayTypes.Where(static t => (t.Flags & TypeFlags.StringLike) == 0).ToList();
                if (filteredTypes.Count != arrayTypes.Count)
                    arrayType = GetUnionTypeEx(filteredTypes, UnionReduction.Subtype, null, null);
            }
            else if ((arrayType.Flags & TypeFlags.StringLike) != 0)
            {
                arrayType = NeverType;
            }
            hasStringConstituent = arrayType != inputType;
            if (hasStringConstituent)
            {
                // Now that we've removed all the StringLike types, if no constituents remain, then the entire
                // arrayOrStringType was a string.
                if ((arrayType.Flags & TypeFlags.Never) != 0)
                    return possibleOutOfBounds ? IncludeUndefinedInIndexSignature(StringType) : StringType;
            }
        }
        if (!IsArrayLikeType(arrayType))
        {
            if (errorNode is not null)
            {
                // Which error we report depends on whether we allow strings or if there was a
                // string constituent. For example, if the input type is number | string, we
                // want to say that number is not an array type. But if the input was just
                // number and string input is allowed, we want to say that number is not an
                // array type or a string type.
                var allowsStrings = (use & IterationUse.AllowsStringInputFlag) != 0 && !hasStringConstituent;
                var (defaultDiagnostic, maybeMissingAwait) = GetIterationDiagnosticDetails(use, inputType, allowsStrings);
                ErrorAndMaybeSuggestAwait(errorNode, maybeMissingAwait && GetAwaitedTypeOfPromise(arrayType) is not null, defaultDiagnostic, TypeToString(arrayType));
            }
            if (hasStringConstituent)
                return possibleOutOfBounds ? IncludeUndefinedInIndexSignature(StringType) : StringType;
            return null;
        }
        var arrayElementType = GetIndexTypeOfType(arrayType, NumberType);
        if (hasStringConstituent && arrayElementType is not null)
        {
            // This is just an optimization for the case where arrayOrStringType is string | string[]
            if ((arrayElementType.Flags & TypeFlags.StringLike) != 0 && !compilerOptions.NoUncheckedIndexedAccess)
                return StringType;
            if (possibleOutOfBounds)
                return GetUnionTypeEx([arrayElementType, StringType, UndefinedType], UnionReduction.Subtype, null, null);
            return GetUnionTypeEx([arrayElementType, StringType], UnionReduction.Subtype, null, null);
        }
        if ((use & IterationUse.PossiblyOutOfBounds) != 0)
            return IncludeUndefinedInIndexSignature(arrayElementType);
        return arrayElementType;
    }

    // Gets the requested "iteration type" from a type that is either `Iterable`-like, `Iterator`-like,
    // `IterableIterator`-like, or `Generator`-like (for a non-async generator); or `AsyncIterable`-like,
    // `AsyncIterator`-like, `AsyncIterableIterator`-like, or `AsyncGenerator`-like (for an async generator).
    internal Type? GetIterationTypeOfGeneratorFunctionReturnType(IterationTypeKind typeKind, Type returnType, bool isAsyncGenerator)
    {
        if (IsTypeAny(returnType))
            return null;
        var iterationTypes = GetIterationTypesOfGeneratorFunctionReturnType(returnType, isAsyncGenerator);
        return iterationTypes.GetType(typeKind);
    }

    internal IterationTypes GetIterationTypesOfGeneratorFunctionReturnType(Type t, bool isAsyncGenerator)
    {
        if (IsTypeAny(t))
            return new IterationTypes(AnyType, AnyType, AnyType);
        var use = isAsyncGenerator ? IterationUse.AsyncGeneratorReturnType : IterationUse.GeneratorReturnType;
        var resolver = isAsyncGenerator ? asyncIterationTypesResolver : syncIterationTypesResolver;
        var result = GetIterationTypesOfIterable(t, use, null);
        if (result.HasTypes())
            return result;
        return GetIterationTypesOfIterator(t, resolver, null, null);
    }

    // Gets the requested "iteration type" from an `Iterable`-like or `AsyncIterable`-like type.
    internal Type? GetIterationTypeOfIterable(IterationUse use, IterationTypeKind typeKind, Type inputType, Node? errorNode)
    {
        if (IsTypeAny(inputType))
            return null;
        var iterationTypes = GetIterationTypesOfIterable(inputType, use, errorNode);
        return iterationTypes.GetType(typeKind);
    }

    // Gets the *yield*, *return*, and *next* types from an `Iterable`-like or `AsyncIterable`-like type.
    //
    // At every level that involves analyzing return types of signatures, we union the return types of all the signatures.
    //
    // Another thing to note is that at any step of this process, we could run into a dead end,
    // meaning either the property is missing, or we run into the anyType. If either of these things
    // happens, we return a default `IterationTypes{}` to signal that we could not find the iteration type.
    // If a property is missing, and the previous step did not result in `any`, then we also give an error
    // if the caller requested it. Then the caller can decide what to do in the case where there is no
    // iterated type.
    //
    // For a **for-of** statement, `yield*` (in a normal generator), spread, array
    // destructuring, or normal generator we will only ever look for a `[Symbol.iterator]()`
    // method.
    //
    // For an async generator we will only ever look at the `[Symbol.asyncIterator]()` method.
    //
    // For a **for-await-of** statement or a `yield*` in an async generator we will look for
    // the `[Symbol.asyncIterator]()` method first, and then the `[Symbol.iterator]()` method.
    internal IterationTypes GetIterationTypesOfIterable(Type t, IterationUse use, Node? errorNode)
    {
        t = GetReducedType(t);
        if (IsTypeAny(t))
            return new IterationTypes(AnyType, AnyType, AnyType);
        var key = (t.Id, use & IterationUse.CacheFlags);
        // If we are reporting errors and encounter a cached `noIterationTypes`, we should ignore the cached value and continue as if nothing was cached.
        // In addition, we should not cache any new results for this call.
        var noCache = false;
        if (iterationTypesCache.TryGetValue(key, out var cached))
        {
            if (errorNode is null || cached.HasTypes())
                return cached;
            noCache = true;
        }
        var result = GetIterationTypesOfIterableWorker(t, use, errorNode);
        if (!noCache)
            iterationTypesCache[key] = result;
        return result;
    }

    private IterationTypes GetIterationTypesOfIterableWorker(Type t, IterationUse use, Node? errorNode)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.Union) != 0)
        {
            var allIterationTypes = new List<IterationTypes>(t.Types().Count);
            foreach (var constituent in t.Types())
            {
                var iterationTypes = GetIterationTypesOfIterableWorker(constituent, use, null);
                if (!iterationTypes.HasTypes())
                {
                    if (errorNode is not null)
                        AddDeferredDiagnostic(() => ReportTypeNotIterableError(errorNode, t, (use & IterationUse.AllowsAsyncIterablesFlag) != 0));
                    return default;
                }
                allIterationTypes.Add(iterationTypes);
            }
            return CombineIterationTypes(allIterationTypes);
        }
        var diags = new List<CheckerDiagnostic>();
        var allowAsync = (use & IterationUse.AllowsAsyncIterablesFlag) != 0;
        if (allowAsync)
        {
            var types = Probe(asyncProtocol: true);
            if (types.HasTypes())
                return types;
        }
        if ((use & IterationUse.AllowsSyncIterablesFlag) != 0)
        {
            var types = Probe(asyncProtocol: false);
            if (types.HasTypes())
                return types;
        }
        if (errorNode is not null)
        {
            // We defer the diagnostic because TypeToString may attempt to resolve symbols that are already being
            // resolved, possibly causing circularities.
            AddDeferredDiagnostic(() =>
            {
                ReportTypeNotIterableError(errorNode, t, allowAsync);
                foreach (var d in diags)
                    AddDiagnostic(d);
            });
        }
        return default;

        IterationTypes Probe(bool asyncProtocol)
        {
            var resolver = asyncProtocol ? asyncIterationTypesResolver : syncIterationTypesResolver;
            var types = GetIterationTypesFast(t, resolver, iterator: false);
            var fast = types.HasTypes();
            if (!fast)
            {
                types = GetIterationTypesOfIterableSlow(t, resolver, errorNode, diags);
                if (!types.HasTypes())
                    return default;
                // A failed probe leaves its diagnostics pending. Only a successful
                // structural lookup publishes them here, before any conversion.
                foreach (var diagnostic in diags)
                    AddDiagnostic(diagnostic);
            }
            // Sync fallback always awaits in an async context. For the async
            // protocol only for-await-of on a known iterable gets this extra pass.
            var awaitValues = asyncProtocol ? fast && (use & IterationUse.ForOfFlag) != 0 : allowAsync;
            return awaitValues ? GetAsyncFromSyncIterationTypes(types, errorNode) : types;
        }
    }

    // An Iterable need not be an Iterator, and vice versa. Their other known
    // implementations have both protocols. Resolve the chosen global lazily
    // so that a probe never forces lookup of the other protocol.
    internal IterationTypes GetIterationTypesFast(Type t, IterationTypesResolver r, bool iterator)
    {
        if (IsReferenceToType(t, iterator ? r.GetGlobalIteratorType() : r.GetGlobalIterableType()) ||
            IsReferenceToType(t, r.GetGlobalIteratorObjectType()) ||
            IsReferenceToType(t, r.GetGlobalIterableIteratorType()) ||
            IsReferenceToType(t, r.GetGlobalGeneratorType()))
        {
            var typeArguments = GetTypeArguments(t);
            return r.GetResolvedIterationTypes(typeArguments[0], typeArguments[1], typeArguments[2]);
        }
        // As an optimization, if the type is an instantiation of one of the following global types, then
        // just grab the related type argument:
        // - `ArrayIterator<T>`
        // - `MapIterator<T>`
        // - `SetIterator<T>`
        // - `StringIterator<T>`
        // - `ReadableStreamAsyncIterator<T>`
        if (IsReferenceToSomeType(t, r.GetGlobalBuiltinIteratorTypes()))
            return r.GetResolvedIterationTypes(GetTypeArguments(t)[0], GetBuiltinIteratorReturnType(), UnknownType);
        return default;
    }

    private static bool IsReferenceToType(Type? t, Type target) =>
        t is not null && (t.ObjectFlags & ObjectFlags.Reference) != 0 && t.Target() == target;

    private static bool IsReferenceToSomeType(Type? t, IReadOnlyList<Type> targets) =>
        t is not null && (t.ObjectFlags & ObjectFlags.Reference) != 0 && targets.Contains(t.Target()!);

    private IterationTypes CombineIterationTypes(List<IterationTypes> iterationTypes) => new(
        GetIterationTypeUnion(iterationTypes, static t => t.YieldType),
        GetIterationTypeUnion(iterationTypes, static t => t.ReturnType),
        GetIterationTypeUnion(iterationTypes, static t => t.NextType));

    private Type? GetIterationTypeUnion(List<IterationTypes> iterationTypes, Func<IterationTypes, Type?> f)
    {
        var types = iterationTypes.Select(f).OfType<Type>().ToList();
        if (types.Count == 0)
            return null;
        return GetUnionType(types);
    }

    private IterationTypes GetAsyncFromSyncIterationTypes(IterationTypes iterationTypes, Node? errorNode)
    {
        if (!iterationTypes.HasTypes() ||
            iterationTypes.YieldType == AnyType && iterationTypes.ReturnType == AnyType && iterationTypes.NextType == AnyType)
            return iterationTypes;
        // if we're requesting diagnostics, report errors for a missing `Awaited<T>`.
        if (errorNode is not null)
            getGlobalAwaitedSymbol();
        return new IterationTypes(
            GetAwaitedTypeEx(iterationTypes.YieldType!, errorNode, null) ?? AnyType,
            GetAwaitedTypeEx(iterationTypes.ReturnType!, errorNode, null) ?? AnyType,
            iterationTypes.NextType);
    }

    // Gets the *yield*, *return*, and *next* types of an `Iterable`-like or `AsyncIterable`-like
    // type from its members.
    //
    // If we successfully found the *yield*, *return*, and *next* types, an `IterationTypes` with non-nil
    // members is returned. Otherwise, a default `IterationTypes{}` is returned.
    //
    // NOTE: You probably don't want to call this directly and should be calling
    // `getIterationTypesOfIterable` instead.
    private IterationTypes GetIterationTypesOfIterableSlow(Type t, IterationTypesResolver r, Node? errorNode, List<CheckerDiagnostic>? diagnosticOutput)
    {
        // The internal name getPropertyNameForKnownSymbolName gives when the global Symbol lacks the
        // member names no property; ours gives null for it.
        var methodName = GetPropertyNameForKnownSymbolName(r.IteratorSymbolName);
        var method = methodName is not null ? GetPropertyOfType(t, methodName) : null;
        if (method is not null && (method.Flags & SymbolFlags.Optional) == 0)
        {
            var methodType = GetTypeOfSymbol(method);
            if (IsTypeAny(methodType))
                return new IterationTypes(AnyType, AnyType, AnyType);
            var allSignatures = GetSignaturesOfType(methodType, SignatureKind.Call);
            var validSignatures = allSignatures.Where(sig => GetMinArgumentCount(sig) == 0).ToList();
            if (validSignatures.Count != 0)
            {
                var iteratorType = GetIntersectionType([.. validSignatures.Select(GetReturnTypeOfSignature)]);
                return GetIterationTypesOfIteratorWorker(iteratorType, r, errorNode, diagnosticOutput);
            }
            if (errorNode is not null && allSignatures.Count != 0)
                CheckTypeAssignableToEx(t, r.GetGlobalIterableTypeChecked(), errorNode, null, diagnosticOutput);
        }
        return default;
    }

    // Gets the *yield*, *return*, and *next* types from an `Iterator`-like or `AsyncIterator`-like type.
    //
    // If we successfully found the *yield*, *return*, and *next* types, an `IterationTypes` with non-nil
    // members is returned. Otherwise, a default `IterationTypes{}` is returned.
    // What the steps of an async iterator give, by its type alone.
    internal Type? GetYieldTypeOfAsyncIterator(Type t) => GetIterationTypesOfIterator(t, asyncIterationTypesResolver, null, null).YieldType;

    private IterationTypes GetIterationTypesOfIterator(Type t, IterationTypesResolver r, Node? errorNode, List<CheckerDiagnostic>? diagnosticOutput) =>
        GetIterationTypesOfIteratorWorker(t, r, errorNode, diagnosticOutput);

    // NOTE: You probably don't want to call this directly and should be calling `getIterationTypesOfIterator` instead.
    private IterationTypes GetIterationTypesOfIteratorWorker(Type t, IterationTypesResolver r, Node? errorNode, List<CheckerDiagnostic>? diagnosticOutput)
    {
        if (IsTypeAny(t))
            return new IterationTypes(AnyType, AnyType, AnyType);
        var iterationTypes = GetIterationTypesFast(t, r, iterator: true);
        if (iterationTypes.HasTypes())
            return iterationTypes;
        return GetIterationTypesOfIteratorSlow(t, r, errorNode, diagnosticOutput);
    }

    private IterationTypes GetIterationTypesOfIteratorSlow(Type t, IterationTypesResolver r, Node? errorNode, List<CheckerDiagnostic>? diagnosticOutput) =>
        CombineIterationTypes([
            GetIterationTypesOfMethod(t, r, "next", errorNode, diagnosticOutput),
            GetIterationTypesOfMethod(t, r, "return", errorNode, diagnosticOutput),
            GetIterationTypesOfMethod(t, r, "throw", errorNode, diagnosticOutput),
        ]);

    private IterationTypes GetIterationTypesOfMethod(Type t, IterationTypesResolver resolver, string methodName, Node? errorNode, List<CheckerDiagnostic>? diagnosticOutput)
    {
        var method = GetPropertyOfType(t, methodName);
        // Ignore 'return' or 'throw' if they are missing.
        if (method is null && methodName != "next")
            return default;
        Type? methodType = null;
        if (method is not null && !(methodName == "next" && (method.Flags & SymbolFlags.Optional) != 0))
            methodType = methodName == "next" ? GetTypeOfSymbol(method) : GetTypeWithFacts(GetTypeOfSymbol(method), TypeFacts.NEUndefinedOrNull);
        if (methodType is not null && IsTypeAny(methodType))
            return new IterationTypes(AnyType, AnyType, AnyType);
        // Both async and non-async iterators *must* have a `next` method.
        IReadOnlyList<Signature> methodSignatures = methodType is not null ? GetSignaturesOfType(methodType, SignatureKind.Call) : [];
        if (methodSignatures.Count == 0)
        {
            if (errorNode is not null)
            {
                var diagnostic = methodName == "next" ? resolver.MustHaveANextMethodDiagnostic : resolver.MustBeAMethodDiagnostic;
                ReportDiagnostic(NewDiagnosticForNode(errorNode, diagnostic, methodName), diagnosticOutput);
            }
            return default;
        }
        // If the method signature comes exclusively from the global iterator or generator type,
        // create iteration types from its type arguments like `getIterationTypesOfIteratorFast`
        // does (so as to remove `undefined` from the next and return types). We arrive here when
        // a contextual type for a generator was not a direct reference to one of those global types,
        // but looking up `methodType` referred to one of them (and nothing else). E.g., in
        // `interface SpecialIterator extends Iterator<number> {}`, `SpecialIterator` is not a
        // reference to `Iterator`, but its `next` member derives exclusively from `Iterator`.
        if (methodSignatures.Count == 1 && methodType!.Symbol is not null)
        {
            var globalGeneratorType = resolver.GetGlobalGeneratorType();
            var globalIteratorType = resolver.GetGlobalIteratorType();
            var isGeneratorMethod = globalGeneratorType.Symbol?.Members?.Get(methodName) is { } generatorMember && generatorMember == methodType.Symbol;
            var isIteratorMethod = !isGeneratorMethod && globalIteratorType.Symbol?.Members?.Get(methodName) is { } iteratorMember && iteratorMember == methodType.Symbol;
            if (isGeneratorMethod || isIteratorMethod)
            {
                var typeParameters = ((InterfaceType)(isGeneratorMethod ? globalGeneratorType : globalIteratorType)).TypeParameters();
                var mapper = (methodType.Flags & TypeFlags.Object) != 0 ? methodType.Mapper() : null;
                Type? nextType = null;
                if (methodName == "next")
                    nextType = MapIterationTypeParameter(typeParameters[2], mapper);
                return new IterationTypes(MapIterationTypeParameter(typeParameters[0], mapper), MapIterationTypeParameter(typeParameters[1], mapper), nextType);
            }
        }
        // Extract the first parameter and return type of each signature.
        List<Type>? methodParameterTypes = null;
        List<Type>? methodReturnTypes = null;
        foreach (var signature in methodSignatures)
        {
            if (methodName != "throw" && signature.Parameters.Count != 0)
                (methodParameterTypes ??= []).Add(GetTypeAtPosition(signature, 0));
            (methodReturnTypes ??= []).Add(GetReturnTypeOfSignature(signature));
        }
        // Resolve the *next* or *return* type from the first parameter of a `next()` or
        // `return()` method, respectively.
        var returnTypes = new List<Type>();
        Type? nextTypeResult = null;
        if (methodName != "throw")
        {
            var methodParameterType = methodParameterTypes is not null ? GetUnionType(methodParameterTypes) : UnknownType;
            if (methodName == "next")
            {
                // The value of `next(value)` is *not* awaited by async generators
                nextTypeResult = methodParameterType;
            }
            else if (methodName == "return")
            {
                // The value of `return(value)` *is* awaited by async generators
                var resolvedMethodParameterType = resolver.ResolveIterationType(methodParameterType, errorNode) ?? AnyType;
                returnTypes.Add(resolvedMethodParameterType);
            }
        }
        // Resolve the *yield* and *return* types from the return type of the method (i.e. `IteratorResult`)
        Type yieldType;
        var methodReturnType = methodReturnTypes is not null ? GetIntersectionType(methodReturnTypes) : NeverType;
        var resolvedMethodReturnType = resolver.ResolveIterationType(methodReturnType, errorNode) ?? AnyType;
        var iterationTypes = GetIterationTypesOfIteratorResult(resolvedMethodReturnType);
        if (!iterationTypes.HasTypes())
        {
            if (errorNode is not null)
                ReportDiagnostic(NewDiagnosticForNode(errorNode, resolver.MustHaveAValueDiagnostic, methodName), diagnosticOutput);
            yieldType = AnyType;
            returnTypes.Add(AnyType);
        }
        else
        {
            yieldType = iterationTypes.YieldType!;
            returnTypes.Add(iterationTypes.ReturnType!);
        }
        return new IterationTypes(yieldType, GetUnionType(returnTypes), nextTypeResult);
    }

    // getMappedType(typeParameter, methodType.Mapper()); an uninstantiated member has no mapper.
    private static Type MapIterationTypeParameter(Type typeParameter, TypeMapper? mapper) =>
        mapper is null ? typeParameter : TypeMapper.GetMappedType(typeParameter, mapper);

    // Gets the *yield* and *return* types of an `IteratorResult`-like type.
    //
    // If we are unable to determine a *yield* or a *return* type, `noIterationTypes` is
    // returned to indicate to the caller that it should handle the error. Otherwise, an
    // `IterationTypes` record is returned.
    private IterationTypes GetIterationTypesOfIteratorResult(Type t)
    {
        if (IsTypeAny(t))
            return new IterationTypes(AnyType, AnyType, AnyType);
        // As an optimization, if the type is an instantiation of one of the global `IteratorYieldResult<T>`
        // or `IteratorReturnResult<TReturn>` types, then just grab its type argument.
        if (IsReferenceToType(t, getGlobalIteratorYieldResultType()))
            return new IterationTypes(GetTypeArguments(t)[0], null, null);
        if (IsReferenceToType(t, getGlobalIteratorReturnResultType()))
            return new IterationTypes(null, GetTypeArguments(t)[0], null);
        // Choose any constituents that can produce the requested iteration type.
        var yieldIteratorResult = FilterType(t, IsYieldIteratorResult);
        Type? yieldType = null;
        if (yieldIteratorResult != NeverType)
            yieldType = GetTypeOfPropertyOfType(yieldIteratorResult, "value");
        var returnIteratorResult = FilterType(t, IsReturnIteratorResult);
        Type? returnType = null;
        if (returnIteratorResult != NeverType)
            returnType = GetTypeOfPropertyOfType(returnIteratorResult, "value");
        if (yieldType is null && returnType is null)
            return default;
        // From https://tc39.github.io/ecma262/#sec-iteratorresult-interface
        // > ... If the iterator does not have a return value, `value` is `undefined`. In that case, the
        // > `value` property may be absent from the conforming object if it does not inherit an explicit
        // > `value` property.
        return new IterationTypes(yieldType, returnType ?? VoidType, null);
    }

    private bool IsYieldIteratorResult(Type t) => IsIteratorResult(t, IterationTypeKind.Yield);

    private bool IsReturnIteratorResult(Type t) => IsIteratorResult(t, IterationTypeKind.Return);

    private bool IsIteratorResult(Type t, IterationTypeKind kind)
    {
        // From https://tc39.github.io/ecma262/#sec-iteratorresult-interface:
        // > [done] is the result status of an iterator `next` method call. If the end of the iterator was reached `done` is `true`.
        // > If the end was not reached `done` is `false` and a value is available.
        // > If a `done` property (either own or inherited) does not exist, it is consider to have the value `false`.
        var doneType = GetTypeOfPropertyOfType(t, "done") ?? falseType;
        return IsTypeAssignableTo(kind == IterationTypeKind.Yield ? falseType : trueType, doneType);
    }

    private CheckerDiagnostic ReportTypeNotIterableError(Node errorNode, Type t, bool allowAsyncIterables)
    {
        var message = allowAsyncIterables
            ? Diagnostic.Type_0_must_have_a_Symbol_asyncIterator_method_that_returns_an_async_iterator
            : Diagnostic.Type_0_must_have_a_Symbol_iterator_method_that_returns_an_iterator;
        var suggestAwait = GetAwaitedTypeOfPromise(t) is not null || !allowAsyncIterables &&
            errorNode.Parent?.Kind == Kind.ForOfStatement &&
            errorNode.Parent.Expression() == errorNode &&
            getGlobalAsyncIterableType() != emptyGenericType &&
            IsTypeAssignableTo(t, CreateTypeFromGenericGlobalType(getGlobalAsyncIterableType(), [AnyType, AnyType, AnyType]));
        return ErrorAndMaybeSuggestAwait(errorNode, suggestAwait, message, TypeToString(t));
    }

    private (Diagnostic Message, bool MaybeMissingAwait) GetIterationDiagnosticDetails(IterationUse use, Type inputType, bool allowsStrings)
    {
        var yieldType = GetIterationTypeOfIterable(use, IterationTypeKind.Yield, inputType, null);
        if (yieldType is not null)
            return (Diagnostic.Type_0_can_only_be_iterated_through_when_using_the_downlevelIteration_flag_or_with_a_target_of_es2015_or_higher, false);
        if (inputType.Symbol is not null && IsES2015OrLaterIterable(inputType.Symbol.Name))
            return (Diagnostic.Type_0_can_only_be_iterated_through_when_using_the_downlevelIteration_flag_or_with_a_target_of_es2015_or_higher, true);
        if (allowsStrings)
            return (Diagnostic.Type_0_is_not_an_array_type_or_a_string_type, true);
        return (Diagnostic.Type_0_is_not_an_array_type, true);
    }

    private static bool IsES2015OrLaterIterable(string n) => n is "Float32Array" or "Float64Array" or "Int16Array" or "Int32Array" or "Int8Array" or
        "NodeList" or "Uint16Array" or "Uint32Array" or "Uint8Array" or "Uint8ClampedArray";

}
