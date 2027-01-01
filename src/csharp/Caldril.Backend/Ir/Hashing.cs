namespace Caldril.Backend.Ir;

// A hash that agrees with equality, for keyed collections a frontend builds in IR, such as the
// TypeScript runtime library's Map and Set (engineering/typescript-evolution/phase-3/
// 29-map-and-set.html).
public abstract partial record IrExpression
{
    // An integer Number from -2^31 to 2^31 - 1 that agrees with Binary Equal on the value's
    // type: two values Equal finds equal hash alike, -0 and 0 included, and so does every NaN,
    // which Equal never finds equal, so that a collection may treat NaN as one key. A number or
    // boolean hashes by its value, in its own type or boxed in an Object carrier; a string by
    // its content; the absent value as itself; any other reference by identity, an interface
    // value by the object it addresses. It is @hash_builtin's hash (INTRINSIC-CORE-009):
    // deterministic, with no per-process seed, and the same on every VM; the hash function
    // itself is not part of the contract. A value of a type parameter is refused: its
    // instantiation may box a number where Equal compares the value.
    public sealed record SameValueHash(IrExpression Value) : IrExpression(IrType.Number);
}
