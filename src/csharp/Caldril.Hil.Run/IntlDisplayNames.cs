namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private object DisplayName(IntlState state, string code)
    {
        bool english = state.Tag.Language == "en";
        string? name = null;
        switch (state.Text("type"))
        {
            case "language":
                var tag = ParseTag(code);
                if (tag.BaseName != tag.Name) throw Range("Expected a language identifier");
                code = tag.BaseName;
                if (Cultures.Value.Contains(code))
                {
                    var culture = CultureFor(code);
                    if (english) name = culture.EnglishName;
                    else if (tag.Language == state.Tag.Language) name = culture.NativeName;
                }
                break;
            case "region":
                if (!IsRegion(code)) throw Range("Invalid region");
                code = code.ToUpperInvariant();
                try
                {
                    var region = new RegionInfo(code);
                    if (english) name = region.EnglishName;
                    else if (state.Tag.Region == code) name = region.NativeName;
                }
                catch (ArgumentException) { }
                break;
            case "currency":
                if (code.Length != 3 || !Letters(code)) throw Range("Invalid currency");
                code = code.ToUpperInvariant();
                if (english) name = Regions().FirstOrDefault(r => r.ISOCurrencySymbol == code)?.CurrencyEnglishName;
                break;
            case "script":
                if (!IsScriptName(code)) throw Range("Invalid script");
                code = Title(code);
                break;
            case "calendar":
                if (!IsTypeName(code)) throw Range("Invalid calendar");
                code = code.ToLowerInvariant();
                break;
            case "dateTimeField":
                if (code is not ("era" or "year" or "quarter" or "month" or "weekOfYear" or "weekday" or "day" or "dayPeriod" or "hour" or "minute" or "second" or "timeZoneName"))
                    throw Range("Invalid date field");
                if (english) name = code;
                break;
        }
        return name ?? (state.Text("fallback") == "code" ? code : U);
    }
}
