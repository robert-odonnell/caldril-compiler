using System.Text;

namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private const string Reserved = ";/?:@&=+$,#";
    private string Escape(string text, bool component, bool form = false)
    {
        byte[] bytes;
        try { bytes = (form ? Encoding.UTF8 : StrictUtf8).GetBytes(text); }
        catch (EncoderFallbackException) { throw Fail("URI malformed", "URIError"); }
        var b = new StringBuilder();
        foreach (byte v in bytes)
        {
            char c = (char)v;
            if (char.IsAsciiLetterOrDigit(c) || (form ? "*-._" : "-_.!~*'()").Contains(c) || !component && Reserved.Contains(c))
                b.Append(c);
            else if (form && v == 32) b.Append('+');
            else b.Append('%').Append(v.ToString("X2", InvariantCulture));
        }
        return b.ToString();
    }

    private string Unescape(string text, bool component, bool form = false)
    {
        var b = new StringBuilder();
        List<byte> bytes = [];
        void Flush()
        {
            if (bytes.Count == 0) return;
            try { b.Append((form ? Encoding.UTF8 : StrictUtf8).GetString([.. bytes])); }
            catch (DecoderFallbackException) { throw Fail("URI malformed", "URIError"); }
            bytes.Clear();
        }
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '%')
            {
                if (i + 2 < text.Length && char.IsAsciiHexDigit(text[i + 1]) && char.IsAsciiHexDigit(text[i + 2]))
                {
                    byte v = byte.Parse(text.AsSpan(i + 1, 2), NumberStyles.AllowHexSpecifier, InvariantCulture);
                    if (!component && Reserved.Contains((char)v)) { Flush(); b.Append(text, i, 3); }
                    else bytes.Add(v);
                    i += 2;
                    continue;
                }
                if (!form) throw Fail("URI malformed", "URIError");
            }
            Flush();
            b.Append(form && text[i] == '+' ? ' ' : text[i]);
        }
        Flush();
        return b.ToString();
    }

    private void Encodings()
    {
        foreach (bool component in new[] { true, false })
        {
            string end = component ? "URIComponent" : "URI";
            Fn(global, "encode" + end, 1, (_, a) => Escape(Str(Arg(a)), component));
            Fn(global, "decode" + end, 1, (_, a) => Unescape(Str(Arg(a)), component));
        }
        Fn(global, "btoa", 1, (_, a) =>
        {
            var s = Str(Arg(a));
            if (s.Any(c => c > 255)) throw Fail("Expected Latin-1 text");
            return Convert.ToBase64String(Encoding.Latin1.GetBytes(s));
        });
        Fn(global, "atob", 1, (_, a) =>
        {
            var s = string.Concat(Str(Arg(a)).Where(c => !" \r\n\t\f".Contains(c)));
            if (!s.Contains('=')) s = s.PadRight((s.Length + 3) / 4 * 4, '=');
            try { return Encoding.Latin1.GetString(Convert.FromBase64String(s)); }
            catch (FormatException) { throw Fail("Invalid base64"); }
        });
        var encoder = prototypes["TextEncoder"] = Create();
        var decoder = prototypes["TextDecoder"] = Create();
        Builtin("TextEncoder", 0, (_, _) => throw Fail("Expected new"), (_, _) => Create("TextEncoder"));
        Builtin("TextDecoder", 0, (_, _) => throw Fail("Expected new"), (_, a) =>
        {
            if (Arg(a) != U && Str(a[0]).Trim().ToLowerInvariant() is not ("utf-8" or "utf8")) throw new Stop("Only UTF-8 is implemented");
            return Create("TextDecoder");
        });
        Fn(encoder, "encode", 0, (_, a) =>
        {
            var data = Encoding.UTF8.GetBytes(Arg(a) == U ? "" : Str(a[0]));
            var result = NewView("Uint8", 1, [(double)data.Length]);
            data.CopyTo(View(result).Block.Writable);
            return result;
        });
        Fn(decoder, "decode", 0, (_, a) =>
        {
            if (Arg(a) == U) return "";
            var obj = Require(a[0]);
            var view = buffers.TryGetValue(obj, out var bytes) ? new BufferView(obj, bytes, 0, bytes.Length, "", 1) : View(obj);
            if (view.Outside) throw Fail("Invalid buffer view");
            var s = Encoding.UTF8.GetString(view.Block.Bytes.Slice(view.Start, view.Size));
            return s.StartsWith('\ufeff') ? s[1..] : s;
        });
        var performance = Create();
        Data(global, "performance", performance);
        Fn(performance, "now", 0, (_, _) => now);
    }
}
