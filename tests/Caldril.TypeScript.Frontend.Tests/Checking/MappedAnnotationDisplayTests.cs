namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class MappedAnnotationDisplayTests
{
    [Fact]
    public void MappedOptionalityIsSeparateFromTheOriginalDeclaration()
    {
        const string source = """
            interface A { some(): boolean; flag: boolean; already?: boolean }
            declare const x: { [K in keyof A]?: boolean };
            x;
            """;
        Assert.Equal("{ some?: boolean | undefined; flag?: boolean | undefined; already?: boolean; }",
            TypeLocationDisplayTests.TypeAt(source, "x", strict: true));
    }

    [Fact]
    public void InstantiatedKeyConstraintUsesTheResolvedKeys()
    {
        const string source = """
            interface Store<T> { get<K extends keyof T>(k: K): unknown }
            declare const s: Store<{ msg: string }>;
            s.get('msg');
            """;
        Assert.Equal("<K extends \"msg\">(k: K) => unknown", TypeLocationDisplayTests.TypeAt(source, "s.get"));
    }
}
