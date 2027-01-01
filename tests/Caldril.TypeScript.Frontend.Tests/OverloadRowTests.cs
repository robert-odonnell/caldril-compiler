namespace Caldril.TypeScript.Frontend.Tests;

// An overloaded generic function whose implementation signature is not one template runs each
// overload as its own row: the overload's binders, parameters and result, the implementation's
// body, presence facts for the callbacks the overload omits or requires.
public sealed class OverloadRowTests
{
    private const string Compose = """
        function compose<R, T1, T2>(f1: (x: T1) => R, f2: (x: T2) => T1): (x: T2) => R;
        function compose<R, T1, T2, T3>(f1: (x: T1) => R, f2: (x: T2) => T1, f3: (x: T3) => T2): (x: T3) => R;
        function compose<R, T1, T2, T3, T4>(f1: (x: T1) => R, f2: (x: T2) => T1, f3: (x: T3) => T2, f4: (x: T4) => T3): (x: T4) => R;
        function compose<R, T1, T2, T3, T4>(f1: (x: T1) => R, f2: (x: T2) => T1, f3?: (x: T3) => T2, f4?: (x: T4) => T3): (x: T2 & T3 & T4) => R {
          return (x) => {
            if (f3 === undefined) {
              return f1(f2(x));
            }
            BODY
            return f1(f2(f3(f4 === undefined ? x : f4(x))));
          };
        }
        """;

    // Each row holds the returned closure's input at the stamp of the last callback it
    // supplies; the four-callback row at (number, string, number, boolean, string), whose
    // input is a string, is the design's heterogeneous control: no one slot is a
    // number & boolean & string.
    [Fact]
    public async Task EachOverloadRowHoldsItsInputAtItsLastCallbacksStamp()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Compose.Replace("BODY", "") + """

            const show = (x: number): string => `<${x}>`;
            const double = (x: number): number => x * 2;
            const add3 = (x: number): number => x + 3;
            const two = compose(show, double);
            const three = compose(show, double, add3);
            const length = (text: string): number => text.length;
            const asNumber = (flag: boolean): number => flag ? 1 : 0;
            const isEmpty = (text: string): boolean => text === "";
            const four = compose(length, show, asNumber, isEmpty);
            console.log(`${two(4)} ${three(4)} ${four("")} ${four("x")}`);
            console.log(`${two === two} ${compose(show, double) === two}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("<8> <14> 3 3\ntrue false\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // The nearest invalid case: the same implementation also passes its input straight to f2.
    // In the three- and four-callback rows the input is a T3 or T4, not the T2 that f2 takes.
    [Theory]
    [InlineData("compose((x: number) => x, (x: number) => x + 1, (s: string) => s.length)('a')")]
    [InlineData("compose((x: number) => x, (x: number) => x + 1, (b: boolean) => b ? 1 : 0, (s: string) => s.length > 0)('a')")]
    public async Task ACallAtTheWrongCallbackTypeTraps(string call)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Compose.Replace("BODY", "f2(x);") +
            $"\nconsole.log({call});", expectedTrap: "TypeMismatch");
        Assert.Equal((1, ""), (run.ExitCode, run.StandardOutput));
        Assert.Contains("object is not assignable to 'f64'", run.StandardError);
    }

    // A parameter the overload supplies at a type parameter is not known to be present: T can
    // be instantiated at a type that holds absence, so the test runs.
    [Fact]
    public async Task AParameterSuppliedAtATypeParameterKeepsItsPresenceTest()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function pick<A>(a: A): (x: A) => A;
            function pick<A, B>(a?: A, b?: B): (x: A & B) => A {
              return (x) => a === undefined ? x : a;
            }
            console.log(`${pick<number | undefined>(undefined)(5)} ${pick(3)(5)}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("5 3\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    private const string Pipe = """
        function pipe<A, B, C>(f: (a: A) => B, g: (b: B) => C): (a: A) => C;
        function pipe<A, B, C, D>(f: (a: A) => B, g: (b: B) => C, h: (c: C) => D): (a: A) => D;
        function pipe<A, B, C, D, E>(f: (a: A) => B, g: (b: B) => C, h: (c: C) => D, k: (d: D) => E): (a: A) => E;
        function pipe<A, B, C, D, E>(f: (a: A) => B, g: (b: B) => C, h?: (c: C) => D, k?: (d: D) => E): (a: A) => C | D | E {
          return (a) => {
            const c = g(f(a));
            if (h === undefined) {
              return c;
            }
            const d = h(c);
            return k === undefined ? RESULT : k(d);
          };
        }
        """;

    // A union of the implementation's type parameters is held as the member the overload
    // promises: C, D or E. Each row's reachable returns produce exactly that member.
    [Fact]
    public async Task EachOverloadRowHoldsAUnionResultAsThePromisedMember()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Pipe.Replace("RESULT", "d") + """

            const length = (text: string): number => text.length;
            const show = (x: number): string => `<${x}>`;
            const positive = (x: number): boolean => x > 0;
            console.log(`${pipe(length, show)("abc")} ${pipe(length, show, length)("abcd")} ${pipe(show, length, show, length)(12345)}`);
            console.log(`${pipe(length, (x: number) => x - 2, positive)("a")}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("<3> 3 3\nfalse\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // The nearest invalid case: the three-callback row returns c, a C, where it promises a D.
    [Fact]
    public async Task ARowReturningAnotherUnionMemberTrapsAtUse()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Pipe.Replace("RESULT", "c") + """

            console.log(pipe((x: number) => x, (x: number) => x + 1, (x: number) => String(x))(1).length);
            """, expectedTrap: "TypeMismatch");
        Assert.Equal((1, ""), (run.ExitCode, run.StandardOutput));
        Assert.Contains("expected String", run.StandardError);
    }

    // A parameter the overload omits is absent in its row, and any use of it says so.
    [Fact]
    public async Task AnOmittedParameterIsUndefinedOutsideAPresenceTestToo()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Compose.Replace("BODY", "const last = f4; console.log(last === undefined, typeof f4);") + """

            console.log(`${compose((x: number) => x, (x: number) => x, (x: number) => x)(1)}`);
            console.log(`${compose((x: number) => x, (x: number) => x, (x: number) => x, (x: string) => x.length)("ab")}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true undefined\n1\nfalse function\n2\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // Two rows can have one signature, since both have the implementation's parameters; a call stack
    // names the function as the source does.
    [Fact]
    public async Task RowsWithOneSignatureStayApart()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function pair(a: number): number[];
            function pair(a: number, b: number): number[];
            function pair<T>(a: T): T[];
            function pair<T>(a: T, b: T, c: T): T[];
            function pair<X>(a: X, b?: X, c?: X): X[] { const r = [a]; if (b !== undefined) r.push(b); if (c !== undefined) r.push(c); return r; }
            console.log(pair(1).length, pair(1, 2).length, pair("a").length, pair("a", "b", "c").join());
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("1 2 1 a,b,c\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // The result's input is a T, and the implementation says that it is a number too.
    [Fact]
    public async Task AnIdentityImplementationUsesTheOverloadInput()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function f<T>(a: T, b: number): (x: T) => T;
            function f<T, U>(a: T, b?: U): (x: T & U) => T { return (x) => x; }
            console.log(f("a", 1)("b"));
            """);
        Assert.Equal((0, "b\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("class A { toString(): string; toString<T>(t: T): string; toString<T>(t?: T): string { return 'A'; } } console.log(`${new A()}`);", "A")]
    [InlineData("class A<T> { f(a: number): number; f<U>(a: U, b: U): U; f<U>(a: U, b?: U): U { return b === undefined ? a : b; } } class P extends A<number> { x = 1 } class Q extends A<string> { y = 1 } function k(z: P | Q): number { return z.f(1); } console.log(k(new P()));", "1")]
    [InlineData("class P { f(a: number): number; f<T>(a: T, b: T): T; f<T>(a: T, b?: T): T { return b === undefined ? a : b; } x = 1; } class Q { f(a: number): number; f<T>(a: T, b: T): T; f<T>(a: T, b?: T): T { return b === undefined ? a : b; } y = 1; } function k(z: P | Q): number { return z.f(1, 2); } console.log(k(new P()));", "2")]
    [InlineData("class P { f<T>(a: T): T; f<T>(a: T, b: T): T; f<T>(a: T, b?: T): T { return a; } y = 1; } class Q { f(a: number): number; f<T>(a: T, b: T): T; f<T>(a: T, b?: T): T { return b === undefined ? a : b; } x = 1; } function k(z: P | Q): number { return z.f(1, 2); } console.log(k(new P()));", "1")]
    public async Task AnOverloadedMethodDispatchesOnTheReceiver(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    // As many type parameters, in another order: they are matched by the parameters and not by their places.
    [Fact]
    public async Task TypeParametersInAnotherOrderAreMatchedByTheParameters()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function turn<A, B>(b: B, a: A): [A, B];
            function turn<A, B>(b: B, a: A, n: number): [A, B];
            function turn<X, Y>(x: X, y: Y, n?: number): [Y, X] { return [y, x]; }
            const [s, n] = turn(1, "ab");
            const [m, t] = turn("abc", 2, 3);
            console.log(s.length, n + 1, m + 1, t.length);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("2 2 3 3\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData("class A { f(a: number): number; f<T>(a: T, b: T): T; f<T>(a: T, b?: T): T { return b === undefined ? a : b; } } class B extends A { override f<T>(a: T, b?: T): T { return a; } }")]
    [InlineData("class A { f(a: number): number; f<T>(a: T, b: T): T; f<T>(a: T, b?: T): T { return b === undefined ? a : b; } } class B extends A { override f(a: unknown, b?: unknown): any { return a; } }")]
    [InlineData("class A { f<T>(a: T, b?: T): T { return a; } } class B extends A { override f(a: number): number; override f<T>(a: T, b?: T): T; override f<T>(a: T, b?: T): T { return b === undefined ? a : b; } }")]
    public async Task ACallUsesTheOverrideOfAnOverloadedMethod(string source)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source + " console.log(new B().f(1));");
        Assert.Equal((0, "1\n"), (run.ExitCode, run.StandardOutput));
    }
}
