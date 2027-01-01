using System.Collections.Concurrent;

namespace Caldril.TypeScript.Frontend.Syntax;

// The text of tokens, each kept once: a program has a few hundred thousand different words and signs, and tens of millions
// of tokens. What is long is mostly there once anyway, and stays its own.
internal static class TokenText
{
    private const int Longest = 40, Most = 1 << 20;
    private static readonly ConcurrentDictionary<string, string> known = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> bySpan = known.GetAlternateLookup<ReadOnlySpan<char>>();
    private static int count;

    internal static string Of(ReadOnlySpan<char> text)
    {
        if (text.Length == 0) return "";
        if (text.Length > Longest) return text.ToString();
        if (bySpan.TryGetValue(text, out var one)) return one;
        var made = text.ToString();
        // A service that runs for long sees more and more words.
        if (count >= Most) return made;
        one = known.GetOrAdd(made, made);
        if (ReferenceEquals(one, made)) Interlocked.Increment(ref count);
        return one;
    }
}
