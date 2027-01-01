using System.Text;

namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private string TextOf(object? x) => Absent(x) ? throw Fail("Expected a string receiver") : Str(x);

    private void Strings()
    {
        var ctor = Require(Get(global, "String"));
        Fn(ctor, "fromCharCode", 1, (_, a) => new string([.. a.Select(v => (char)UInt(Num(v)))]));
        Fn(ctor, "fromCodePoint", 1, (_, a) => string.Concat(a.Select(v =>
        {
            double n = Num(v);
            if (n != (uint)n || n > 0x10ffff) throw Fail("Invalid code point", "RangeError");
            return n < 65536 ? ((char)n).ToString() : char.ConvertFromUtf32((int)n);
        })));
        Fn(ctor, "raw", 1, (_, a) =>
        {
            var raw = Box(Get(Arg(a), "raw"));
            long n = LengthOf(raw);
            var b = new StringBuilder();
            for (long i = 0; i < n; i++)
            {
                Tick();
                if (i > 0 && i < a.Length) b.Append(Str(a[i]));
                b.Append(Str(Get(raw, Index(i))));
            }
            return b.ToString();
        });
        var proto = prototypes["String"];
        Data(proto, "length", 0d, A.None);
        foreach (string name in new[] { "trim", "trimStart", "trimEnd", "toLowerCase", "toUpperCase", "toLocaleLowerCase",
            "toLocaleUpperCase", "normalize", "at", "charAt", "charCodeAt", "codePointAt", "slice", "substring", "substr",
            "startsWith", "endsWith", "includes", "indexOf", "lastIndexOf", "repeat", "padStart", "padEnd", "concat",
            "localeCompare", "match", "search", "matchAll", "replace", "replaceAll", "split" })
            Fn(proto, name, name switch
            {
                "trim" or "trimStart" or "trimEnd" or "toLowerCase" or "toUpperCase" or "toLocaleLowerCase" or "toLocaleUpperCase" or "normalize" => 0,
                "replace" or "replaceAll" or "split" or "slice" or "substring" or "substr" => 2, _ => 1
            }, (x, a) => name is "match" or "search" or "matchAll" or "split" or "replace" or "replaceAll" ? Search(name, x, Arg(a), Arg(a, 1)) : StringMethod(name, TextOf(x), a));
        TextMethods(proto);
    }

    private object? StringMethod(string method, string s, object?[] args)
    {
        int n = s.Length;
        var x = Arg(args);
        var y = Arg(args, 1);
        int Clamp(object? v) => (int)Math.Clamp(Int(v), 0, n);
        switch (method)
        {
            case "trim": return s.Trim(Spaces);
            case "trimStart": return s.TrimStart(Spaces);
            case "trimEnd": return s.TrimEnd(Spaces);
            case "toLocaleUpperCase" or "toLocaleLowerCase": return LocaleCase(s, method == "toLocaleUpperCase", x);
            case "toUpperCase": return ChangeCase(s, true);
            case "toLowerCase": return ChangeCase(s, false);
            case "normalize":
                var form = (x == U ? "NFC" : Str(x)) switch
                {
                    "NFC" => NormalizationForm.FormC, "NFKC" => NormalizationForm.FormKC,
                    "NFD" => NormalizationForm.FormD, "NFKD" => NormalizationForm.FormKD,
                    _ => throw Fail("Invalid normalization form", "RangeError")
                };
                try { return s.Normalize(form); } catch (ArgumentException) { return s; }
            case "concat": return s + string.Concat(args.Select(Str));
            case "at" or "charAt" or "charCodeAt" or "codePointAt":
                long i = Int(x);
                if (i < 0 && method == "at") i += n;
                if (i < 0 || i >= n) return method switch { "charAt" => "", "charCodeAt" => double.NaN, _ => U };
                if (method is "at" or "charAt") return s[(int)i].ToString();
                return method == "codePointAt" && char.IsSurrogatePair(s, (int)i) ? (double)char.ConvertToUtf32(s, (int)i) : (double)s[(int)i];
            case "substring" or "slice" or "substr":
                int start = method == "substring" ? Clamp(x) : (int)Relative(x, n, 0);
                int end = y == U ? n : method switch
                {
                    "substring" => Clamp(y), "substr" => Math.Min(n, start + Clamp(y)), _ => (int)Relative(y, n, n)
                };
                if (end < start && method == "substring") (end, start) = (start, end);
                return s[start..Math.Max(start, end)];
            case "repeat":
                var count = Int(x);
                if (count < 0 || count > int.MaxValue || count * n > int.MaxValue) throw Fail("Invalid repeat count", "RangeError");
                Tick(count * n * 2);
                return n == 0 ? "" : string.Concat(Enumerable.Repeat(s, (int)count));
            case "padStart" or "padEnd":
                var limit = Int(x);
                if (limit <= n) return s;
                var fill = y == U ? " " : Str(y);
                if (fill.Length == 0) return s;
                Tick(limit * 4);
                int extra = (int)limit - n;
                var pad = string.Concat(Enumerable.Repeat(fill, extra / fill.Length)) + fill[..(extra % fill.Length)];
                return method == "padStart" ? pad + s : s + pad;
            case "localeCompare":
                var right = Str(x);
                if (args.Length <= 1) return (double)TextOrder(s, right);
                return Collate(PrepareFormat("Collator", y, Arg(args, 2)), s, right);
        }
        if (method is "startsWith" or "endsWith" or "includes" && IsRegExp(x))
            throw Fail("Cannot search for a regular expression");
        var needle = Str(x);
        double pos = Num(y);
        int at = method == "lastIndexOf" && double.IsNaN(pos) || method == "endsWith" && y == U ? n : (int)Math.Clamp(Truncate(pos), 0, n);
        return method switch
        {
            "startsWith" => s.AsSpan(at).StartsWith(needle, StringComparison.Ordinal),
            "endsWith" => s.AsSpan(0, at).EndsWith(needle, StringComparison.Ordinal),
            "includes" => s.IndexOf(needle, at, StringComparison.Ordinal) >= 0,
            "lastIndexOf" => needle.Length == 0 ? (double)at : (double)s.AsSpan(0, Math.Min(n, at + needle.Length)).LastIndexOf(needle, StringComparison.Ordinal),
            _ => (double)s.IndexOf(needle, at, StringComparison.Ordinal)
        };
    }
}
