namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class SignatureTruncationTests
{
    private static string Signature(string source)
    {
        var program = NativeProgramTests.Check(new { noLib = true, strict = true }, ("/main.ts", source));
        Assert.DoesNotContain(program.GetProperty("diagnostics").EnumerateArray(), row => row[0].GetString() == "/main.ts");
        var facts = program.GetProperty("files")[0].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        return Assert.Single(facts.GetProperty("signatures").EnumerateArray())[4].GetString()!;
    }

    // compiler/promiseTypeStrictNull.ts
    [Fact]
    public void RepeatedCallbackReferencesConsumeTheBudgetBeforeTheReturnType()
    {
        var signature = Signature("""
            interface Promise<T> { value: T }
            interface PromiseLike<T> { value: T }
            declare function then<T>(
                onfulfilled?: ((value: boolean) => T | PromiseLike<T>) | null,
                onrejected?: ((reason: any) => PromiseLike<never>) | null
            ): Promise<T>;
            then<boolean>();
            """);
        Assert.Equal("(onfulfilled?: ((value: boolean) => boolean | PromiseLike<boolean>) | null | undefined, " +
            "onrejected?: ((reason: any) => PromiseLike<never>) | null | undefined): Promise<...>", signature);
    }

    // compiler/arrayFromAsync.ts
    [Fact]
    public void UnionKeepsEachIterableArgumentButElidesTheArrayResult()
    {
        var signature = Signature("""
            interface Promise<T> { value: T }
            interface PromiseLike<T> { value: T }
            interface ArrayLike<T> { item: T }
            interface AsyncIterable<T> { next: T }
            interface Iterable<T> { advance: T }
            interface Array<T> { [index: number]: T }
            declare function fromAsync<T>(
                iterableOrArrayLike: ArrayLike<T | PromiseLike<T>> | AsyncIterable<T> | Iterable<T | PromiseLike<T>>
            ): Promise<T[]>;
            fromAsync<number>({ next: 1 });
            """);
        Assert.Equal("(iterableOrArrayLike: ArrayLike<number | PromiseLike<number>> | AsyncIterable<number> | " +
            "Iterable<number | PromiseLike<number>>): Promise<...>", signature);
    }

    // compiler/pipeCallbackInferenceCheckOrder.ts
    [Fact]
    public void ExplicitThisIsVisitedLastAndDisplayedFirst()
    {
        var signature = Signature("""
            interface TaggedErrorClass<T, U> { tag: T; state: U }
            interface Pipes {
                pipe<T>(this: TaggedErrorClass<"FooError", { readonly _tag: "FooError" }>,
                    ab: (_: TaggedErrorClass<"FooError", { readonly _tag: "FooError" }>) =>
                        TaggedErrorClass<"FooError", { readonly _tag: "FooError" }> & (new (...args: any[]) => { error: T })
                ): TaggedErrorClass<"FooError", { readonly _tag: "FooError" }>;
            }
            declare const instance: Pipes & TaggedErrorClass<"FooError", { readonly _tag: "FooError" }>;
            declare const input: any;
            instance.pipe<number>(input);
            """);
        const string tag = "TaggedErrorClass<\"FooError\", { readonly _tag: \"FooError\"; }>";
        Assert.Equal($"(this: TaggedErrorClass<...>, ab: (_: {tag}) => {tag} & ...): TaggedErrorClass<...>", signature);
    }

    // The signature, parameter punctuation and number account for 12 bytes.
    // The builder considers the arguments before charging the name "Box".
    [Theory]
    [InlineData(148, "boolean")]
    [InlineData(149, "...")]
    public void TypeArgumentsAreElidedOnlyAfterTheBudgetIsExceeded(int length, string argument)
    {
        var name = new string('n', length);
        var signature = Signature($$"""
            interface Box<T> { value: T }
            declare function produce<T>({{name}}: number): Box<T>;
            produce<boolean>(0);
            """);
        Assert.Equal($"({name}: number): Box<{argument}>", signature);
    }

    [Fact]
    public void ReadonlyPropertyCrossingTheLimitKeepsTheLastMemberAndCountsTheOthers()
    {
        var name = new string('p', 149);
        var signature = Signature($$"""
            declare function read(): {
                readonly {{name}}: number;
                b: number; c: number; d: number; e: number; f: number; g: number;
            };
            read();
            """);
        Assert.Equal($"(): {{ readonly {name}: number; ... 5 more ...; g: number; }}", signature);
    }

    [Theory]
    [InlineData(138, "boolean")]
    [InlineData(139, "...")]
    public void TupleElementsContributeToTheArgumentBudget(int length, string argument)
    {
        var name = new string('n', length);
        var signature = Signature($$"""
            interface Box<T> { value: T }
            declare function produce<T>({{name}}: [number, number]): Box<T>;
            declare const values: [number, number];
            produce<boolean>(values);
            """);
        Assert.Equal($"({name}: [number, number]): Box<{argument}>", signature);
    }
}
