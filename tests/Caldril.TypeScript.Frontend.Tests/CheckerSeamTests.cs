using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// Check inferred types, TypeScript diagnostics and level exclusions separately.
public sealed class CheckerSeamTests
{
    private static async Task<string> RunAsync(string source)
    {
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    // Return types inferred from bodies, context through a conditional and into a field's
    // initializer, and a value where a void result is expected.
    [Theory]
    // Return types inferred from bodies: a function's, an arrow function's block body's.
    [InlineData("""
        function double(n: number) { return n * 2; }
        function parity(n: number) { return n % 2 === 0 ? "even" : "odd"; }
        const square = (x: number) => { return x * x; };
        console.log(double(21));
        console.log(parity(3));
        console.log(square(7));
        """, "42\nodd\n49\n")]
    // Inference across calls: one function's inferred type is another's argument and result.
    [InlineData("""
        function base() { return 40; }
        function next() { return base() + 2; }
        function makeAdder(n: number) { return (x: number) => x + n; }
        const add = makeAdder(next());
        console.log(add(1));
        """, "43\n")]
    // Methods' return types inferred, overridden and dispatched virtually.
    [InlineData("""
        class Counter {
          count: number = 0;
          bump() { this.count += 1; return this.count; }
          label() { return "count " + this.count; }
        }
        class Doubler extends Counter {
          override bump() { this.count += 2; return this.count; }
        }
        const c: Counter = new Doubler();
        c.bump();
        console.log(c.bump());
        console.log(c.label());
        """, "4\ncount 4\n")]
    // Contextual typing into a field's initializer and through a conditional's branches.
    [InlineData("""
        class Scale {
          by: number = 3;
          apply: (n: number) => number = (n) => n * this.by;
        }
        function pick(up: boolean): (x: number) => number { return up ? (x) => x + 1 : (x) => x - 1; }
        console.log(new Scale().apply(5));
        console.log(pick(true)(10) + pick(false)(10));
        """, "15\n20\n")]
    // A function whose value its context discards: the closure is made at the context's
    // type, (n: number) => void, and evaluates its body for its effect.
    [InlineData("""
        function twice(n: number): number { console.log(n); return n * 2; }
        function each(f: (n: number) => void): void { f(1); f(2); }
        each((n) => twice(n));
        """, "1\n2\n")]
    public async Task TypesInferredFromBodiesCallsAndContextRun(string source, string expected)
    {
        Assert.Equal(expected, await RunAsync(source));
    }

    // `export default o.b` stores the read's value; only the checked
    // view has its symbol, where the binder made an alias. It is no re-export, which would never read.
    [Fact]
    public async Task ADefaultExportOfAPropertyReadIsNeverLoweredAsAReExport()
    {
        const string source = """
            class C { get b(): number { console.log("read"); return 1; } }
            const o = new C();
            export default o.b;
            console.log("main");
            """;
        Assert.Equal("read\nmain\n", await RunAsync(source));
    }

    // A closure is made at the function type its context expects when its own result
    // converts to that one's inside it: a derived class's instance returned as its base.
    [Fact]
    public async Task AClosureIsMadeAtTheTypeItsContextExpects()
    {
        Assert.Equal("9\n", await RunAsync("""
            class Shape { area(): number { return 0; } }
            class Square extends Shape { side: number = 3; override area(): number { return this.side * this.side; } }
            const make: () => Shape = () => new Square();
            console.log(make().area());
            """));
    }

    // TypeScript's own errors carry its code as the diagnostic's external code
    // beside RILL0400, and its text alone as the message;
    // the profile's and lowering's refusals stay RILL0350, with no external code.
    [Theory]
    [InlineData("let s: string = 1;", DiagnosticCode.TypeCheckError, "TS2322", "Type 'number' is not assignable to type 'string'.")]
    [InlineData("function f(n: number): number { return n; } f(\"x\");", DiagnosticCode.TypeCheckError, "TS2345", "Argument of type 'string' is not assignable to parameter of type 'number'.")]
    [InlineData("console.log(missing);", DiagnosticCode.TypeCheckError, "TS2304", "Cannot find name 'missing'.")]
    // Reported by the ported checker itself.
    [InlineData("let a: typeof a = 1;", DiagnosticCode.TypeCheckError, "TS2502", "'a' is referenced directly or indirectly in its own type annotation.")]
    [InlineData("function f(c: boolean): number { if (c) { return 1; } }", DiagnosticCode.TypeCheckError, "TS2366", "Function lacks ending return statement and return type does not include 'undefined'.")]
    [InlineData("console.error(missing);", DiagnosticCode.TypeCheckError, "TS2304", "Cannot find name 'missing'.")]
    public async Task TypeScriptsErrorsCarryItsCodes(string source, DiagnosticCode code, string? externalCode, string message)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, diagnostic =>
            diagnostic.Code == code && diagnostic.ExternalCode == externalCode && diagnostic.Message == message);
    }

    // No message repeats a code, and only a RILL0400 diagnostic carries one: TypeScript's
    // code is the external code alone.
    [Theory]
    [InlineData("let s: string = 1; console.log(missing); let a: typeof a = 1;")]
    [InlineData("const f = (x) => x; class A { x: number; } console.warn(\"x\");")]
    [InlineData("function f(c: boolean): number { if (c) { return 1; } } let n = 1; if (n) { }")]
    [InlineData("const f = String; f({ a: 1 }, 2);")]
    public async Task NoMessageRepeatsItsCode(string source)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.NotEmpty(compilation.Diagnostics.Items);
        foreach (var diagnostic in compilation.Diagnostics.Items)
        {
            Assert.DoesNotMatch(@"^TS[0-9]+: ", diagnostic.Message);
            if (diagnostic.ExternalCode is { } externalCode)
            {
                Assert.Matches(@"^TS[0-9]+$", externalCode);
                Assert.Equal(DiagnosticCode.TypeCheckError, diagnostic.Code);
            }
        }
    }

    // CMP-HIL-006(14)
    [Theory]
    [InlineData("class A { x: number = 1; } class B { y: string = \"\"; x: number = 2; } let a: A = new A(); a = new B();")]
    [InlineData("class A { x: number = 1; } class B { x: number = 2; } function f(a: A): number { return a.x; } f(new B());")]
    public async Task StructuralSimilarityDoesNotMakeBAnA(string source)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.Equal("Using an object whose members cannot be verified against the requested type is not in Caldril at level 4. " +
            "The source type is 'B' and the destination is 'A'. Construct an object with the declared fields.",
            Assert.Single(compilation.Diagnostics.Items).Message);
    }

    [Theory]
    [InlineData("let n = 1; if (n) { console.log(n); }", "1\n")]
    [InlineData("function f(): void { } const c = true; const v = c ? f() : f(); console.log(v);", "undefined\n")]
    [InlineData("const f = String; console.log(f({ a: 1 }));", "[object Object]\n")]
    public async Task OrdinaryValuesReachTheirConsumers(string source, string expected) =>
        Assert.Equal(expected, await RunAsync(source));

    [Fact]
    public async Task ALocalClassCanBeNamedConsole()
    {
        var compilation = await Toolchain.CompileAsync("class console { } const c = new console();");
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
        Assert.NotNull(compilation.Image);
    }

    [Theory]
    [InlineData("console.warn(\"x\");", "x\n")]
    [InlineData("function f(x: Function): void { console.error(x); } f(() => 1);", "[Function]\n")]
    public async Task AConsoleDiagnosticUsesTheErrorStream(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, "", expected), (run.ExitCode, run.StandardOutput, run.StandardError));
    }

    // CMP-HIL-006(10)
    [Fact]
    public async Task NormalizationRequiresTheUnicodeLibrary()
    {
        var compilation = await Toolchain.CompileAsync("const s: string = \"abc\"; console.log(s.normalize());");
        Assert.Null(compilation.Image);
        Assert.Equal("Unicode normalization is not available yet and will come as a library. Normalize the text with a declared Unicode service.",
            Assert.Single(compilation.Diagnostics.Items).Message);
    }

    // The slices' samples, whose output is what JavaScript prints.
    [Theory]
    [InlineData(Samples.Numbers, "75\nodd\n0.30000000000000004\n1024\ntrue\ntrue\n")]
    [InlineData(Samples.Shapes, "16\nsquare: sq #1\nfalse\ntrue\n")]
    [InlineData(Samples.Closures, "11\n6\n3628800\n18\n3\n6\n")]
    public async Task TheSlicesSamplesRun(string source, string expected) => Assert.Equal(expected, await RunAsync(source));

    // The three slices' samples.
    private static class Samples
    {
        public const string Numbers = """
            function fib(n: number): number {
              if (n < 2) {
                return n;
              }
              return fib(n - 1) + fib(n - 2);
            }
            function describe(n: number): string {
              return n % 2 === 0 ? "even" : "odd";
            }
            let total = 0;
            for (let i = 0; i < 10; i++) {
              if (i === 7) continue;
              total += fib(i);
            }
            console.log(total);
            console.log(describe(total));
            console.log(0.1 + 0.2);
            console.log(2 ** 10);
            let x = 100;
            while (true) {
              x = x / 2;
              if (x < 1) break;
            }
            console.log(x > 0 && !(x === 1));
            const greeting = "hello" + ", " + "world";
            console.log(greeting === "hello, world");
            """;

        public const string Shapes = """
            class Shape {
              protected readonly name: string;
              private count: number = 0;
              constructor(name: string) { this.name = name; }
              area(): number { return 0; }
              describe(): string {
                this.count += 1;
                return this.name + " #" + this.count;
              }
            }
            class Circle extends Shape {
              radius: number;
              constructor(radius: number) {
                super("circle");
                this.radius = radius;
              }
              override area(): number { return 3 * this.radius * this.radius; }
            }
            class Square extends Shape {
              side: number = 2;
              override area(): number { return this.side * this.side; }
              override describe(): string { return "square: " + super.describe(); }
            }
            function total(a: Shape, b: Shape): number { return a.area() + b.area(); }
            const c = new Circle(2);
            const s: Shape = new Square("sq");
            console.log(total(c, s));
            console.log(s.describe());
            console.log(s instanceof Circle);
            const same: Shape = c;
            console.log(same === c);
            """;

        public const string Closures = """
            function makeCounter(start: number): () => number {
              let count = start;
              return () => { count += 1; return count; };
            }
            const a = makeCounter(10);
            console.log(a());
            let shared = 1;
            const read = (): number => shared;
            const bump = (by: number): void => { shared += by; };
            bump(5);
            console.log(read());
            const fact: (n: number) => number = (n) => n <= 1 ? 1 : n * fact(n - 1);
            console.log(fact(10));
            function twice(f: (x: number) => number, x: number): number { return f(f(x)); }
            console.log(twice((x) => x * 3, 2));
            class Acc {
              sum: number = 0;
              adder(): (n: number) => void { return (n) => { this.sum += n; }; }
            }
            const acc = new Acc();
            const add = acc.adder();
            add(3);
            console.log(acc.sum);
            const outer = (x: number) => (y: number) => (z: number) => x + y + z;
            console.log(outer(1)(2)(3));
            """;
    }

    // A call no overload matches is refused at the argument the last overload fails on,
    // as TypeScript reports it, not over the whole file, and TypeScript's chain follows its
    // message in the same text: which overload failed and why.
    [Fact]
    public async Task NoOverloadMatchesIsReportedAtTheFailingArgument()
    {
        const string source = """
            class Row { index: number = 0; }
            function compose<T>(g: T, options: {}, row: number): T;
            function compose<T>(g: T, options: {}, row: Row): T;
            function compose<T>(g: T, options: {}, row: number | Row): T { return g; }
            console.log(compose(1, {}, "not-a-row"));
            """;
        var compilation = await Toolchain.CompileAsync(source);
        Assert.False(compilation.Succeeded);
        var refusal = Assert.Single(compilation.Diagnostics.Items, static d => d.ExternalCode == "TS2769");
        Assert.Equal((source.IndexOf("\"not-a-row\"", StringComparison.Ordinal), "\"not-a-row\"".Length), (refusal.Span.Start, refusal.Span.Length));
        Assert.Equal("""
            No overload matches this call.
              The last overload gave the following error.
                Argument of type 'string' is not assignable to parameter of type 'Row'.
            """.ReplaceLineEndings("\n"), refusal.Message);
        Assert.Equal("The last overload is declared here.", Assert.Single(refusal.Notes).Message);
    }
}
