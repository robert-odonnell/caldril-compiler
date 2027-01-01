namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ClassViewAndUnionReadTests
{
    [Theory]
    [InlineData("""
        interface Entry<T> { value: T; get(): T }
        class Cell<T> {
          value: T;
          constructor(value: T) { this.value = value; }
          get(): T { return this.value; }
        }
        function enter<T>(c: Cell<T>): Entry<T> { return c; }
        const c = new Cell(1);
        const e = enter(c);
        e.value = 12;
        interface Indexed { get(i: number): number }
        function first(x: Indexed): number { return x.get(0); }
        console.log(e === c, first(c), enter(new Cell("s")).get());
        """, "true 12 s\n")]
    [InlineData("""
        class Animal { n = 1; }
        class Dog extends Animal { bark = true; }
        class Kennel { pick(x: number): Dog { return new Dog(); } }
        interface Pair { pick(x: number, y: number): Animal }
        interface Triple { pick(x: number, y: number, z: number): Animal | undefined }
        const k = new Kennel();
        function pair(p: Pair): number { return p.pick(1, 2).n; }
        function triple(p: Triple): number { return p.pick(1, 2, 3)!.n; }
        console.log(pair(k), triple(k));
        """, "1 1\n")]
    [InlineData("""
        type A = { kind: "a"; value: string; score?: number };
        type B = { kind: "b"; value: number; score: number };
        function print(u: A | B): void {
          const { value: text, score = 9 } = u;
          console.log(`${text} ${score}`);
        }
        print({kind: "a", value: "one"});
        print({kind: "b", value: 2, score: 3});
        """, "one 9\n2 3\n")]
    [InlineData("""
        function read(values: readonly string[] | readonly boolean[] | readonly number[]): void {
          console.log(values.length, values[0]);
        }
        read(["s"]); read([false]); read([4, 5]);
        """, "1 s\n1 false\n2 4\n")]
    [InlineData("""
        type Column = { kind: "text"; values: readonly string[] } | { kind: "number"; values: readonly number[] };
        let reads = 0;
        function column(x: Column): Column { reads++; return x; }
        function index(): number { reads++; return 0; }
        function print(c: Column): void {
          const { values } = column(c);
          console.log(values.length, values[index()]);
        }
        print({kind: "number", values: [5]}); print({kind: "text", values: ["s"]});
        console.log(reads);
        """, "1 5\n1 s\n4\n")]
    [InlineData("""
        const xs = [1, 2, 3];
        const ro: readonly number[] = xs;
        console.log(ro.reduceRight((a, b) => a - b));
        console.log(xs.reduceRight((a, b) => a - b, 10));
        console.log(ro.reduceRight((a, b, i) => a + i + "=" + b + " ", ""));
        const shrinking = [1, 2, 3, 4];
        console.log(shrinking.reduceRight((sum, v, i) => {
          if (i === 3) shrinking.length = 1;
          return sum + v;
        }, 0));
        const empty: number[] = [];
        console.log(empty.reduceRight((a, b) => a + b, 7));
        try { empty.reduceRight((a, b) => a + b); } catch (e) { console.log(e instanceof TypeError); }
        """, "0\n4\n2=3 1=2 0=1 \n5\n7\ntrue\n")]
    [InlineData("""
        const error = new Error();
        const view: ErrorOptions = error;
        view.cause = 3;
        console.log(error.cause === 3);
        """, "true\n")]
    [InlineData("""
        interface Textual { toString(): string; }
        class Box<T> {
          value: T;
          constructor(value: T) { this.value = value; }
          toString(): string { return "p"; }
        }
        function show<T extends Textual>(x: T): string { return String(x); }
        console.log(show(new Box(1)));
        """, "p\n")]
    [InlineData("""
        class CountError extends Error {
          code = 9;
          override readonly cause: number = 1;
        }
        class LabelError extends Error {
          code = "code";
          override readonly cause: string = "why";
        }
        function describe(e: CountError | LabelError): void {
          const { code, cause } = e;
          console.log(`${code} ${cause}`);
        }
        describe(new CountError()); describe(new LabelError());
        """, "9 1\ncode why\n")]
    [InlineData("""
        const reason = new Error("why");
        const options: ErrorOptions = { cause: reason };
        console.log(new RangeError("r", options).cause === reason);
        console.log(new SyntaxError("s", {cause: 7}).cause === 7);
        console.log(new TypeError().cause == null);
        class Wrapped extends Error {
          override readonly cause: Error;
          constructor(cause: Error) { super("outer", {cause}); this.cause = cause; }
        }
        const outer = new Wrapped(reason);
        console.log(`${outer.cause.message} ${outer.cause === reason}`);
        """, "true\ntrue\ntrue\nwhy true\n")]
    public async Task Runs(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput);
    }

    [Fact]
    public async Task AReadonlyCauseCannotBeReplacedThroughError()
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, """
            class E extends Error {
              override readonly cause: number | undefined = 1;
            }
            function replace(e: Error): void { e.cause = "outside the declared type"; }
            function read(e: E): unknown { return e.cause; }
            const e = new E();
            replace(e);
            console.log(typeof read(e));
            """);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Message ==
            "Treating a readonly member as writable is not in Caldril at level 2. The source type is 'E' and the destination is 'Error' at 'cause'. Make a writable copy first.");
    }

    [Fact]
    public async Task ARefusedUnionRestReportsTheBindingOnce()
    {
        var compilation = await Toolchain.CompileAsync("""
            type U = { a: number; b: string } | { a: number; c: string } | { a: number; d: string } | { a: number; e: string } | { a: number; f: string };
            function read(u: U): number {
              const { a, ...rest } = u;
              return "b" in rest ? a + rest.b.length : a;
            }
            """);
        Assert.Null(compilation.Image);
        Assert.Single(compilation.Diagnostics.Items, d => d.Message ==
            "Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.");
        Assert.DoesNotContain(compilation.Diagnostics.Items, d => d.Message.Contains("no storage", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("class E extends Error { override cause: number | boolean | undefined = 1; } console.log(new E().cause);", "1")]
    [InlineData("interface I { f(): readonly (number | string)[] } class C { f(): number[] { return [1]; } } const x: I = new C(); console.log(x.f().join());", "1")]
    [InlineData("interface I { n: number } class C<T> { constructor(readonly n: T) {} } const x: I = new C(3); console.log(x.n);", "3")]
    [InlineData("type U = { kind: 'a'; n: number } | { kind: 'b'; n: number }; class C { kind: 'a' | 'b' = 'a'; n = 2; } const x: U = new C(); console.log(x.kind, x.n);", "a 2")]
    public async Task AReadDoesNotChangeTheSource(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("interface W { n: number } interface R { readonly n: number } function f(existing: R): W { return existing; }", "Treating a readonly member as writable is not in Caldril at level 4.", "The source type is 'R' and the destination is 'W' at 'n'.")]
    public async Task RefusalNamesItsCause(string source, string trigger, string rule)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        var first = compilation.Diagnostics.Items.First().Message;
        Assert.Contains(trigger, first);
        Assert.Contains(rule, first);
        Assert.DoesNotContain("yet", first);
    }
}
