// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// checkAwaitedType, getAwaitedType, getAwaitedTypeEx, getAwaitedTypeNoAlias,
// getAwaitedTypeNoAliasEx, isAwaitedTypeInstantiation, isAwaitedTypeNeeded,
// createAwaitedTypeIfNeeded, tryCreateAwaitedType, unwrapAwaitedType, isThenableType,
// getAwaitedTypeOfPromise, getAwaitedTypeOfPromiseEx, GetPromisedTypeOfPromise,
// getPromisedTypeOfPromiseEx, getTypeOfFirstParameterOfSignature,
// getTypeOfFirstParameterOfSignatureWithFallback, createPromiseType, createPromiseLikeType,
// createPromiseReturnType, checkAsyncFunctionReturnType, isUnwrappedReturnTypeUndefinedVoidOrAny,
// and the getGlobalPromiseConstructorSymbol resolver.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The awaited and promised types are cached in cachedTypes under
// CachedTypeKind.AwaitedType and CachedTypeKind.PromisedTypeOfPromise, as upstream caches them; a
// missing result is not cached. The thenable error is reported with its head message only (no
// message chain, so the chained 'this' context detail is dropped). checkAsyncFunctionReturnType is called by checkSignatureDeclaration, which is
// the statement checks' (wave 2).
// Also ported: upstream 9bfc2c1 "Unwrap NoInfer when computing awaited types" (#65836) —
// getAwaitedTypeNoAliasEx.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private Func<Symbol?> getGlobalPromiseConstructorSymbol => field ??= MemoizeSymbol(() => ResolveName(null, "Promise", SymbolFlags.Value, Diagnostic.Cannot_find_global_value_0, false, false));

    internal Type CheckAwaitedType(Type t, bool withAlias, Node? errorNode, Diagnostic? diagnosticMessage = null)
    {
        var awaitedType = withAlias ? GetAwaitedTypeEx(t, errorNode, diagnosticMessage) : GetAwaitedTypeNoAliasEx(t, errorNode, diagnosticMessage);
        return awaitedType ?? ErrorType;
    }

    // Gets the "awaited type" of a type.
    //
    // The "awaited type" of an expression is its "promised type" if the expression is a
    // Promise-like type; otherwise, it is the type of the expression. If the "promised
    // type" is itself a Promise-like, the "promised type" is recursively unwrapped until a
    // non-promise type is found.
    //
    // This is used to reflect the runtime behavior of the `await` keyword.
    internal Type? GetAwaitedType(Type t) => GetAwaitedTypeEx(t, null, null);

    internal Type? GetAwaitedTypeEx(Type t, Node? errorNode, Diagnostic? diagnosticMessage, params object?[] args)
    {
        var awaitedType = GetAwaitedTypeNoAliasEx(t, errorNode, diagnosticMessage, args);
        return awaitedType is null ? null : CreateAwaitedTypeIfNeeded(awaitedType);
    }

    // Gets the "awaited type" of a type without introducing an `Awaited<T>` wrapper.
    internal Type? GetAwaitedTypeNoAlias(Type t) => GetAwaitedTypeNoAliasEx(t, null, null);

    internal Type? GetAwaitedTypeNoAliasEx(Type t, Node? errorNode, Diagnostic? diagnosticMessage, params object?[] args)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (IsTypeAny(t))
            return t;
        // If this is already an `Awaited<T>`, just return it. This avoids `Awaited<Awaited<T>>` in higher-order
        if (IsAwaitedTypeInstantiation(t))
            return t;
        // If we've already cached an awaited type, return a possible `Awaited<T>` for it.
        var key = (CachedTypeKind.AwaitedType, t.Id);
        if (cachedTypes.TryGetValue(key, out var cached))
            return cached;
        // For a union, get a union of the awaited types of each constituent. NoInfer<T> may wrap a union or
        // a promise, so it is unwrapped and its awaited type is wrapped again to keep blocking inferences.
        // Both are pushed on the stack so that promises referencing themselves through them are detected.
        if ((t.Flags & TypeFlags.Union) != 0 || IsNoInferType(t))
        {
            if (awaitedTypeStack.Contains(t))
            {
                if (errorNode is not null)
                    Error(errorNode, Diagnostic.Type_is_referenced_directly_or_indirectly_in_the_fulfillment_callback_of_its_own_then_method);
                return null;
            }
            awaitedTypeStack.Add(t);
            Type? awaitedType = null;
            if ((t.Flags & TypeFlags.Union) != 0)
            {
                awaitedType = MapType(t, u => GetAwaitedTypeNoAliasEx(u, errorNode, diagnosticMessage, args));
            }
            else if (GetAwaitedTypeNoAliasEx(t.AsSubstitutionType().BaseType, errorNode, diagnosticMessage, args) is { } baseAwaitedType)
            {
                awaitedType = GetNoInferType(baseAwaitedType);
            }
            awaitedTypeStack.RemoveAt(awaitedTypeStack.Count - 1);
            if (awaitedType is null)
                return null;
            cachedTypes[key] = awaitedType;
            return awaitedType;
        }
        // If `type` is generic and should be wrapped in `Awaited<T>`, return it.
        if (IsAwaitedTypeNeeded(t))
        {
            cachedTypes[key] = t;
            return t;
        }
        Type? thisTypeForError = null;
        var promisedType = GetPromisedTypeOfPromiseEx(t, null, ref thisTypeForError);
        if (promisedType is not null)
        {
            if (t == promisedType || awaitedTypeStack.Contains(promisedType))
            {
                // Verify that we don't have a bad actor in the form of a promise whose
                // promised type is the same as the promise type, or a mutually recursive
                // promise. If so, we return undefined as we cannot guess the shape. If this
                // were the actual case in the JavaScript, this Promise would never resolve.
                if (errorNode is not null)
                    Error(errorNode, Diagnostic.Type_is_referenced_directly_or_indirectly_in_the_fulfillment_callback_of_its_own_then_method);
                return null;
            }
            // Keep track of the type we're about to unwrap to avoid bad recursive promise types.
            // See the comments above for more information.
            awaitedTypeStack.Add(t);
            var awaitedType = GetAwaitedTypeNoAliasEx(promisedType, errorNode, diagnosticMessage, args);
            awaitedTypeStack.RemoveAt(awaitedTypeStack.Count - 1);
            if (awaitedType is null)
                return null;
            cachedTypes[key] = awaitedType;
            return awaitedType;
        }
        // The type was not a promise, so it could not be unwrapped any further.
        // As long as the type does not have a callable "then" property, it is
        // safe to return the type; otherwise, an error is reported and we return
        // undefined.
        //
        // An example of a non-promise "thenable" might be:
        //
        //  await { then(): void {} }
        //
        // The "thenable" does not match the minimal definition for a promise. When
        // a Promise/A+-compatible or ES6 promise tries to adopt this value, the promise
        // will never settle. We treat this as an error to help flag an early indicator
        // of a runtime problem. If the user wants to return this value from an async
        // function, they would need to wrap it in some other value. If they want it to
        // be treated as a promise, they can cast to <any>.
        if (IsThenableType(t))
        {
            // Upstream chains the 'this' context message (when thisTypeForError is set) under the head
            // message; CheckerDiagnostic has no message chain, so the head message is reported alone.
            if (errorNode is not null && diagnosticMessage is not null)
                Error(errorNode, diagnosticMessage, args);
            return null;
        }
        cachedTypes[key] = t;
        return t;
    }

    private bool IsAwaitedTypeInstantiation(Type t)
    {
        if ((t.Flags & TypeFlags.Conditional) != 0)
        {
            var awaitedSymbol = getGlobalAwaitedSymbolOrNil();
            return awaitedSymbol is not null && t.Alias is not null && t.Alias.Symbol == awaitedSymbol && t.Alias.TypeArguments is { Count: 1 };
        }
        return false;
    }

    private bool IsAwaitedTypeNeeded(Type t)
    {
        // If this is already an `Awaited<T>`, we shouldn't wrap it. This helps to avoid `Awaited<Awaited<T>>` in higher-order.
        if (IsTypeAny(t) || IsAwaitedTypeInstantiation(t))
            return false;
        // We only need `Awaited<T>` if `T` contains possibly non-primitive types.
        if (IsGenericObjectType(t))
        {
            var baseConstraint = GetBaseConstraintOfType(t);
            // We only need `Awaited<T>` if `T` is a type variable that has no base constraint, or the base constraint of `T` is `any`, `unknown`, `{}`, `object`,
            // or is promise-like.
            if (baseConstraint is not null)
                return (baseConstraint.Flags & TypeFlags.AnyOrUnknown) != 0 || IsEmptyObjectType(baseConstraint) || SomeType(baseConstraint, IsThenableType);
            return MaybeTypeOfKind(t, TypeFlags.TypeVariable);
        }
        return false;
    }

    private Type CreateAwaitedTypeIfNeeded(Type t)
    {
        // We wrap type `T` in `Awaited<T>` based on the following conditions:
        // - `T` is not already an `Awaited<U>`, and
        // - `T` is generic, and
        // - One of the following applies:
        //   - `T` has no base constraint, or
        //   - The base constraint of `T` is `any`, `unknown`, `object`, or `{}`, or
        //   - The base constraint of `T` is an object type with a callable `then` method.
        if (IsAwaitedTypeNeeded(t))
        {
            var awaitedType = TryCreateAwaitedType(t);
            if (awaitedType is not null)
                return awaitedType;
        }
        return t;
    }

    private Type? TryCreateAwaitedType(Type t)
    {
        // Nothing to do if `Awaited<T>` doesn't exist
        var awaitedSymbol = getGlobalAwaitedSymbol();
        if (awaitedSymbol is not null)
        {
            // Unwrap unions that may contain `Awaited<T>`, otherwise its possible to manufacture an `Awaited<Awaited<T> | U>` where
            // an `Awaited<T | U>` would suffice.
            return GetTypeAliasInstantiation(awaitedSymbol, [UnwrapAwaitedType(t)], null);
        }
        return null;
    }

    // For a generic `Awaited<T>`, gets `T`.
    internal Type UnwrapAwaitedType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.Union) != 0)
            return MapType(t, UnwrapAwaitedType)!;
        if (IsAwaitedTypeInstantiation(t))
            return t.Alias!.TypeArguments![0];
        return t;
    }

    internal bool IsThenableType(Type t)
    {
        if (AllTypesAssignableToKind(GetBaseConstraintOrType(t), TypeFlags.Primitive | TypeFlags.Never))
        {
            // primitive types cannot be considered "thenable" since they are not objects.
            return false;
        }
        var thenFunction = GetTypeOfPropertyOfType(t, "then");
        return thenFunction is not null && GetSignaturesOfType(GetTypeWithFacts(thenFunction, TypeFacts.NEUndefinedOrNull), SignatureKind.Call).Count != 0;
    }

    internal Type? GetAwaitedTypeOfPromise(Type t) => GetAwaitedTypeOfPromiseEx(t, null, null);

    internal Type? GetAwaitedTypeOfPromiseEx(Type t, Node? errorNode, Diagnostic? diagnosticMessage, params object?[] args)
    {
        Type? thisTypeForError = null;
        var promisedType = GetPromisedTypeOfPromiseEx(t, errorNode, ref thisTypeForError);
        return promisedType is not null ? GetAwaitedTypeEx(promisedType, errorNode, diagnosticMessage, args) : null;
    }

    internal Type? GetPromisedTypeOfPromise(Type t)
    {
        Type? thisTypeForError = null;
        return GetPromisedTypeOfPromiseEx(t, null, ref thisTypeForError);
    }

    // Gets the "promised type" of a promise.
    // @param type The type of the promise.
    // @remarks The "promised type" of a type is the type of the "value" parameter of the "onfulfilled" callback.
    private Type? GetPromisedTypeOfPromiseEx(Type t, Node? errorNode, ref Type? thisTypeForErrorOut)
    {
        //  { // type
        //      then( // thenFunction
        //          onfulfilled: ( // onfulfilledParameterType
        //              value: T // valueParameterType
        //          ) => any
        //      ): any;
        //  }
        if (IsTypeAny(t))
            return null;
        var key = (CachedTypeKind.PromisedTypeOfPromise, t.Id);
        if (cachedTypes.TryGetValue(key, out var cached))
            return cached;
        if (IsReferenceToType(t, getGlobalPromiseType()))
        {
            var result = GetTypeArguments(t)[0];
            cachedTypes[key] = result;
            return result;
        }
        // primitives with a `{ then() }` won't be unwrapped/adopted.
        if (AllTypesAssignableToKind(GetBaseConstraintOrType(t), TypeFlags.Primitive | TypeFlags.Never))
            return null;
        var thenFunction = GetTypeOfPropertyOfType(t, "then");
        if (thenFunction is not null && IsTypeAny(thenFunction))
            return null;
        IReadOnlyList<Signature> thenSignatures = thenFunction is not null ? GetSignaturesOfType(thenFunction, SignatureKind.Call) : [];
        if (thenSignatures.Count == 0)
        {
            if (errorNode is not null)
                Error(errorNode, Diagnostic.A_promise_must_have_a_then_method);
            return null;
        }
        Type? thisTypeForError = null;
        var candidates = new List<Signature>();
        foreach (var thenSignature in thenSignatures)
        {
            var thisType = GetThisTypeOfSignature(thenSignature);
            if (thisType is not null && thisType != VoidType && !IsTypeRelatedTo(t, thisType, RelationKind.Subtype))
                thisTypeForError = thisType;
            else
                candidates.Add(thenSignature);
        }
        if (candidates.Count == 0)
        {
            thisTypeForErrorOut = thisTypeForError;
            if (errorNode is not null)
                Error(errorNode, Diagnostic.The_this_context_of_type_0_is_not_assignable_to_method_s_this_of_type_1, TypeToString(t), TypeToString(thisTypeForError!));
            return null;
        }
        var onfulfilledParameterType = GetTypeWithFacts(GetUnionType([.. candidates.Select(GetTypeOfFirstParameterOfSignature)]), TypeFacts.NEUndefinedOrNull);
        if (IsTypeAny(onfulfilledParameterType))
            return null;
        var onfulfilledParameterSignatures = GetSignaturesOfType(onfulfilledParameterType, SignatureKind.Call);
        if (onfulfilledParameterSignatures.Count == 0)
        {
            if (errorNode is not null)
                Error(errorNode, Diagnostic.The_first_parameter_of_the_then_method_of_a_promise_must_be_a_callback);
            return null;
        }
        var promised = GetUnionTypeEx([.. onfulfilledParameterSignatures.Select(GetTypeOfFirstParameterOfSignature)], UnionReduction.Subtype, null, null);
        cachedTypes[key] = promised;
        return promised;
    }

    private Type GetTypeOfFirstParameterOfSignature(Signature signature) =>
        GetTypeOfFirstParameterOfSignatureWithFallback(signature, NeverType);

    private Type GetTypeOfFirstParameterOfSignatureWithFallback(Signature signature, Type fallbackType) =>
        signature.Parameters.Count > 0 ? GetTypeAtPosition(signature, 0) : fallbackType;

    internal Type CreatePromiseType(Type promisedType)
    {
        // creates a `Promise<T>` type where `T` is the promisedType argument
        var globalPromiseType = getGlobalPromiseTypeChecked();
        if (globalPromiseType != emptyGenericType)
        {
            // if the promised type is itself a promise, get the underlying type; otherwise, fallback to the promised type
            // Unwrap an `Awaited<T>` to `T` to improve inference.
            promisedType = GetAwaitedTypeNoAlias(UnwrapAwaitedType(promisedType)) ?? UnknownType;
            return CreateTypeReference(globalPromiseType, [promisedType]);
        }
        return UnknownType;
    }

    // spec: CMP-HIL-020(8). Check the callback's immediate input.
    // Unwrapping it here would exclude PromiseLike<PromiseLike<T>>.
    internal bool ImplementsPromiseLike(Type type) =>
        GetPromisedTypeOfPromise(type) is { } item && getGlobalPromiseLikeType() is { } contract &&
        contract != emptyGenericType && IsTypeAssignableTo(type, CreateTypeReference(contract, [item]));

    internal Type CreatePromiseLikeType(Type promisedType)
    {
        // creates a `PromiseLike<T>` type where `T` is the promisedType argument
        var globalPromiseLikeType = getGlobalPromiseLikeType();
        if (globalPromiseLikeType != emptyGenericType)
        {
            // if the promised type is itself a promise, get the underlying type; otherwise, fallback to the promised type
            // Unwrap an `Awaited<T>` to `T` to improve inference.
            promisedType = GetAwaitedTypeNoAlias(UnwrapAwaitedType(promisedType)) ?? UnknownType;
            return CreateTypeReference(globalPromiseLikeType, [promisedType]);
        }
        return UnknownType;
    }

    internal Type CreatePromiseReturnType(Node fn, Type promisedType)
    {
        var promiseType = CreatePromiseType(promisedType);
        if (promiseType == UnknownType)
        {
            Error(fn, IsImportCall(fn)
                ? Diagnostic.A_dynamic_import_call_returns_a_Promise_Make_sure_you_have_a_declaration_for_Promise_or_include_ES2015_in_your_lib_option
                : Diagnostic.An_async_function_or_method_must_return_a_Promise_Make_sure_you_have_a_declaration_for_Promise_or_include_ES2015_in_your_lib_option);
            return ErrorType;
        }
        if (getGlobalPromiseConstructorSymbol() is null)
            Error(fn, IsImportCall(fn)
                ? Diagnostic.A_dynamic_import_call_in_ES5_requires_the_Promise_constructor_Make_sure_you_have_a_declaration_for_the_Promise_constructor_or_include_ES2015_in_your_lib_option
                : Diagnostic.An_async_function_or_method_in_ES5_requires_the_Promise_constructor_Make_sure_you_have_a_declaration_for_the_Promise_constructor_or_include_ES2015_in_your_lib_option);
        return promiseType;
    }

    // Checks the return type of an async function to ensure it is a compatible
    // Promise implementation.
    //
    // This checks that an async function has a valid Promise-compatible return type.
    // An async function has a valid Promise-compatible return type if the resolved value
    // of the return type has a construct signature that takes in an `initializer` function
    // that in turn supplies a `resolve` function as one of its arguments and results in an
    // object with a callable `then` signature.
    internal void CheckAsyncFunctionReturnType(Node node, Node returnTypeNode)
    {
        var returnType = GetTypeFromTypeNode(returnTypeNode);
        if (IsErrorType(returnType))
            return;
        var globalPromiseType = getGlobalPromiseTypeChecked();
        if (globalPromiseType != emptyGenericType && !IsReferenceToType(returnType, globalPromiseType))
        {
            // The promise type was not a valid type reference to the global promise type, so we
            // report an error and return the unknown type.
            Error(returnTypeNode, Diagnostic.The_return_type_of_an_async_function_or_method_must_be_the_global_Promise_T_type_Did_you_mean_to_write_Promise_0, TypeToString(GetAwaitedTypeNoAlias(returnType) ?? VoidType));
            return;
        }
        CheckAwaitedType(returnType, false, node, Diagnostic.The_return_type_of_an_async_function_must_either_be_a_valid_promise_or_must_not_contain_a_callable_then_member);
    }

    internal bool IsUnwrappedReturnTypeUndefinedVoidOrAny(Node fn, Type returnType)
    {
        var t = UnwrapReturnType(returnType, GetFunctionFlags(fn));
        return t is not null && (MaybeTypeOfKind(t, TypeFlags.Void) || (t.Flags & (TypeFlags.Any | TypeFlags.Undefined)) != 0);
    }
}
