namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    // Every finite binary64 is an integer multiple of 2^-1074. Sum those
    // integers exactly and round once, including at the overflow boundary.
    private double SumPrecise(object? source)
    {
        var cursor = Open(source);
        BigInteger sum = 0;
        bool minusZero = true;
        double special = 0;
        long count = 0;
        try
        {
            foreach (var item in cursor.All())
            {
                if (count++ >= 9007199254740991L) throw Fail("Too many values", "RangeError");
                if (item is not double n) throw Fail("Expected a number");
                if (!double.IsFinite(n)) { special += n; continue; }
                if (n == 0 && double.IsNegative(n)) continue;
                minusZero = false;
                ulong bits = BitConverter.DoubleToUInt64Bits(n);
                int exponent = (int)(bits >> 52 & 2047);
                const ulong unit = 1UL << 52;
                BigInteger magnitude = bits & (unit - 1);
                if (exponent != 0) magnitude = (magnitude + unit) << (exponent - 1);
                sum += n < 0 ? -magnitude : magnitude;
            }
        }
        catch (Thrown) { CloseAll([cursor], true); throw; }
        if (special != 0) return special;
        if (minusZero) return -0d;
        var absolute = BigInteger.Abs(sum);
        int shift = Math.Max(0, (int)absolute.GetBitLength() - 53);
        var significand = absolute >> shift;
        if (shift > 0)
        {
            var remainder = absolute - (significand << shift);
            var half = BigInteger.One << (shift - 1);
            if (remainder > half || remainder == half && !significand.IsEven) significand++;
        }
        return Math.ScaleB((double)significand * sum.Sign, shift - 1074);
    }
}
