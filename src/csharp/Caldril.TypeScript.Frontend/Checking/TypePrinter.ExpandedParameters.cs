// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/nodebuilderimpl.go:
// getExpandedParameters (with its getUniqAssociatedNamesFromTupleType and
// expandSignatureParametersWithTupleMembers closures).
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The node builder prints a signature whose rest parameter has a tuple
// type with the tuple's elements as parameters (enterSignatureScope); TypePrinter.cs's
// SignatureToText reads the first expansion, as upstream's skipUnionExpanding callers do.

using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    internal List<List<Symbol>> GetExpandedParameters(Signature sig, bool skipUnionExpanding)
    {
        if (SignatureHasRestParameter(sig))
        {
            var restIndex = sig.Parameters.Count - 1;
            var restSymbol = sig.Parameters[restIndex];
            var restType = GetTypeOfSymbol(restSymbol);
            List<string> GetUniqAssociatedNamesFromTupleType(Type t, Symbol rest)
            {
                var names = t.TargetTupleType().ElementInfos.Select((info, i) => GetTupleElementLabel(info, rest, i)).ToList();
                if (names.Count > 0)
                {
                    var duplicates = new List<int>();
                    var uniqueNames = new HashSet<string>(StringComparer.Ordinal);
                    for (var i = 0; i < names.Count; i++)
                    {
                        if (!uniqueNames.Add(names[i]))
                            duplicates.Add(i);
                    }
                    var counters = new Dictionary<string, int>(StringComparer.Ordinal);
                    foreach (var i in duplicates)
                    {
                        var counter = counters.TryGetValue(names[i], out var c) ? c : 1;
                        string name;
                        while (true)
                        {
                            name = names[i] + "_" + counter.ToString(System.Globalization.CultureInfo.InvariantCulture);
                            if (uniqueNames.Contains(name))
                            {
                                counter++;
                                continue;
                            }
                            uniqueNames.Add(name);
                            break;
                        }
                        names[i] = name;
                        counters[names[i]] = counter + 1;
                    }
                }
                return names;
            }
            List<Symbol> ExpandSignatureParametersWithTupleMembers(Type t, int index, Symbol rest)
            {
                var elementTypes = GetTypeArguments(t);
                var associatedNames = GetUniqAssociatedNamesFromTupleType(t, rest);
                var restParams = elementTypes.Select((elementType, i) =>
                {
                    // Lookup the label from the individual tuple passed in before falling back to the signature `rest` parameter name
                    var name = associatedNames[i];
                    var flags = t.TargetTupleType().ElementInfos[i].Flags;
                    var checkFlags = (flags & ElementFlags.Variable) != 0 ? CheckFlags.RestParameter :
                        (flags & ElementFlags.Optional) != 0 ? CheckFlags.OptionalParameter : CheckFlags.None;
                    var symbol = NewSymbolEx(SymbolFlags.FunctionScopedVariable, name, checkFlags);
                    ValueSymbolLinksOf(symbol).ResolvedType = (flags & ElementFlags.Rest) != 0 ? CreateArrayType(elementType) : elementType;
                    return symbol;
                });
                return [.. sig.Parameters.Take(index), .. restParams];
            }
            if (IsTupleType(restType))
                return [ExpandSignatureParametersWithTupleMembers(restType, restIndex, restSymbol)];
            if (!skipUnionExpanding && (restType.Flags & TypeFlags.Union) != 0 && restType.Types().All(IsTupleType))
                return [.. restType.Types().Select(t => ExpandSignatureParametersWithTupleMembers(t, restIndex, restSymbol))];
        }
        return [[.. sig.Parameters]];
    }
}
