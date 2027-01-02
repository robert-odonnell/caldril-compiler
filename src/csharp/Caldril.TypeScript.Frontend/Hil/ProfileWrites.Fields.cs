using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class ProfileWrites
{
    // spec: CMP-HIL-004(5), CMP-HIL-006(12,15). Follow a named store
    // back through parameters, including a projection such as row.inner.
    // When the receiver is T the existing instantiation check can ask
    // about the caller's actual slot instead of the bound of T.
    private sealed record FieldPath(string Name, FieldPath? Next = null)
    {
        internal int Depth { get; } = (Next?.Depth ?? 0) + 1;
    }

    private readonly record struct FieldStore(Node Parameter, FieldPath Path, Type Value, Node? Input, bool SameField);
    private readonly Queue<FieldStore> fieldStores = [];
    private readonly List<(Node Body, Node Call)> fieldCalls = [];

    private void RecordField(Node owner, FieldPath field, Type value, Node? input, bool sameField = false)
    {
        // Carry a self-copy through a wrapper without widening the read
        // to the type of the helper's parameter. Readonly still applies.
        if (field.Next == null && input != null && HilBuilder.WithoutClaims(owner) is { Kind: Kind.Identifier } left &&
            SkipParentheses(input) is { Kind: Kind.PropertyAccessExpression, ExpressionSlot: { Kind: Kind.Identifier } right } read &&
            Key(read) == field.Name && checker.GetResolvedSymbol(left) == checker.GetResolvedSymbol(right)) sameField = true;
        // Recursive wrappers can project another level on every turn.
        while (field.Depth <= 32)
        {
            owner = HilBuilder.WithoutClaims(owner);
            if (owner.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression && Key(owner) is { } key)
            {
                field = new(key, field);
                owner = owner.ExpressionSlot!;
                continue;
            }
            if (owner.Kind != Kind.Identifier || Origin(owner) is not { } original) return;
            if (original is { Kind: Kind.Parameter, NameSlot.Kind: Kind.Identifier, DotDotDotTokenSlot: null })
                fieldStores.Enqueue(new(original, field, value, input, sameField));
            if (original is not { Kind: Kind.VariableDeclaration, InitializerSlot: { } initial } ||
                initial.Pos >= owner.Pos || HilBuilder.WithoutClaims(initial).Kind is not
                    (Kind.PropertyAccessExpression or Kind.ElementAccessExpression)) return;
            owner = initial;
        }
    }

    private void CheckFieldAliases()
    {
        if (fieldStores.Count == 0) return;
        var calls = fieldCalls.ToLookup(c => c.Body, c => c.Call);
        HashSet<FieldStore> seen = [];
        while (fieldStores.TryDequeue(out var store))
        {
            if (!seen.Add(store)) continue;
            var (parameter, path, value, input, sameField) = store;
            var body = parameter.Parent!;
            if (checker.CouldContainTypeVariables(At(parameter)) && Receiver(At(parameter), path) is { } receiver)
            {
                var (destination, name) = receiver;
                var projected = sameField ? destination : input != null && SkipParentheses(input) is
                    { Kind: Kind.PropertyAccessExpression or Kind.ElementAccessExpression } read && Key(read) == name &&
                    At(read.ExpressionSlot!) is TypeParameter projectedFrom ? projectedFrom : null;
                genericWrites.Add(new(body, destination, checker.GetStringLiteralType(name), value, null, input, projected));
                continue;
            }
            if (!calls.Contains(body) || body.ParametersList is not { } parameters) continue;
            var position = parameters.IndexOf(parameter);
            if (position < 0) continue;
            var from = input != null && HilBuilder.WithoutClaims(input) is { Kind: Kind.Identifier } id &&
                Origin(id) is { Kind: Kind.Parameter, DotDotDotTokenSlot: null, InitializerSlot: null } source &&
                source.Parent == body && source.Symbol() is { } symbol && !checker.IsSymbolAssigned(symbol)
                ? parameters.IndexOf(source) : -1;
            foreach (var call in calls[body])
            {
                if (call.ArgumentsList is not { } args || position >= args.Count || args.Any(a => a.Kind == Kind.SpreadElement)) continue;
                var given = from >= 0 && from < args.Count ? args[from] : null;
                RecordField(args[position], path, given == null ? value : At(given), given ?? input, sameField);
            }
        }

        (Type Destination, string Name)? Receiver(Type type, FieldPath path)
        {
            while (path.Next is { } rest)
            {
                if (checker.GetTypeOfPropertyOfType(checker.GetNonNullableType(type), path.Name) is not { } member) return null;
                type = member;
                path = rest;
            }
            return type is TypeParameter { IsThisType: false } ? (type, path.Name) : null;
        }
    }
}
