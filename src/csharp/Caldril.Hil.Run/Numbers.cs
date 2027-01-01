namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private RandomNumbers? firstStream;
    private static readonly string Digits = "0123456789abcdefghijklmnopqrstuvwxyz";

    private static string FormatInteger(BigInteger n, int radix)
    {
        if (n.IsZero) return "0";
        var value = BigInteger.Abs(n);
        List<char> chars = [];
        while (value > 0)
        {
            value = BigInteger.DivRem(value, radix, out var digit);
            chars.Add(Digits[(int)digit]);
        }
        if (n.Sign < 0) chars.Add('-');
        chars.Reverse();
        return new string([.. chars]);
    }
    private static double ParseInteger(string text, int radix)
    {
        var s = text.TrimStart(Spaces);
        bool negative = s.StartsWith('-');
        if (negative || s.StartsWith('+')) s = s[1..];
        if (radix is 0 or 16 && s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) { s = s[2..]; radix = 16; }
        if (radix == 0) radix = 10;
        if (radix is < 2 or > 36) return double.NaN;
        var n = BigInteger.Zero;
        int i = 0;
        foreach (char c in s)
        {
            int d = char.IsAscii(c) ? Digits.IndexOf(char.ToLowerInvariant(c)) : -1;
            if (d < 0 || d >= radix) break;
            n = n * radix + d;
            i++;
        }
        return i == 0 ? double.NaN : negative ? -Rounded(n) : Rounded(n);
    }
    // The nearest number. .NET's own conversion cuts off what does not fit.
    private static double Rounded(BigInteger n) => BigInteger.Abs(n) <= 1L << 53 ? (double)n : double.Parse(n.ToString(InvariantCulture), InvariantCulture);

    private static double ParseFloat(string text)
    {
        var s = text.TrimStart(Spaces);
        int i = s.StartsWith('+') || s.StartsWith('-') ? 1 : 0;
        if (s.AsSpan(i).StartsWith("Infinity", StringComparison.Ordinal)) return Number(s[..(i + 8)]);
        int Advance(int pos)
        {
            while (pos < s.Length && char.IsAsciiDigit(s[pos])) pos++;
            return pos;
        }
        i = Advance(i);
        if (i < s.Length && s[i] == '.') i = Advance(i + 1);
        if (i < s.Length && s[i] is 'e' or 'E')
        {
            int exponent = i + 1;
            if (exponent < s.Length && s[exponent] is '-' or '+') exponent++;
            if (Advance(exponent) > exponent) i = Advance(exponent);
        }
        return i == 0 ? double.NaN : Number(s[..i]);
    }

    private string Fixed(double n, long places)
    {
        if (places is < 0 or > 100) throw Fail("Invalid fraction digits", "RangeError");
        if (!double.IsFinite(n) || Math.Abs(n) >= 1e21) return DecimalText(n);
        // Scale the exact binary fraction, then round a tie away from zero.
        int power = Math.Max(-1074, Math.ILogB(Math.Abs(n)) - 52);
        BigInteger units = n == 0 ? 0 : new BigInteger(Math.ScaleB(Math.Abs(n), -power)) * BigInteger.Pow(10, (int)places);
        if (power < 0) units += BigInteger.One << (-power - 1);
        string digits = (units << power).ToString(InvariantCulture).PadLeft((int)places + 1, '0');
        return (n < 0 ? "-" : "") + (places == 0 ? digits : digits.Insert(digits.Length - (int)places, "."));
    }

    private void Numbers()
    {
        var number = Require(Get(global, "Number"));
        Data(number, "MAX_VALUE", double.MaxValue, A.None);
        Data(number, "MIN_VALUE", double.Epsilon, A.None);
        Data(number, "EPSILON", Math.ScaleB(1, -52), A.None);
        Data(number, "MAX_SAFE_INTEGER", 9007199254740991d, A.None);
        Data(number, "MIN_SAFE_INTEGER", -9007199254740991d, A.None);
        Data(number, "NaN", double.NaN, A.None);
        Data(number, "POSITIVE_INFINITY", double.PositiveInfinity, A.None);
        Data(number, "NEGATIVE_INFINITY", double.NegativeInfinity, A.None);
        Fn(number, "isInteger", 1, (_, a) => Arg(a) is double d && double.IsInteger(d));
        Fn(number, "isSafeInteger", 1, (_, a) => Arg(a) is double d && double.IsInteger(d) && Math.Abs(d) <= 9007199254740991d);
        Fn(number, "isFinite", 1, (_, a) => Arg(a) is double d && double.IsFinite(d));
        Fn(number, "isNaN", 1, (_, a) => Arg(a) is double.NaN);
        Fn(global, "isFinite", 1, (_, a) => double.IsFinite(Num(Arg(a))));
        Fn(global, "isNaN", 1, (_, a) => double.IsNaN(Num(Arg(a))));
        Fn(global, "parseInt", 2, (_, a) => ParseInteger(Str(Arg(a)), (int)UInt(Num(Arg(a, 1)))));
        Fn(global, "parseFloat", 1, (_, a) => ParseFloat(Str(Arg(a))));
        Data(number, "parseInt", Get(global, "parseInt"));
        Data(number, "parseFloat", Get(global, "parseFloat"));
        var proto = prototypes["Number"];
        double ThisNumber(object? x) => (x is Obj o ? boxes.GetValueOrDefault(o) : x) is double d ? d : throw Fail("Expected Number");
        Fn(proto, "toFixed", 1, (x, a) => Fixed(ThisNumber(x), Int(Arg(a))));
        Fn(proto, "toPrecision", 1, (x, a) => Significant(ThisNumber(x), Arg(a), false));
        Fn(proto, "toExponential", 1, (x, a) => Significant(ThisNumber(x), Arg(a), true));
        foreach (var name in new[] { "Number", "BigInt" })
        {
            var valueOf = Get(prototypes[name], "valueOf");
            Fn(prototypes[name], "toLocaleString", 0, (x, a) =>
            {
                var value = Call(valueOf, x);
                return FormatValue(PrepareFormat("NumberFormat", Arg(a), Arg(a, 1)), [value], false);
            });
            Fn(prototypes[name], "toString", name == "BigInt" ? 0 : 1, (x, a) =>
            {
                var value = Call(valueOf, x);
                long radix = Arg(a) == U ? 10 : Int(a[0]);
                if (radix is < 2 or > 36) throw Fail("Invalid radix", "RangeError");
                if (radix == 10) return Str(value);
                if (value is BigInteger n) return FormatInteger(n, (int)radix);
                return RadixText((double)value!, (int)radix);
            });
        }
        var big = Require(Get(global, "BigInt"));
        foreach (var name in new[] { "asIntN", "asUintN" })
            Fn(big, name, 2, (_, a) =>
            {
                long bits = ToIndex(Arg(a));
                var value = Primitive(Arg(a, 1), "number");
                if (value is double) throw Fail("Expected BigInt");
                var x = (BigInteger)Call(big, U, value)!;
                if (bits > x.GetBitLength() && (name == "asIntN" || x.Sign >= 0)) return x;
                if (bits > int.MaxValue) throw Fail("BigInt too large", "RangeError");
                Tick(bits / 8);
                var size = BigInteger.One << (int)bits;
                var result = x & (size - 1);
                return name == "asIntN" && result * 2 >= size ? result - size : result;
            });
        Maths();
    }

    private void Maths()
    {
        var math = Create();
        Data(global, "Math", math);
        Data(math, Sym("toStringTag"), "Math", A.Configurable);
        foreach (var (name, value) in new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["PI"] = Math.PI, ["E"] = Math.E, ["LN10"] = Ieee754.Log(10), ["LN2"] = Ieee754.Log(2),
            ["LOG2E"] = Ieee754.Log2(Math.E), ["LOG10E"] = Ieee754.Log10(Math.E), ["SQRT2"] = Math.Sqrt(2), ["SQRT1_2"] = Math.Sqrt(0.5)
        }) Data(math, name, value, A.None);
        foreach (var (name, fn) in new Dictionary<string, Func<double, double>>(StringComparer.Ordinal)
        {
            ["abs"] = Math.Abs, ["floor"] = Math.Floor, ["ceil"] = Math.Ceiling, ["trunc"] = Math.Truncate,
            ["round"] = n => n % 1 >= 0.5 || n % 1 is >= -0.5 and < 0 ? Math.Ceiling(n) : Math.Floor(n),
            ["sign"] = n => double.IsNaN(n) || n == 0 ? n : Math.Sign(n),
            ["sqrt"] = Math.Sqrt, ["cbrt"] = Ieee754.Cbrt, ["sin"] = Ieee754.Sin, ["cos"] = Ieee754.Cos, ["tan"] = Ieee754.Tan,
            ["asin"] = Ieee754.Asin, ["acos"] = Ieee754.Acos, ["atan"] = Ieee754.Atan, ["log"] = Ieee754.Log, ["log2"] = Ieee754.Log2,
            ["log10"] = Ieee754.Log10, ["exp"] = Ieee754.Exp, ["fround"] = n => (float)n, ["clz32"] = n => BitOperations.LeadingZeroCount(UInt(n)),
            ["sinh"] = Ieee754.Sinh, ["cosh"] = Ieee754.Cosh, ["tanh"] = Ieee754.Tanh, ["asinh"] = Ieee754.Asinh, ["acosh"] = Ieee754.Acosh,
            ["atanh"] = Ieee754.Atanh, ["log1p"] = Ieee754.Log1p, ["expm1"] = Ieee754.Expm1
        }) Fn(math, name, 1, (_, a) => fn(Num(Arg(a))));
        Fn(math, "f16round", 1, (_, a) => (double)(Half)Num(Arg(a)));
        Fn(math, "sumPrecise", 1, (_, a) => SumPrecise(Arg(a)));
        Fn(math, "max", 2, (_, a) => a.Select(Num).Aggregate(double.NegativeInfinity, Math.Max));
        Fn(math, "min", 2, (_, a) => a.Select(Num).Aggregate(double.PositiveInfinity, Math.Min));
        Fn(math, "hypot", 2, (_, a) => Hypot([.. a.Select(Num)]));
        Fn(math, "atan2", 2, (_, a) => Ieee754.Atan2(Num(Arg(a)), Num(Arg(a, 1))));
        Fn(math, "pow", 2, (_, a) => Binary("**", Num(Arg(a)), Num(Arg(a, 1))));
        Fn(math, "imul", 2, (_, a) => (double)(int)(UInt(Num(Arg(a))) * UInt(Num(Arg(a, 1)))));
        // ECMA-262 21.3.2.28. Each realm gets its own sequence.
        var random = firstStream is null
            ? firstStream = new RandomNumbers((host ?? new Host()).Seed)
            : new RandomNumbers(firstStream.NextSeed());
        Fn(math, "random", 0, (_, _) => random.Next());
    }

    // The values are divided by the largest, so that no square overflows or vanishes, and the sum is compensated (Kahan): what the VM's
    // library does, to the last bit.
    private static double Hypot(double[] values)
    {
        if (values.Any(double.IsInfinity)) return double.PositiveInfinity;
        if (values.Any(double.IsNaN)) return double.NaN;
        var scale = values.Select(Math.Abs).DefaultIfEmpty().Max();
        if (scale == 0) return 0;
        var (sum, correction) = (0d, 0d);
        foreach (var value in values)
        {
            var part = value / scale;
            var adjusted = part * part - correction;
            var next = sum + adjusted;
            correction = next - sum - adjusted;
            sum = next;
        }
        return Math.Sqrt(sum) * scale;
    }
}
