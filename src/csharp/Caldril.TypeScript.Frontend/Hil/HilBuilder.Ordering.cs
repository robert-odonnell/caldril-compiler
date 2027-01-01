using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilBuilder
{
    // spec: CMP-HIL-005(3). Use the signature selected for each call, including
    // T[K] inside a callback. Different calls may choose different ordered types.
    private bool? GenericOrder(Node comparison)
    {
        var left = TypeAt(comparison.LeftSlot!);
        var right = TypeAt(comparison.RightSlot!);
        if (((left.Flags | right.Flags) & TypeFlags.TypeVariable) == 0) return null;
        return OrderedAtCalls(comparison, left, right, []);
    }

    private bool OrderedAtCalls(Node site, Type left, Type right, HashSet<Node> active)
    {
        if (KindsOf(left, 0) is (Kinds.String or Kinds.Number or Kinds.BigInt) and var kind &&
            KindsOf(right, 0) == kind) return true;
        if (((left.Flags | right.Flags) & TypeFlags.TypeVariable) == 0 || active.Count >= 20 ||
            Around(site, static n => IsFunctionLikeDeclaration(n) && n.TypeParameters().Count > 0) is not { } function || !active.Add(function))
            return false;
        var binding = function.Kind == Kind.ArrowFunction || function.Kind == Kind.FunctionExpression ? function.Parent : function;
        if (binding is not { Kind: Kind.FunctionDeclaration or Kind.VariableDeclaration, NameSlot: { Kind: Kind.Identifier } name } ||
            binding.Symbol() is not { } declared || declared.Declarations is not [_] || changed.Contains(Declared(declared)) ||
            HasSyntacticModifier(binding.Kind == Kind.VariableDeclaration ? binding.Parent!.Parent! : binding, ModifierFlags.Export))
            return false;
        var calls = CallsOf(Declared(declared), name);
        var valid = calls.Count > 0 && calls.All(call =>
            checker.GetResolvedSignatureAt(call) is { Mapper: { } mapper, Declaration: var target } && target == function &&
            OrderedAtCalls(call, Actual(left, site.LeftSlot, call, mapper),
                Actual(right, site.RightSlot, call, mapper), active));
        active.Remove(function);
        return valid;

        Type Actual(Type operand, Node? expression, Node call, TypeMapper mapper)
        {
            // A keyof T parameter can denote different fields at different
            // calls. Only substitute the selected key for an unchanged binding.
            if (site.Kind == Kind.BinaryExpression && operand is IndexedAccessType { IndexType: { } index } item && index.IsIndex() &&
                expression is { Kind: Kind.ElementAccessExpression } &&
                expression.ArgumentExpression() is { Kind: Kind.Identifier } key &&
                Named(key) is { ValueDeclaration: { Kind: Kind.Parameter } parameter } symbol &&
                parameter.Parent == function && !changed.Contains(symbol) &&
                call.ArgumentsList is { } args && !args.Any(a => a.Kind == Kind.SpreadElement))
            {
                var position = function.ParametersList!.IndexOf(parameter);
                if (function.Parameters()[0].NameSlot?.Text != "this" && position >= 0 && position < args.Count && TypeAt(args[position]) is LiteralType { Value: string field } &&
                    checker.GetTypeOfPropertyOfType(checker.InstantiateType(item.ObjectType, mapper)!, field) is { } selected)
                    return selected;
            }
            return checker.InstantiateType(operand, mapper)!;
        }
    }

    private readonly Dictionary<Symbol, List<Node>> orderCalls = [];

    // Taking the function as a value leaves the set of calls open.
    private List<Node> CallsOf(Symbol symbol, Node name)
    {
        if (orderCalls.TryGetValue(symbol, out var known)) return known;
        List<Node> calls = [];
        return orderCalls[symbol] = own.All(Visit) ? calls : [];

        bool Visit(Node node)
        {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            if (node.Kind == Kind.Identifier && node != name && node.Text == name.Text)
            {
                if (node.Parent?.Kind is Kind.ExportSpecifier or Kind.ShorthandPropertyAssignment) return false;
                if (Named(node) == symbol)
                {
                    if (SkipOuter(node).Parent is not { Kind: Kind.CallExpression } call ||
                        SkipParentheses(call.ExpressionSlot!) != node) return false;
                    calls.Add(call);
                }
            }
            return node.Children.All(Visit);
        }
    }
}
