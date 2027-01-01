namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ExceptionLoweringTests
{
    private static async Task<string> RunAsync(string source)
    {
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    // `throw new Error(m)` throws m; `catch (e)` receives it as the `unknown` e, which
    // `instanceof Error` narrows so that `e.message` reads it. `new Error()` has the message "",
    // and `catch { }` needs no binding.
    [Fact]
    public async Task AnErrorThrownAcrossACallIsCaughtAndReadThroughItsMessage()
    {
        var output = await RunAsync("""
            function divide(a: number, b: number): number {
              if (b === 0) throw new Error("division by zero");
              return a / b;
            }
            try {
              console.log(divide(6, 3));
              console.log(divide(1, 0));
              console.log("not reached");
            } catch (e) {
              if (e instanceof Error) console.log("caught: " + e.message);
            }
            try { throw new Error(); } catch (e) { if (e instanceof Error) console.log("[" + e.message + "]"); }
            try { throw new Error("unbound"); } catch { console.log("caught without a binding"); }
            console.log("after");
            """);
        Assert.Equal("2\ncaught: division by zero\n[]\ncaught without a binding\nafter\n", output);
    }

    // A finally runs when its try completes, and when a `break`, `continue` or `return` leaves
    // it (the return's value is computed first). An error thrown in the catch still runs the
    // finally, then continues outward; an error the finally throws replaces the pending one.
    [Fact]
    public async Task AFinallyRunsOnEveryWayOutOfItsTry()
    {
        var output = await RunAsync("""
            function steps(n: number): number {
              let total = 0;
              for (let i = 0; i < n; i++) {
                try {
                  if (i === 1) continue;
                  if (i === 3) break;
                  total += 10;
                } finally {
                  total += 1;
                  console.log("finally " + i);
                }
              }
              return total;
            }
            console.log(steps(5));
            function early(): string {
              try {
                return "from try";
              } finally {
                console.log("cleanup");
              }
            }
            console.log(early());
            function throwing(): void {
              try {
                throw new Error("from try");
              } catch (e) {
                throw new Error("from catch");
              } finally {
                console.log("finally after the catch threw");
              }
            }
            try { throwing(); } catch (e) { if (e instanceof Error) console.log(e.message); }
            function replaced(): void {
              try {
                throw new Error("pending");
              } finally {
                throw new Error("replacement");
              }
            }
            try { replaced(); } catch (e) { if (e instanceof Error) console.log(e.message); }
            """);
        Assert.Equal("finally 0\nfinally 1\nfinally 2\nfinally 3\n24\ncleanup\nfrom try\nfinally after the catch threw\nfrom catch\nreplacement\n", output);
    }

    // `throw e` in the catch that caught e throws the same error again (a rethrow, which keeps
    // its original raise site for the host's report). Narrowing by an early exit
    // (`if (!(e instanceof Error)) throw e;`) also lets the message be read. A catch inside a
    // loop can `break` out of it.
    [Fact]
    public async Task ACaughtErrorIsThrownAgainUnchanged()
    {
        var output = await RunAsync("""
            function nested(): void {
              try {
                try {
                  throw new Error("inner");
                } catch (e) {
                  if (e instanceof Error) console.log("first: " + e.message);
                  throw e;
                } finally {
                  console.log("inner finally");
                }
              } catch (e) {
                if (!(e instanceof Error)) throw e;
                console.log("second: " + e.message);
              }
            }
            nested();
            let tries = 0;
            while (true) {
              tries++;
              try {
                if (tries < 3) throw new Error("attempt " + tries);
                console.log("succeeded on " + tries);
                break;
              } catch (e) {
                if (e instanceof Error) console.log(e.message + " failed");
              }
            }
            """);
        Assert.Equal("first: inner\ninner finally\nsecond: inner\nattempt 1 failed\nattempt 2 failed\nsucceeded on 3\n", output);
    }

    // An error nobody catches ends the run with exit code 1 after the finally bodies on its way
    // out have run. The VM reports the program error code, `trap Caldril.TypeScript.Runtime.Error:
    // <message>` and the stack on stderr.
    [Fact]
    public async Task AnUncaughtErrorEndsTheRunAfterTheFinalliesItLeaves()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function fail(): void { throw new Error("escapes"); }
            console.log("before");
            try {
              fail();
            } finally {
              console.log("on the way out");
            }
            console.log("not reached");
            """);
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("before\non the way out\n", run.StandardOutput.Replace("\r\n", "\n"));
        Assert.Contains("trap Caldril.TypeScript.Runtime.Error: escapes", run.StandardError, StringComparison.Ordinal);
    }

    // An `Error` made with `new` is an object: returned, compared by identity, held in a field,
    // read through `message` and `name` ("Error"), tested with `instanceof`, and thrown later
    // (ErrorObjectTests covers subclasses).
    [Fact]
    public async Task AnErrorIsAValueBeforeItIsThrown()
    {
        var output = await RunAsync("""
            function make(message: string): Error { return new Error(message); }
            const err = make("built");
            console.log(err.message);
            console.log(err.name);
            console.log(err instanceof Error);
            const same = err;
            console.log(same === err);
            console.log(make("a") === make("a"));
            try { throw err; } catch (e) { if (e instanceof Error) console.log("thrown: " + e.message); }
            class Holder { last: Error = new Error("none yet"); }
            const holder = new Holder();
            holder.last = new Error("held");
            console.log(holder.last.message);
            class Box { v: number = 1; }
            console.log(new Box() instanceof Error);
            """);
        Assert.Equal("built\nError\ntrue\ntrue\nfalse\nthrown: built\nheld\nfalse\n", output);
    }

    // A closure created in a catch keeps that catch's error (its message, in a cell): it reads it
    // after the catch has finished, or throws it again. Each run of a catch has its own binding,
    // as in the loop.
    [Fact]
    public async Task AClosureKeepsTheErrorItsCatchCaught()
    {
        var output = await RunAsync("""
            let saved: () => string = () => "none";
            try { throw new Error("kept"); } catch (e) {
              saved = () => e instanceof Error ? e.message : "?";
            }
            console.log(saved());
            let again: () => void = () => { };
            try { throw new Error("later"); } catch (e) { again = () => { throw e; }; }
            try { again(); } catch (f) { if (f instanceof Error) console.log("again: " + f.message); }
            let chain: () => string = () => "end";
            for (let i = 0; i < 3; i++) {
              try { if (i !== 1) throw new Error("e" + i); } catch (e) {
                const before = chain;
                chain = () => (e instanceof Error ? e.message : "?") + " " + before();
              }
            }
            console.log(chain());
            """);
        Assert.Equal("kept\nagain: later\ne2 e0 end\n", output);
    }

    // A try in an arrow function, a method (reading and writing `this`) and a constructor; a
    // catch that both captures its error in a closure and throws it again; a return from a try
    // whose catch would return something else, through its finally.
    [Fact]
    public async Task ATryWorksInClosuresMethodsAndConstructors()
    {
        var output = await RunAsync("""
            const safe = (n: number): string => {
              try {
                if (n < 0) throw new Error("neg");
                return "ok " + n;
              } catch (e) {
                return e instanceof Error ? "bad " + e.message : "?";
              } finally {
                console.log("closure finally " + n);
              }
            };
            console.log(safe(1)); console.log(safe(-1));
            class Account {
              balance: number = 0;
              constructor(start: number) {
                if (start < 0) throw new Error("negative start");
                this.balance = start;
              }
              withdraw(amount: number): number {
                try {
                  if (amount > this.balance) throw new Error("insufficient: " + this.balance);
                  this.balance -= amount;
                  return this.balance;
                } catch (e) {
                  if (e instanceof Error) console.log(e.message);
                  return -1;
                }
              }
            }
            const account = new Account(10);
            console.log(account.withdraw(3)); console.log(account.withdraw(30));
            try { new Account(-5); } catch (e) { if (e instanceof Error) console.log("ctor: " + e.message); }
            function both(): void {
              try {
                throw new Error("both");
              } catch (e) {
                const peek = () => e instanceof Error ? e.message : "?";
                console.log("peek " + peek());
                throw e;
              }
            }
            try { both(); } catch (e) { if (e instanceof Error) console.log("outer " + e.message); }
            function ret(): string { try { return "r"; } catch (e) { return "c"; } finally { console.log("f"); } }
            console.log(ret());
            """);
        Assert.Equal("closure finally 1\nok 1\nclosure finally -1\nbad neg\n7\ninsufficient: 7\n-1\nctor: negative start\npeek both\nouter both\nf\nr\n", output);
    }

    // A function whose every path returns or throws needs no ending return (the binder's flow
    // analysis, as TypeScript's); one declared or inferred `never` is called for its effect.
    [Fact]
    public async Task AFunctionThatOnlyThrowsNeedsNoReturn()
    {
        var output = await RunAsync("""
            function fail(message: string): never { throw new Error(message); }
            function check(n: number): number {
              if (n < 0) fail("negative: " + n);
              return n * 2;
            }
            function positive(n: number): number {
              if (n > 0) return n;
              throw new Error("not positive: " + n);
            }
            function name(n: number): string {
              switch (n) {
                case 1: return "one";
                case 2: return "two";
                default: throw new Error("no name for " + n);
              }
            }
            const quit = () => { throw new Error("from an arrow"); };
            console.log(check(4));
            try { check(-1); } catch (e) { if (e instanceof Error) console.log(e.message); }
            console.log(positive(5));
            try { positive(0); } catch (e) { if (e instanceof Error) console.log(e.message); }
            console.log(name(2));
            try { name(3); } catch (e) { if (e instanceof Error) console.log(e.message); }
            try { quit(); } catch (e) { if (e instanceof Error) console.log(e.message); }
            """);
        Assert.Equal("8\nnegative: -1\n5\nnot positive: 0\ntwo\nno name for 3\nfrom an arrow\n", output);
    }

    [Fact]
    public async Task AThrownStringKeepsItsValue() =>
        Assert.Equal("text\n", await RunAsync("try { throw 'text'; } catch (e) { console.log(e); }"));

    [Theory]
    [InlineData("try { } catch ({ message }) { }", "TS2339: Property 'message' does not exist on type 'unknown'.")]
    [InlineData("try { } catch (e: Error) { }", "TS1196: Catch clause variable type annotation must be 'any' or 'unknown' if specified.")]
    [InlineData("try { } catch (e) { throw e.message; }", "TS18046: 'e' is of type 'unknown'.")]
    [InlineData("const err = new Error(42);", "TS2769: No overload matches this call.")]
    [InlineData("class Plain {} Plain();", "TS2348: Value of type 'typeof Plain' is not callable. Did you mean to include 'new'?")]
    public async Task TypeScriptRejectsInvalidCatchesAndErrorConstruction(string source, string message)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, diagnostic => diagnostic.Matches(message));
    }

    [Theory]
    [InlineData("function f(): number { try { return 1; } finally { return 2; } } console.log(f());", false)]
    [InlineData("while (true) { try { } finally { break; } }", false)]
    [InlineData("for (let i = 0; i < 1; i++) { try { } finally { continue; } }", false)]
    [InlineData("L: { try { } finally { break L; } }", true)]
    public async Task AJumpFromFinallyHasNoLoweringYet(string source, bool labelled)
    {
        var compilation = await Toolchain.CompileAtLevelAsync(labelled ? Toolchain.Level2.Value : Toolchain.Level4.Value, source);
        Assert.Null(compilation.Image);
        Assert.Equal("Caldril cannot yet compile a jump from finally. Save the result in a local variable and leave the loop after the finally block.",
            Assert.Single(compilation.Diagnostics.Items).Message);
    }
}
