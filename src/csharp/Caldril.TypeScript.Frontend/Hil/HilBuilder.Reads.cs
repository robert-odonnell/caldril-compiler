using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

// Whether an object is only read by those who get it at a place. TypeScript programs seldom say `readonly`, and what is
// written through the same type elsewhere is then no matter.
internal sealed partial class HilBuilder
{
    // The functions of the library that write what they are called on.
    private static readonly HashSet<string> writers = ["push", "pop", "shift", "unshift", "splice", "sort", "reverse", "fill", "copyWithin", "set", "add", "delete", "clear"];

    // One that is still being asked about is taken for one that only reads: something else has to say that it does not. What
    // was said on the strength of that is forgotten when it turns out otherwise.
    private readonly Dictionary<Node, bool> reading = [];
    private readonly List<Node> supposed = [];

    // Whether all that is done with the object here, by this name for it, is to read it. What a member gives is another
    // object. A method that is called has the object as its own type says.
    private bool IsOnlyRead(Node use, int depth = 0)
    {
        if (depth > 12) return false;
        var node = use;
        while (node.Parent is { Kind: Kind.ParenthesizedExpression or Kind.AsExpression or Kind.TypeAssertionExpression or Kind.NonNullExpression or Kind.SatisfiesExpression } outer) node = outer;
        var parent = node.Parent!;
        switch (parent.Kind)
        {
            case Kind.PropertyAccessExpression or Kind.ElementAccessExpression:
                if (parent.ExpressionSlot != node) return true;
                var member = parent;
                while (member.Parent is { Kind: Kind.ParenthesizedExpression or Kind.NonNullExpression or Kind.AsExpression or Kind.TypeAssertionExpression or Kind.SatisfiesExpression } outer) member = outer;
                if (IsTarget(parent) || member.Parent is { Kind: Kind.DeleteExpression } || member.Parent is { Kind: Kind.PrefixUnaryExpression or Kind.PostfixUnaryExpression, OperatorKind: Kind.PlusPlusToken or Kind.MinusMinusToken }) return false;
                return !(member.Parent is { Kind: Kind.CallExpression } called && called.ExpressionSlot == member && parent.Kind == Kind.PropertyAccessExpression && writers.Contains(parent.NameSlot!.Text) && SymbolOf(parent) is { } symbol && IsLibrary(symbol));
            case Kind.ForOfStatement or Kind.ForInStatement: return parent.ExpressionSlot == node;
            case Kind.SpreadElement or Kind.SpreadAssignment or Kind.TypeOfExpression or Kind.VoidExpression or Kind.ExpressionStatement or Kind.TemplateSpan or Kind.PrefixUnaryExpression or Kind.IfStatement or Kind.WhileStatement or Kind.DoStatement or Kind.SwitchStatement or Kind.CaseClause: return true;
            case Kind.AwaitExpression: return IsOnlyRead(parent, depth + 1);
            case Kind.ConditionalExpression: return parent.ConditionSlot == node || IsOnlyRead(parent, depth + 1);
            case Kind.BinaryExpression:
                return parent.OperatorTokenSlot!.Kind switch
                {
                    Kind.QuestionQuestionToken or Kind.BarBarToken or Kind.AmpersandAmpersandToken => IsOnlyRead(parent, depth + 1),
                    Kind.CommaToken => parent.LeftSlot == node || IsOnlyRead(parent, depth + 1),
                    >= Kind.FirstAssignment and <= Kind.LastAssignment => false,
                    _ => true,
                };
            case Kind.VariableDeclaration:
                return parent.InitializerSlot == node && (parent.NameSlot!.Kind != Kind.Identifier || parent.Symbol() is { } own && OnlyReads(parent, Declared(own), parent.NameSlot.Text, parent.Parent!.Parent!.Parent));
            case Kind.CallExpression or Kind.NewExpression:
                return parent.ArgumentsList is { } given && given.IndexOf(node) is >= 0 and var at && !given.Take(at).Any(static one => one.Kind == Kind.SpreadElement) && checker.GetResolvedSignature(parent, CheckMode.Normal) is { Declaration: { } declared } signature &&
                    (IsOnlyRead(signature, at) || IsFunctionLikeDeclaration(declared) && declared.BodySlot is not null && OnlyReads(declared, at));
            default: return false;
        }
    }

    // A function that is given it, and those that can take its place.
    private readonly Dictionary<Node, List<Node>> places = [];
    private bool OnlyReads(Node function, int at) =>
        (places.TryGetValue(function, out var known) ? known : places[function] = Overriding(function)).TrueForAll(made => made.Parameters() is var parameters && at < parameters.Count && OnlyReads(parameters[at]));

    private bool OnlyReads(Node parameter)
    {
        // One of a constructor that is a member as well is kept.
        if (parameter.DotDotDotTokenSlot is not null || parameter.ModifiersList is { Count: > 0 }) return false;
        return parameter.NameSlot is not { Kind: Kind.Identifier } name || parameter.Symbol() is { } symbol && OnlyReads(parameter, Declared(symbol), name.Text, parameter.Parent);
    }

    private bool OnlyReads(Node declaration, Symbol symbol, string name, Node? scope)
    {
        if (reading.TryGetValue(declaration, out var known)) return known;
        // One that others can import is used where this does not look.
        if (scope is null || declaration.Parent?.Parent is { Kind: Kind.VariableStatement, ModifiersList: { } modifiers } && modifiers.Exists(static modifier => modifier.Kind == Kind.ExportKeyword)) return false;
        var before = supposed.Count;
        reading[declaration] = true;
        supposed.Add(declaration);
        if (!EveryUse(scope, symbol, name, node => IsOnlyRead(node)))
        {
            foreach (var one in supposed.Skip(before)) reading.Remove(one);
            supposed.RemoveRange(before, supposed.Count - before);
            return reading[declaration] = false;
        }
        if (before == 0) supposed.Clear();
        return true;
    }

    private bool EveryUse(Node scope, Symbol symbol, string name, Func<Node, bool> allowed)
    {
        var todo = new Stack<Node>([scope]);
        while (todo.TryPop(out var node))
        {
            if (node.Kind == Kind.Identifier && node.Text == name && node.Parent is { } parent &&
                (parent.Kind == Kind.ExportSpecifier || IsUse(node, parent)) && Named(node) == symbol &&
                (parent.Kind is Kind.ShorthandPropertyAssignment or Kind.ExportSpecifier || IsTarget(node) || !allowed(node)))
                return false;
            foreach (var child in node.Children) todo.Push(child);
        }
        return true;
    }

    // spec: CMP-HIL-004(5). The constraint at a write can hide the
    // value's original T. Recover it only within this invocation. A
    // retained alias could receive a different T on the next call.
    private bool WritesBack(Node use, Type source)
    {
        if (use.Parent is not { Kind: Kind.VariableDeclaration, NameSlot: { Kind: Kind.Identifier } name } declaration ||
            declaration.InitializerSlot != use || (GetCombinedNodeFlags(declaration) & NodeFlags.Const) == 0 ||
            declaration.Symbol() is not { } binding || Holder(declaration) is not { Kind: not Kind.SourceFile } scope ||
            captured.Contains(Declared(binding))) return false;
        return EveryUse(scope, Declared(binding), name.Text, node => IsOnlyRead(node) || Preserves(node));

        bool Preserves(Node receiver)
        {
            if (receiver.Parent is not { Kind: Kind.PropertyAccessExpression, NameSlot: { } field } access ||
                access.ExpressionSlot != receiver) return false;
            if (access.Parent is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken,
                    RightSlot: { } value } write && write.LeftSlot == access &&
                checker.GetPropertyOfType(source, field.Text) is { } slot && !checker.IsReadonlySymbol(slot))
                return Fits(value, checker.GetWriteTypeOfSymbol(slot));
            return field.Text is "push" or "unshift" && SymbolOf(access) is { } method && IsLibrary(method) &&
                access.Parent is { Kind: Kind.CallExpression, ArgumentsList: { } arguments } call && call.ExpressionSlot == access &&
                checker.IsArrayType(source) && !checker.IsReadonlyArrayType(source) &&
                checker.GetTypeArguments(source) is [var item] && arguments.TrueForAll(argument => Fits(argument, item));
        }

        bool Fits(Node expression, Type slot) =>
            slot is TypeParameter { IsThisType: false } && SkipParentheses(expression) is { Kind: Kind.Identifier } value &&
            !checker.IsCarried(value) && Named(value) is { } symbol && TypeOf(symbol) is TypeParameter actual &&
            checker.IsTypeAssignableTo(actual, slot);
    }
}
