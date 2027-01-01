namespace Caldril.TypeScript.Frontend.Tests;

// `throw x` carries x as the exception payload and
// `catch (e)` receives that very object, so Error subclasses with fields, `instanceof` a subclass,
// `e.name` and the identity of a caught error work. The runtime library's failures are RangeError
// and TypeError objects. Expected output follows Caldril's TypeScript profile.
public sealed class ErrorObjectTests
{
    private static async Task<string> RunAsync(string source, TestLevel level = TestLevel.Level4)
    {
        var run = level == TestLevel.Level3
            ? await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source)
            : await Toolchain.RunLevel4Async(source);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    // A subclass of Error with a field and its own name; `instanceof` the subclass narrows the
    // caught `unknown` so that its field reads.
    // spec: VM-TRAP-012(3), VM-TRAP-015(1)
    [Fact]
    public async Task AnErrorSubclassWithAFieldIsCaughtAsItself()
    {
        var output = await RunAsync("""
            class ParseError extends Error {
              line: number;
              constructor(message: string, line: number) {
                super(message);
                this.name = "ParseError";
                this.line = line;
              }
            }
            function parse(text: string): number {
              if (text === "") throw new ParseError("empty input", 3);
              return text.length;
            }
            try {
              console.log(parse("abc"));
              parse("");
            } catch (e) {
              if (e instanceof ParseError) console.log(e.name + " " + e.message + " " + e.line);
              console.log(e instanceof Error, e instanceof RangeError);
            }
            """);
        Assert.Equal("3\nParseError empty input 3\ntrue false\n", output);
    }

    // The caught error is the thrown object: identity holds through a catch, a rethrow from
    // another function, and a finally on the way.
    // spec: VM-TRAP-007(2), VM-TRAP-012(3)
    [Fact]
    public async Task ACaughtErrorIsTheThrownObject()
    {
        var output = await RunAsync("""
            class Boom extends Error {}
            function inner(thrown: Boom): void {
              try { throw thrown; } finally { console.log("cleanup"); }
            }
            function middle(thrown: Boom): void {
              try { inner(thrown); } catch (e) { console.log("middle saw " + (e === thrown)); throw e; }
            }
            const thrown = new Boom("deep");
            try {
              middle(thrown);
            } catch (e) {
              console.log("outer " + (e === thrown) + " " + (e instanceof Boom));
              if (e instanceof Boom) console.log(e.message + " " + e.name);
            }
            """);
        Assert.Equal("cleanup\nmiddle saw true\nouter true true\ndeep Error\n", output);
    }

    // `name` is the constructing class's: "Error" for Error and for a subclass that does not set
    // its own, "RangeError" and "TypeError" for the library's. `new Error()` has the message "".
    [Fact]
    public async Task NamesAndMessagesFollowTheConstructingClass()
    {
        var output = await RunAsync("""
            class Plain extends Error {}
            const errors: Error[] = [new Error("a"), new Plain("b"), new RangeError("c"), new TypeError(), new Error()];
            for (const e of errors) console.log("[" + e.name + "] [" + e.message + "]");
            const r = new RangeError("r");
            console.log(r instanceof Error, r instanceof RangeError, r instanceof TypeError);
            """);
        Assert.Equal("[Error] [a]\n[Error] [b]\n[RangeError] [c]\n[TypeError] []\n[Error] []\ntrue true false\n", output);
    }

    // The runtime library's failures are RangeError and TypeError objects with
    // messages that are not prefixed by their kind (14, item 7).
    // spec: VM-TRAP-015(1)
    [Fact]
    public async Task TheLibrarysFailuresAreRangeErrorsAndTypeErrors()
    {
        var output = await RunAsync("""
            const a = [1, 2];
            try {
              a.length = -1;
            } catch (e) {
              if (e instanceof RangeError) console.log(e.name + " " + e.message);
            }
            try {
              const b: number[] = [];
              console.log(b.reduce((x, y) => x + y));
            } catch (e) {
              if (e instanceof TypeError) console.log(e.name + ": " + e.message);
              console.log(e instanceof RangeError);
            }
            """, TestLevel.Level3);
        Assert.Equal("RangeError Invalid array length\nTypeError: Reduce of empty array with no initial value\nfalse\n", output);
    }

    // A caught error can be passed, stored, compared and thrown again from a closure; a
    // reassigned catch variable throws its new value.
    [Fact]
    public async Task ACaughtErrorIsAnOrdinaryValue()
    {
        var output = await RunAsync("""
            const kept: Error[] = [];
            function describe(e: Error): string {
              return e.name + ": " + e.message;
            }
            try { throw new TypeError("first"); } catch (e) { if (e instanceof Error) { kept.push(e); console.log(describe(e)); } }
            try {
              throw new Error("one");
            } catch (e) {
              const again = (): void => { throw e; };
              try { again(); } catch (f) { console.log(f === e, f === kept[0]); }
            }
            try {
              throw new Error("a");
            } catch (e) {
              e = new Error("b");
              try { throw e; } catch (f) { if (f instanceof Error) console.log(f.message); }
            }
            """);
        Assert.Equal("TypeError: first\ntrue false\nb\n", output);
    }

    // An error thrown in an async function reaches the awaiter's catch as the same object.
    [Fact]
    public async Task AnErrorObjectCrossesAnAwait()
    {
        var output = await RunAsync("""
            class Oops extends Error {
              code: number;
              constructor(code: number) {
                super("oops");
                this.code = code;
              }
            }
            async function work(): Promise<number> {
              throw new Oops(7);
            }
            async function run(): Promise<void> {
              try {
                await work();
              } catch (e) {
                if (e instanceof Oops) console.log(e.code + " " + e.message);
              }
            }
            void run();
            """, TestLevel.Level3);
        Assert.Equal("7 oops\n", output);
    }

    // An uncaught error ends the run with the program's error code: its display name, the
    // project module's identity then Caldril.TypeScript.Runtime.Error (14 item 26), and
    // its message.
    // spec: VM-TRAP-008(5), VM-TRAP-014(3)
    [Fact]
    public async Task AnUncaughtErrorReportsTheRuntimeLibraryCode()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class ParseError extends Error {}
            console.log("start");
            throw new ParseError("no input");
            """);
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("start\n", run.StandardOutput.Replace("\r\n", "\n"));
        Assert.StartsWith("trap Caldril.TypeScript.Runtime.Error: no input", run.StandardError, StringComparison.Ordinal);
    }

    // only an instance of a class can (an Error, or since wave 9 any other
    // class's object, ThrownObjectTests): a primitive is refused where it is thrown, and a value of
    // a union that holds no object of a class is a bug that traps where it is thrown.
    [Fact]
    public async Task LayoutRestrictsThrowsButHilPreservesThePayload()
    {
        var refused = await CompileDiagnostics.CheckAsync("""throw "text";""");
        Assert.True(refused.HasErrors);
        Assert.Contains(refused.Items, static d => d.Message.Contains("only an instance of a class can", StringComparison.Ordinal));

        var run = await Toolchain.CompileAndRunAsync("""
            function rethrow(x: Error | number): void { throw x; }
            try { rethrow(new Error("fine")); } catch (e) { if (e instanceof Error) console.log(e.message); }
            try { rethrow(5); } catch (e) { console.log(e); }
            """);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("fine\n5\n", run.StandardOutput.Replace("\r\n", "\n"));
        Assert.Empty(run.StandardError);
    }
}
