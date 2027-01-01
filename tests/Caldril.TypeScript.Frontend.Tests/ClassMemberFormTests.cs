namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ClassMemberFormTests
{
    [Fact]
    public async Task StaticAutoAccessorUsesOrderedClassStorage()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class C {
              static accessor count = 2;
              static { C.count += 1; }
              static get next(): number { return C.count + 1; }
            }
            console.log(C.next);
            C.count = 8;
            console.log(C.count);
            """, nameof(StaticAutoAccessorUsesOrderedClassStorage));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("4\n8", run.StandardOutput.Replace("\r", "").Trim());
    }

    [Fact]
    public async Task DirectOverloadsUseTheImplementationAndCheckResults()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class C {
              static id(x: number): number;
              static id(x: string): string;
              static id(x: number | string): number | string { return x; }
            }
            console.log(C.id(3) + 1, C.id("a") + "b");
            """, nameof(DirectOverloadsUseTheImplementationAndCheckResults));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("4 ab", run.StandardOutput.Trim());
    }

    [Theory]
    [InlineData("class A { x = 1 } class D extends A { y = 2 } class C { static update(xs: D[]): void; static update(xs: A[]): void { xs.push(new A()); } } const ds: D[] = [new D()]; C.update(ds);", "Writing 'A' into the overload's 'D[]' is not in Caldril at level 4. Write an element accepted by every overload or make a wider copy first.")]
    [InlineData("class A { m(): void; }", "implementation is missing")]
    [InlineData("class A { constructor(); }", "implementation is missing")]
    public async Task MissingImplementationsAndUnrepresentedReceiversAreRefused(string source, string reason)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains(reason, StringComparison.Ordinal));
    }
}
