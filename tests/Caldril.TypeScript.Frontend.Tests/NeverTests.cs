namespace Caldril.TypeScript.Frontend.Tests;

public sealed class NeverTests
{
    [Fact]
    public async Task ExhaustiveDefaultsAndNeverArguments()
    {
        await Prints("""
            type Expr = { tag: "n"; n: number } | { tag: "s"; s: string };
            function impossible(x: never): never { return x; }
            function show(x: Expr): string {
              switch (x.tag) {
                case "s": return x.s;
                case "n": return String(x.n);
                default: { const end: never = x; return impossible(end); }
              }
            }
            console.log(show({ tag: "n", n: 3 }));
            console.log(show({ tag: "s", s: "done" }));
            """, "3\ndone\n");
    }

    [Fact]
    public async Task OnlyTheSelectedBranchRunsAndItsExceptionLeavesTheExpression()
    {
        await Prints("""
            function fail(site: string): never { console.log(site); throw new Error(site); }
            function get(x: number | undefined): number { return x ?? fail("missing"); }
            function pick(b: boolean): string { return b ? fail("left") : "right"; }
            function stop(): number { return fail("named"); }
            const closure = (): string => fail("closure");
            console.log(get(0));
            console.log(pick(false));
            try { console.log(get(undefined)); } catch { console.log("caught"); }
            try { console.log(pick(true)); } catch { console.log("caught"); }
            try { console.log(stop()); } catch { console.log("caught"); } finally { console.log("finally"); }
            try { console.log(closure()); } catch { console.log("caught"); }
            """,
            "0\nright\nmissing\ncaught\nleft\ncaught\nnamed\ncaught\nfinally\nclosure\ncaught\n");
    }

    [Fact]
    public async Task NeverSlotsInArraysFieldsGenericArgumentsAndPromises()
    {
        await Prints("""
            function fail(): never { throw new Error("failed"); }
            class Box<T> { readonly items: T[]; constructor(items: T[]) { this.items = items; } }
            class Field { readonly value: never; constructor(value: never) { this.value = value; } }
            function field(x: Field): string { return x.value; }
            const empty: never[] = [];
            const box = new Box<never>(empty);
            console.log(box.items.length);
            async function reject(): Promise<never> { return fail(); }
            async function adopt(): Promise<number> { return reject(); }
            const fresh: () => Promise<string> = async (): Promise<never> => fail();
            try { console.log(await fresh()); } catch { console.log("fresh"); }
            const work = async (): Promise<string> => await reject();
            try { console.log(await adopt()); } catch { console.log("adopt"); }
            try { console.log(await work()); } catch { console.log("await"); }
            try { console.log(field(new Field(fail()))); } catch { console.log("field"); }
            """, "0\nfresh\nadopt\nawait\nfield\n");
    }

    [Fact]
    public async Task ExplicitWideningCopyAndForwardingArrowRun()
    {
        await Prints("""
            const xs: number[] = [1, 2];
            const ys: ReadonlyArray<number | string> = [...xs];
            xs[0] = 9;
            const f = (x: number | string): boolean => x === 1;
            const g: (x: number) => boolean = (x) => f(x);
            console.log(ys[0]);
            console.log(g(1));
            """, "1\ntrue\n", TestLevel.Level3);
    }

    [Fact]
    public async Task BottomOperandsPreserveShortCircuitingAndEarlierEffects()
    {
        await Prints("""
            function fail(): never { console.log("fail"); throw new Error(); }
            function first(): number { console.log("first"); return 3; }
            function last(): number { console.log("last"); return 1; }
            function sum(a: number, b: number, c: number): number { return a + b + c; }
            function guard(b: boolean): boolean { return b && fail(); }
            console.log(guard(false));
            try { console.log(sum(first(), fail(), last())); } catch {}
            try { console.log(first() + fail()); } catch {}
            try { if (fail()) console.log("after"); } catch {}
            try { const xs: number[] = [fail()]; console.log(xs.length); } catch {}
            try { await fail(); } catch {}
            """, "false\nfirst\nfail\nfirst\nfail\nfail\nfail\nfail\n");
    }

    [Fact]
    public async Task AFalseAssertionToNeverEvaluatesItsOperandThenHardTraps()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function read(): number { console.log("read"); return 1; }
            try { const n: never = read() as never; console.log(n); }
            catch { console.log("caught"); }
            """, expectedTrap: "TypeMismatch");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Equal("read\n", run.StandardOutput.Replace("\r\n", "\n"));
        Assert.Contains("expected a value of type never", run.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ImportedFunctionsKeepTheirDeclaredOrInstantiatedResultSlots()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Bottom", [], ("fail.ts", """
            export function fail(): never { throw new Error("named"); }
            export function stop<T>(): T { throw new Error("generic"); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [("app.ts", """
            import { fail, stop } from "Bottom/fail.ts";
            function named(): number { return fail(); }
            function generic(): string { return stop<never>(); }
            try { console.log(named()); } catch (e) { if (e instanceof Error) console.log(e.message); }
            try { console.log(generic()); } catch (e) { if (e instanceof Error) console.log(e.message); }
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("named\ngeneric\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task AUnionMethodAndAnOptionalCallTerminateOnlyOnTheSelectedPath()
    {
        await Prints("""
            function fail(): never { throw new Error("fail"); }
            class A { read(): never { return fail(); } }
            class B { read(): number { return 7; } }
            function read(x: A | B): number { return x.read(); }
            function optional(f: (() => never) | undefined): string { return f?.() ?? "absent"; }
            console.log(read(new B()));
            try { console.log(read(new A())); } catch { console.log("method"); }
            console.log(optional(undefined));
            try { console.log(optional(fail)); } catch { console.log("call"); }
            """, "7\nmethod\nabsent\ncall\n");
    }

    [Theory]
    [InlineData("function bad(): never {}", "cannot have a reachable end point")]
    [InlineData("function f(x: never): void {} f(1);", "not assignable to parameter of type 'never'")]
    [InlineData("const xs: never[] = [1];", "not assignable to type 'never'")]
    public async Task RefusalsNameTheRule(string source, string message)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, item => item.Message.Contains(message, StringComparison.Ordinal));
    }

    private static async Task Prints(string source, string expected, TestLevel level = TestLevel.Level4)
    {
        var result = level == TestLevel.Level3
            ? await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source)
            : await Toolchain.RunLevel4Async(source);
        Assert.True(result.ExitCode == 0, result.StandardError);
        Assert.Equal(expected, result.StandardOutput.Replace("\r\n", "\n"));
    }
}
