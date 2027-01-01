using System.Text;

namespace Caldril.Hil.Run.Tests;

public sealed class MathFixture
{
    [Fact]
    public void MatchesPortableBlocks()
    {
        using var data = new BinaryReader(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "math.bin")));
        string Text() => Encoding.ASCII.GetString(data.ReadBytes(data.ReadInt32()));
        Assert.Equal("RILLF641", Encoding.ASCII.GetString(data.ReadBytes(8)));
        Assert.Equal("Caldril ieee754", Text());
        int block = data.ReadInt32();
        var inputs = new double[data.ReadInt32()];
        for (int i = 0; i < inputs.Length; i++) inputs[i] = data.ReadDouble();
        var powers = new (double X, double Y)[data.ReadInt32()];
        for (int i = 0; i < powers.Length; i++) powers[i] = (data.ReadDouble(), data.ReadDouble());
        int sections = data.ReadInt32();
        Assert.Equal(28, sections);
        List<string> failures = [];
        for (int section = 0; section < sections; section++)
        {
            string name = Text();
            int count = data.ReadInt32(), blocks = data.ReadInt32();
            Assert.Equal(name == "pow" ? powers.Length : inputs.Length, count);
            Assert.Equal((count + block - 1) / block, blocks);
            int wrong = 0, first = -1;
            for (int start = 0; start < count; start += block)
            {
                ulong hash = 0xcbf29ce484222325;
                void Add(byte b) => hash = unchecked((hash ^ b) * 0x100000001b3);
                for (int i = start; i < Math.Min(count, start + block); i++)
                {
                    double x = inputs[i], y = inputs[(i * 7919 + 13) % inputs.Length];
                    if (name == "number-to-string")
                    {
                        foreach (char c in Machine.DecimalText(x)) Add((byte)c);
                        Add(255);
                        continue;
                    }
                    var result = name switch
                    {
                        "atan2" => Ieee754.Atan2(x, y), "fmod" => x % y,
                        "pow" => Ieee754.Pow(powers[i].X, powers[i].Y),
                        _ => Unary(name, x)
                    };
                    // The fixture folds every NaN payload to one quiet NaN.
                    ulong bits = double.IsNaN(result) ? 0x7ff8000000000000 : BitConverter.DoubleToUInt64Bits(result);
                    for (int j = 0; j < 8; j++) Add((byte)(bits >> (8 * j)));
                }
                if (data.ReadUInt64() != hash && wrong++ == 0) first = start;
            }
            if (wrong != 0) failures.Add($"{name} differs in {wrong} blocks starting at {first}");
        }
        Assert.Equal(data.BaseStream.Length, data.BaseStream.Position);
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    private static double Unary(string name, double x) => name switch
    {
        "sin" => Ieee754.Sin(x), "cos" => Ieee754.Cos(x), "tan" => Ieee754.Tan(x),
        "asin" => Ieee754.Asin(x), "acos" => Ieee754.Acos(x), "atan" => Ieee754.Atan(x),
        "exp" => Ieee754.Exp(x), "expm1" => Ieee754.Expm1(x), "cbrt" => Ieee754.Cbrt(x),
        "log" => Ieee754.Log(x), "log2" => Ieee754.Log2(x), "log10" => Ieee754.Log10(x), "log1p" => Ieee754.Log1p(x),
        "sinh" => Ieee754.Sinh(x), "cosh" => Ieee754.Cosh(x), "tanh" => Ieee754.Tanh(x),
        "asinh" => Ieee754.Asinh(x), "acosh" => Ieee754.Acosh(x), "atanh" => Ieee754.Atanh(x),
        "sqrt" => Math.Sqrt(x), "floor" => Math.Floor(x), "ceil" => Math.Ceiling(x), "trunc" => Math.Truncate(x),
        // The portable operation rounds away from zero. ECMAScript Math.round rounds ties upward.
        "round" => Math.Round(x, MidpointRounding.AwayFromZero),
        _ => throw new InvalidDataException(name)
    };
}
