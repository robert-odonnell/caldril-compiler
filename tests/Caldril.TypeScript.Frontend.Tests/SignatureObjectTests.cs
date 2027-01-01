namespace Caldril.TypeScript.Frontend.Tests;

public sealed class SignatureObjectTests
{
    [Theory]
    [InlineData("""
        interface Gen<T> { (): T }
        class Holder { constructor(public gen: Gen<number>) {} }
        function call<T>(gen: Gen<T>): T { return gen(); }
        const f = () => 42;
        const h = new Holder(f);
        console.log(call(h.gen), h.gen === f);
        """, "42 true")]
    [InlineData("""
        class Item { value = 7; }
        interface Factory<T> { new (): T }
        class Holder { constructor(public factory: Factory<Item>) {} }
        function make(f: { new (): Item }): Item { return new f(); }
        const h = new Holder(Item);
        console.log(make(h.factory).value, h.factory === Item);
        """, "7 true")]
    [InlineData("""
        class Holder { f: { (): number; (i: number): number } = () => 4; }
        const h = new Holder();
        const f = h.f;
        console.log(f(), f(2), f === h.f);
        """, "4 4 true")]
    public async Task SignatureOnlyValuesKeepIdentity(string source, string expected)
    {
        var run = await Toolchain.CompileAndRunAsync(source, nameof(SignatureOnlyValuesKeepIdentity));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput.Trim());
    }

    // A signature with no executable use needs no dispatch table.
    [Theory]
    [InlineData("interface F { (): number; x: number } function f(x: F) {}")]
    [InlineData("interface F { new (): F; x: number } function f(x: F) {}")]
    [InlineData("interface F { (): void; (n: number): string } function f(x: F) {}")]
    [InlineData("interface F { (...n: string[]): number; (n: number): number } function f(x: F) {}")]
    [InlineData("interface F { (): number; new (): F } function f(x: F) {}")]
    public async Task UnusedSignaturesCanBeDeclared(string source)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
        Assert.NotNull(compilation.Image);
    }
}
