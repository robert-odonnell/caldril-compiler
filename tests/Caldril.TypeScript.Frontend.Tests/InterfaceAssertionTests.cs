namespace Caldril.TypeScript.Frontend.Tests;

public sealed class InterfaceAssertionTests
{
    [Theory]
    [InlineData("""
        interface I { n: number; get(): number }
        class C implements I { n = 3; get(): number { return this.n; } }
        const c = new C();
        const i = c as I;
        i.n = 5;
        console.log(i.get(), c.n, i === c, (<I>c).get(), (new C() as I).get());
        """, "5 5 true 5 3\n")]
    [InlineData("""
        interface I { get(): number }
        class C { get(): number { return 1; } }
        class D extends C { override get(): number { return 2; } }
        const d: C = new D();
        const absent: C | undefined = undefined;
        console.log((d as I).get(), (d as I | undefined)!.get(), (absent as I | undefined) === undefined);
        function present(c: C | undefined): number { return (c as I).get(); }
        console.log(present(d));
        """, "2 2 true\n2\n")]
    [InlineData("""
        interface I<T> { get(): T }
        class C<T> implements I<T> { v: T; constructor(v: T) { this.v = v; } get(): T { return this.v; } }
        class D extends C<number> { constructor() { super(8); } }
        function read<T>(c: C<T>): T { return (c as I<T>).get(); }
        console.log((new D() as I<number>).get(), read(new C("s")), (new C(2) as I<number>).get());
        """, "8 s 2\n")]
    [InlineData("""
        interface I { get(): number }
        interface J extends I { extra: string }
        class C implements I { get(): number { return 1; } }
        class D extends C implements J { extra = "e"; }
        function up(j: J): number { return (j as I).get(); }
        function fromView(i: I): string { return i instanceof D ? (i as J).extra : "absent"; }
        function fromClass(c: C): string { return c instanceof D ? (c as J).extra : "absent"; }
        console.log(up(new D()), fromView(new D()), fromClass(new D()));
        """, "1 e e\n")]
    [InlineData("""
        interface I { get(): number }
        class C implements I { get(): number { return 1; } }
        class D extends C { override get(): number { return 2; } }
        function ofClass<T extends C>(c: T): number { return (c as I).get(); }
        function ofView<T extends I>(i: T): number { return (i as I).get(); }
        console.log(ofClass(new C()), ofClass(new D()), ofView(new D()), ofView({ get() { return 3; } }));
        """, "1 2 2 3\n")]
    public async Task AnAssertionViewsTheSameObject(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal(expected, run.StandardOutput);
        Assert.Equal(0, run.ExitCode);
    }

    [Theory]
    [InlineData("i: I", "i")]
    [InlineData("c: C", "c")]
    public async Task AnObjectAssertionWithNoTestIsRefused(string parameter, string value)
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, $$"""
            interface I { get(): number }
            interface J extends I { extra: string }
            class C implements I { get(): number { return 1; } }
            function read({{parameter}}): string { return ({{value}} as J).extra; }
            read(new C());
            """);
        Assert.Null(result.Image);
        Assert.Equal("Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.",
            Assert.Single(result.Diagnostics.Items).Message);
    }

    [Fact]
    public async Task ACheckableAssertionRejectsAbsence()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface I { get(): number }
            class C implements I { get(): number { return 1; } }
            function present(c: C | undefined): number { return (c as I).get(); }
            console.log(present(new C()));
            present(undefined);
            """, expectedTrap: "TypeMismatch");
        Assert.Equal((1, "1\n"), (run.ExitCode, run.StandardOutput));
        Assert.Contains("expected a value of type I", run.StandardError);
    }

    [Fact]
    public async Task AReadOfAFreshInstanceIsAllowed()
    {
        var run = await Toolchain.RunLevel4Async(
            "interface W { n: number } class C { constructor(readonly n: number) {} } const w = new C(1) as W; console.log(w.n);");
        Assert.Equal((0, "1\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task AnAssertionKeepsTheRulesOfAnAssignment()
    {
        var compilation = await Toolchain.CompileAsync(
            "interface W { n: number } class C { constructor(readonly n: number) {} } function f<T extends C>(c: T): W { return c as W; }");
        Assert.Null(compilation.Image);
        Assert.Equal("Treating a readonly member as writable is not in Caldril at level 4. The source type is 'T' and the destination is 'W' at 'n'. Make a writable copy first.",
            Assert.Single(compilation.Diagnostics.Items).Message);
    }
}
