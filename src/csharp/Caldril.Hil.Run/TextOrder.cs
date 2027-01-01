namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    // spec: TS-LIBRARY-011(2). Keep the no-locale order in step with
    // Caldril.TypeScript.Runtime/Library/string.ts, including ties between different spellings.
    private static int TextOrder(string a, string b)
    {
        if (a == b) return 0;
        var left = ChangeCase(a, false);
        var right = ChangeCase(b, false);
        int letters = Order(left, false).AsSpan().SequenceCompareTo(Order(right, false));
        if (letters != 0) return Math.Sign(letters);
        int accents = Order(left, true).AsSpan().SequenceCompareTo(Order(right, true));
        if (accents != 0) return Math.Sign(accents);
        for (int i = 0; i < a.Length && i < b.Length; i = Pattern.Next(a, i, true))
        {
            int x = Pattern.Point(a, i, true), y = Pattern.Point(b, i, true);
            if (x == y) continue;
            int raised = Raised(x).CompareTo(Raised(y));
            return raised != 0 ? raised : x.CompareTo(y);
        }
        return a.Length.CompareTo(b.Length);

        static bool Raised(int c) => c == 0x130 || System.Text.Rune.IsValid(c) &&
            System.Text.Rune.ToLowerInvariant(new(c)).Value != c;
    }

    private static int[] Order(string text, bool accents)
    {
        const string punctuation = "_-,;:!?.'\"()[]{}@*/\\&#%`^+<=>|~$";
        const string latinLetters = "saaaaaaaceeeeiiiidnooooo ouuuuytyaaaaaaccccccccddddeeeeeeeeeegggggggghhhhiiiiiiiiiiiijjkkqllllllllllnnnnnnnnnoooooooorrrrrrssssssssttttttuuuuuuuuuuuuwwyyyzzzzzzs";
        const string latinAccents = "/01238:/W01280128/3012380/01281/84466XX112277<<<<//446677XX<<226677WW22//334466XX7///22WW/11WW<<////11WW<<///4466;;//11WW<<1122WW<<WW<<//334466::;;XX222281177<</";
        static int Weight(int c)
        {
            if (c <= 32) return c;
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9') return c + 0x4000;
            if (c < 128) return 40 + punctuation.IndexOf((char)c);
            if (c is < 0xc0 or 0xf7 or >= 0x2000 and < 0x2c00 or >= 0x3000 and < 0x3040)
                return 256 + c;
            return 0x10000 + c;
        }

        List<int> order = new(text.Length);
        for (int i = 0; i < text.Length; i = Pattern.Next(text, i, true))
        {
            int c = Pattern.Point(text, i, true);
            if (c is >= 0x300 and < 0x370)
            {
                if (accents) order.Add(c);
            }
            else if (c is >= 0xdf and < 0x180 and not 0xf7)
            {
                int second = c switch { 'ß' => 's', 'æ' or 'œ' => 'e', 'þ' => 'h', 'ĳ' => 'j', _ => 0 };
                order.Add(accents ? 1 : Weight(latinLetters[c - 0xdf]));
                if (second != 0) order.Add(accents ? 1 : Weight(second));
                int accent = latinAccents[c - 0xdf];
                if (accents) order.Add(accent == '/' ? 0x400 + c : 0x300 + accent - '0');
            }
            else order.Add(accents ? 1 : Weight(c));
        }
        return [.. order];
    }
}
