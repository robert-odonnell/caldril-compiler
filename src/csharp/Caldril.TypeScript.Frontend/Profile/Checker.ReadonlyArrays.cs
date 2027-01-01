using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    // spec: 03-profile.html §§3,6. Prove each use of the binding before
    // allowing a narrower element slot. An unrecognised use keeps invariance.
    private readonly Dictionary<Node, string?> arrayEscapes = new(ReferenceEqualityComparer.Instance);

    internal bool ReadOnlyArrayParameter(Symbol binder, out string? escape)
    {
        escape = null;
        if (binder.Declarations is not [{ Parent: { Kind: Kind.FunctionDeclaration or Kind.MethodDeclaration } function,
                ConstraintSlot: not null }] || function.Body() is null || function.Symbol()?.Declarations is not [_] ||
            !IsArrayType(GetBaseConstraintOrType(GetDeclaredTypeOfSymbol(binder))))
            return false;
        var parameters = function.Parameters().Where(p => p.Type() is { } t && GetTypeFromTypeNode(t).Symbol == binder).ToList();
        if (parameters.Count == 0)
            return false;
        foreach (var parameter in parameters)
        {
            // spec: TS-PATTERN-019(33)
            // Each call makes the array of a rest parameter, with the element type that its own arguments have.
            escape = ArrayEscape(parameter, isRest: parameter.DotDotDotTokenSlot is not null && parameters.Count == 1);
            if (escape is not null)
                return false;
        }
        return true;
    }

    // Only a direct declaration supplies a proof for an ordinary parameter.
    // A variable can be rebound to another function with the same signature.
    private bool DirectArrayHelper(Node callee, Node declaration)
    {
        var symbol = ProfileCallSymbol(callee);
        if (symbol is null)
            return false;
        return ((symbol.Flags & SymbolFlags.Alias) == 0 ? symbol : ResolveAlias(symbol)) == declaration.Symbol();
    }

    private string? ArrayEscape(Node parameter, bool isRest = false)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (arrayEscapes.TryGetValue(parameter, out var known))
            return known;
        if (parameter is not { NameSlot: { Kind: Kind.Identifier } name, Parent: { } function } ||
            parameter.Symbol() is not { } binding || function.Body() is null ||
            parameter.DotDotDotTokenSlot is not null && !isRest || parameter.Initializer() is not null || parameter.QuestionTokenSlot is not null)
            return "an unrecognised parameter binding";
        // A cycle is not by itself evidence of read-only use.
        arrayEscapes.Add(parameter, $"recursive forwarding of '{name.Text}'");
        return arrayEscapes[parameter] = Visit(function, false);

        string? Visit(Node node, bool captured)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (node.Kind == Kind.Identifier && node.Text == name.Text && node != name &&
                (node.Parent?.Kind == Kind.ShorthandPropertyAssignment || GetSymbolAtLocation(node, true) == binding))
            {
                if (captured) return $"closure capture of '{name.Text}'";
                return ArrayUse(ProfileOutsideParentheses(node), name.Text);
            }
            captured |= node != function && (IsFunctionLike(node) || node.Kind is Kind.ClassExpression or Kind.ClassDeclaration);
            foreach (var child in node.Children)
                if (Visit(child, captured) is { } escape)
                    return escape;
            return null;
        }
    }

    // The parameter position an argument fills. Null when a spread leaves it open. A tag's
    // substitutions follow its strings array.
    private static int? FixedArgumentPosition(Node call, Node argument)
    {
        var tagged = call.Kind == Kind.TaggedTemplateExpression;
        var args = tagged ? [.. call.TagSubstitutions()] : call.ArgumentsList ?? [];
        return args.Any(static a => a.Kind == Kind.SpreadElement) || args.IndexOf(argument) is not (>= 0 and var index)
            ? null : tagged ? index + 1 : index;
    }

    private string? ArrayUse(Node reference, string name)
    {
        var use = reference.ArgumentOwner!;
        if (IsAssignmentTarget(reference))
            return $"assignment to '{name}'";
        if (use.Kind == Kind.ForOfStatement && use.Expression() == reference ||
            use.Kind == Kind.SpreadElement && use.Parent?.Kind is Kind.ArrayLiteralExpression or Kind.CallExpression)
            return null;
        if (use.Kind == Kind.ElementAccessExpression && use.Expression() == reference)
        {
            if (IsAssignmentTarget(use) || use.Parent?.Kind == Kind.DeleteExpression)
                return $"element write to '{name}[i]'";
            return IsTypeAssignableToKind(GetTypeAtLocation(use.ArgumentExpression()!), TypeFlags.NumberLike)
                ? null : $"unrecognised index on '{name}'";
        }
        if (use.Kind == Kind.PropertyAccessExpression && use.Expression() == reference)
        {
            var member = use.Name()!.Text;
            if (member == "length")
                return IsAssignmentTarget(use) ? $"write to '{name}.length'" : null;
            if (use.Parent is not { IsCall: true } call || call.Expression() != use ||
                ProfileArrayMethod(call) != member)
                return $"unrecognised use of '{name}.{member}'";
            switch (member)
            {
                case "keys" or "values" or "entries":
                    var iterator = ProfileOutsideParentheses(call);
                    var consumer = iterator.Parent!;
                    if (consumer.Kind == Kind.ForOfStatement && consumer.Expression() == iterator ||
                        consumer.Kind == Kind.SpreadElement && consumer.Parent?.Kind is Kind.ArrayLiteralExpression or Kind.CallExpression ||
                        consumer.Kind == Kind.CallExpression && consumer.ArgumentsList is [var source, ..] && source == iterator &&
                        consumer.Expression()?.Name()?.Text == "from" && IsFreshArrayProducer(consumer) &&
                        ArrayCallReceiver(consumer) is { } receiver && IsProfileArrayGlobal(receiver, "Array"))
                        return null;
                    return $"an escaping iterator from '{name}.{member}()'";
                case "at" or "includes" or "indexOf" or "lastIndexOf" or "join" or "slice" or "concat" or
                    "flat" or "with" or "toReversed" or "toSpliced" or "toSorted":
                    return null;
                case "map" or "flatMap" or "filter" or "forEach" or "some" or "every" or "find" or "findLast" or
                    "findIndex" or "findLastIndex" or "reduce" or "reduceRight":
                    var index = member is "reduce" or "reduceRight" ? 3 : 2;
                    if (call.ArgumentsList is not [var first, ..] || first.Kind == Kind.SpreadElement)
                        return $"unknown callback to '{name}.{member}'";
                    var callback = SkipParentheses(first);
                    var target = callback.Kind is Kind.ArrowFunction or Kind.FunctionExpression ? callback :
                        GetSignaturesOfType(GetTypeAtLocation(callback), SignatureKind.Call) is [var signature] ? signature.Declaration : null;
                    if (target is null || target.Parameters().Any(p => p.DotDotDotTokenSlot is not null))
                        return $"unknown callback to '{name}.{member}'";
                    if (target.Parameters().Count <= index)
                        return null;
                    if (target != callback && (target.Kind != Kind.FunctionDeclaration || !DirectArrayHelper(callback, target)))
                        return $"unknown array parameter of callback to '{name}.{member}'";
                    return ArrayEscape(target.Parameters()[index]) is { } issue
                        ? $"callback to '{name}.{member}' ({issue})" : null;
                default:
                    return $"'{name}.{member}()'";
            }
        }
        // concat copies the elements of each array argument.
        if (use.IsCall && use.Expression() != reference && ProfileArrayMethod(use) == "concat")
            return null;
        if (use.IsCall && FixedArgumentPosition(use, reference) is { } position && GetResolvedSignatureAt(use).Declaration is { } helper &&
            helper.Kind == Kind.FunctionDeclaration && helper.Symbol()?.Declarations is [_] && DirectArrayHelper(use.Expression()!, helper) && helper.Parameters().Count > position &&
            helper.Parameters()[position] is { TypeSlot: { } annotation } parameter)
        {
            var type = GetTypeFromTypeNode(annotation);
            if (IsReadonlyArrayType(type))
                return null;
            if (IsArrayType(GetBaseConstraintOrType(type)))
                return ArrayEscape(parameter) is { } reason ? $"passing '{name}' to {helper.Name()?.Text} ({reason})" : null;
        }
        return use.Kind switch
        {
            Kind.ReturnStatement => $"returning '{name}'",
            Kind.CallExpression or Kind.TaggedTemplateExpression => $"passing '{name}' to a parameter without a read-only proof",
            _ => $"an alias or unsupported use of '{name}'"
        };
    }
}
