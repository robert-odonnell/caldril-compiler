// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/services.go:
// GetSignatureFromDeclaration, GetContextualType (without ContextFlags.IgnoreNodeInferences,
// which only the language service passes), GetRootSymbols, getImmediateRootSymbols,
// tryGetTarget, GetExportSymbolOfSymbol, IsUnknownSymbol, and exports.go's GetBaseTypes,
// GetPropertiesOfType and GetIndexInfosOfType.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C# for type analysis and declaration publication. Where
// the port already has an internal member of upstream's exported name and signature, the
// public accessor carries the suffix "Of", as GetSymbolAtLocationOf and IsErrorTypeOf do.
// Deferred: tryGetTarget's export type links, which come with module resolution.

using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    // GetSignatureFromDeclaration
    // What the body alone shows of a parameter, whatever the function says itself.
    internal TypePredicate? PredicateOfBody(Node function) => GetTypePredicateFromBody(function);

    // spec: CMP-HIL-004(4). An annotation alone supplies neither proof.
    internal bool ShowsPredicate(Node declared) => declared.BodySlot is not null &&
        GetTypePredicateOfSignature(GetSignatureFromDeclaration(declared)) is { Type: { } said } predicate &&
        (declared.TypeSlot is null || PredicateOfBody(declared) is { Type: { } found } own &&
            own.ParameterIndex == predicate.ParameterIndex && IsTypeAssignableTo(found, said));

    // spec: CMP-HIL-004(4), CMP-HIL-006(12). Infer a single substitution
    // from all promised inputs. A null inference signature joins the
    // candidates for each type parameter. Never infer from the promised
    // result, since that is what we need to prove.
    internal Signature ImplementationFor(Signature implementation, Signature overload, bool proveResult)
    {
        if (implementation.TypeParameters is not { Count: > 0 } parameters) return implementation;
        var inference = NewInferenceContext(parameters, null, InferenceFlags.None, null);
        ApplyToParameterTypes(overload, implementation, (source, target) =>
            InferTypes(inference.Inferences, source, target, InferencePriority.None, false));
        // An omitted optional input supplies no evidence. Do not use
        // defaulted type arguments to prove the result: unknown, for
        // instance, can disappear from an intersection.
        if (proveResult && !inference.Inferences.All(HasInferenceCandidates)) return implementation;
        return GetSignatureInstantiation(implementation, GetInferredTypes(inference), false, null);
    }

    internal bool GivesAsMuch(Node overload)
    {
        if (overload.Symbol()?.Declarations?.FirstOrDefault(one => one.Kind == overload.Kind && one.BodySlot != null) is not { } body)
            return false;
        var implementation = GetSignatureFromDeclaration(body);
        var signature = GetSignatureFromDeclaration(overload);
        var given = GetReturnTypeOfSignature(implementation);
        var said = GetReturnTypeOfSignature(signature);
        // spec: CMP-HIL-004(4). A concrete overload can establish the
        // result of a generic body just as a generic overload can.
        var aligned = ImplementationFor(implementation, signature, proveResult: true);
        if (aligned != implementation && IsSignatureAssignableTo(aligned, signature, ignoreReturnTypes: true))
            given = GetReturnTypeOfSignature(aligned);
        return (said.Flags & (TypeFlags.AnyOrUnknown | TypeFlags.Void)) != 0 ||
            (given.Flags & TypeFlags.Any) == 0 && IsTypeAssignableTo(given, said) ||
            (implementation.TypeParameters is not { Count: > 0 } || aligned != implementation) &&
                BranchProvesResult(body, overload, said);
    }

    // spec: CMP-HIL-004(4). Follow a conditional result only when the
    // overload's inputs eliminate one arm. Use the checker's equality
    // and typeof rules, with undefined for an omitted input.
    private bool BranchProvesResult(Node body, Node overload, Type promised)
    {
        if (body.BodySlot?.Statements() is not [{ Kind: Kind.ReturnStatement,
                ExpressionSlot: { Kind: Kind.ConditionalExpression } value }]) return false;
        var implementation = GetSignatureFromDeclaration(body);
        var signature = GetSignatureFromDeclaration(overload);
        while (value.Kind == Kind.ConditionalExpression)
        {
            if (value.ConditionSlot is not { Kind: Kind.BinaryExpression,
                    OperatorTokenSlot.Kind: Kind.EqualsEqualsEqualsToken or Kind.ExclamationEqualsEqualsToken,
                    LeftSlot: { } left, RightSlot: { } right } test) return false;
            var byKind = left.Kind == Kind.TypeOfExpression;
            var tested = byKind ? left.ExpressionSlot! : left;
            if (tested.Kind != Kind.Identifier || GetSymbolAtLocationOf(tested) is not { } parameter ||
                parameter.ValueDeclaration is not { Kind: Kind.Parameter, InitializerSlot: null, DotDotDotTokenSlot: null } ||
                IsSymbolAssigned(parameter)) return false;
            var index = implementation.Parameters.IndexOf(parameter);
            if (index < 0 || SignatureHasRestParameter(signature) && index >= signature.Parameters.Count - 1) return false;
            if (byKind ? right.Kind != Kind.StringLiteral :
                right.Kind is not (Kind.StringLiteral or Kind.NumericLiteral or Kind.TrueKeyword or Kind.FalseKeyword or Kind.NullKeyword) &&
                !(right.Kind == Kind.Identifier && GetResolvedSymbol(right) == undefinedSymbol)) return false;

            var input = TryGetTypeAtPosition(signature, index) ?? UndefinedType;
            var op = test.OperatorTokenSlot!.Kind;
            Type Narrow(bool yes) => byKind
                ? NarrowTypeByLiteralExpression(input, right, yes == (op == Kind.EqualsEqualsEqualsToken))
                : NarrowTypeByEquality(input, op, right, yes);
            var yes = (Narrow(true).Flags & TypeFlags.Never) == 0;
            var no = (Narrow(false).Flags & TypeFlags.Never) == 0;
            if (yes == no) return false;
            value = yes ? value.WhenTrueSlot! : value.WhenFalseSlot!;
        }
        var arm = GetTypeAtLocation(value);
        return (arm.Flags & TypeFlags.Any) == 0 && IsTypeAssignableTo(arm, promised);
    }

    public Signature GetSignatureFromDeclarationOf(Node declaration) => GetSignatureFromDeclaration(declaration);

    // GetContextualType(node, ContextFlagsNone)
    public Type? GetContextualTypeOf(Node expression) => GetContextualType(expression, ContextFlags.None);

    // GetBaseTypes
    public IReadOnlyList<Type> GetBaseTypesOf(Type t) => GetBaseTypes(t);

    // GetPropertiesOfType
    public IReadOnlyList<Symbol> GetPropertiesOf(Type t) => GetPropertiesOfType(t);

    // GetIndexInfosOfType
    public IReadOnlyList<IndexInfo> GetIndexInfosOf(Type t) => GetIndexInfosOfType(t);

    internal Symbol GlobalThisSymbol => globalThisSymbol;

    // IsUnknownSymbol: the symbol the checker resolves a name it cannot find to.
    public bool IsUnknownSymbol(Symbol symbol) => symbol == unknownSymbol;

    // GetExportSymbolOfSymbol: the exported symbol a module's local declaration stands for.
    public Symbol GetExportSymbolOfSymbol(Symbol symbol) => GetMergedSymbol(symbol.ExportSymbol ?? symbol)!;

    // GetRootSymbols: the declared symbols a checker-made symbol stands for, such as the
    // member a derived class's instantiated base type exposes, or the properties a union's
    // synthetic property combines; the symbol itself when it stands for no other.
    public IReadOnlyList<Symbol> GetRootSymbols(Symbol symbol)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var roots = GetImmediateRootSymbols(symbol);
        if (roots is null || roots.Count == 0)
            return [symbol];
        var result = new List<Symbol>();
        foreach (var root in roots)
            result.AddRange(GetRootSymbols(root));
        return result;
    }

    // Each root once, in the order they are come to. Unions and intersections of the same types lead to the same symbols by
    // many ways, and following each of them grows with their product.
    public IReadOnlyList<Symbol> GetDistinctRootSymbols(Symbol symbol)
    {
        var result = new List<Symbol>();
        var seen = new HashSet<Symbol>();
        var left = new Stack<Symbol>([symbol]);
        while (left.TryPop(out var next))
        {
            if (!seen.Add(next)) continue;
            if (GetImmediateRootSymbols(next) is { Count: > 0 } roots)
                for (var i = roots.Count - 1; i >= 0; i--) left.Push(roots[i]);
            else result.Add(next);
        }
        return result;
    }

    private List<Symbol>? GetImmediateRootSymbols(Symbol symbol)
    {
        if ((GetCheckFlags(symbol) & CheckFlags.Synthetic) != 0)
        {
            return [.. ValueSymbolLinksOf(symbol).ContainingType!.Types()
                .Select(t => GetPropertyOfType(t, symbol.Name))
                .Where(static property => property is not null)
                .Select(static property => property!)];
        }
        if ((symbol.Flags & SymbolFlags.Transient) != 0)
        {
            if (spreadLinks.TryGetValue(symbol, out var spread) && spread.LeftSpread is { } leftSpread)
                return [leftSpread, spread.RightSpread!];
            if (mappedSymbolLinks.TryGetValue(symbol, out var mapped) && mapped.SyntheticOrigin is { } syntheticOrigin)
                return [syntheticOrigin];
            if (TryGetTarget(symbol) is { } target)
                return [target];
        }
        return null;
    }

    private Symbol? TryGetTarget(Symbol symbol)
    {
        Symbol? target = null;
        var next = symbol;
        while (true)
        {
            next = ValueSymbolLinksOfOrNull(next)?.Target;
            if (next is null)
                break;
            target = next;
        }
        return target;
    }
}
