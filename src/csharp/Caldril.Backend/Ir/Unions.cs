namespace Caldril.Backend.Ir;

// Unions, nullability and narrowing
// (engineering/typescript-evolution/phase-3/11-unions-and-nullability.html).
//
// The carriers, chosen by the frontend from the checker's type:
// - a nullable reference (a class, string or function type with null) is
//   that type with IsNullable: a reserved handle is its absent value;
// - any union with a number or boolean member, and any union of references
//   that has no single class carrier, is IrType.Object: the reference itself,
//   or the scalar in the VM's scalar box (VM-VAL-008, VM-LAYOUT-007);
// - with null among its members, a union is IrType.Object.OrNull();
// - a literal union is its primitive.
// A number or boolean is never nullable itself: `number | null` is
// IrType.Object.OrNull(), holding f64 boxes, as Caldril's `f64?` does
// (03-profile.html §5).
//
// There are two absent values, `undefined` and `null`, and each is one reserved
// handle that means the same in every type (IrAbsence). A nullable type may hold
// either, so no conversion ever changes one into the other: AbsentAs gives an
// absent value another type and keeps which one it is.
public readonly partial record struct IrType
{
    // IsNullable is declared with IrType's other instance state in
    // Ir/ExecutableProgram.cs.

    public static readonly IrType Object = new(IrTypeKind.Object);

    public IrType OrNull() => this with { IsNullable = true };

    public IrType NonNull() => this with { IsNullable = false };
}

public abstract partial record IrExpression
{
    // An absent value of a nullable type: `undefined`, unless it says `null`.
    public sealed record Null(IrType Absent, IrAbsence Which = IrAbsence.Undefined) : IrExpression(Absent);

    // Whether the value is absent, either way: `x == null`, `??`, `?.`, and
    // `!o` on a nullable object. A number or boolean never is.
    public sealed record IsNull(IrExpression Value) : IrExpression(IrType.Boolean);

    // Whether the value is this one of the two absent values: `x === null` or
    // `x === undefined`.
    public sealed record IsAbsence(IrExpression Value, IrAbsence Which) : IrExpression(IrType.Boolean);

    // A value already known to be absent, as an absent value of another
    // nullable type. It stays the one it was. What a conversion writes for its
    // operand's absent value is this and never a new Null, which would turn
    // `null` into `undefined`. A value that is not absent must not reach it:
    // nothing converts or checks one here.
    public sealed record AbsentAs(IrExpression Value, IrType Carrier) : IrExpression(Carrier);

    // Whether the value holds a value of the member type, tested at run time:
    // a number, boolean or string (`typeof`), an instance of a class or a
    // class derived from it (`instanceof`), or a closure callable through the
    // function type (VM-LAYOUT-010(5)). Null holds none of them unless the
    // member type is nullable.
    public sealed record HasType(IrExpression Value, IrType Member) : IrExpression(IrType.Boolean);

    // Whether `typeof value` is the kind, for any carrier, `unknown`'s
    // included: no member list is needed. A function is a closure of one of
    // the program's function types; an object is any other reference that is
    // not a string or a boxed scalar. Null is none of them: what `typeof`
    // gives for the absent value is the frontend's choice (IsNull).
    public sealed record TypeOf(IrExpression Value, IrTypeOfKind Kind) : IrExpression(IrType.Boolean);

    // Union construction: the value in a wider carrier. A number or boolean
    // enters Object in its scalar box; a reference keeps its identity; a
    // value enters its own type's nullable form, or a base class's, and a
    // function value a function type it is callable through, the same closure
    // (Ir/FunctionVariance.cs).
    public sealed record Inject(IrExpression Value, IrType Carrier) : IrExpression(Carrier);

    // The checked narrowing: the value as the narrower target type, or a
    // trap. It serves `x!`, `as` to a narrower type, a checked type
    // predicate, and the read of a narrowed value alike, since the profile
    // never trusts a narrowing. Null traps NullDeref unless the target is
    // nullable; a value of another member traps TypeMismatch (the VM's cast).
    public sealed record Narrow(IrExpression Value, IrType Target) : IrExpression(Target)
    {
        // The message of the NullDeref trap, when the frontend supplies its own (Ir/Witnesses.cs);
        // null, the backend's, which names the target type in TypeScript's terms.
        public string? NullMessage { get; init; }
    }

    // Evaluates Value once into Target, then Body, whose value this is: how
    // `a ?? b`, `a?.b` and `typeof a` read their operand once.
    public sealed record Let(IrLocal Target, IrExpression Value, IrExpression Body) : IrExpression(Body.Type);
}

// Which of the two absent values.
public enum IrAbsence : byte
{
    Undefined,
    Null,
}

// The answers of `typeof` that IrExpression.TypeOf tests; "undefined" is
// IsNull, and "bigint" and "symbol" have no values in the profile.
public enum IrTypeOfKind : byte
{
    BigInt,
    Number,
    String,
    Boolean,
    Function,
    Object,
}
