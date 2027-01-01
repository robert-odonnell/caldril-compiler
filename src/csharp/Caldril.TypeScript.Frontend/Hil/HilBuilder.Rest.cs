using Caldril.Hil;
using Key = Caldril.Shapes.Key;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilBuilder
{
    // spec: CMP-HIL-006(12,16). Keep a construction fact through a local
    // const and plain reads. Reject captures, writes, escapes and back edges.
    private Node? Unexposed(Node use)
    {
        if (use.Kind != Kind.Identifier || Named(use) is not { ValueDeclaration: { } declaration } symbol ||
            declaration.Kind is not (Kind.VariableDeclaration or Kind.BindingElement) ||
            declaration.End >= use.Pos || captured.Contains(symbol) || changed.Contains(symbol) ||
            GetRootDeclaration(declaration) is not { Kind: Kind.VariableDeclaration } root ||
            (GetCombinedNodeFlags(root) & NodeFlags.Const) == 0 ||
            root.Parent!.Parent is not { Kind: Kind.VariableStatement, Parent: { } scope } statement ||
            HasSyntacticModifier(statement, ModifierFlags.Export)) return null;
        for (var p = use.Parent; p != scope; p = p.Parent)
            if (p == null || IsFunctionLikeDeclaration(p) || p.Kind is Kind.ForStatement or Kind.ForInStatement or
                Kind.ForOfStatement or Kind.WhileStatement or Kind.DoStatement) return null;
        return Safe(scope) ? declaration : null;

        bool Safe(Node node)
        {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            if (node.Pos >= use.Pos || node.End <= declaration.End) return true;
            if (node.Kind == Kind.Identifier && node.Text == use.Text && node.Parent is { } parent)
            {
                if (parent.Kind is Kind.ExportSpecifier or Kind.ShorthandPropertyAssignment) return false;
                if (IsUse(node, parent) && Named(node) == symbol)
                    return parent is { Kind: Kind.VariableDeclaration, NameSlot.Kind: Kind.ObjectBindingPattern } ||
                        parent is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.InKeyword } && parent.RightSlot == node ||
                        parent is { Kind: Kind.CallExpression, ExpressionSlot.Kind: Kind.PropertyAccessExpression } &&
                            SymbolOf(parent.ExpressionSlot!) is { Parent.Name: "ObjectConstructor", Name: "keys" } keys &&
                            IsLibrary(keys) && !Roots(keys).Any(changed.Contains) ||
                        parent.Kind == Kind.PropertyAccessExpression && parent.ExpressionSlot == node &&
                            SkipOuter(parent) is var member && (member.Parent?.Kind != Kind.CallExpression ||
                                member.Parent.ExpressionSlot != member) && IsOnlyRead(node);
            }
            return node.Children.All(Safe);
        }
    }

    private readonly Dictionary<Node, (Op Copy, Key[] Keys)> removedFields = [];

    private bool KnownCopy(Node at, Type result, Key[] keys)
    {
        var source = at.Parent?.Parent switch
        {
            { Kind: Kind.VariableDeclaration } binding => binding.InitializerSlot,
            { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken } assignment => assignment.RightSlot,
            _ => null,
        };
        if (source == null || (source.Kind == Kind.ObjectLiteralExpression ? source : Unexposed(source)?.InitializerSlot)
            is not { Kind: Kind.ObjectLiteralExpression, PropertiesList: { } properties } ||
            !properties.TrueForAll(p => p is { Kind: Kind.PropertyAssignment, NameSlot.Kind: Kind.Identifier or
                Kind.StringLiteral or Kind.NumericLiteral } && p.NameSlot.Text != "__proto__" && T(TypeAt(p.InitializerSlot!)).Only(Kinds.Primitive)))
            return false;
        // The receiver must expose every key of this literal. A rest target
        // in an assignment can ask for a different layout, so check it too.
        var type = TypeAt(source);
        return checker.GetIndexInfosOf(type).Count == 0 && checker.GetIndexInfosOf(result).Count == 0 &&
            properties.TrueForAll(p => MemberName(p.NameSlot!) is { } key &&
                checker.GetTypeOfPropertyOfType(type, key) is { } item &&
                (keys.Contains(new Key(key)) || checker.GetTypeOfPropertyOfType(result, key) is { } field &&
                    checker.IsTypeIdenticalTo(item, field)));
    }

    private Operand.Temp RestOf(Operand value, List<(string? Name, Operand? Key)> taken, Node at, Type type)
    {
        var copy = new Op(OpKind.Rest) { Operands = [value, .. taken.Select(static one => one.Key ?? NameAsKey(one.Name!))],
            Relies = Relies.AllShown, At = At(at) };
        if (taken.Count != 0 && taken.All(p => p.Name != null))
        {
            Key[] keys = [.. taken.Select(p => new Key(p.Name!)).Distinct()];
            if (at.Kind == Kind.BindingElement) removedFields[at] = (copy, keys);
            if (Project != null && KnownCopy(at, type, keys)) copy.Relies = Relies.None;
        }
        return Emit(copy, T(type));
    }

    // spec: CMP-HIL-006(12,16). Object rest excludes its named keys even
    // if they existed on the source with different types. The values copied
    // into all the other fields may still be shared.
    private bool RestFits(Node use, Type source, Type place)
    {
        if (use.Kind != Kind.Identifier || Named(use)?.ValueDeclaration is not { Kind: Kind.BindingElement } binding ||
            !removedFields.TryGetValue(binding, out var rest) || Unexposed(use) != binding ||
            !shapes.AcceptsRemoved(source, place, rest.Keys) || Project == null) return false;
        Project.RestPlaces[rest.Copy] = T(place);
        return true;
    }
}
