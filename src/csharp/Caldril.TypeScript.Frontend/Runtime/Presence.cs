using Caldril.Backend.Ir;

namespace Caldril.TypeScript.Runtime;

// What a producer gives when it finds nothing.
public enum PresenceMiss : byte
{
    // Undefined: `at`, `find`, `findLast`, `pop`, `shift`, `Map.get`, a dictionary read
    // whose value type includes undefined, a regular expression's match and capture reads.
    Absent,
    // No result: the producer traps, as a read outside an array does (profile Q2). `pop()!` and
    // `shift()!` trap on an empty array, and a dictionary read whose value type has no
    // undefined traps on a missing key.
    Trap,
}

// The one place where a runtime producer that can find nothing decides its result: the
// result's carrier, the value of a miss and the value of a hit. A miss is undefined and a hit
// is the element as it is stored, null included. A producer in a runtime-library module
// (`String.at`, the regular expression reads) makes its miss itself; its call takes the
// carrier from here.
public readonly record struct Presence(PresenceMiss Miss)
{
    public static Presence OrAbsent => new(PresenceMiss.Absent);
    public static Presence OrTrap => new(PresenceMiss.Trap);

    // The result's carrier for an element carried as `element`: the element's own carrier when
    // a miss traps, or else the carrier of `T | undefined`, the element's nullable form or a
    // nullable Object holding the box of a number or boolean (Ir/Unions.cs).
    public IrType Carrier(IrType element) =>
        Miss == PresenceMiss.Trap ? element
        : element.IsNullable ? element : element.IsReference ? element.OrNull() : IrType.Object.OrNull();

    // The value of a miss, in the result's carrier.
    public IrExpression Missing(IrType carrier) =>
        Miss == PresenceMiss.Absent
            ? new IrExpression.Null(carrier)
            : throw new InvalidOperationException("A producer whose miss traps has no value for a miss.");

    // The value of a hit, in the result's carrier.
    public static IrExpression Found(IrExpression value, IrType carrier) =>
        value.Type == carrier ? value : new IrExpression.Inject(value, carrier);
}
