namespace Caldril.TypeScript.Frontend.Tests;

// Both named and anonymous local class expressions are excluded from level 2.
public sealed class ClassExpressionTests
{
    [Fact]
    public async Task ANamedExpressionCapturingABindingIsRefused() =>
        await RefusesLocalClass("""
            class Item {}
            function make(n: number) {
              return class Item {
                start = n;
                constructor(step: number) { n += step; }
                bump(): number { return ++n; }
                same(x: unknown): boolean { const Alias = Item; return x instanceof Alias; }
              };
            }
            const A = make(10);
            const B = make(30);
            const x = new A(2);
            const y = new A(5);
            const z = new B(1);
            console.log(A === A, A === B, x.start, y.start, x.bump(), y.bump(), z.bump());
            console.log(x instanceof A, x instanceof B, x.same(y), x.same(z), x instanceof Item);
            """);

    [Fact]
    public async Task AnAnonymousExpressionInAFunctionIsRefused() =>
        await RefusesLocalClass("""
            function make(n: number) {
              let assigned: number;
              assigned = n;
              return new (class { value = ++assigned; })();
            }
            console.log(make(4).value);
            """);

    [Fact]
    public async Task AClassExpressionInsideALoopIsRefused() =>
        await RefusesLocalClass("""
            const readers: (() => number)[] = [];
            for (let i = 0; i < 3; i++) {
              let n: number;
              n = i;
              const C = class Inner {
                value = n;
                read(): number { return this instanceof Inner ? this.value : -1; }
              };
              readers.push(() => new C().read());
            }
            console.log(readers[0](), readers[1](), readers[2]());
            """);

    [Fact]
    public async Task AClassClosingOverItsInnerNameIsRefused() =>
        await RefusesLocalClass("""
            function make(start: number) {
              return class Inner {
                value = ++start;
                next(): number { return new Inner().value; }
              };
            }
            let C = make(10);
            const saved = C;
            const x = new C();
            C = make(20);
            console.log(x.next(), new C().value, x instanceof C, x instanceof saved);
            """);

    [Theory]
    [InlineData("class Box<T> { static f() { return class {}; } }")]
    [InlineData("function f() { const C = class { value = n; }; const n = 1; }")]
    public Task RefusesUnavailableEnvironment(string source) => RefusesLocalClass(source);

    private static async Task RefusesLocalClass(string source)
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Message ==
            "Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.");
    }

    [Theory]
    [InlineData("const C = class Inner {}; new Inner();", "TS2304")]
    [InlineData("const C = class { read(): number { return 'bad'; } };", "TS2322")]
    public async Task CheckerEnforcesNameScopeAndMemberTypes(string source, string code)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == code);
    }

    [Fact]
    public async Task AClassExpressionAtModuleScopeHasItsOwnConstructor()
    {
        var run = await Toolchain.RunLevel4Async("""
            const C = class { static accessor n = 1; value = 7; };
            console.log(C.n, new C().value, new C() instanceof C, new C() instanceof (class {}));
            """);
        Assert.Equal((0, "1 7 true false\n"), (run.ExitCode, run.StandardOutput));
    }
}
