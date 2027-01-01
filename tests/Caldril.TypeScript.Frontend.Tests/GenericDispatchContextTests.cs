namespace Caldril.TypeScript.Frontend.Tests;

public sealed class GenericDispatchContextTests
{
    [Fact]
    public async Task InferredAndExplicitCallsPreserveClassAndFunctionArguments()
    {
        static string Calls(string type) => $$"""
            console.log(first{{type}}("free"), Box.first{{type}}("static"),
                box.first{{type}}("member"), box.through{{type}}("super"));
            """;
        var result = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function first<X>(x: X): X;
            function first<X, Y>(x: X, y: Y): X;
            function first<A, B>(x: A, y?: B): A { return x; }
            class Box<T> {
                constructor(public value: T) {}
                static first<U>(x: U): U { return x; }
                first<U>(x: U): U { return x; }
            }
            class Child<T> extends Box<T> {
                through<U>(x: U): U { return super.first<U>(x); }
            }
            const box = new Child<number>(42);
            """ + "\n" + Calls("") + "\n" + Calls("<string>") + "\nconsole.log(box.value);");
        Assert.Equal("free static member super\nfree static member super\n42\n", result.StandardOutput.ReplaceLineEndings("\n"));
    }
}
