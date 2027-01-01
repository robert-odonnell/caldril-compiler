namespace Caldril.TypeScript.Frontend.Tests;

// spec: CMP-HIL-005(3,8). The first value passes. The second fails at the consuming operation.
public sealed class DomainTestTrapTests
{
    private const string Classes = "class A { n = 1; } class B extends A { s = \"b\"; } ";
    private const string Kinds = "interface P { kind: \"p\"; n: number } interface Q { kind: \"q\"; n: number } ";

    [Theory]
    [InlineData("TypeOfIs", "const f = (v: any): string | number => { const r: string | number = v; return r; }; console.log(f(1)); console.log(f(true));",
        "1", "TypeMismatch", "expected a value of type string | number")]
    [InlineData("HasType", Classes + "const f = (v: A): string => (v as B).s; console.log(f(new B())); console.log(f(new A()));",
        "b", "TypeMismatch", "expected a value of type B")]
    [InlineData("Literals", "function lies(v: string): v is \"a\" | \"b\" { return true; } function f(v: string): \"a\" | \"b\" { return lies(v) ? v : \"a\"; } console.log(f(\"b\")); console.log(f(\"c\"));",
        "b", "TypeMismatch", "PredicateHolds")]
    [InlineData("Conforms", Kinds + "function mk(s: \"p\"): P; function mk(s: \"q\"): Q; function mk(s: string): P | Q { return { kind: \"q\", n: 1 }; } console.log(mk(\"q\").n); console.log(mk(\"p\").n);",
        "1", "TypeMismatch", "OverloadHolds for P")]
    [InlineData("TupleShape", "function mk(s: \"p\"): [number, string]; function mk(s: \"q\"): [string, number]; function mk(s: string): [number, string] | [string, number] { return [\"a\", 1]; } console.log(mk(\"q\")[0]); console.log(mk(\"p\")[1]);",
        "a", "TypeMismatch", "expected String")]
    [InlineData("Absent", "function lies(v: string | null | undefined): v is null { return true; } function f(v: string | null | undefined): boolean { if (lies(v)) { const n: null = v; return n === null; } return false; } console.log(f(null)); console.log(f(undefined));",
        "true", "TypeMismatch", "PredicateHolds")]
    [InlineData("NotSentinel", "const f = <T>(v: T): NonNullable<T> => v as NonNullable<T>; console.log(f(\"a\")); console.log(f(undefined));",
        "a", "TypeMismatch", "expected a value of type NonNullable<T>")]
    [InlineData("AnyOf", "const f = (v: string | null | undefined): string | undefined => v as string | undefined; console.log(f(undefined)); console.log(f(null));",
        "undefined", "TypeMismatch", "expected a value of type string | undefined")]
    [InlineData("AllOf", "function f(v: unknown): object { return v as object; } console.log(typeof f({ n: 1 })); console.log(typeof f(\"s\"));",
        "object", "TypeMismatch", "expected a value of type object")]
    // A number has no absent value of its own, so `undefined` would be read as 0.
    [InlineData("AbsentAsGiven", "function lies<T>(v: T | undefined): v is T { return true; } function f<T>(v: T | undefined, d: T): T { return lies(v) ? v : d; } console.log(f<number | undefined>(undefined, 2)); console.log(f<number>(undefined, 2));",
        "undefined", "TypeMismatch", "expected Number")]
    // Written between the check and the read.
    [InlineData("a pattern", "const o: { x: \"a\" | \"b\" } = { x: \"a\" }; function clear(): void { o.x = \"b\"; } function f(): \"a\" { if (o.x !== \"a\") return \"a\"; clear(); const { x } = o; return x; } console.log(o.x); console.log(f());",
        "a", "TypeMismatch", "Unchanged for \"a\"")]
    [InlineData("an assigned pattern", "const o: { x: \"a\" | \"b\" } = { x: \"a\" }; function clear(): void { o.x = \"b\"; } function f(): \"a\" { if (o.x !== \"a\") return \"a\"; clear(); let x: \"a\"; ({ x } = o); return x; } console.log(o.x); console.log(f());",
        "a", "TypeMismatch", "Unchanged for \"a\"")]
    [InlineData("an array pattern", "const o: { t: [number | undefined] } = { t: [1] }; function clear(): void { o.t[0] = undefined; } function f(): number { if (o.t[0] === undefined) return -1; clear(); const [x] = o.t; return x; } console.log(o.t[0]); console.log(f());",
        "1", "TypeMismatch", "expected Number")]
    [InlineData("an assigned optional member", "interface O { x?: number } const o: O = { x: 1 }; function clear(): void { o.x = undefined; } let x = 0; if (o.x !== undefined) { ({ x } = o); console.log(x); clear(); ({ x } = o); console.log(x); }",
        "1", "TypeMismatch", "expected Number")]
    [InlineData("a nested pattern", "interface P { p?: { q: number; l: number[] } } const o: P = { p: { q: 1, l: [2] } }; function clear(): void { o.p = undefined; } if (o.p) { const { p: { q, l: [r] } } = o; console.log(q + r); clear(); const { p: { q: s } } = o; console.log(s); }",
        "3", "NullDeref", "expected view1")]
    [InlineData("a nested array pattern", "interface P { p?: number[] } const o: P = { p: [3] }; function clear(): void { o.p = undefined; } if (o.p) { const { p: [q] } = o; console.log(q); clear(); const { p: [r] } = o; console.log(r); }",
        "3", "TypeMismatch", "expected an array")]
    [InlineData("a called member", "interface M { run?: (n: number) => number } const h: { m: M } = { m: { run(n) { return n; } } }; function clear(): void { h.m = {}; } function f(): number { if (h.m.run === undefined) return -1; clear(); return h.m.run(4); } console.log(1); console.log(f());",
        "1", "TypeMismatch", "expected Function")]
    [InlineData("a called method", "interface M { run?(n: number): number } const h: { m: M } = { m: { run(n) { return n; } } }; function clear(): void { h.m = {}; } function f(): number { if (h.m.run === undefined) return -1; clear(); return h.m.run(4); } console.log(1); console.log(f());",
        "1", "TypeMismatch", "Unchanged for (n: number) => number")]
    public async Task AValueThatFailsItsTestTraps(string test, string source, string printed, string trap, string message)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, expectedTrap: trap);
        Assert.True(run.ExitCode == 1, test);
        Assert.Equal(printed + "\n", run.StandardOutput.Replace("\r\n", "\n"));
        Assert.Matches($@"^trap {trap}: main\.ts:1:\d+: {System.Text.RegularExpressions.Regex.Escape(message)}\r?\n", run.StandardError);
    }

    [Theory]
    [InlineData("{ halted: false, status: 503, reason: 'bad tag' }")]
    [InlineData("{ halted: true, status: 'bad status', reason: 'error' }")]
    [InlineData("{ halted: true, status: 503 }")]
    public async Task ObjectGuardChecksEveryReadonlyMemberBeforeReadingOne(string invalid)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $$"""
            interface Halt { readonly halted: true; readonly status: number; readonly reason: string; }
            function claimsHalt(value: object): value is Halt { return true; }
            function read(value: object): number { return claimsHalt(value) ? value.status : 0; }
            console.log(read({ halted: true, status: 200, reason: "done" }));
            console.log(read({{invalid}}));
            """, expectedTrap: "TypeMismatch");
        Assert.Equal((1, "200\n"), (run.ExitCode, run.StandardOutput.Replace("\r\n", "\n")));
    }

    // spec: CMP-HIL-006(9). The assertion cannot establish an erased type argument.
    [Theory]
    [InlineData("function f<T>(v: T | null): T { return v as T; } console.log(f<boolean | null>(null)); console.log(f<boolean>(null));")]
    [InlineData("class A { a = 1; } class B extends A { } class G<T> extends A { constructor(readonly t: T) { super(); } } const xs: A[] = [new G(3), new B()]; for (const x of xs) console.log((x as G<number>).t);")]
    [InlineData("function checked<T>(v: unknown): T { return v as T; } function forward<U>(v: unknown): U { return checked<U>(v); } console.log(forward<number>(7)); console.log(forward<number>(null));")]
    [InlineData("function checked<T>(v: unknown): T { return v as T; } function forward<U>(v: unknown): U { return checked<U>(v); } console.log(forward<number>(7)); console.log(forward<number>(undefined));")]
    [InlineData("function checked<T>(v: unknown): T { return v as T; } function forward<U>(v: unknown): U { return checked<U>(v); } console.log(forward<number>(7)); console.log(forward<number>('7'));")]
    public async Task AnUnverifiableGenericAssertionIsRefused(string source)
    {
        var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, source);
        Assert.Null(compilation.Image);
        Assert.Equal("Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.",
            Assert.Single(compilation.Diagnostics.Items).Message);
    }

    [Theory]
    [InlineData("'only'")]
    [InlineData("number | string")]
    [InlineData("() => number")]
    public async Task AGenericCastNeedsAnExactTestAtTheCall(string argument)
    {
        var compilation = await Toolchain.CompileAsync($$"""
            function checked<T>(value: unknown): T { return value as T; }
            checked<{{argument}}>("other");
            """);
        Assert.False(compilation.Succeeded);
    }

    // The default takes the place of an `undefined` that the narrowing left out.
    [Fact]
    public async Task ADefaultStandsInForAMemberClearedSince()
    {
        var run = await Toolchain.CompileAndRunAsync("const o: { x?: number } = { x: 1 }; function clear(): void { o.x = undefined; } function f(): number { if (o.x === undefined) return -1; clear(); const { x = 5 } = o; return x; } console.log(f());");
        Assert.Equal((0, "5\n"), (run.ExitCode, run.StandardOutput.Replace("\r\n", "\n")));
    }

    // spec: CMP-HIL-005(3)
    [Fact]
    public async Task RenamedSnapshotAfterCall()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const o:{k:0|1}={k:0};
            function change(){o.k=1}
            function read():0{if(o.k!==0)return 0;change();const {k:saved}=o;return saved}
            console.log(read());
            """, expectedTrap: "TypeMismatch");
        Assert.Contains("Unchanged for 0", run.StandardError);
    }
}
