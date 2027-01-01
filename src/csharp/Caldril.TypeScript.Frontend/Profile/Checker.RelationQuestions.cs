// What the profile stage's relation detector asks of the checker
// (Profiling/Detectors/ProfileRelationDetector.cs, through its facade). ArgumentSites and ConstraintSites
// follow upstream's getSignatureApplicabilityError and checkTypeArguments (microsoft/TypeScript
// revision 502a981, tsc/internal/checker/checker.go). Copyright (c) Microsoft Corporation for
// those. Licensed under the Apache License, Version 2.0. Modified: translated to C#; they list
// what is related, for the signature the checker chose, instead of relating it.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    internal IReadOnlyList<AssignmentSite> AssignmentSites => assignmentSites ?? [];

    private bool IsUnresolved(Signature signature) => signature == unknownSignature || signature == anySignature || signature == resolvingSignature;

    // The `this` argument, each argument against its parameter, and what a rest parameter that is
    // not an array collects: a new tuple, so it relates by the readonly forms.
    internal IEnumerable<AssignmentSite> ArgumentSites(Node call) => ArgumentSites(call, GetResolvedSignatureAt(call));

    private IEnumerable<AssignmentSite> ArgumentSites(Node call, Signature signature)
    {
        if (IsUnresolved(signature))
            yield break;
        if (GetThisTypeOfSignature(signature) is { } wanted && wanted != VoidType &&
            call.Kind != Kind.NewExpression && !(call.Kind == Kind.CallExpression && IsSuperProperty(call.Expression()!)))
        {
            var receiver = GetThisArgumentOfCall(call);
            yield return new(GetThisArgumentType(receiver), wanted, receiver ?? call, null, Diagnostic.The_this_context_of_type_0_is_not_assignable_to_method_s_this_of_type_1);
        }
        var head = Diagnostic.Argument_of_type_0_is_not_assignable_to_parameter_of_type_1;
        var arguments = GetEffectiveCallArguments(call);
        var rest = GetNonArrayRestType(signature);
        var single = rest is null ? arguments.Count : Math.Min(GetParameterCount(signature) - 1, arguments.Count);
        for (var i = 0; i < single; i++)
        {
            var argument = arguments[i];
            if (argument.Kind == Kind.OmittedExpression)
                continue;
            var place = GetEffectiveCheckNode(argument);
            yield return new(GetTypeOfExpressionAt(argument), GetTypeAtPosition(signature, i), place, place, head);
        }
        if (rest is null)
            yield break;
        var collected = GetSpreadArgumentType(arguments, single, arguments.Count, rest, null, CheckMode.Normal);
        var at = arguments.Count == single ? call : GetEffectiveCheckNode(arguments[single]);
        var tuples = IsTupleType(collected) && IsTupleType(rest);
        yield return new(tuples ? ReadonlyTupleOf(collected) : collected, tuples ? ReadonlyTupleOf(rest) : rest, at, null, head);
    }

    // Each type argument of the call, written or inferred, against its constraint.
    internal IEnumerable<(Symbol? Parameter, AssignmentSite Site)> ConstraintSites(Node call)
    {
        var signature = GetResolvedSignatureAt(call);
        if (IsUnresolved(signature) || signature is not { Target.TypeParameters: { } parameters, Mapper: { } mapper })
            yield break;
        var written = call.TypeArguments();
        for (var i = 0; i < parameters.Count; i++)
        {
            if (GetConstraintOfTypeParameter(parameters[i]) is not { } constraint)
                continue;
            var argument = InstantiateType(parameters[i], mapper)!;
            yield return (parameters[i].Symbol, new(argument, GetTypeWithThisArgument(InstantiateType(constraint, mapper)!, argument, false),
                i < written.Count ? written[i] : call.Expression() ?? call, null, Diagnostic.Type_0_does_not_satisfy_the_constraint_1));
        }
    }

    internal Type? AwaitedTypeOf(Type type) => GetAwaitedTypeNoAlias(type);
}
