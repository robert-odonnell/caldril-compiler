using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilBuilder
{
    // spec: CMP-HIL-005(6). A private list can start empty when the
    // very next statement appends every item in order. Until that loop
    // ends no call, alias, read of length or early exit is allowed.
    private string? DenseInitialization(Node made)
    {
        if (made.ArgumentsList is not [var count] || made.Parent is not
            { Kind: Kind.VariableDeclaration, NameSlot: { Kind: Kind.Identifier } name,
              Parent: { DeclarationsList.Count: 1, Parent: { Kind: Kind.VariableStatement,
                  Parent.StatementsList: { } statements } statement } } declaration ||
            (GetCombinedNodeFlags(declaration) & NodeFlags.Const) == 0 || Named(name) is not { } array)
            return null;
        var next = statements.SkipWhile(s => s != statement).Skip(1).FirstOrDefault();
        if (next is { Kind: Kind.ExpressionStatement, ExpressionSlot: { Kind: Kind.CallExpression,
                ExpressionSlot: { Kind: Kind.PropertyAccessExpression, NameSlot.Text: "fill", ExpressionSlot: { } list },
                ArgumentsList: [{ Kind: Kind.TrueKeyword or Kind.FalseKeyword or Kind.NullKeyword or Kind.StringLiteral or Kind.NumericLiteral }] } }
            && IsBinding(list, array)) return "filled next";
        if (next is not { Kind: Kind.ForStatement,
                InitializerSlot.DeclarationsList: [{ NameSlot: { Kind: Kind.Identifier } variable,
                    InitializerSlot: { Kind: Kind.NumericLiteral, Text: "0" } } start],
                ConditionSlot: { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.LessThanToken,
                    LeftSlot: { } tested, RightSlot: { } bound },
                IncrementorSlot: { Kind: Kind.PrefixUnaryExpression or Kind.PostfixUnaryExpression,
                    OperatorKind: Kind.PlusPlusToken, ExpressionSlot: { } advanced },
                StatementSlot: { } body } || (GetCombinedNodeFlags(start) & NodeFlags.Let) == 0 ||
            Named(variable) is not { } index || !IsBinding(tested, index) || !IsBinding(advanced, index) ||
            !SameCount(count, bound)) return null;

        var steps = body.Kind == Kind.Block ? body.Statements().ToArray() : [body];
        if (steps.Length == 0 || !Store(steps[0], first: true) ||
            steps.Skip(1).Any(s => !Store(s, first: false))) return null;
        return "initialized in order";

        bool SameCount(Node a, Node b) =>
            IsWhole(a) && IsWhole(b) && SourceText(a) == SourceText(b) ||
            a.Kind == Kind.Identifier && Named(a) is { ValueDeclaration: { InitializerSlot: { } value } local } symbol &&
                (GetCombinedNodeFlags(local) & NodeFlags.Const) != 0 && IsWhole(value) && IsBinding(b, symbol) ||
            a is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.PlusToken } &&
                b is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.PlusToken } &&
                SameCount(a.LeftSlot!, b.LeftSlot!) && SameCount(a.RightSlot!, b.RightSlot!);

        bool Store(Node step, bool first)
        {
            if (!first && step is { Kind: Kind.IfStatement, ElseStatementSlot: null })
                return Pure(step.ExpressionSlot!) && Store(step.StatementSlot!, false);
            return step is { Kind: Kind.ExpressionStatement, ExpressionSlot: { Kind: Kind.BinaryExpression,
                OperatorTokenSlot: { } op, LeftSlot: { Kind: Kind.ElementAccessExpression, ExpressionSlot: { } target } access,
                RightSlot: { } right } } && (op.Kind == Kind.EqualsToken || !first && op.Kind == Kind.PlusEqualsToken) &&
                IsBinding(target, array) && IsBinding(access.ArgumentExpression()!, index) && Pure(right);
        }

        bool Pure(Node item) => item.Kind switch
        {
            Kind.Identifier => IsBinding(item, index),
            Kind.NumericLiteral or Kind.StringLiteral or Kind.TrueKeyword or Kind.FalseKeyword or Kind.NullKeyword => true,
            Kind.ConditionalExpression => Pure(item.ConditionSlot!) && Pure(item.WhenTrueSlot!) && Pure(item.WhenFalseSlot!),
            Kind.BinaryExpression when item.OperatorTokenSlot!.Kind is Kind.PlusToken or Kind.MinusToken or
                Kind.AsteriskToken or Kind.EqualsEqualsEqualsToken or Kind.GreaterThanToken or Kind.LessThanToken =>
                Pure(item.LeftSlot!) && Pure(item.RightSlot!),
            _ => false,
        };
    }
}
