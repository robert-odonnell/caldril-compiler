namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private object? Constant(Operand.Constant c) => c.Kinds switch
    {
        Kinds.Undefined => U, Kinds.Null => null, Kinds.Boolean => c.Text == "true",
        Kinds.String => new JsonReader(this, c.Text).String(),
        Kinds.BigInt => Integer(c.Text[..^1]) ?? throw new Stop("Invalid bigint"),
        Kinds.Number => Number(c.Text),
        _ => throw new Stop("Unknown literal " + c.Text)
    };

    private bool Truth(object? x) => !Absent(x) && !(x is Obj html && undetectable.ContainsKey(html)) && x switch
    {
        bool b => b, double n => n != 0 && !double.IsNaN(n), BigInteger n => !n.IsZero,
        string s => s.Length != 0, _ => true
    };

    private string TypeOf(object? x) => x switch
    {
        Obj o when undetectable.ContainsKey(o) => "undefined", string => "string", bool => "boolean", double => "number", BigInteger => "bigint",
        Symbol => "symbol", _ when x == U => "undefined", _ => Callable(x) ? "function" : "object"
    };

    private object? Primitive(object? x, string hint = "default")
    {
        if (x is not Obj o) return x;
        var exotic = Get(o, Sym("toPrimitive"));
        if (!Absent(exotic))
        {
            var converted = Call(exotic, o, hint);
            return converted is Obj ? throw Fail("Expected a primitive") : converted;
        }
        return OrdinaryPrimitive(o, hint);
    }

    private object? OrdinaryPrimitive(Obj o, string hint)
    {
        string first = hint == "string" ? "toString" : "valueOf";
        foreach (string name in new[] { first, first == "toString" ? "valueOf" : "toString" })
        {
            var method = Get(o, name);
            if (!Callable(method)) continue;
            var result = Call(method, o);
            if (result is not Obj) return result;
        }
        throw Fail("Cannot convert object to primitive value");
    }

    private string Str(object? value) => Primitive(value, "string") switch
    {
        null => "null", bool b => b ? "true" : "false", string s => s, double d => DecimalText(d),
        BigInteger n => n.ToString(InvariantCulture), Symbol => throw Fail("Cannot convert a Symbol to a string"),
        _ => "undefined"
    };

    internal static string DecimalText(double n)
    {
        if (n == 0) return "0";
        if (n < 0) return "-" + DecimalText(-n);
        string s = n.ToString("R", InvariantCulture);
        int i = s.IndexOf('E');
        if (i < 0) return s;
        int exponent = int.Parse(s.AsSpan(i + 1), InvariantCulture);
        if (exponent is < -6 or >= 21) return s[..i] + "e" + (exponent < 0 ? "" : "+") + Index(exponent);
        string digits = s[..i].Replace(".", "", StringComparison.Ordinal);
        int point = exponent + 1;
        return point <= 0 ? "0." + new string('0', -point) + digits :
            point >= digits.Length ? digits.PadRight(point, '0') : digits.Insert(point, ".");
    }

    internal const string White = " \t\r\n\v\f\u00a0\ufeff\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200a\u2028\u2029\u202f\u205f\u3000";
    private static readonly char[] Spaces = White.ToCharArray();
    private static int Radix(string s) => s.Length >= 2 && s[0] == '0' ? s[1] switch
    {
        'b' or 'B' => 2, 'o' or 'O' => 8, 'x' or 'X' => 16, _ => 10
    } : 10;
    private static BigInteger? Integer(string s)
    {
        s = s.Trim(Spaces);
        if (s.Length == 0) return BigInteger.Zero;
        int radix = Radix(s);
        if (radix == 10) return BigInteger.TryParse(s, NumberStyles.AllowLeadingSign, InvariantCulture, out var n) ? n : null;
        if (s.Length == 2) return null;
        BigInteger result = 0;
        foreach (char c in s.AsSpan(2))
        {
            int d = "0123456789abcdef".IndexOf(char.ToLowerInvariant(c));
            if (d < 0 || d >= radix) return null;
            result = result * radix + d;
        }
        return result;
    }

    private static double Number(string s)
    {
        s = s.Trim(Spaces);
        if (s.Length == 0) return 0;
        if (s is "Infinity" or "+Infinity") return double.PositiveInfinity;
        if (s == "-Infinity") return double.NegativeInfinity;
        if (Radix(s) != 10) return Integer(s) is { } n ? Rounded(n) : double.NaN;
        return s.All(c => char.IsAsciiDigit(c) || c is '.' or '-' or '+' or 'E' or 'e') &&
            double.TryParse(s, NumberStyles.Float, InvariantCulture, out double d) ? d : double.NaN;
    }

    private double Num(object? value) => Primitive(value, "number") switch
    {
        null => 0, bool b => b ? 1 : 0, string s => Number(s), double d => d,
        BigInteger or Symbol => throw Fail("Cannot convert to number"), _ => double.NaN
    };
    private static uint UInt(double d) => double.IsFinite(d) ? (uint)(long)(Math.Truncate(d) % 4294967296d) : 0;
    private object Numeric(object? x)
    {
        var p = Primitive(x, "number");
        return p is BigInteger b ? b : (object)Num(p);
    }
    private static bool Same(object? x, object? y) => x is double a && y is double b ? a == b : Equals(x, y);
    private bool Loose(object? x, object? y)
    {
        if (Absent(x) || Absent(y)) return (Absent(x) || x is Obj left && undetectable.ContainsKey(left)) && (Absent(y) || y is Obj right && undetectable.ContainsKey(right));
        if (x is Obj && y is Obj) return x == y;
        if (x is bool) return Loose(Num(x), y);
        if (y is bool) return Loose(x, Num(y));
        if (x is Obj) return Loose(Primitive(x), y);
        if (y is Obj) return Loose(x, Primitive(y));
        if (x is string && y is string || x is Symbol || y is Symbol) return Same(x, y);
        return Compare(x, y) == 0;
    }

    private int? Compare(object? x, object? y)
    {
        var a = Primitive(x, "number");
        var b = Primitive(y, "number");
        if (a is string s && b is string t) return string.CompareOrdinal(s, t);
        if (a is BigInteger && b is string right) b = Integer(right) ?? (object)double.NaN;
        if (b is BigInteger && a is string left) a = Integer(left) ?? (object)double.NaN;
        a = Numeric(a);
        b = Numeric(b);
        if (a is double.NaN || b is double.NaN) return null;
        if (a is BigInteger m) return b is BigInteger n ? m.CompareTo(n) : Mixed(m, (double)b);
        return b is BigInteger k ? -Mixed(k, (double)a) : ((double)a).CompareTo((double)b);

        static int Mixed(BigInteger n, double d)
        {
            if (!double.IsFinite(d)) return -Math.Sign(d);
            int c = n.CompareTo(new BigInteger(d));
            return c != 0 ? c : -Math.Sign(d % 1);
        }
    }

    private object Unary(string op, object? x) => op switch
    {
        "!" => !Truth(x), "+" => Num(x),
        _ => Numeric(x) switch
        {
            BigInteger b => op == "-" ? -b : ~b,
            double d => op == "-" ? -d : (double)~(int)UInt(d),
            _ => throw new InvalidOperationException()
        }
    };

    private object Binary(string op, object? x, object? y)
    {
        if (op is "<" or "<=" or ">" or ">=")
        {
            int? c = Compare(x, y);
            return op switch { "<" => c < 0, ">" => c > 0, "<=" => c <= 0, _ => c >= 0 };
        }
        if (op == "+")
        {
            x = Primitive(x);
            y = Primitive(y);
            if (x is string || y is string) return Str(x) + Str(y);
        }
        x = Numeric(x);
        y = Numeric(y);
        if (x is BigInteger m && y is BigInteger n)
        {
            if (op is "/" or "%" && n.IsZero) throw Fail("Division by zero.", "RangeError");
            if (op == "**" && n.Sign < 0) throw Fail("A bigint exponent must not be negative.", "RangeError");
            if (op is "**" or "<<" or ">>" && BigInteger.Abs(n) > 1000000) throw new Stop("Bigint limit");
            if (op == "**") Tick(m.GetByteCount() * (long)n);
            return op switch
            {
                "+" => m + n, "-" => m - n, "*" => m * n, "/" => m / n, "%" => m % n, "**" => BigInteger.Pow(m, (int)n),
                "&" => m & n, "|" => m | n, "^" => m ^ n, "<<" => m << (int)n, ">>" => m >> (int)n,
                _ => throw Fail("Invalid bigint operator")
            };
        }
        if (x is not double a || y is not double b) throw Fail("Cannot mix BigInt and Number");
        int i = (int)UInt(a), j = (int)UInt(b);
        return op switch
        {
            "+" => a + b, "-" => a - b, "*" => a * b, "/" => a / b, "%" => a % b,
            "**" => Math.Abs(a) == 1 && !double.IsFinite(b) ? double.NaN : Ieee754.Pow(a, b),
            "&" => (double)(i & j), "|" => (double)(i | j), "^" => (double)(i ^ j),
            "<<" => (double)(i << j), ">>" => (double)(i >> j), ">>>" => (double)(uint)(i >>> j),
            _ => throw new Stop("Unknown operator " + op)
        };
    }
}
