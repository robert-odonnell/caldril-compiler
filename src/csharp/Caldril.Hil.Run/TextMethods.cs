using System.Text;

namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private static string ChangeCase(string s, bool upper)
    {
        var b = new StringBuilder();
        var cased = Unicode.Property("Cased")!;
        var skip = Unicode.Property("Case_Ignorable")!;
        bool before = false;
        for (int i = 0; i < s.Length; i = Pattern.Next(s, i, true))
        {
            int c = Pattern.Point(s, i, true);
            if (!Rune.IsValid(c)) b.Append((char)c);
            else if (upper) b.Append(Unicode.Upper.TryGetValue(c, out var expansion) ? expansion :
                c == 0x131 ? "I" : Rune.ToUpperInvariant(new Rune(c)).ToString());
            else if (c == 0x130) b.Append("i\u0307");
            else if (c == 0x3a3 && before)
            {
                int j = i + 1;
                while (j < s.Length && skip(Pattern.Point(s, j, true))) j = Pattern.Next(s, j, true);
                b.Append(j < s.Length && cased(Pattern.Point(s, j, true)) ? 'σ' : 'ς');
            }
            else b.Append(Rune.ToLowerInvariant(new Rune(c)));
            if (!skip(c)) before = cased(c);
        }
        return b.ToString();
    }

    private static string LegacyEscape(string s, bool encode)
    {
        var b = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (encode && !char.IsAsciiLetterOrDigit(c) && !"@*_+-./".Contains(c))
                b.Append(c < 256 ? "%" : "%u").Append(((int)c).ToString(c < 256 ? "X2" : "X4", InvariantCulture));
            else if (!encode && c == '%' && i + 2 < s.Length)
            {
                int count = s[i + 1] == 'u' ? 4 : 2;
                int start = i + count / 2;
                if (start + count <= s.Length && ushort.TryParse(s.AsSpan(start, count), NumberStyles.AllowHexSpecifier, InvariantCulture, out var n))
                { b.Append((char)n); i = start + count - 1; }
                else b.Append(c);
            }
            else b.Append(c);
        }
        return b.ToString();
    }

    private static bool WellFormed(string text)
    {
        for (int i = 0; i < text.Length; i = Pattern.Next(text, i, true))
            if (char.IsSurrogate(text[i]) && !char.IsSurrogatePair(text, i)) return false;
        return true;
    }

    private void TextMethods(Obj proto)
    {
        Fn(global, "escape", 1, (_, a) => LegacyEscape(Str(Arg(a)), true));
        Fn(global, "unescape", 1, (_, a) => LegacyEscape(Str(Arg(a)), false));
        Data(proto, "trimLeft", Get(proto, "trimStart"));
        Data(proto, "trimRight", Get(proto, "trimEnd"));
        Fn(proto, "isWellFormed", 0, (x, _) => WellFormed(TextOf(x)));
        Fn(proto, "toWellFormed", 0, (x, _) =>
        {
            var b = new StringBuilder();
            foreach (var rune in TextOf(x).EnumerateRunes()) b.Append(rune);
            return b.ToString();
        });
        foreach (var (name, tag, attr) in new[] {
            ("anchor","a","name"), ("link","a","href"), ("fontcolor","font","color"), ("fontsize","font","size"),
            ("big","big",""), ("blink","blink",""), ("bold","b",""), ("fixed","tt",""), ("italics","i",""),
            ("small","small",""), ("strike","strike",""), ("sub","sub",""), ("sup","sup","") })
            Fn(proto, name, attr.Length == 0 ? 0 : 1, (x, a) =>
            {
                var s = TextOf(x);
                string pair = attr == "" ? "" : " " + attr + "=\"" + Str(Arg(a)).Replace("\"", "&quot;", StringComparison.Ordinal) + "\"";
                return "<" + tag + pair + ">" + s + "</" + tag + ">";
            });
    }
}
