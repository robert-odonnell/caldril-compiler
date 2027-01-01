namespace Caldril.Hil.Run;

// The tables are the general categories, other properties,
// case mappings and sequences in Unicode.txt, built by properties.py.
internal static class Unicode
{
    private static readonly Dictionary<string, Func<int, bool>> tests = [];
    internal static readonly Dictionary<string, HashSet<string>> Sequences = [];
    internal static readonly Dictionary<int, string> Upper = [];
    private static readonly Dictionary<int, int> folds = [];
    private static readonly Dictionary<int, int[]> variants;
    private static readonly string[] categories = new string[0x110000];
    private static string Category(int c) => categories[c];
    private static int Hex(string x) => int.Parse(x, NumberStyles.HexNumber, InvariantCulture);
    private static string Text(IEnumerable<string> codes) => string.Concat(codes.Select(s => char.ConvertFromUtf32(Hex(s))));

    static Unicode()
    {
        tests["ASCII"] = c => c < 128;
        tests["Assigned"] = c => Category(c) != "Cn";
        tests["Any"] = _ => true;
        int start = 0;
        string previous = "Cn";
        using var reader = new StreamReader(typeof(Unicode).Assembly.GetManifestResourceStream("Unicode.txt")!);
        while (reader.ReadLine() is { } line)
        {
            var pair = line.Split(':');
            string name = pair[0], data = pair[1];
            var words = data.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (name == "category")
            {
                int end = Hex(words[0]);
                Array.Fill(categories, previous, start, end - start);
                (start, previous) = (end, words[1]);
            }
            else if (name == "fold") folds[Hex(words[0])] = Hex(words[1]);
            else if (name == "upper") Upper[Hex(words[0])] = Text(words.Skip(1));
            else if (data.StartsWith('+'))
            {
                if (!Sequences.TryGetValue(name, out var set)) Sequences[name] = set = [];
                var codes = data[1..].Split("..", StringSplitOptions.None);
                if (codes.Length == 2)
                    for (int i = Hex(codes[0]); i <= Hex(codes[1]); i++) set.Add(char.ConvertFromUtf32(i));
                else set.Add(Text(data[1..].Split()));
            }
            else
            {
                Func<int, bool> test;
                if (data.StartsWith('='))
                {
                    var category = data[1..];
                    test = c => category == "LC" ? Category(c) is "Lu" or "Ll" or "Lt" :
                        Category(c).StartsWith(category, StringComparison.Ordinal);
                }
                else
                {
                    var ends = words.SelectMany(w => w.Split('-').Select(Hex)).ToArray();
                    test = c => Array.BinarySearch(ends, c) is var index && (index >= 0 || (index & 1) == 0);
                }
                foreach (var alias in name.Split())
                    tests[(data.StartsWith('=') ? "gc=" : "") + alias] = test;
            }
        }
        Array.Fill(categories, previous, start, categories.Length - start);
        Sequences["RGI_Emoji"] = [.. Sequences.Values.SelectMany(x => x)];
        variants = folds.Keys.GroupBy(Fold).ToDictionary(g => g.Key, g => g.Append(g.Key).ToArray());
    }

    internal static int Fold(int c) => folds.GetValueOrDefault(c, c);
    internal static int[]? Variants(int c) => variants.GetValueOrDefault(Fold(c));
    internal static Func<int, bool>? Property(string name)
    {
        if (!name.Contains('=')) return tests.GetValueOrDefault(name) ?? tests.GetValueOrDefault("gc=" + name);
        var parts = name.Split('=');
        if (parts.Length != 2) return null;
        var prefix = parts[0] switch
        {
            "General_Category" or "gc" => "gc=", "Script" or "sc" => "sc=",
            "Script_Extensions" or "scx" => "scx=", _ => null
        };
        return prefix == null ? null : tests.GetValueOrDefault(prefix + parts[1]);
    }
}
