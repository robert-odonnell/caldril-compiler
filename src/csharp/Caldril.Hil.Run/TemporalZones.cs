using System.Text.RegularExpressions;

namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private static string LocalZone() => TimeZoneInfo.Local.Id == "Etc/UTC" ? "UTC" : TimeZoneInfo.Local.Id;

    private static string OffsetText(long offset)
    {
        var n = Math.Abs(offset);
        var text = (offset < 0 ? "-" : "+") + FormattableString.Invariant($"{n / Scales[4]:00}:{n / Scales[5] % 60:00}");
        if (n % Scales[5] != 0) text += ":" + (n / SecondNs % 60).ToString("D2", InvariantCulture) + Fraction(n, -1);
        return text;
    }

    [GeneratedRegex(@"^([+-])([0-9]{2})(?:(:?)([0-9]{2})(?:\3([0-9]{2})(?:[.,]([0-9]{1,9}))?)?)?\z")]
    private static partial Regex OffsetPattern();

    private long ReadOffset(string text, bool zone = false)
    {
        if (text is "Z" or "z" && !zone) return 0;
        var m = OffsetPattern().Match(text);
        if (!m.Success || zone && m.Groups[5].Success) throw Range("Invalid UTC offset");
        int h = ParseDigits(m, 2), min = ParseDigits(m, 4), sec = ParseDigits(m, 5);
        if (h > 23 || min > 59 || sec > 59) throw Range("Invalid UTC offset");
        return (m.Groups[1].Value == "-" ? -1 : 1) * ((h * 3600 + min * 60 + sec) * SecondNs + FractionNs(m.Groups[6].Value));
    }

    private static readonly Lazy<Dictionary<string, string>> ZoneNames = new(() =>
        TimeZoneInfo.GetSystemTimeZones().ToDictionary(zone => zone.Id, zone => zone.Id, StringComparer.OrdinalIgnoreCase));

    [GeneratedRegex(@"^[A-Za-z_.][A-Za-z0-9_.+-]*(?:/[A-Za-z_.][A-Za-z0-9_.+-]*)*\z")]
    private static partial Regex ZonePattern();

    private string ZoneId(object? input, bool identifierOnly = false)
    {
        if (input is Obj obj && moments.TryGetValue(obj, out var z) && z.Zone != null) return z.Zone;
        if (input is not string text) throw Fail("Expected a time zone");
        if (text.Length == 0 || text.Any(c => c > 127)) throw Range("Invalid time zone");
        if (!identifierOnly && (text.Contains('[') || text.Length >= 10 && (char.IsAsciiDigit(text[0]) || text[0] is '+' or '-')))
        {
            var parsed = ParseDateText(text, "ZonedDateTime");
            text = parsed.Zone ?? parsed.Offset ?? throw Range("Missing time zone");
            if (text is "Z" or "z") return "UTC";
        }
        if (text[0] is '+' or '-') return OffsetText(ReadOffset(text, true));
        if (!ZonePattern().IsMatch(text)) throw Range("Invalid time zone");
        if (text.Equals("UTC", StringComparison.OrdinalIgnoreCase)) return "UTC";
        if (ZoneNames.Value.TryGetValue(text, out var id)) return id;
        if (text.Contains(' ') || text.Contains("..", StringComparison.Ordinal) || text.StartsWith('/') ||
            !TimeZoneInfo.TryFindSystemTimeZoneById(text, out var found)) throw Range("Unknown time zone");
        return found.Id;
    }

    private static DateTime SystemDate(BigInteger stamp)
    {
        var ticks = FloorDiv(stamp, 100) + DateTime.UnixEpoch.Ticks;
        return new((long)BigInteger.Clamp(ticks, DateTime.MinValue.Ticks, DateTime.MaxValue.Ticks), DateTimeKind.Unspecified);
    }

    private long ZoneOffset(string id, BigInteger stamp)
    {
        if (id[0] is '+' or '-') return ReadOffset(id, true);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(id);
        return zone.GetUtcOffset(DateTime.SpecifyKind(SystemDate(stamp), DateTimeKind.Utc)).Ticks * 100;
    }

    // On a repeated clock reading the earlier instant has the larger offset.
    // On a skipped reading use the offset before the jump for compatible disambiguation.
    private BigInteger InZone(BigInteger local, string id, string disambiguation = "compatible")
    {
        if (id[0] is '+' or '-') return local - ReadOffset(id, true);
        // Round-trip both candidate instants. Local-time APIs cannot
        // distinguish every gap, particularly a change across the date line.
        long before = ZoneOffset(id, local - DayNs), after = ZoneOffset(id, local + DayNs);
        if (before == after) return local - before;
        bool first = ZoneOffset(id, local - before) == before;
        bool second = ZoneOffset(id, local - after) == after;
        if (first != second) return local - (first ? before : after);
        if (disambiguation == "reject") throw Range(first ? "Ambiguous time" : "Skipped time");
        return local - (disambiguation == "later" && first || disambiguation == "earlier" && !first ? after : before);
    }

    private BigInteger StartOfDay(BigInteger midnight, string zone)
    {
        var stamp = InZone(midnight, zone);
        if (stamp + ZoneOffset(zone, stamp) != midnight)
        {
            // A gap may straddle midnight. Use the transition itself.
            var left = stamp - DayNs;
            while (stamp - left > 1)
            {
                var mid = (left + stamp) / 2;
                if (mid + ZoneOffset(zone, mid) >= midnight) stamp = mid;
                else left = mid;
            }
        }
        if (BigInteger.Abs(stamp) > EpochLimit) throw Range("Day boundary out of range");
        return stamp;
    }

    private Obj? Transition(Moment m, object? option)
    {
        string direction = option as string ?? Str(Get(Require(option), "direction"));
        int step = direction switch { "next" => 1, "previous" => -1, _ => throw Range("Invalid direction") };
        var zone = m.Zone!;
        if (zone == "UTC" || zone[0] is '+' or '-') return null;
        var start = m.Stamp - (step == -1 ? 1 : 0);
        long offset = ZoneOffset(zone, start);
        var previous = start;
        for (int i = 1; i < 182622; i++)
        {
            Tick();
            var end = start + (BigInteger)step * i * DayNs;
            if (BigInteger.Abs(end) > EpochLimit || SystemDate(end) is { Year: 1 or 9999 }) return null;
            if (ZoneOffset(zone, end) != offset)
            {
                while (BigInteger.Abs(end - previous) > 1)
                {
                    var mid = (end + previous) / 2;
                    if (ZoneOffset(zone, mid) == offset) previous = mid;
                    else end = mid;
                }
                return TemporalObject(m with { Stamp = BigInteger.Max(end, previous) });
            }
            previous = end;
        }
        return null;
    }
}
