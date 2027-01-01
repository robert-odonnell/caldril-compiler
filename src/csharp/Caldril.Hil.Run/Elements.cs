namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private static object ReadBytes(BufferView view, int offset, string kind, int width, bool little)
    {
        if (view.Block.Shared)
        {
            lock (view.Block) return ReadElement(view, offset, kind, width, little);
        }
        return ReadElement(view, offset, kind, width, little);
    }

    private static object ReadElement(BufferView view, int offset, string kind, int width, bool little)
    {
        ulong bits = 0;
        for (int i = 0; i < width; i++)
            bits |= (ulong)view.Block.Bytes[view.Start + offset + (little ? i : width - 1 - i)] << (8 * i);
        return kind switch
        {
            "Float16" => (double)BitConverter.UInt16BitsToHalf((ushort)bits),
            "Float64" => BitConverter.UInt64BitsToDouble(bits), "Float32" => (double)BitConverter.UInt32BitsToSingle((uint)bits),
            "BigInt64" => new BigInteger((long)bits), "BigUint64" => new BigInteger(bits),
            "Int32" => (double)(int)bits, "Int16" => (double)(short)bits, "Int8" => (double)(sbyte)bits,
            _ => (double)bits
        };
    }

    private ulong Bits(string kind, object? value)
    {
        if (kind.StartsWith("Big", StringComparison.Ordinal))
        {
            var x = Primitive(value, "number");
            var integer = x switch
            {
                BigInteger b => b,
                bool b => b ? BigInteger.One : BigInteger.Zero,
                string s => Integer(s) ?? throw Fail("Invalid integer", "SyntaxError"),
                _ => throw Fail("Expected BigInt")
            };
            return (ulong)(integer & ulong.MaxValue);
        }
        double n = Num(value);
        return kind switch
        {
            "Float16" => BitConverter.HalfToUInt16Bits((Half)n),
            "Float64" => BitConverter.DoubleToUInt64Bits(n), "Float32" => BitConverter.SingleToUInt32Bits((float)n),
            "Uint8Clamped" => (byte)Math.Round(Math.Clamp(n, 0, 255)), _ => UInt(n)
        };
    }

    private static void WriteBytes(BufferView view, int offset, int width, bool little, ulong bits)
    {
        if (view.Block.Shared)
        {
            lock (view.Block) WriteElement(view, offset, width, little, bits);
        }
        else WriteElement(view, offset, width, little, bits);
    }

    private static void WriteElement(BufferView view, int offset, int width, bool little, ulong bits)
    {
        for (int i = 0; i < width; i++)
            view.Block.Writable[view.Start + offset + (little ? i : width - 1 - i)] = (byte)(bits >> (8 * i));
    }

    private bool NumericKey(Obj obj, Key key, out BufferView view, out int index)
    {
        index = -1;
        if (!views.TryGetValue(obj, out view!) || view.Data || key.Kind != Caldril.Shapes.KeyKind.Text) return false;
        if (Obj.Index(key) is uint i)
        {
            if (i < view.Count) index = (int)i;
            return true;
        }
        return key.Name == "-0" || DecimalText(Number(key.Name)) == key.Name;
    }

}
