using System.Collections.Immutable;
using Caldril.Backend.Ir;

namespace Caldril.Backend.Emission;

// spec: VM-VAL-008(3). When a direct call only checks its argument
// and gives the same scalar back, the injection supplies both the
// discriminant and the payload. Never infer a tag from scalar bits.
internal sealed class UnionProjection
{
    private enum Fact { Unknown, Payload, Yes, No, NumberName, BooleanName }

    private readonly Fact[] locals;
    private readonly IrType scalar;
    private int remaining = 64;

    private UnionProjection(int count, IrType type)
    {
        locals = new Fact[count];
        locals[0] = Fact.Payload;
        scalar = type;
    }

    public static bool ReturnsPayload(IrFunction function, IrType type)
    {
        if (function.Kind != IrFunctionKind.Free || function.ParameterCount != 1 ||
            function.IsAsync || function.ImportedMember is not null ||
            function.ReturnType != type || type != IrType.Number && type != IrType.Boolean ||
            function.Locals.Length is 0 or > 32 || function.Locals[0].Type.Kind != IrTypeKind.Object)
            return false;
        return new UnionProjection(function.Locals.Length, type).Returns(function.Body) == true;
    }

    // null means this block fell through. Any unproved operation,
    // including a call, trap, store outside the frame or loop, stops the proof.
    private bool? Returns(ImmutableArray<IrStatement> body)
    {
        foreach (var statement in body)
        {
            if (--remaining < 0) return false;
            switch (statement)
            {
                case IrStatement.Assign set:
                    if ((locals[set.Target.Index] = Read(set.Value)) == Fact.Unknown) return false;
                    break;
                case IrStatement.If branch:
                    var take = Read(branch.Condition);
                    if (take is not (Fact.Yes or Fact.No)) return false;
                    if (Returns(take == Fact.Yes ? branch.Then : branch.Else) is { } answer) return answer;
                    break;
                case IrStatement.Return { Value: { } result }:
                    return result.Type == scalar && Read(result) == Fact.Payload;
                default:
                    return false;
            }
        }
        return null;
    }

    private Fact Read(IrExpression expression)
    {
        if (--remaining < 0) return Fact.Unknown;
        switch (expression)
        {
            case IrExpression.Local local:
                return locals[local.Source.Index];
            case IrExpression.Boolean literal:
                return Answer(literal.Value);
            case IrExpression.String { Text: "number" }: return Fact.NumberName;
            case IrExpression.String { Text: "boolean" }: return Fact.BooleanName;
            case IrExpression.Inject inject when inject.Carrier.Kind == IrTypeKind.Object:
                return Read(inject.Value);
            case IrExpression.Narrow narrow when narrow.Target == scalar && Read(narrow.Value) == Fact.Payload:
                return Fact.Payload;
            case IrExpression.TypeOf test when Read(test.Value) == Fact.Payload:
                return Answer(test.Kind == (scalar == IrType.Number ? IrTypeOfKind.Number : IrTypeOfKind.Boolean));
            case IrExpression.HasType test when Read(test.Value) == Fact.Payload &&
                test.Member.NonNull().Kind is IrTypeKind.Number or IrTypeKind.Boolean or IrTypeKind.String or IrTypeKind.Class:
                return Answer(test.Member.NonNull() == scalar);
            case IrExpression.IsNull absent when Read(absent.Value) == Fact.Payload:
            case IrExpression.IsAbsence missing when Read(missing.Value) == Fact.Payload:
                return Fact.No;
            case IrExpression.Conditional conditional:
                return Read(conditional.Condition) switch
                {
                    Fact.Yes => Read(conditional.WhenTrue),
                    Fact.No => Read(conditional.WhenFalse),
                    _ => Fact.Unknown,
                };
            case IrExpression.Unary { Operator: IrUnaryOperator.Not } unary:
                return Read(unary.Operand) switch { Fact.Yes => Fact.No, Fact.No => Fact.Yes, _ => Fact.Unknown };
            case IrExpression.Let let:
                if ((locals[let.Target.Index] = Read(let.Value)) == Fact.Unknown) return Fact.Unknown;
                return Read(let.Body);
            case IrExpression.Binary { Operator: IrBinaryOperator.Equal or IrBinaryOperator.NotEqual } binary:
                var left = Read(binary.Left);
                var right = Read(binary.Right);
                if (left is not (Fact.NumberName or Fact.BooleanName) || right is not (Fact.NumberName or Fact.BooleanName))
                    return Fact.Unknown;
                return Answer((left == right) == (binary.Operator == IrBinaryOperator.Equal));
            default:
                return Fact.Unknown;
        }
    }

    private static Fact Answer(bool condition) => condition ? Fact.Yes : Fact.No;
}
