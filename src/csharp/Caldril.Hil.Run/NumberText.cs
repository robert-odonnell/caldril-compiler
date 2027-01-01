namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    // Express a finite magnitude in units of half the least subnormal.
    private static BigInteger Units(double n)
    {
        if (n == 0) return 0;
        int exponent = Math.Max(-1074, Math.ILogB(n) - 52);
        return new BigInteger(Math.ScaleB(n, -exponent)) << (1075 + exponent);
    }

    private static string RadixText(double number, int radix)
    {
        if (number == 0 || !double.IsFinite(number)) return DecimalText(number);
        var x = Math.Abs(number);
        var value = Units(x);
        var lower = (Units(Math.BitDecrement(x)) + value) / 2;
        var upper = ((x == double.MaxValue ? BigInteger.One << 2099 : Units(Math.BitIncrement(x))) + value) / 2;
        bool even = (BitConverter.DoubleToInt64Bits(x) & 1) == 0;
        var scale = BigInteger.One << 1075;
        int places = 0;
        while (scale * radix <= value) { scale *= radix; places--; }
        // Stop at the first digit count whose rounding interval contains x.
        while (true)
        {
            var floor = BigInteger.DivRem(value, scale, out var rem);
            var down = value - rem;
            var up = down + scale;
            bool left = down > lower || even && down == lower;
            bool right = up < upper || even && up == upper;
            if (left || right)
            {
                if (!left || right && (2 * rem > scale || 2 * rem == scale && !floor.IsEven)) floor++;
                string digits = FormatInteger(floor, radix);
                if (places < 0) digits += new string('0', -places);
                if (places > 0)
                {
                    digits = digits.PadLeft(places + 1, '0');
                    digits = digits.Insert(digits.Length - places, ".");
                }
                return (number < 0 ? "-" : "") + digits;
            }
            value *= radix;
            upper *= radix;
            lower *= radix;
            places++;
        }
    }

    private string Significant(double number, object? digits, bool exponential)
    {
        if (digits == U && !exponential) return DecimalText(number);
        long requested = Int(digits);
        if (!double.IsFinite(number)) return DecimalText(number);
        if (requested < (exponential ? 0 : 1) || requested > 100) throw Fail("Invalid precision", "RangeError");
        double x = Math.Abs(number);
        var parts = x.ToString("R", InvariantCulture).Split('E');
        string raw = parts[0].Replace(".", "", StringComparison.Ordinal);
        int point = parts[0].IndexOf('.');
        int power = (parts.Length == 1 ? 0 : int.Parse(parts[1], InvariantCulture))
            + (point < 0 ? raw.Length : point) - 1;
        if (x != 0)
        {
            power -= raw.Length - raw.TrimStart('0').Length;
            raw = raw.Trim('0');
        }
        int precision = (int)requested + (exponential ? 1 : 0);
        if (digits != U)
        {
            var n = Units(x);
            var d = BigInteger.One << 1075;
            int shift = precision - power - 1;
            if (shift >= 0) n *= BigInteger.Pow(10, shift);
            else d *= BigInteger.Pow(10, -shift);
            if (x != 0 && n < d * BigInteger.Pow(10, precision - 1)) { n *= 10; power--; }
            var rounded = (n * 2 + d) / (2 * d);
            raw = rounded.ToString(InvariantCulture).PadLeft(precision, '0');
            if (raw.Length > precision) { power++; raw = raw[..precision]; }
        }
        string sign = number < 0 ? "-" : "";
        if (exponential || power < -6 || power >= precision)
            return sign + (raw.Length > 1 ? raw.Insert(1, ".") : raw) + "e" + (power < 0 ? "" : "+") + Index(power);
        if (power < 0) return sign + "0." + new string('0', -1 - power) + raw;
        return sign + (power + 1 == raw.Length ? raw : raw.Insert(power + 1, "."));
    }
}
