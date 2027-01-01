// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// getInstantiationExpressionType.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Type argument lists are stored as child nodes,
// and the checker only handles TypeScript source.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private readonly Dictionary<(Node, int), Type> instantiationExpressionTypes = [];

    private Type GetInstantiationExpressionType(Type exprType, Node node)
    {
        if (exprType == silentNeverType || IsErrorType(exprType) || node.TypeArgumentsList is not { } arguments)
            return exprType;
        var key = (node, exprType.Id);
        if (instantiationExpressionTypes.TryGetValue(key, out var cached))
            return cached;

        var hasSomeApplicableSignature = false;
        Type? nonApplicableType = null;
        var result = InstantiateConstituent(exprType);
        instantiationExpressionTypes[key] = result;
        if ((hasSomeApplicableSignature ? nonApplicableType : exprType) is { } errorType)
        {
            var file = GetSourceFileOfNode(node);
            var start = arguments.Count != 0 ? ErrorRanges.SkipTrivia(file.SourceText, arguments[0].Pos)
                : arguments is TypeArgumentList list ? list.Start + 1 : node.End;
            AddDiagnostic(CheckerDiagnostic.Create(file, start, arguments.Count != 0 ? arguments[^1].End : start,
                Diagnostic.Type_0_has_no_signatures_for_which_the_type_argument_list_is_applicable, TypeToString(errorType)));
        }
        return result;

        // Check each union constituent separately. In an intersection any
        // part can provide the matching signature, and other members survive.
        Type InstantiateConstituent(Type constituent)
        {
            var hasSignatures = false;
            var applicable = false;
            var instantiated = InstantiatePart(constituent);
            hasSomeApplicableSignature |= applicable;
            if (hasSignatures && !applicable)
                nonApplicableType ??= constituent;
            return instantiated;

            Type InstantiatePart(Type part)
            {
                RuntimeHelpers.EnsureSufficientExecutionStack();
                if ((part.Flags & TypeFlags.Object) != 0)
                {
                    var resolved = ResolveStructuredTypeMembers(part);
                    if (resolved.Signatures is not { Count: > 0 })
                        return part;
                    hasSignatures = true;
                    var calls = resolved.CallSignatures();
                    var constructs = resolved.ConstructSignatures();
                    var newCalls = InstantiateSignatures(calls);
                    var newConstructs = InstantiateSignatures(constructs);
                    applicable |= newCalls.Count != 0 || newConstructs.Count != 0;
                    if (newCalls.SequenceEqual(calls) && newConstructs.SequenceEqual(constructs))
                        return part;
                    var symbol = NewSymbol(SymbolFlags.None, InternalSymbolName.InstantiationExpression);
                    symbol.Declarations = part.Symbol?.Declarations;
                    var specialized = NewObjectType(ObjectFlags.Anonymous | ObjectFlags.InstantiationExpressionType, symbol);
                    SetStructuredTypeMembers(specialized, resolved.Members, newCalls, newConstructs, resolved.IndexInfos);
                    specialized.AsInstantiationExpressionType().Node = node;
                    return specialized;
                }
                if ((part.Flags & TypeFlags.InstantiableNonPrimitive) != 0 && GetBaseConstraintOfType(part) is { } constraint)
                {
                    var specialized = InstantiatePart(constraint);
                    if (specialized != constraint)
                        return specialized;
                }
                if ((part.Flags & TypeFlags.Union) != 0)
                    return MapType(part, InstantiateConstituent)!;
                if ((part.Flags & TypeFlags.Intersection) != 0)
                    return GetIntersectionType(SameMap(part.Types(), InstantiatePart));
                return part;
            }
        }

        List<Signature> InstantiateSignatures(IReadOnlyList<Signature> signatures)
        {
            var applicable = new List<Signature>();
            foreach (var signature in signatures)
            {
                ThrowIfCancellationRequested();
                if (signature.TypeParameters is not { Count: > 0 } || !HasCorrectTypeArgumentArity(signature, arguments))
                    continue;
                var types = CheckTypeArguments(signature, arguments, reportErrors: true, headMessage: null);
                applicable.Add(types is null ? signature : GetSignatureInstantiation(signature, types, false, null));
            }
            return applicable;
        }
    }
}
