using Caldril.TypeScript.Frontend;

namespace Caldril.Hil.Combine;

internal enum Link { None, Published, Namespace, Parallel }

// The blocks share a number. Each can observe the preceding result
// and change what the next block will see.
internal sealed record Wide(int Initial, Link Link, Block[] Steps)
{
    internal const int First = 1_000_000;

    internal static Wide Pick(int seed)
    {
        // Keep the shuffle independent of the host's random library.
        uint state = unchecked((uint)seed * 2654435761);
        int Next(int count)
        {
            state = unchecked(state * 1664525 + 1013904223);
            return (int)(((ulong)state * (uint)count) >> 32);
        }

        var initial = Next(8) + 1;
        var link = Next(16) switch { 0 => Link.Published, 1 => Link.Namespace, 2 => Link.Parallel, _ => Link.None };
        var count = Next(2) + 3;
        Block[] candidates = seed < 2 * First ? [.. Block.All] : [.. Block.All, .. Block.Variants()];
        for (var i = 0; i < count; ++i)
        {
            var j = i + Next(candidates.Length - i);
            (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
            candidates[i] = candidates[i].Render(Next(4) == 0);
        }
        return new(initial, link, candidates[..count]);
    }

    internal string Label => $"{Link}/{string.Join('/', Steps.Select(s => s.Name))}";

    internal IEnumerable<Wide> Subsets()
    {
        for (var mask = 0; mask < 1 << Steps.Length; ++mask)
        {
            var subset = this with { Steps = [.. Steps.Where((_, i) => (mask & (1 << i)) != 0)] };
            if (Link != Link.None) yield return subset with { Link = Link.None };
            yield return subset;
        }
    }

    internal TypeScriptSourceFile[] Sources(Sample sample)
    {
        List<TypeScriptSourceFile> files = [];
        var init = Initial.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var from = $"'./{sample.Library}'";
        List<string> lines = [];
        switch (Link)
        {
            case Link.Published:
                files.Add(new(sample.Library, """
                    export const units: number = "😀".length;
                    export function plus(x: number, text: string): number { return x + text.length; }
                    """));
                lines.Add($"import {{ units, plus }} from {from};");
                lines.Add($"console.log(units, plus({init}, '😀'), '😀'.length);");
                init = $"plus({init}, '😀')";
                break;
            case Link.Namespace:
                files.Add(new(sample.Library, Initial % 2 == 0
                    ? "const value = 1; export { value as '2', value as '10', value as '.#exports' };"
                    : "export const z = 1; export const a = 2;"));
                lines.Add($"import * as api from {from};");
                lines.Add("function names(value: object) { return Object.keys(value).join(); }");
                lines.Add("console.log(names(api), Object.keys(api).join(), Object.hasOwn(api, '.#exports'), 'toString' in api);");
                break;
            case Link.Parallel:
                files.Add(new(sample.Library, """
                    console.log("enter"); await 0; console.log("resume"); export const a = await 1;
                    """));
                files.Add(new(sample.Sibling, "console.log('other'); export const b = await 2;"));
                lines.Add($"import {{ a }} from {from}; import {{ b }} from './{sample.Sibling}';");
                lines.Add("console.log(a,b);");
                init += " + a + b";
                break;
        }
        lines.Add($"let n: number = {init};");
        lines.Add(Body(Steps));
        lines.Add("console.log(n);");
        files.Insert(0, new(sample.Entry, string.Join('\n', lines)));
        return [.. files];
    }

    private static string Body(ReadOnlySpan<Block> steps)
    {
        if (steps.IsEmpty) return "";
        var first = steps[0];
        var rest = Body(steps[1..]);
        if (first.Name == "namespace") return first.Source + "\n" + rest;
        var source = "{\n" + first.Source + "\n}";
        // A namespace cannot be enclosed by a statement.
        const string marker = "/*next*/";
        if (!source.Contains(marker, StringComparison.Ordinal)) return source + "\n" + rest;
        if (rest.Contains("namespace Parts", StringComparison.Ordinal))
            return source.Replace(marker, "", StringComparison.Ordinal) + "\n" + rest;
        return source.Replace(marker, rest, StringComparison.Ordinal);
    }
}
