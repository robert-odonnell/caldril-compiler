// Analysis casing ported from microsoft/TypeScript (revision 502a981),
// tsc/internal/stringutil/js_case.go and js_case_generated.go.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: share the VM's Unicode 17 tables, excluding changes since the
// checker's pinned Unicode 15.1. Preserve lone UTF-16 surrogates directly.
using System.Text;

namespace Caldril.TypeScript.Frontend.Checking;

// P-9. The VM's mapping, and with `typeScript` the checker's (Checker.ComputedTexts.cs).
internal static partial class UnicodeCase
{
    private static int Lookup(int[] ranges, int cp, int missing = -1)
    {
        int lo = 0, hi = ranges.Length / 3;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            var i = mid * 3;
            if (cp < ranges[i]) hi = mid;
            else if (cp > ranges[i + 1]) lo = mid + 1;
            else return ranges[i + 2] + cp - ranges[i];
        }
        return missing;
    }

    // Differences of unicodeCasedRanges and unicodeCaseIgnorableRanges
    // in js_case_generated.go against Cased and CaseIgnorable in the VM.
    private static bool NewlyCased(int cp) => cp is
        >= 0x1C89 and <= 0x1C8A or >= 0xA7CB and <= 0xA7CF or 0xA7D2 or 0xA7D4 or
        >= 0xA7DA and <= 0xA7DC or 0xA7F1 or >= 0x10D50 and <= 0x10D65 or
        >= 0x10D70 and <= 0x10D85 or >= 0x16EA0 and <= 0x16EB8 or >= 0x16EBB and <= 0x16ED3;

    private static bool NewlyIgnorable(int cp) => cp is
        0x897 or >= 0x1ACF and <= 0x1ADD or >= 0x1AE0 and <= 0x1AEB or 0xA7F1 or
        0x10D4E or >= 0x10D69 and <= 0x10D6D or 0x10D6F or 0x10EC5 or
        >= 0x10EFA and <= 0x10EFC or >= 0x113BB and <= 0x113C0 or 0x113CE or
        0x113D0 or 0x113D2 or >= 0x113E1 and <= 0x113E2 or 0x11B60 or
        >= 0x11B62 and <= 0x11B64 or 0x11B66 or 0x11DD9 or 0x11F5A or
        >= 0x1611E and <= 0x16129 or >= 0x1612D and <= 0x1612F or
        >= 0x16D40 and <= 0x16D42 or >= 0x16D6B and <= 0x16D6C or
        >= 0x16FF2 and <= 0x16FF3 or >= 0x1E5EE and <= 0x1E5EF or 0x1E6E3 or
        0x1E6E6 or >= 0x1E6EE and <= 0x1E6EF or 0x1E6F5 or 0x1E6FF;

    public static string Map(string text, bool upper, bool initialOnly, bool typeScript = false)
    {
        var result = new StringBuilder(text.Length);
        var precedingCased = false;
        var pendingSigma = -1;
        void Emit(int cp)
        {
            if (cp <= char.MaxValue) result.Append((char)cp);
            else result.Append(char.ConvertFromUtf32(cp));
        }
        for (var at = 0; at < text.Length;)
        {
            if (initialOnly && at != 0)
            {
                result.Append(text.AsSpan(at));
                break;
            }
            int cp = text[at++];
            if (char.IsSurrogatePair(text, at - 1))
                cp = char.ConvertToUtf32((char)cp, text[at++]);

            // spec: INTRINSIC-STRING-020(2). Skip the whole ignorable
            // run even when some of its characters are also cased.
            var newlyCased = typeScript && NewlyCased(cp);
            var cased = !upper && !newlyCased && (typeScript && cp == 0x295 || Lookup(Cased, cp) >= 0);
            var ignorable = !upper && (typeScript
                ? cp == 0x1171E || !NewlyIgnorable(cp) && Lookup(CaseIgnorable, cp) >= 0
                : Lookup(CaseIgnorable, cp) >= 0);
            if (!upper && !ignorable)
            {
                if (pendingSigma >= 0 && cased) result[pendingSigma] = 'σ';
                pendingSigma = -1;
                var sigma = cp == 'Σ' && precedingCased;
                precedingCased = cased;
                if (sigma)
                {
                    pendingSigma = result.Length;
                    result.Append('ς');
                    continue;
                }
            }
            // Four previously cased scalars gained uppercase mappings
            // after 15.1, in addition to the newly cased characters.
            if (newlyCased || typeScript && upper && cp is 0x19B or 0x264 or 0xA7D3 or 0xA7D5)
            {
                Emit(cp);
                continue;
            }
            var index = Lookup(upper ? UpperFull : LowerFull, cp);
            if (index < 0) Emit(Lookup(upper ? Upper : Lower, cp, cp));
            else
            {
                var expansion = upper ? UpperText : LowerText;
                Emit(expansion[index]);
                Emit(expansion[index + 1]);
                if (expansion[index + 2] != 0) Emit(expansion[index + 2]);
            }
        }
        return result.ToString();
    }
}
