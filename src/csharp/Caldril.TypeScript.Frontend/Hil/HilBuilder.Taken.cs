using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;

namespace Caldril.TypeScript.Frontend.Hil;

// Whether a method leaves its object: `const go = point.go` and then `go()` has no `this`, and nothing in its type says so.
internal sealed partial class HilBuilder
{
    private readonly Dictionary<Node, bool> needsObject = [];

    // What a read of the member relies on, where the value goes on to something that can call it.
    private Relies Taken(Node read, Symbol? symbol) => symbol is not null && IsMethod(symbol) && GoesOn(read) &&
        NeedsObject(symbol) && !SuppliesReceiver(read, symbol) && !ReceiverFree(read, symbol) ? Relies.HasObject : Relies.None;

    // spec: CMP-HIL-014(1), TS-FUNCTION-009(13). With a fixed allocation
    // the selected implementation is known, even through a base type.
    // An unknown receiver still needs the proof for every possible override.
    private (Symbol Member, Symbol Root, Node Declaration)? FixedMethod(Node read, Symbol method)
    {
        if (read.Kind is not (Kind.PropertyAccessExpression or Kind.ElementAccessExpression) ||
            Roots(method).Any(changed.Contains)) return null;
        var receiver = SkipParentheses(read.ExpressionSlot!);
        while (receiver.Kind == Kind.Identifier && Named(receiver) is
            { ValueDeclaration: { Kind: Kind.VariableDeclaration, InitializerSlot: { } initial } } binding &&
            checker.IsFixedReceiver(binding) && !changed.Contains(binding) && initial.Pos < receiver.Pos)
            receiver = SkipParentheses(initial);
        if (receiver.Kind != Kind.NewExpression || ClassNamed(receiver.ExpressionSlot!) is not { } type || RulesOf(type) is not null ||
            checker.GetPropertyOfType(TypeAt(receiver), method.Name) is not { } selected ||
            Roots(selected) is not [var actual] || changed.Contains(actual) ||
            actual.ValueDeclaration is not { Kind: Kind.MethodDeclaration } declared ||
            declared.Parent != type) return null;
        return (selected, actual, declared);
    }

    private bool ReceiverFree(Node read, Symbol method)
    {
        if (FixedMethod(read, method) is not { } selected) return false;
        var declared = selected.Declaration;
        if (own.Contains(GetSourceFileOfNode(declared)!))
            return AstQueries.Implementation(selected.Root, declared) is { } body && !UsesThis(body);
        return !ImportedNeedsObject(declared, exact: true);
    }

    // spec: CMP-HIL-012(4). A library array visitor supplies its
    // second argument on each call. Only an unchanged binding proves
    // it is the same collection on which the method was selected.
    private bool SuppliesReceiver(Node read, Symbol method) =>
        IsLibrary(method) && method.Name is "get" or "has" &&
        read.ExpressionSlot is { Kind: Kind.Identifier } source && Named(source) is { } binding &&
        !changed.Contains(binding) && !Roots(method).Any(changed.Contains) &&
        TypeAt(source).Symbol is { Name: "Set" or "ReadonlySet" or "Map" or "ReadonlyMap" } table && IsLibrary(table) &&
        read.Parent is { Kind: Kind.CallExpression, ArgumentsList: [var callback, { Kind: Kind.Identifier } receiver], ExpressionSlot: { } call } &&
        callback == read && Named(receiver) == binding &&
        SymbolOf(call) is { Parent.Name: "Array" or "ReadonlyArray", Name: "map" or "flatMap" or "filter" or "some" or "every" or
            "find" or "findIndex" or "findLast" or "findLastIndex" or "forEach" } visitor && IsLibrary(visitor);

    // `a.m()`, `a.m.bind(a)`, `a.m === b.m` and `if (a.m)` take nothing.
    private static bool GoesOn(Node read)
    {
        var at = read;
        while (at.Parent is { Kind: Kind.ParenthesizedExpression or Kind.AsExpression or Kind.TypeAssertionExpression or Kind.SatisfiesExpression or Kind.NonNullExpression } around) at = around;
        return at.Parent switch
        {
            // Calling the result of a selector does not restore the
            // receiver that was used inside the selector.
            { Kind: Kind.CallExpression or Kind.TaggedTemplateExpression } when read.Kind == Kind.CallExpression => true,
            { Kind: Kind.CallExpression or Kind.PropertyAccessExpression or Kind.ElementAccessExpression or Kind.TypeOfExpression or Kind.VoidExpression or Kind.ExpressionStatement or Kind.IfStatement or Kind.WhileStatement or Kind.DoStatement } parent => parent.ExpressionSlot != at,
            { Kind: Kind.TaggedTemplateExpression } => false,
            { Kind: Kind.PrefixUnaryExpression } => false,
            { Kind: Kind.ConditionalExpression } parent => parent.ConditionSlot != at,
            { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsEqualsEqualsToken or Kind.ExclamationEqualsEqualsToken or Kind.EqualsEqualsToken or Kind.ExclamationEqualsToken or Kind.InstanceOfKeyword } => false,
            { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.AmpersandAmpersandToken or Kind.CommaToken } parent => parent.LeftSlot != at,
            _ => true,
        };
    }

    // An interface does not say whether the function behind a member of it uses its object, so it may.
    private bool NeedsObject(Symbol symbol) => Roots(symbol).SelectMany(static root => Declarations(root)).Any(declared => declared.Kind switch
    {
        _ when LibraryDeclaration(declared) => !IsForAll(declared),
        _ when !own.Contains(GetSourceFileOfNode(declared)!) => ImportedNeedsObject(declared),
        // A client can add a subclass after this project's bodies have been checked.
        Kind.MethodDeclaration when IsClassLike(declared.Parent!) =>
            Project?.CheckingBodies == true && CanOverride(declared) || Overriding(declared).Exists(UsesThis),
        Kind.MethodDeclaration => UsesThis(declared),
        Kind.MethodSignature => true,
        _ => false,
    });

    // spec: CMP-HIL-014(1). For a known body, use its HIL including
    // parameter defaults and captures in nested arrows. Otherwise a
    // virtual method may still be replaced by a subclass.
    private bool ImportedNeedsObject(Node member, bool exact = false)
    {
        if (ImportedMember(member) is not { } function || !function.IsStatic && !exact) return true;
        return needsObject.TryGetValue(member, out var known) ? known : needsObject[member] = function.UsesReceiver();
    }

    // `Math.max`, `JSON.parse`, `Object.keys` and `console.log` need no object. `Promise.resolve` and `Uint8Array.from` make what their object says.
    private static bool IsForAll(Node declared) => declared.Parent?.NameSlot?.Text is { } holder &&
        (holder is "Math" or "JSON" or "Console" or "Reflect" or "Atomics" || holder.EndsWith("Constructor", StringComparison.Ordinal) && holder is not "PromiseConstructor" && (holder is "ArrayConstructor" || !holder.EndsWith("ArrayConstructor", StringComparison.Ordinal)));

    private bool UsesThis(Node function) => needsObject.TryGetValue(function, out var known) ? known : needsObject[function] = Has(function);

    private static bool Has(Node node) => node.Children.Any(static part => part.Kind is Kind.ThisKeyword or Kind.SuperKeyword ||
        part.Kind is not (Kind.FunctionExpression or Kind.FunctionDeclaration or Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor) && !IsClassLike(part) && Has(part));
}
