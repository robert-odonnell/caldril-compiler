namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private void ByteStrings()
    {
        var ctor = typedConstructors["Uint8"];
        var proto = prototypes["Uint8Array"];
        foreach (bool hex in new[] { true, false })
        {
            string suffix = hex ? "Hex" : "Base64";
            Fn(ctor, "from" + suffix, 1, (_, a) => DecodeBytes(null, a, hex));
            Fn(proto, "setFrom" + suffix, 1, (x, a) => DecodeBytes(Uint8(x, true), a, hex));
        }
        Fn(proto, "toHex", 0, (x, _) => Convert.ToHexStringLower(BytesOf(Uint8(x, false))));
        Fn(proto, "toBase64", 0, (x, a) =>
        {
            var v = Uint8(x, false);
            var options = Arg(a);
            bool url = UrlAlphabet(options);
            bool omit = options != U && Truth(Get(options, "omitPadding"));
            var text = Convert.ToBase64String(BytesOf(v));
            if (omit) text = text.TrimEnd('=');
            return url ? text.Replace('+', '-').Replace('/', '_') : text;
        });
    }

    private BufferView Uint8(object? value, bool write)
    {
        var v = Typed(value, write, false);
        return v.Kind == "Uint8" ? v : throw Fail("Expected Uint8Array");
    }

    private ReadOnlySpan<byte> BytesOf(BufferView v) => v.Outside ? throw Fail("Invalid buffer view") :
        v.Block.Bytes.Slice(v.Start, v.Size);

    private bool UrlAlphabet(object? options)
    {
        var alphabet = options == U ? U : Get(Require(options), "alphabet");
        if (alphabet == U || alphabet is "base64") return false;
        return alphabet is "base64url" ? true : throw Fail("Unknown alphabet");
    }

    private Obj DecodeBytes(BufferView? dest, object?[] args, bool hex)
    {
        if (Arg(args) is not string text) throw Fail("Expected a string");
        var options = hex ? U : Arg(args, 1);
        bool url = UrlAlphabet(options);
        var last = options == U ? U : Get(options, "lastChunkHandling");
        if (last != U && last is not ("strict" or "loose" or "stop-before-partial"))
            throw Fail("Unknown last chunk handling");
        if (dest?.Outside == true) throw Fail("Invalid buffer view");
        int limit = dest?.Size ?? int.MaxValue;
        List<byte> bytes = [];
        int read = 0;
        // A syntax error leaves every preceding complete chunk in the target.
        try
        {
            if (hex)
            {
                if (text.Length % 2 != 0) throw Fail("Odd hex length", "SyntaxError");
                while (read < text.Length && bytes.Count < limit)
                {
                    Tick();
                    if (!char.IsAsciiHexDigit(text[read]) || !char.IsAsciiHexDigit(text[read + 1]))
                        throw Fail("Invalid hex digit", "SyntaxError");
                    bytes.Add(byte.Parse(text.AsSpan(read, 2), NumberStyles.HexNumber, InvariantCulture));
                    read += 2;
                }
            }
            else read = Base64(text, bytes, limit, url, last);
        }
        finally
        {
            if (dest != null) bytes.CopyTo(dest.Block.Writable[dest.Start..]);
        }
        if (dest == null)
        {
            var array = NewView("Uint8", 1, [(double)bytes.Count]);
            bytes.CopyTo(View(array).Block.Writable);
            return array;
        }
        var result = Create();
        Data(result, "read", (double)read, A.Ordinary);
        Data(result, "written", (double)bytes.Count, A.Ordinary);
        return result;
    }

    private int Base64(string text, List<byte> bytes, int limit, bool url, object? last)
    {
        const string letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
        string alphabet = letters + (url ? "-_" : "+/");
        int index = 0, read = 0, count = 0, bits = 0;
        Thrown Invalid() => Fail("Invalid base64", "SyntaxError");
        void Skip()
        {
            while (index < text.Length && text[index] is ' ' or '\t' or '\f' or '\n' or '\r') index++;
        }
        while (bytes.Count < limit)
        {
            Tick();
            Skip();
            if (index == text.Length || text[index] == '=')
            {
                if (index == text.Length)
                {
                    if (count == 0) return index;
                    if (last is "stop-before-partial") return read;
                    if (last is "strict" || count == 1) throw Invalid();
                }
                else
                {
                    if (count < 2) throw Invalid();
                    index++;
                    Skip();
                    if (count == 2)
                    {
                        if (index == text.Length && last is "stop-before-partial") return read;
                        if (index == text.Length || text[index++] != '=') throw Invalid();
                        Skip();
                    }
                    if (index != text.Length) throw Invalid();
                }
                bits <<= (4 - count) * 6;
                if (last is "strict" && (bits & (count == 2 ? 0xffff : 0xff)) != 0) throw Invalid();
                bytes.Add((byte)(bits >> 16));
                if (count == 3) bytes.Add((byte)(bits >> 8));
                return index;
            }
            int digit = alphabet.IndexOf(text[index++]);
            if (digit < 0) throw Invalid();
            if (count > limit - bytes.Count) return read;
            bits = bits << 6 | digit;
            if (++count == 4)
            {
                bytes.Add((byte)(bits >> 16));
                bytes.Add((byte)(bits >> 8));
                bytes.Add((byte)bits);
                read = index;
                bits = count = 0;
            }
        }
        return read;
    }
}
