namespace Caldril.TypeScript.Frontend.Tests;

// The local class exclusion applies from level 2, including in a library.
public sealed class LocalClassTests
{
    [Fact]
    public async Task AnEscapingConstructorIsRefused() =>
        await RefusesLocalClass("""
            function make(n: number) {
              class Item {
                start = n;
                constructor(amount: number) { n += amount; }
                bump(): number { return ++n; }
                same(x: unknown): boolean { return x instanceof Item; }
              }
              return Item;
            }
            const A = make(10);
            const B = make(30);
            const x = new A(2);
            const y = new A(5);
            const z = new B(1);
            console.log(A === A, A === B, x.start, y.start, x.bump(), y.bump(), z.bump());
            console.log(x instanceof A, x instanceof B, x.same(y), x.same(z), z.same(x));
            """);

    [Fact]
    public async Task ALoopLocalClassIsRefused() =>
        await RefusesLocalClass("""
            const readers: (() => number)[] = [];
            for (let i = 0; i < 3; i++) {
              class Local { read(): number { return i; } }
              readers.push(() => new Local().read());
            }
            console.log(readers[0](), readers[1](), readers[2]());
            """);

    [Fact]
    public async Task ALocalClassUsedByAHoistedClosureIsRefused() =>
        await RefusesLocalClass("""
            function f(): number {
              function read(): number { return new C().n; }
              class C { n = 7; }
              return read();
            }
            console.log(f());
            """);

    [Fact]
    public async Task EarlyIndirectClassReadIsRefused() =>
        await RefusesLocalClass("""
            function f(): void {
              function read(): void { console.log(C === C); }
              read();
              class C {}
            }
            f();
            """);

    [Fact]
    public async Task BlockClassShadowsFileClassAndCapturesFieldInitializer()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class C { value = 1; }
            const outer = new C();
            {
              let n = 5;
              class C { value = n; }
              const Alias = C;
              n = 8;
              console.log(new Alias().value, outer instanceof Alias, C === Alias);
            }
            console.log(outer instanceof C);
            """);
        Assert.Equal("8 false true\ntrue\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task AClassInAStaticBlockIsRefused() =>
        await RefusesLocalClass("""
            class Boot {
              static {
                let n = 3;
                class C { read(): number { return n; } }
                n++;
                console.log(new C().read());
              }
            }
            """);

    [Fact]
    public async Task ALibraryFunctionCannotDefineALocalClass()
    {
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level2, "Local", null, [], ("factory.ts", """
            export function value(n: number): number {
              class C { n = n; }
              const x = new C();
              return x instanceof C ? x.n : -1;
            }
            """));
        Assert.Null(result.Image);
        Assert.Equal(LocalClassMessage, Assert.Single(result.Diagnostics.Items).Message);
    }

    [Fact]
    public async Task CheckerRejectsUnassignedCapturedVariable()
    {
        var result = await Toolchain.CompileAsync("""
            function f(): void {
              let n: number;
              class C { read(): number { return n; } }
            }
            """);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS2454");
    }

    [Fact]
    public async Task AStaticAutoAccessorWorksAtModuleScope()
    {
        var run = await Toolchain.RunLevel4Async("class C<T> { static accessor n = 1; } console.log(C.n);");
        Assert.Equal((0, "1\n"), (run.ExitCode, run.StandardOutput));
    }

    private const string LocalClassMessage =
        "Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.";

    private static async Task RefusesLocalClass(string source)
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Message == LocalClassMessage);
    }
}
