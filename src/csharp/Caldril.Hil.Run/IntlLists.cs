namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private List<Piece> ListPieces(IntlState state, object? input)
    {
        List<string> items = [];
        if (input != U)
            foreach (var value in Values(input))
                items.Add(value as string ?? throw Fail("List elements must be strings"));
        List<Piece> pieces = [];
        string separator = state.Culture.TextInfo.ListSeparator + " ";
        for (int i = 0; i < items.Count; i++)
        {
            if (i != 0)
            {
                string join = separator;
                if (i == items.Count - 1 && state.Tag.Language == "en" && state.Text("type") != "unit" && state.Text("style") != "narrow")
                    join = (i == 1 ? " " : separator) + (state.Text("type") == "disjunction" ? "or " : state.Text("style") == "short" ? "& " : "and ");
                pieces.Add(new("literal", join));
            }
            pieces.Add(new("element", items[i]));
        }
        return pieces;
    }

    // The public globalization API has no plural-rule tables. For English
    // the regular rules depend on the displayed fraction, including zeros.
    private static string[] PluralForms(IntlState state) => state.Tag.Language != "en" ? ["other"] :
        state.Text("type") == "ordinal" ? ["one", "two", "few", "other"] : ["one", "other"];

    private static string Plural(IntlState state, DecimalInput value)
    {
        if (value.Special != null || state.Tag.Language != "en") return "other";
        var (whole, fraction) = DecimalDigits(state, value);
        if (fraction.Length != 0) return "other";
        var n = BigInteger.Parse(whole, InvariantCulture);
        if (state.Text("type") != "ordinal") return n == 1 ? "one" : "other";
        if ((int)(n % 100) is >= 11 and <= 13) return "other";
        return (int)(n % 10) switch { 1 => "one", 2 => "two", 3 => "few", _ => "other" };
    }

    private string PluralRange(IntlState state, object?[] args)
    {
        if (Arg(args) == U || Arg(args, 1) == U) throw Fail("Missing endpoint");
        var first = DecimalValue(args[0]);
        var last = DecimalValue(args[1]);
        if (first.Special == "nan" || last.Special == "nan") throw Range("Invalid range");
        return first == last ? Plural(state, first) : "other";
    }

    private List<Piece> RelativePieces(IntlState state, double n, string unit)
    {
        if (!double.IsFinite(n)) throw Range("Invalid relative time");
        if (unit.EndsWith('s')) unit = unit[..^1];
        if (unit is not ("year" or "quarter" or "month" or "week" or "day" or "hour" or "minute" or "second"))
            throw Range("Invalid relative time unit");
        bool english = state.Tag.Language == "en";
        if (english && state.Text("numeric") == "auto")
        {
            if (unit == "second" && n == 0) return [new("literal", "now")];
            if (unit == "day" && n is -1 or 0 or 1) return [new("literal", n < 0 ? "yesterday" : n == 0 ? "today" : "tomorrow")];
            if (unit is "week" or "month" or "quarter" or "year" && n is -1 or 0 or 1)
                return [new("literal", (n < 0 ? "last " : n == 0 ? "this " : "next ") + unit)];
        }
        var result = NumberPieces(state, Math.Abs(n)).Select(p => p with { Unit = unit }).ToList();
        bool past = double.IsNegative(n);
        if (english && !past) result.Insert(0, new("literal", "in "));
        var suffix = " " + unit + (english && Math.Abs(n) != 1 ? "s" : "");
        result.Add(new("literal", suffix + (english && past ? " ago" : "")));
        return result;
    }
}
