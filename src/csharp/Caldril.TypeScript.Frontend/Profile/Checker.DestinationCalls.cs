// A generic call whose result goes to a place that holds it differently (03-profile.md section 3;
// the back-half design, section 3.5). For `const a: (number | string)[] = wrap(1)` TypeScript
// gives T the type `number`, and a `number[]` cannot be that array. The instance that is called
// can be made at the destination's type instead, as `wrap<number | string>(1)` would be.
//
// Nothing here changes what TypeScript answered: the declaration, T, the types of the arguments
// and of the call stay what they were. This is the instance the program runs, and what the values
// it makes are stored as.
//
// It needs a proof. The body of a generic function is compiled for every T, so it does the same
// at the wider one, if what goes in and out holds there:
// - the type arguments meet their constraints;
// - each argument enters its parameter at them, under the profile's relation. An array that the
//   function was given, keeps or returns would have to be the wider one already, so a function
//   that returns its own argument is refused, and one that builds its result is not;
// - the result at them enters the destination.
// A call without the proof is left as it is, and the relation refuses its result.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private readonly Dictionary<Node, Signature?> destinationCalls = [];
    private readonly Dictionary<Node, string> unprovedCalls = [];

    // The calls decided while another is being proved: they may rest on it.
    private List<Node>? decidedInProof;

    // The signature a call is made at where that is not the one TypeScript resolved; null for any other call.
    internal Signature? DestinationSignature(Node call)
    {
        if (!call.IsCall && call.Kind != Kind.NewExpression || call.TypeArguments().Count != 0)
            return null;
        if (destinationCalls.TryGetValue(call, out var known))
            return known;
        RuntimeHelpers.EnsureSufficientExecutionStack();
        // A call around this one is decided first: it says what this one's place is, and asks for this one.
        PlaceInDestinationCall(call);
        if (destinationCalls.TryGetValue(call, out known))
            return known;
        // A question about the call from within is one about the instance TypeScript chose.
        destinationCalls[call] = null;
        var signature = ProvedAtDestination(call);
        destinationCalls[call] = signature;
        decidedInProof?.Add(call);
        return signature;
    }

    private Signature? ProvedAtDestination(Node call)
    {
        var resolved = GetResolvedSignatureAt(call);
        if (IsUnresolved(resolved) || resolved is not { Mapper: { } mapper, Target: { TypeParameters: { Count: > 0 } parameters } declared } ||
            GetReturnTypeOfSignature(declared) is var open && !CouldContainTypeVariables(open) || DestinationOf(call, GetReturnTypeOfSignature(resolved), out var givesValue) is not { } destination)
            return null;
        var given = GetReturnTypeOfSignature(resolved);
        if (destination.Distributed().Any(member => IsTypeIdenticalTo(given, member)) || !IsTypeAssignableTo(given, destination))
            return null;

        var inference = NewInferenceContext(parameters, declared, InferenceFlags.None, null);
        InferTypes(inference.Inferences, destination, open, InferencePriority.ReturnType, false);
        var arguments = parameters.Select(parameter => InstantiateType(parameter, mapper)!).ToList();
        var changed = -1;
        // A result that is T itself is converted like any value.
        var alone = StoredType(givesValue ? GetPromisedTypeOfPromise(open) ?? open : open).Distributed();
        for (var i = 0; i < parameters.Count; i++)
            if (!alone.Contains(parameters[i]) && inference.Inferences[i].Candidates?.Distinct().ToArray() is [var wanted] && wanted != arguments[i] && (wanted.Flags & (TypeFlags.Any | TypeFlags.Void)) == 0 && IsTypeAssignableTo(arguments[i], wanted))
                (arguments[i], changed) = (wanted, i);
        if (changed < 0)
            return null;

        var signature = GetSignatureInstantiation(declared, arguments, false, null);
        if (!IsTypeProfileAssignableTo(GetReturnTypeOfSignature(signature), destination))
            return null;
        var written = $"'{parameters[changed].Symbol!.Name}' as '{TypeToString(arguments[changed])}'";
        for (var i = 0; i < parameters.Count; i++)
            if (GetConstraintOfTypeParameter(parameters[i]) is { } constraint &&
                !IsTypeProfileAssignableTo(arguments[i], GetTypeWithThisArgument(InstantiateType(constraint, signature.Mapper!)!, arguments[i], false)))
                return Unproved($"The call cannot make it with {written}, which does not satisfy '{TypeToString(constraint)}'.");

        // What an argument builds is built for the parameter it goes to.
        var outer = decidedInProof;
        var decided = decidedInProof = [];
        destinationCalls[call] = signature;
        string? refusal = null;
        try
        {
            foreach (var site in ArgumentSites(call, signature))
            {
                var stored = site.Expression is { } argument ? ProfileArrayAllocations(argument, site.Source) : site.Source;
                if (IsTypeProfileAssignableTo(stored, site.Target) && (site.Expression is null || !ReturnsAnotherArray(site.Expression, stored, site.Target)))
                    continue;
                refusal = $"The call cannot make it with {written}: its argument of type '{TypeToString(site.Source)}' is not a '{TypeToString(site.Target)}'. " +
                    "Give the argument that type where it is declared, or copy what the call gives into a new value.";
                break;
            }
        }
        finally
        {
            decidedInProof = outer;
        }
        if (refusal is null)
        {
            outer?.AddRange(decided);
            return signature;
        }
        foreach (var inner in decided)
        {
            destinationCalls.Remove(inner);
            unprovedCalls.Remove(inner);
        }
        return Unproved(refusal);

        Signature? Unproved(string reason)
        {
            unprovedCalls[call] = reason;
            return null;
        }
    }

    // `pairs.map((k): [string, number] => [k, 1])` for `readonly [string, number | null]`s: the tuple is made as the function
    // says, and is no such tuple. A function that says nothing builds its literals as what the call takes.
    private bool ReturnsAnotherArray(Node argument, Type source, Type target)
    {
        if (GetSingleCallSignature(GetNonNullableType(source)) is not { } given || GetSingleCallSignature(GetNonNullableType(target)) is not { } taken)
            return false;
        var wanted = GetReturnTypeOfSignature(taken).Distributed().Where(IsArrayOrTuple).ToArray();
        if (wanted.Length == 0)
            return false;
        var function = SkipPassing(argument);
        if (function.Kind is Kind.ArrowFunction or Kind.FunctionExpression && function.Type() is null && function.Body() is { } body)
            return (body.Kind == Kind.Block ? ReturnedExpressions(body) : [body]).Any(value => !BuildsArrays(value) && IsAnother(ProfileArrayAllocations(value, GetTypeAtLocation(value))));
        return IsAnother(GetReturnTypeOfSignature(given));

        bool IsAnother(Type type) => type.Distributed().Any(member => IsArrayOrTuple(member) && !wanted.Any(array => HoldsAlike(member, array)));
        bool IsArrayOrTuple(Type type) => IsArrayType(type) || IsTupleType(type);
        bool HoldsAlike(Type made, Type array) => GetTypeArguments(made) is var items && GetTypeArguments(array) is var slots &&
            IsTupleType(made) == IsTupleType(array) && items.Count == slots.Count && items.Zip(slots).All(pair => IsTypeIdenticalTo(pair.First, pair.Second));
    }

    private bool BuildsArrays(Node value)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var expression = SkipPassing(value);
        return expression.Kind == Kind.ConditionalExpression ? BuildsArrays(expression.WhenTrueSlot!) && BuildsArrays(expression.WhenFalseSlot!) :
            expression.Kind == Kind.ArrayLiteralExpression || IsFreshArrayProducer(expression);
    }

    // `satisfies` compares and stores nothing: the value goes where the whole expression does.
    private static Node OutsideSatisfies(Node expression)
    {
        var value = ProfileOutsideParentheses(expression);
        while (value.Parent is { Kind: Kind.SatisfiesExpression } outer)
            value = ProfileOutsideParentheses(outer);
        return value;
    }

    // Where a call's result is stored. A task that is awaited or returned by an async function
    // gives its place a value.
    private Type? DestinationOf(Node call, Type result, out bool givesValue)
    {
        var value = OutsideSatisfies(call);
        var task = GetPromisedTypeOfPromise(result) is not null;
        givesValue = task && (value.Parent?.Kind == Kind.AwaitExpression || IsReturnedByAsync(value));
        if (value.Parent is { Kind: Kind.AwaitExpression } awaited)
            return task && StorageContextOf(OutsideSatisfies(awaited)) is { } place && AsValue(OutsideSatisfies(awaited), place) is { } settled ? CreatePromiseType(settled) : null;
        if (StorageContextOf(value) is not { } context)
            return null;
        if (!IsReturnedByAsync(value))
            return context;
        var returned = WithoutPromiseLike(context);
        return task ? CreatePromiseType(returned) : returned;

        Type AsValue(Node at, Type place) => IsReturnedByAsync(at) ? WithoutPromiseLike(place) : place;
    }

    // The type an expression's value is stored as, where a call in it is made at its destination;
    // null for any other expression.
    internal Type? DestinationType(Node expression)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var value = SkipParentheses(expression);
        switch (value.Kind)
        {
            case Kind.CallExpression or Kind.NewExpression or Kind.TaggedTemplateExpression:
                return DestinationSignature(value) is { } signature ? GetReturnTypeOfSignature(signature) : null;
            case Kind.SatisfiesExpression:
                return DestinationType(value.Expression()!);
            case Kind.AwaitExpression:
                return DestinationType(value.Expression()!) is { } task ? GetPromisedTypeOfPromise(task) : null;
            case Kind.NonNullExpression:
                return DestinationType(value.Expression()!) is { } present ? GetNonNullableType(present) : null;
            case Kind.ConditionalExpression:
                return JoinedAtDestination([value.WhenTrueSlot!, value.WhenFalseSlot!], null);
            case Kind.BinaryExpression when value.OperatorTokenSlot!.Kind is Kind.QuestionQuestionToken or Kind.BarBarToken:
                return JoinedAtDestination([value.LeftSlot!, value.RightSlot!], value.LeftSlot);
            case Kind.BinaryExpression when value.OperatorTokenSlot!.Kind == Kind.CommaToken:
                return DestinationType(value.RightSlot!);
            case Kind.ArrowFunction or Kind.FunctionExpression when DestinationResult(value) is { } result &&
                GetSingleCallOrConstructSignature(GetTypeAtLocation(value)) is { } function:
                var built = CloneSignature(function);
                built.ResolvedReturnType = result;
                return GetOrCreateTypeFromSignature(built);
            default:
                return null;
        }
    }

    // What a function that writes no result type returns, where a call it returns is made at its destination.
    internal Type? DestinationResult(Node function)
    {
        if (function.Kind is not (Kind.ArrowFunction or Kind.FunctionExpression or Kind.MethodDeclaration) || function.Type() is not null ||
            function.Kind == Kind.MethodDeclaration && function.Parent?.Kind != Kind.ObjectLiteralExpression ||
            (GetFunctionFlags(function) & FunctionFlags.Generator) != 0 || function.Body() is not { } body)
            return null;
        if (PromisedByPlace(function) is { } promised)
            return promised;
        if (IsRunForItsEffect(function))
            return (GetFunctionFlags(function) & FunctionFlags.Async) == 0 ? VoidType : CreatePromiseType(VoidType);
        var returned = body.Kind == Kind.Block ? ReturnedExpressions(body) : [body];
        if (returned.Count == 0 || JoinedAtDestination(returned, null) is not { } result)
            return null;
        return (GetFunctionFlags(function) & FunctionFlags.Async) == 0 ? result : CreatePromiseType(GetPromisedTypeOfPromise(result) ?? result);
    }

    // `async p => ({ status: 200 })` where a `Reply | Promise<Reply>` is wanted: its promise is a Promise<Reply>, as if the
    // function said so. Null where the place asks for no promise alone among other types, or for the one the function gives.
    private Type? PromisedByPlace(Node function)
    {
        if (function.Kind is not (Kind.ArrowFunction or Kind.FunctionExpression) || (GetFunctionFlags(function) & FunctionFlags.Async) == 0 ||
            StorageContextOf(function) is not { } place || GetSingleCallSignature(GetNonNullableType(place)) is not { } expected ||
            GetReturnTypeOfSignature(expected) is not { } wanted || (wanted.Flags & TypeFlags.Union) == 0 ||
            wanted.Types().Where(member => GetPromisedTypeOfPromise(member) is not null).ToArray() is not [var promise] || !IsReferenceToType(promise, getGlobalPromiseType()) || GetPromisedTypeOfPromise(promise) is not { } result ||
            (result.Flags & (TypeFlags.Any | TypeFlags.Void)) != 0 || GetPromisedTypeOfPromise(GetReturnTypeOfSignature(GetSignatureFromDeclaration(function))) is not { } given)
            return null;
        return given == result || (given.Flags & TypeFlags.Void) != 0 || !IsTypeAssignableTo(given, result) ? null : promise;
    }

    // spec: TS-VALUE-011(23)
    // `x => ok && log(x)` where a function without a result is expected: nobody reads the `false`, so the body is run as a statement is.
    private bool IsRunForItsEffect(Node function) => function.Kind == Kind.ArrowFunction && function.Body() is { Kind: not Kind.Block } body && HasVoidArm(body) &&
        GetContextualReturnType(function, ContextFlags.None) is { } expected &&
        ((GetFunctionFlags(function) & FunctionFlags.Async) == 0 || (expected.Flags & TypeFlags.Void) != 0 ? expected : GetPromisedTypeOfPromise(expected)) is { Flags: var flags } && (flags & TypeFlags.Void) != 0;

    private bool HasVoidArm(Node expression)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        expression = SkipParentheses(expression);
        return expression.Kind == Kind.ConditionalExpression ? IsVoid(expression.WhenTrueSlot!) || IsVoid(expression.WhenFalseSlot!) :
            (LogicalJoins.Is(expression) || IsNullishCoalesce(expression)) && IsVoid(expression.RightSlot!);

        bool IsVoid(Node arm) => (GetTypeAtLocation(arm).Flags & TypeFlags.Void) != 0 || HasVoidArm(arm);
    }

    // The arms' types together. An arm that builds its value enters the type another arm is made at.
    private Type? JoinedAtDestination(List<Node> arms, Node? absent)
    {
        var made = arms.Select(DestinationType).ToArray();
        if (made.OfType<Type>().ToArray() is not { Length: > 0 } built)
            return null;
        var together = GetUnionType(built);
        var types = new List<Type>(built);
        for (var i = 0; i < arms.Count; i++)
        {
            if (made[i] is not null)
                continue;
            var type = GetTypeAtLocation(arms[i]);
            if (arms[i] == absent)
                type = GetNonNullableType(type);
            if (!IsTypeProfileAssignableTo(ProfileArrayAllocations(arms[i], type), together))
                types.Add(GetWidenedType(type));
        }
        return GetUnionType(types);
    }

    // The place of a value inside an argument of such a call, which TypeScript types for the instance it chose.
    private Type? PlaceInDestinationCall(Node expression)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (expression.Parent is not { } parent)
            return null;
        if ((parent.IsCall || parent.Kind == Kind.NewExpression) && FixedArgumentPosition(parent, expression) is { } position)
            return DestinationSignature(parent) is { } signature ? GetTypeAtPosition(signature, position) : null;
        if (PassesContext(parent, expression))
            return PlaceInDestinationCall(parent);
        switch (parent.Kind)
        {
            case Kind.PropertyAssignment when parent.Initializer() == expression && parent.Parent is { } literal && GetSymbolOfDeclaration(parent) is { } symbol && HasBindableName(parent):
                return PlaceInDestinationCall(literal) is { } holder ? GetTypeOfPropertyOfContextualTypeEx(holder, symbol.Name, ValueSymbolLinksOf(symbol).NameType) : null;
            case Kind.ArrayLiteralExpression when expression.Kind != Kind.SpreadElement && parent.ElementsList is { } elements:
                return PlaceInDestinationCall(parent) is { } array ? GetContextualTypeForElementExpression(array, elements.IndexOf(expression), elements.Count, -1, -1) : null;
            case Kind.ArrowFunction when parent.Body() == expression:
                return ResultPlace(parent);
            case Kind.ReturnStatement when FindAncestor(parent.Parent, IsFunctionLike) is { Kind: Kind.ArrowFunction or Kind.FunctionExpression } function:
                return ResultPlace(function);
            default:
                return null;
        }

        Type? ResultPlace(Node function) =>
            function.Type() is null && (GetFunctionFlags(function) & (FunctionFlags.Async | FunctionFlags.Generator)) == 0 &&
            PlaceInDestinationCall(function) is { } place && GetSingleCallSignature(GetNonNullableType(place)) is { } expected ? GetReturnTypeOfSignature(expected) : null;
    }
}
