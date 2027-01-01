namespace Caldril.TypeScript.Frontend.Tests;

// A catch can observe the identity of a thrown object. VM traps bypass catch.
public sealed class ThrownObjectTests
{
    private static async Task<string> RunAsync(string source, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.CompileAndRunAsync(source, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    // The interpreter's pattern (the corpus's mini-interpreter): a `return` statement throws a
    // signal object, the call catches it, narrows it by `instanceof` and reads its field, and
    // throws anything else on, through a `finally`.
    // spec: VM-TRAP-012(3), VM-TRAP-015(1)
    [Fact]
    public async Task ASignalObjectIsThrownCaughtAndNarrowed()
    {
        var output = await RunAsync("""
            class ReturnSignal {
              constructor(readonly value: number) {}
            }
            class Failure extends Error {}
            function body(n: number): void {
              if (n < 0) throw new Failure(`negative ${n}`);
              throw new ReturnSignal(n * 2);
            }
            let depth = 0;
            function call(n: number): number {
              depth++;
              try {
                body(n);
              } catch (signal) {
                if (signal instanceof ReturnSignal) {
                  return signal.value;
                }
                throw signal;
              } finally {
                depth--;
              }
              return 0;
            }
            console.log(call(21));
            try {
              call(-1);
            } catch (e) {
              console.log(e instanceof Failure ? `failed: ${e.message}` : "other");
            }
            console.log(depth);
            """);
        Assert.Equal("42\nfailed: negative -1\n0\n", output);
    }

    // The catch receives the very object thrown: `===` holds, through a rethrow, a closure that
    // throws the caught value again, and a union of classes thrown where it is passed.
    [Fact]
    public async Task ACaughtObjectIsTheThrownObject()
    {
        var output = await RunAsync("""
            class Point {
              constructor(readonly x: number) {}
            }
            class Signal {
              constructor(readonly code: number) {}
            }
            const thrown = new Point(3);
            try {
              try {
                throw thrown;
              } catch (inner) {
                console.log(inner === thrown);
                const again = (): void => {
                  throw inner;
                };
                again();
              }
            } catch (outer) {
              console.log(outer === thrown);
              if (outer instanceof Point) console.log(outer.x);
            }
            function fail(x: Error | Point | Signal): void {
              throw x;
            }
            const values = [new Error("e"), new Point(1), new Signal(2)];
            for (const v of values) {
              try {
                fail(v);
              } catch (e) {
                if (e instanceof Error) console.log(`error ${e.message} ${e === v}`);
                else if (e instanceof Point) console.log(`point ${e.x} ${e === v}`);
                else if (e instanceof Signal) console.log(`signal ${e.code} ${e === v}`);
              }
            }
            """);
        Assert.Equal("true\ntrue\n3\nerror e true\npoint 1 true\nsignal 2 true\n", output);
    }

    // An object thrown in an async function reaches the awaiter's catch as itself, and a generic
    // class's object is thrown and narrowed at its instantiation.
    [Fact]
    public async Task ObjectsCrossAnAwaitAndGenericOnesAreThrown()
    {
        var output = await RunAsync("""
            class Signal {
              constructor(readonly code: number) {}
            }
            class Carrier<T> {
              constructor(readonly payload: T) {}
            }
            async function work(): Promise<number> {
              throw new Signal(9);
            }
            async function run(): Promise<void> {
              try {
                await work();
              } catch (e) {
                if (e instanceof Signal) console.log(`async ${e.code}`);
              }
            }
            await run();
            function carry(text: string): void {
              throw new Carrier<string>(text);
            }
            try {
              carry("cargo");
            } catch (e) {
              if (e instanceof Carrier) console.log("carried");
            }
            """);
        Assert.Equal("async 9\ncarried\n", output);
    }

    [Fact]
    public async Task AGenericErrorKeepsItsMessageAndIdentity()
    {
        var output = await RunAsync("""
            class Fault<T> extends Error {
              constructor(readonly detail: T) { super("fault"); }
            }
            const fault = new Fault<number>(42);
            console.log(String(fault) + " " + fault.toString());
            try { throw fault; } catch (e) {
              if (e instanceof Error) console.log(`${e === fault} ${e.message}`);
            }
            """);
        Assert.Equal("Error: fault Error: fault\ntrue fault\n", output);
    }

    // An ordinary object carries no error message. Report the program code after cleanup.
    // spec: VM-TRAP-008(5), VM-TRAP-012(4)
    [Fact]
    public async Task AnUncaughtObjectReportsTheProgramCodeAfterCleanup()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Halt {
              constructor(readonly at: number) {}
            }
            try {
              throw new Halt(4);
            } finally {
              console.log("cleanup");
            }
            """, expectedTrap: "Caldril.TypeScript.Runtime.Error");
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("cleanup\n", run.StandardOutput.Replace("\r\n", "\n"));
        Assert.StartsWith("trap Caldril.TypeScript.Runtime.Error: Uncaught exception", run.StandardError, StringComparison.Ordinal);
    }

    // A TypeScript catch never catches a trap, whatever the program throws elsewhere: an index out
    // of range is a bug, and it ends the run past the
    // catch.
    // spec: VM-TRAP-002(3)
    [Fact]
    public async Task ACatchStillNeverCatchesATrap()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class Signal {}
            const xs: number[] = [1];
            try {
              if (xs.length > 5) throw new Signal();
              console.log(xs[3]);
            } catch (e) {
              console.log("caught");
            }
            """, expectedTrap: "InvalidArray");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Equal("", run.StandardOutput);
        Assert.DoesNotContain("caught", run.StandardOutput, StringComparison.Ordinal);
    }

    // The catch variable is unknown. Rethrowing it preserves the replacement value too.
    [Fact]
    public async Task ACaughtVariableIsUnknown()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Signal {}
            function test(replace: boolean): void {
              try {
                throw new Signal();
              } catch (e) {
                if (replace) e = 5;
                throw e;
              }
            }
            try {
              test(false);
            } catch (e) {
              console.log(e instanceof Signal);
            }
            try { test(true); } catch (e) { console.log(e === 5); }
            test(true);
            """, expectedTrap: "Caldril.TypeScript.Runtime.Error");
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("true\ntrue\n", run.StandardOutput.Replace("\r\n", "\n"));
        Assert.StartsWith("trap Caldril.TypeScript.Runtime.Error: Uncaught exception", run.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ThrowingUnknownChecksItsValue()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Signal {}
            function fail(value: unknown): void { throw value; }
            const signal = new Signal();
            try { fail(signal); } catch (e) {
              console.log(e === signal);
              e = undefined;
              console.log(e == null);
            }
            try { fail(null); } catch (e) { console.log(e === null); }
            fail(null);
            """, expectedTrap: "Caldril.TypeScript.Runtime.Error");
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("true\ntrue\ntrue\n", run.StandardOutput.Replace("\r\n", "\n"));
        Assert.StartsWith("trap Caldril.TypeScript.Runtime.Error: Uncaught exception", run.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AssigningTheCatchBindingInALoopReplacesTheThrownObject()
    {
        var output = await RunAsync("""
            class A {}
            class B {}
            try {
              try { throw new A(); }
              catch (e) {
                for (e of [new B()]) {}
                throw e;
              }
            } catch (e) { console.log(e instanceof B); }
            """);
        Assert.Equal("true\n", output);
    }

    // A rethrow must preserve the value even when the VM needs an error wrapper.
    [Theory]
    [InlineData("const value = 1;")]
    [InlineData("const value = [new Error('x')];")]
    [InlineData("const value = { code: 1 };")]
    [InlineData("const value = (): number => 1;")]
    [InlineData("class S {} function missing(): S | null { return null; } const value = missing();")]
    public async Task AThrownValueSurvivesARethrow(string declaration)
    {
        var output = await RunAsync($$"""
            {{declaration}}
            try {
                try { throw value; } catch (first) { throw first; }
            } catch (second) {
                console.log(second === value);
            }
            """);
        Assert.Equal("true\n", output);
    }
}
