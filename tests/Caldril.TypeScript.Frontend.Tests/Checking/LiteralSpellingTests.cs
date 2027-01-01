namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class LiteralSpellingTests
{
    // The native .types writer supplies the lexical context. A context-free
    // index query can legitimately print the canonical literal instead.
    private static string Display(string expression) =>
        TypeLocationDisplayTests.TypeAt($"const value = {expression};", "value");

    // computedMemberNamesNonWidening, narrowingNoInfer1 and
    // declarationEmitNonAsciiStringLiteralType.
    [Theory]
    [InlineData("{ tag: 'a' } as const", "{ readonly tag: 'a'; }")]
    [InlineData("{ tag: `⚠️` } as const", "{ readonly tag: `⚠️`; }")]
    [InlineData("{ tag: 'a' as const }", "{ tag: 'a'; }")]
    [InlineData("{ tag: 'a' as 'a' }", "{ tag: 'a'; }")]
    [InlineData("{ tag: 'a' }", "{ tag: string; }")]
    [InlineData("{ tag: 'a' as string }", "{ tag: string; }")]
    [InlineData("{ '🤪': 1 }", "{ '\\uD83E\\uDD2A': number; }")]
    [InlineData("'🤪'", "\"🤪\"")]
    [InlineData("'\\x001'", "\"\\x001\"")]
    [InlineData("'\\x00a'", "\"\\0a\"")]
    public void PreserveSpellingOnlyForEquivalentInitializers(string expression, string expected) =>
        Assert.Equal(expected, Display(expression));
}
