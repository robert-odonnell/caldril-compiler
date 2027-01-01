namespace Caldril.TypeScript.Frontend.Tests;

// The assigned type of an evolving let is determined at each read.
public sealed class EvolvingLetTests
{
    [Fact]
    public async Task AnEvolvingExportIsInitializedBeforeTheImporterReadsIt()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("l.ts", "let x; x = 1; console.log(x); export { x };"));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", "import { x } from 'Lib/l.ts'; console.log(x);")]);
        Assert.Equal((0, "1\n1\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task ReadsFollowAssignmentsAndControlFlow()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function example(flag: boolean): void {
                let x;
                console.log(x === undefined);
                console.log((x = 3) + 1);
                if (flag) { x = "yes"; } else { x = 7; }
                if (typeof x === "string") { console.log(x + "!"); }
                else { console.log(x + 1); }
                x = false;
                console.log(x);
            }
            example(true);
            example(false);
            for (let i = 0; i < 2; i++) {
                let x;
                console.log(x === undefined);
                x = i;
                console.log(x);
            }
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true\n4\nyes!\nfalse\ntrue\n4\n8\nfalse\ntrue\n0\ntrue\n1\n",
            run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task ClosureReadsTheLastAssignmentAndPreservesIdentity()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class Box { constructor(public value: number) {} }
            function check(): void {
                let x;
                x = 3;
                console.log(x++);
                console.log(x);
                const numbers = [5];
                x = numbers;
                x.push(6);
                console.log(numbers[1]);
                const box = new Box(8);
                x = box;
                const read = () => x;
                console.log(read() === box);
                console.log(read().value);
            }
            check();
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("3\n4\n6\ntrue\n8\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task ABindingCanHoldEitherClass()
    {
        var run = await Toolchain.RunLevel4Async("""
            class A { n = 1; } class B { n = 2; }
            function f(b: boolean) { let x; if (b) x = new A(); else x = new B(); return x.n; }
            console.log(f(true), f(false));
            """);
        Assert.Equal((0, "1 2\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task AnUncheckedRestAssignmentIsRefused()
    {
        var result = await Toolchain.CompileAsync("function f(o: { a: number, b: string }) { let a, x; ({ a, ...x } = o); }");
        Assert.Null(result.Image);
        Assert.Equal("Spreading an unchecked value is not in Caldril at level 4. Validate the source and copy the known fields explicitly.",
            Assert.Single(result.Diagnostics.Items).Message);
    }
}
