using Caldril.Backend.Ir;
using Caldril.Bytecode;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Runtime;

// `a.length = n` (phase-3/14, item 18; 19-runtime-library-start.md): a length up to the current
// one truncates the array in place, through the VM's truncate (INTRINSIC-ARRAY-009), so every alias
// sees the shorter array. A longer one is refused: JavaScript grows the array
// with holes, and the profile's arrays are dense (03-profile.md section 5), so it traps
// (InvalidArray), naming what to write instead.
public sealed partial class RuntimeLibrary
{
    // The largest array length, 2^32 - 1.
    private const double MaximumArrayLength = 4294967295;

    private const string InvalidLengthMessage = "Invalid array length: use a whole number that is not negative.";

    // The message of the trap for a length beyond the current one.
    public const string ArrayGrowthMessage =
        "an array's length cannot grow by assignment in this profile: arrays are dense, so append elements with 'push' (a fill value pushed in a loop, for example)";

    private static IrExpression InvalidDenseLength(IrExpression length) =>
        Or(Ne(Trunc(length), length), Or(Lt(length, Num(0)), Gt(length, Num(int.MaxValue))));

    // a.length = length. A length that is not an integer from 0 to 2^32 - 1 fails with
    // a RangeError, which a program can catch; one beyond the current length traps.
    public IrExpression ArraySetLength(IrExpression array, IrExpression length) =>
        Invoke(Name("Array.setLength", RequireArray(array.Type)), IrType.Void, [array, length], f =>
        {
            var a = f.Parameter("a", array.Type);
            var n = f.Parameter("length", IrType.Number);
            return
            [
                If(Or(Or(Ne(Trunc(Get(n)), Get(n)), Lt(Get(n), Num(0))), Gt(Get(n), Num(MaximumArrayLength))),
                    FailRange(InvalidLengthMessage)),
                If(Gt(Get(n), Length(Get(a))), new IrStatement.Trap(TrapCode.InvalidArray, ArrayGrowthMessage)),
                Do(new IrExpression.ArrayTruncate(Get(a), Get(n))),
            ];
        });
}
