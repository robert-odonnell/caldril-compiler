using System.Collections.Immutable;
using Caldril.Rmod;

namespace Caldril.Backend.Ir;

// Short constructors for writing IR by hand: a frontend's hand-written helper
// functions (the TypeScript runtime library's), and backend tests.
// `using static Caldril.Backend.Ir.IrCode;`
public static class IrCode
{
    public static IrExpression Num(double value) => new IrExpression.Number(value);

    public static IrExpression Text(string text) => new IrExpression.String(text);

    public static IrExpression True => new IrExpression.Boolean(true);

    public static IrExpression False => new IrExpression.Boolean(false);

    public static IrExpression Get(IrLocal local) => new IrExpression.Local(local);

    public static IrExpression Add(IrExpression left, IrExpression right) => Arithmetic(IrBinaryOperator.Add, left, right);

    public static IrExpression Sub(IrExpression left, IrExpression right) => Arithmetic(IrBinaryOperator.Subtract, left, right);

    public static IrExpression Mul(IrExpression left, IrExpression right) => Arithmetic(IrBinaryOperator.Multiply, left, right);

    public static IrExpression Div(IrExpression left, IrExpression right) => Arithmetic(IrBinaryOperator.Divide, left, right);

    public static IrExpression Eq(IrExpression left, IrExpression right) => Comparison(IrBinaryOperator.Equal, left, right);

    public static IrExpression Ne(IrExpression left, IrExpression right) => Comparison(IrBinaryOperator.NotEqual, left, right);

    public static IrExpression Lt(IrExpression left, IrExpression right) => Comparison(IrBinaryOperator.Less, left, right);

    public static IrExpression Le(IrExpression left, IrExpression right) => Comparison(IrBinaryOperator.LessOrEqual, left, right);

    public static IrExpression Gt(IrExpression left, IrExpression right) => Comparison(IrBinaryOperator.Greater, left, right);

    public static IrExpression Ge(IrExpression left, IrExpression right) => Comparison(IrBinaryOperator.GreaterOrEqual, left, right);

    public static IrExpression And(IrExpression left, IrExpression right) => new IrExpression.Logical(IrLogicalOperator.And, left, right);

    public static IrExpression Or(IrExpression left, IrExpression right) => new IrExpression.Logical(IrLogicalOperator.Or, left, right);

    public static IrExpression Not(IrExpression operand) => new IrExpression.Unary(IrUnaryOperator.Not, operand);

    public static IrExpression Neg(IrExpression operand) => new IrExpression.Unary(IrUnaryOperator.Negate, operand);

    public static IrExpression Cond(IrExpression condition, IrExpression whenTrue, IrExpression whenFalse) =>
        new IrExpression.Conditional(condition, whenTrue, whenFalse);

    public static IrExpression Intrinsic(IntrinsicId id, IrType result, params IrExpression[] arguments) =>
        new IrExpression.Intrinsic(id, [.. arguments], result);

    // A value known to be absent, as an absent value of the nullable type: the one it was.
    public static IrExpression AbsentAs(IrExpression absent, IrType carrier) => absent switch
    {
        IrExpression.Null literal => new IrExpression.Null(carrier, literal.Which) { Span = literal.Span },
        _ when absent.Type == carrier => absent,
        _ => new IrExpression.AbsentAs(absent, carrier),
    };

    public static IrExpression Concat(IrExpression left, IrExpression right) =>
        Intrinsic(IntrinsicId.StringConcat, IrType.String, left, right);

    // A number's text: ECMA-262 Number::toString. Negative zero is "0", as in JavaScript.
    public static IrExpression NumberText(IrExpression value) =>
        Intrinsic(IntrinsicId.SourceNumberToString, IrType.String, value);

    public static IrExpression Floor(IrExpression value) => Intrinsic(IntrinsicId.F64Floor, IrType.Number, value);

    public static IrExpression Trunc(IrExpression value) => Intrinsic(IntrinsicId.F64Trunc, IrType.Number, value);

    // The truncated remainder (C's fmod, ECMAScript's %).
    public static IrExpression Rem(IrExpression left, IrExpression right) =>
        Intrinsic(IntrinsicId.F64Remainder, IrType.Number, left, right);

    public static IrExpression Call(int function, IrType result, params IrExpression[] arguments) =>
        new IrExpression.Call(new IrCallee.Function(function), [.. arguments], result);

    public static IrStatement Set(IrLocal target, IrExpression value) => new IrStatement.Assign(target, value);

    public static IrStatement Do(IrExpression expression) => new IrStatement.Evaluate(expression);

    public static IrStatement If(IrExpression condition, params IrStatement[] then) =>
        new IrStatement.If(condition, [.. then], []);

    public static IrStatement IfElse(IrExpression condition, ImmutableArray<IrStatement> then, ImmutableArray<IrStatement> otherwise) =>
        new IrStatement.If(condition, then, otherwise);

    public static IrStatement While(IrExpression condition, params IrStatement[] body) =>
        new IrStatement.Loop(condition, [.. body], []);

    public static IrStatement Return(IrExpression value) => new IrStatement.Return(value);

    public static IrStatement Break => new IrStatement.Break();

    public static IrStatement Continue => new IrStatement.Continue();

    // Arrays and strings (Ir/Arrays.cs, Ir/Strings.cs).
    public static IrExpression ArrayOf(IrType element, params IrExpression[] elements) =>
        new IrExpression.ArrayLiteral(IrType.ArrayOf(element), [.. elements]);

    public static IrExpression Length(IrExpression array) => new IrExpression.ArrayLength(array);

    public static IrExpression At(IrExpression array, IrExpression index) => new IrExpression.ArrayGet(array, index);

    public static IrStatement Store(IrExpression array, IrExpression index, IrExpression value) =>
        new IrStatement.ArraySet(array, index, value);

    public static IrExpression ByteLength(IrExpression text) => new IrExpression.StringByteLength(text);

    public static IrExpression ByteAt(IrExpression text, IrExpression offset) => new IrExpression.StringByteAt(text, offset);

    public static IrExpression StartsWithAt(IrExpression text, IrExpression prefix, IrExpression offset) =>
        new IrExpression.StringStartsWithAt(text, prefix, offset);

    // The code-point intrinsics (Ir/CodePoints.cs).
    public static IrExpression CodePointCount(IrExpression text, IrExpression from, IrExpression to) =>
        new IrExpression.StringCodePoints(text, from, to);

    public static IrExpression CodePointAdvance(IrExpression text, IrExpression from, IrExpression count) =>
        new IrExpression.StringAdvance(text, from, count);

    public static IrExpression ByteIndexOf(IrExpression text, IrExpression needle, IrExpression from) =>
        new IrExpression.StringIndexOf(text, needle, from);

    private static IrExpression.Binary Arithmetic(IrBinaryOperator @operator, IrExpression left, IrExpression right) =>
        new IrExpression.Binary(@operator, left, right, IrType.Number);

    private static IrExpression.Binary Comparison(IrBinaryOperator @operator, IrExpression left, IrExpression right) =>
        new IrExpression.Binary(@operator, left, right, IrType.Boolean);
}

// Collects a function's parameters and locals in slot order: parameters
// first, as the calling convention requires.
public sealed class IrFunctionBuilder(string name, IrType returnType)
{
    private readonly List<IrLocal> locals = [];
    private int parameters;

    public IrLocal Parameter(string parameter, IrType type)
    {
        if (locals.Count != parameters)
            throw new InvalidOperationException("Parameters precede locals.");
        parameters++;
        return Local(parameter, type);
    }

    public IrLocal Local(string local, IrType type)
    {
        var slot = new IrLocal(locals.Count, local, type);
        locals.Add(slot);
        return slot;
    }

    public IrFunction Build(params IrStatement[] body) =>
        new(name, IrFunctionKind.Free, null, parameters, [.. locals], returnType, [.. body]);
}
