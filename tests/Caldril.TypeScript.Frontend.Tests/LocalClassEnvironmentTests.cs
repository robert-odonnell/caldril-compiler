namespace Caldril.TypeScript.Frontend.Tests;

public sealed class LocalClassEnvironmentTests
{
    [Fact]
    public async Task AFactoryCannotCreateALocalPrivateBrand()
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, """
            function make(n: number) {
              return class {
                #value = n;
                read(): number { return this.#value; }
                has(x: object): boolean { return #value in x; }
              };
            }
            const A = make(1);
            const B = make(2);
            const a = new A();
            const b = new B();
            console.log(a.read(), b.read(), a.has(new A()), a.has(b), b.has(a));
            """);
        Assert.Null(result.Image);
        Assert.Equal("Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.",
            Assert.Single(result.Diagnostics.Items).Message);
    }

    [Fact]
    public async Task AnImplicitConstructorCannotCaptureAFactoryParameter()
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, """
            class Base { constructor(public n: number) {} }
            function make(offset: number) {
              class Item extends Base {
                static scale = 3;
                total(): number { return this.n + offset; }
              }
              return Item;
            }
            const A = make(10);
            const B = make(20);
            const alias = A;
            alias.scale += 2;
            const a = new A(A.scale);
            console.log(a.total(), new B(B.scale).total(), a instanceof A, a instanceof B, a instanceof Base);
            """);
        Assert.Null(result.Image);
        Assert.Equal("Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.",
            Assert.Single(result.Diagnostics.Items).Message);
    }
}
