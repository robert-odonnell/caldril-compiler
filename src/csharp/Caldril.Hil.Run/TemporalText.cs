using System.Text;

namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private static string Fraction(long ns, int digits)
    {
        var fraction = (ns % SecondNs).ToString("D9", InvariantCulture);
        fraction = digits < 0 ? fraction.TrimEnd('0') : fraction[..digits];
        return fraction.Length == 0 ? "" : "." + fraction;
    }

    private int Precision(Obj? opts)
    {
        var value = Option(opts, "fractionalSecondDigits");
        if (value == U) return -1;
        if (value is not double && Str(value) == "auto") return -1;
        if (value is double d && d >= 0 && d < 10) return (int)d;
        throw Range("Invalid precision");
    }

    private string DurationText(Moment m, int digits, long step, string mode)
    {
        var p = (BigInteger[])m.Parts!.Clone();
        int sign = p[LeadingUnit(p)].Sign;
        if (step > 1)
        {
            Balance(p, Math.Clamp(LeadingUnit(p), 3, 6), RoundNs(TimeSum(p, 3), step, mode));
            Duration(p);
        }
        var builder = new StringBuilder(sign < 0 && p.Any(n => n != 0) ? "-P" : "P");
        for (int i = 0; i < 4; i++)
            if (!p[i].IsZero) builder.Append(BigInteger.Abs(p[i])).Append("YMWD"[i]);
        var seconds = BigInteger.Abs(TimeSum(p, 6));
        if (TimeSum(p) != 0 || digits >= 0 || p.All(x => x.IsZero))
        {
            builder.Append('T');
            if (!p[4].IsZero) builder.Append(BigInteger.Abs(p[4])).Append('H');
            if (!p[5].IsZero) builder.Append(BigInteger.Abs(p[5])).Append('M');
            if (!seconds.IsZero || digits >= 0 || p.All(x => x.IsZero))
                builder.Append(seconds / SecondNs).Append(Fraction((long)(seconds % SecondNs), digits)).Append('S');
        }
        return builder.ToString();
    }

    private string TemporalText(Moment m, object? options)
    {
        var opts = Options(options);
        bool zoned = m.Zone != null, instant = m.Kind == "Instant";
        bool date = m.Kind is not ("PlainTime" or "Instant" or "Duration");
        bool clock = m.Kind is not ("PlainDate" or "PlainYearMonth" or "PlainMonthDay");
        string calendar = date ? Choice(opts, "calendarName", "auto", "auto", "always", "never", "critical") : "never";
        int digits = clock ? Precision(opts) : -1;
        bool offset = !zoned || Choice(opts, "offset", "auto", "auto", "never") == "auto";
        string mode = clock ? RoundMode(opts, "trunc") : "trunc";
        int unit = clock ? Unit(Option(opts, "smallestUnit"), -1) : -1;
        var zone = instant ? Option(opts, "timeZone") : U;
        if (zone != U) m = m with { Zone = ZoneId(zone) };
        string zoneName = zoned ? Choice(opts, "timeZoneName", "auto", "auto", "never", "critical") : "never";
        if (unit >= 0 && unit < (m.Parts == null ? 5 : 6)) throw Range("Invalid smallest unit");
        if (unit >= 6) digits = (unit - 6) * 3;
        long step = unit == 5 ? Scales[5] : digits < 0 ? 1 : (long)Math.Pow(10, 9 - digits);
        if (m.Parts != null) return DurationText(m, digits, step, mode);
        if (step > 1)
        {
            m = zoned ? m with { Stamp = RoundMoment(new("Instant", m.Stamp), unit, step, mode).Stamp }
                : RoundMoment(m, unit, step, mode);
            ValidateMoment(m);
        }
        var d = LocalDate(m);
        bool show = calendar is "always" or "critical" || calendar == "auto" && m.Calendar != "iso8601";
        string text = "";
        if (date || instant)
        {
            text = d.Date;
            if (!show && m.Calendar == "iso8601")
            {
                if (m.Kind == "PlainYearMonth") text = text[..^3];
                if (m.Kind == "PlainMonthDay") text = text[^5..];
            }
        }
        if (clock)
        {
            if (text.Length != 0) text += "T";
            text += FormattableString.Invariant($"{d.Field(4):00}:{d.Field(5):00}");
            if (unit != 5) text += ":" + d.Field(6).ToString("D2", InvariantCulture) + Fraction(d.Clock, digits);
        }
        if (instant && m.Zone == null) text += "Z";
        if (m.Zone != null && offset) text += OffsetText((long)RoundNs(ZoneOffset(m.Zone, m.Stamp), Scales[5], "halfExpand"));
        if (zoneName != "never") text += (zoneName == "critical" ? "[!" : "[") + m.Zone + "]";
        if (show) text += (calendar == "critical" ? "[!" : "[") + "u-ca=" + m.Calendar + "]";
        return text;
    }
}
