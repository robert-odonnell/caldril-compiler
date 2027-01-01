namespace Caldril.Hil.Run;

// See LICENSE in this directory. The VM and the interpreter must perform
// the same operations on both halves of a binary64, including signed zero.
internal static partial class Ieee754
{
    private static int High(double x) => (int)(BitConverter.DoubleToUInt64Bits(x) >> 32);
    private static uint Low(double x) => (uint)BitConverter.DoubleToUInt64Bits(x);
    private static double Words(long high, long low) => BitConverter.UInt64BitsToDouble((ulong)high << 32 | (uint)low);
    private static double Divide(double x, double y) => x / y;
}
