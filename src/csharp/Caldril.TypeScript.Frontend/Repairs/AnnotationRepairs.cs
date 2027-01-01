using Caldril.TypeScript.Frontend.Findings;
using System.Collections.Immutable;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using CheckerType = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend;

// A mutable container keeps the types it was made with (03-profile.md section 3), so a `number[]`
// cannot be seen as a `(number | string)[]`. The repair declares the container with the type of the
// place it goes to: where it is a variable, a parameter, a member, or what a function returns. What
// that declaration takes its value from is declared the same way, back to where the container is made.
//
// Only types are written, so the program does what it did. Whether every other use of the container
// allows the new type is not asked here: the edited program is compiled (RepairSession).
internal sealed class AnnotationRepairs(Checker language, SourceSpans locations, Func<Node, CheckerType> typeAt,
    Func<Node, Symbol?> declaredAt, Func<SourceFile, bool> includes, Func<CheckerType, bool> readOnly)
{
    private readonly Checker checker = language;
    private readonly SourceSpans spans = locations;
    private readonly Func<Node, CheckerType> typeOf = typeAt;
    private readonly Func<Node, Symbol?> declared = declaredAt;
    private readonly Func<SourceFile, bool> contains = includes;

    // Value goes to a place that holds the target.
    public ImmutableArray<DiagnosticFix> Of(Node value, CheckerType target)
    {
        var search = new Search(this);
        search.Value(value, target);
        return search.Edits.Count == 0 || search.IsImpossible ? [] :
            [new($"{string.Join(" ", search.Said)} It is then made with the type of the place it goes to.", [.. search.Edits]) { Name = RepairNames.Annotate }];
    }

    // The type to declare the container with, so that the place takes it; null where the place says none.
    private CheckerType? Wanted(CheckerType held, CheckerType target)
    {
        var arms = checker.GetNonNullableType(target).Distributed().Where(arm => checker.IsTypeAssignableTo(held, arm)).ToArray();
        if (arms is not [var wanted] || (wanted.Flags & TypeFlags.Object) == 0)
            return null;
        // The container is written where it is made, whoever only reads it later.
        if (checker.IsArrayType(wanted) && checker.IsArrayOrTupleType(held) && !IsReadonly(held))
            wanted = checker.CreateArrayType(checker.GetTypeArguments(wanted)[0]);
        else if (wanted.Symbol?.Name is "ReadonlyMap" or "ReadonlySet" && held.Symbol?.Name is "Map" or "Set" && held.Target() is { } collection)
            wanted = checker.CreateTypeReference(collection, [.. checker.GetTypeArguments(wanted)]);
        return checker.IsTypeIdenticalTo(held, wanted) ? null : wanted;
    }

    private bool IsReadonly(CheckerType type) => readOnly(type);

    private sealed class Search(AnnotationRepairs repairs)
    {
        private readonly Checker checker = repairs.checker;
        private readonly SourceSpans spans = repairs.spans;
        private readonly Dictionary<Node, CheckerType> declared = new(ReferenceEqualityComparer.Instance);

        public List<DiagnosticEdit> Edits { get; } = [];
        public List<string> Said { get; } = [];

        // One declaration would need two types, or a type that cannot be written where it stands.
        public bool IsImpossible { get; private set; }

        public void Value(Node expression, CheckerType target)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            CompilationBudget.Checkpoint();
            var value = SkipWrappers(expression);
            if (value.Kind == Kind.ConditionalExpression)
            {
                Value(value.WhenTrueSlot!, target);
                Value(value.WhenFalseSlot!, target);
                return;
            }
            if (value is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.QuestionQuestionToken or Kind.BarBarToken })
            {
                Value(value.LeftSlot!, target);
                Value(value.RightSlot!, target);
                return;
            }
            var held = checker.GetNonNullableType(repairs.typeOf(value));
            if (repairs.Wanted(held, target) is not { } wanted)
                return;
            switch (value.Kind)
            {
                case Kind.Identifier or Kind.PropertyAccessExpression:
                    if (repairs.declared(value) is { ValueDeclaration: { } declaration } symbol && Holds(symbol, held))
                        Declare(symbol, declaration, wanted);
                    break;
                case Kind.ElementAccessExpression:
                    Element(value.Expression()!, held, wanted);
                    break;
                case Kind.AwaitExpression:
                    Value(value.Expression()!, checker.CreatePromiseType(wanted));
                    break;
                case Kind.CallExpression:
                    Result(value, held, wanted);
                    break;
                default:
                    Made(value, held, wanted);
                    break;
            }
        }

        // Where the container is made, or a part of it is taken from somewhere else.
        private void Made(Node value, CheckerType held, CheckerType wanted)
        {
            switch (value.Kind)
            {
                case Kind.ArrayLiteralExpression when checker.IsArrayType(wanted):
                    foreach (var element in value.ElementsList ?? [])
                        if (element.Kind is not (Kind.SpreadElement or Kind.OmittedExpression))
                            Value(element, checker.GetTypeArguments(wanted)[0]);
                    break;
                case Kind.ObjectLiteralExpression:
                    foreach (var property in value.PropertiesList ?? [])
                        if (property.Kind is Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment && property.Symbol() is { } symbol &&
                            checker.GetPropertyOfType(wanted, symbol.Name) is { } slot)
                            Value(property.Initializer() ?? property.Name()!, checker.GetTypeOfSymbol(slot));
                    break;
                // `new Map<string, number>()` and `[] as number[]` say the type where they make it.
                case Kind.NewExpression when value.TypeArguments() is { Count: > 0 } written && held.Target() == wanted.Target() &&
                    checker.GetTypeArguments(wanted) is { } arguments && arguments.Count == written.Count:
                    for (var i = 0; i < written.Count; i++)
                        if (!checker.IsTypeIdenticalTo(checker.GetTypeFromTypeNode(written[i]), arguments[i]))
                            Write(spans.Of(written[i]), "", "Write the type argument ", arguments[i], value);
                    break;
                // `new Map([["a", 1]])` takes them from its argument.
                case Kind.NewExpression when IsInferred(value) && held.Target() == wanted.Target():
                    Write(spans.Of(value.Expression()!) with { Start = spans.Of(value.Expression()!).End, Length = 0 }, "Make it with ", checker.GetTypeArguments(wanted), value);
                    break;
                case Kind.NewExpression when held.Symbol is { ValueDeclaration: { Kind: Kind.ClassDeclaration } declaration } && declaration.TypeParameters().Count == 0:
                    foreach (var slot in checker.GetPropertiesOfType(wanted))
                        if (checker.GetPropertyOfType(held, slot.Name) is { ValueDeclaration: { } member } own && !checker.IsTypeIdenticalTo(checker.GetTypeOfSymbol(own), checker.GetTypeOfSymbol(slot)))
                            Declare(own, member, IsOptional(member) ? checker.RemoveMissingOrUndefinedType(checker.GetTypeOfSymbol(slot)) : checker.GetTypeOfSymbol(slot));
                    break;
                case Kind.AsExpression when value.Type() is { } type && SkipParentheses(value.Expression()!).Kind is Kind.ArrayLiteralExpression or Kind.ObjectLiteralExpression &&
                    !Utilities.IsConstAssertion(value):
                    Write(spans.Of(type), "", "Make it as ", wanted, value);
                    break;
            }
        }

        // An element of an array: the array holds that type then.
        private void Element(Node array, CheckerType held, CheckerType wanted)
        {
            var type = checker.GetNonNullableType(repairs.typeOf(array));
            if (checker.IsArrayType(type) && !repairs.IsReadonly(type) && checker.IsTypeIdenticalTo(checker.GetNonNullableType(checker.GetTypeArguments(type)[0]), held))
                Value(array, checker.CreateArrayType(WithAbsent(wanted, checker.GetTypeArguments(type)[0], isOptional: false)));
        }

        private void Result(Node call, CheckerType held, CheckerType wanted)
        {
            if (checker.GetResolvedSignatureAt(call) is not { TypeParameters: null or { Count: 0 }, Target: null, Declaration: { } function } signature ||
                function.Kind is not (Kind.FunctionDeclaration or Kind.MethodDeclaration or Kind.FunctionExpression or Kind.ArrowFunction) || function.Body() is not { } body ||
                function.AsteriskTokenSlot is not null || function.Symbol()?.Declarations is not [_] || !IsEditable(function))
                return;
            var result = checker.GetReturnTypeOfSignature(signature);
            if (!checker.IsTypeIdenticalTo(checker.GetNonNullableType(result), held) || !Once(function, wanted))
                return;
            var type = function.Type();
            if (type is null && spans.EndOfParameterList(function) is null)
                return;
            var name = function.Name() is { } named ? $"'{spans.Text(named)}'" : "the function";
            Write(type is null ? spans.Of(function) with { Start = spans.EndOfParameterList(function)!.Value, Length = 0 } : spans.Of(type),
                type is null ? ": " : "", $"Declare that {name} returns ", WithAbsent(wanted, result, isOptional: false), function);
            var value = (Checker.GetFunctionFlags(function) & FunctionFlags.Async) != 0 ? checker.AwaitedTypeOf(wanted) ?? wanted : wanted;
            foreach (var returned in body.Kind == Kind.Block ? Checker.ReturnedExpressions(body) : [body])
                Value(returned, value);
        }

        private void Declare(Symbol symbol, Node declaration, CheckerType wanted)
        {
            if (!IsEditable(declaration) || !Once(declaration, wanted))
                return;
            var name = declaration.Name();
            switch (declaration.Kind)
            {
                // A literal's member has the type of its value.
                case Kind.PropertyAssignment:
                    Value(declaration.Initializer()!, wanted);
                    return;
                case Kind.ShorthandPropertyAssignment:
                    Value(name!, wanted);
                    return;
                case Kind.VariableDeclaration when declaration.Parent is { Parent: { Kind: Kind.ForOfStatement } loop } && loop.Initializer() == declaration.Parent:
                    Element(loop.Expression()!, checker.GetNonNullableType(checker.GetTypeOfSymbol(symbol)), wanted);
                    return;
                case Kind.VariableDeclaration or Kind.Parameter or Kind.PropertyDeclaration or Kind.PropertySignature when name is { Kind: not (Kind.ArrayBindingPattern or Kind.ObjectBindingPattern) }:
                    break;
                default:
                    return;
            }
            var (type, initializer) = (declaration.Type(), declaration.Initializer());
            if (type is null && initializer is null || declaration.Kind == Kind.Parameter && declaration.DotDotDotTokenSlot is not null)
                return;
            // `const m = new Map<string, number>()` says its type once.
            if (type is not null || !IsMadeAs(initializer!, wanted))
            {
                var place = type is null ? spans.Of(name!) with { Start = spans.Of(name!).End, Length = 0 } : spans.Of(type);
                Write(place, type is null ? ": " : "", $"Declare '{spans.Text(name!)}' as ", WithAbsent(wanted, checker.GetTypeOfSymbol(symbol), IsOptional(declaration)), declaration);
            }
            if (initializer is not null)
                Value(initializer, wanted);
        }

        private static bool IsOptional(Node declaration) => (declaration.QuestionTokenSlot ?? declaration.PostfixTokenSlot)?.Kind == Kind.QuestionToken;

        // Whether the expression is given the type itself, so that a declaration without one has it.
        private bool IsMadeAs(Node initializer, CheckerType wanted) => SkipWrappers(initializer) switch
        {
            { Kind: Kind.NewExpression } made when made.TypeArguments().Count != 0 || IsInferred(made) => checker.GetTypeAtLocation(made).Target() == wanted.Target(),
            { Kind: Kind.NewExpression } made => checker.GetTypeAtLocation(made).Symbol?.ValueDeclaration?.Kind == Kind.ClassDeclaration && IsEditable(checker.GetTypeAtLocation(made).Symbol!.ValueDeclaration!),
            { Kind: Kind.AsExpression } asserted => SkipParentheses(asserted.Expression()!).Kind is Kind.ArrayLiteralExpression or Kind.ObjectLiteralExpression && !Utilities.IsConstAssertion(asserted),
            _ => false,
        };

        // The arguments of a class that has type parameters, which TypeScript inferred.
        private bool IsInferred(Node made) => made.TypeArguments().Count == 0 && (checker.GetTypeAtLocation(made).ObjectFlags & ObjectFlags.Reference) != 0 &&
            checker.GetTypeAtLocation(made) is { Symbol: not null } type && checker.GetTypeArguments(type).Count != 0;

        private void Write(SourceSpan place, string before, string what, CheckerType wanted, Node at) => Write(place, before, what, [wanted], at);

        private void Write(SourceSpan place, string what, IReadOnlyList<CheckerType> arguments, Node at) => Write(place, "<", what, arguments, at, ">");

        private void Write(SourceSpan place, string before, string what, IReadOnlyList<CheckerType> types, Node at, string after = "")
        {
            var written = types.Select(type => checker.AnnotationText(type, at)).ToArray();
            if (written.Any(static type => type.Refusal is not null))
            {
                IsImpossible = true;
                return;
            }
            var text = string.Join(", ", written.Select(static type => type.Text)) + after;
            Edits.Add(new(place, before + text));
            Said.Add($"{what}'{(after.Length == 0 ? "" : before)}{text}'.");
        }

        // False where the declaration was dealt with. Two places can want two types of it.
        private bool Once(Node declaration, CheckerType wanted)
        {
            if (declared.TryAdd(declaration, wanted))
                return true;
            IsImpossible |= !checker.IsTypeIdenticalTo(declared[declaration], wanted);
            return false;
        }

        // Whether the symbol is declared with the type it has here, and not with one a type argument
        // or a test made of it.
        private bool Holds(Symbol symbol, CheckerType held) =>
            symbol.ValueDeclaration is { Kind: Kind.VariableDeclaration } variable && variable.Type() is null && variable.Initializer() is { Kind: Kind.ArrayLiteralExpression, ElementsList.Count: 0 } ||
            checker.IsTypeIdenticalTo(checker.GetNonNullableType(checker.GetTypeOfSymbol(symbol)), held);

        private bool IsEditable(Node declaration) =>
            Utilities.GetSourceFileOfNode(declaration) is { IsDeclarationFile: false } file && repairs.contains(file) &&
            (declaration.Flags & NodeFlags.Ambient) == 0;

        // `null` and `undefined` stay in the type of a declaration that has them.
        private CheckerType WithAbsent(CheckerType wanted, CheckerType old, bool isOptional)
        {
            var absent = old.Distributed().Where(arm => (arm.Flags & TypeFlags.Null) != 0 || (arm.Flags & TypeFlags.Undefined) != 0 && !isOptional).ToList();
            return absent.Count == 0 ? wanted : checker.GetUnionType([wanted, .. absent]);
        }

        // Parentheses, `x!` and `satisfies` give the value itself.
        private static Node SkipWrappers(Node expression)
        {
            var value = SkipParentheses(expression);
            while (value.Kind is Kind.NonNullExpression or Kind.SatisfiesExpression)
                value = SkipParentheses(value.Expression()!);
            return value;
        }

        private static Node SkipParentheses(Node node) => Utilities.SkipParentheses(node);
    }
}
