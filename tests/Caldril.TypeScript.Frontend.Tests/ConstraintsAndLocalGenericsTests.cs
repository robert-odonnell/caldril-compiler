namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ConstraintsAndLocalGenericsTests
{
    [Fact]
    public async Task PrimitiveConstraintValuesEnterPrimitiveAndUnionSlots()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function text(s: string): string { return s; }
            function show(x: number | string | boolean): string { return String(x); }
            function pass<S extends string, T extends S>(x: T): string { return text(x); }
            function key<K extends string | number>(x: K): string { return show(x); }
            function forward<S extends string | number, T extends S>(x: T): S { return x; }
            function flag<B extends boolean>(x: B): boolean { return x; }
            console.log("keys", pass("yes"), key(0), key("0"), flag(false));
            function both(x: string | number): string { return key(x); }
            console.log("both", both(7), both("seven"), both(forward<string | number, number>(9)));
            """);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("keys yes 0 0 false\nboth 7 seven 9\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task LocalFunctionsShareTheCellOfTheirOwnInstantiation()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Source<T> {
              readonly value: T;
              constructor(value: T) { this.value = value; }
              choose<U>(other: U): (n: number) => T {
                const value = this.value;
                function end(n: number): T { return n === 0 ? value : start(n - 1, other); }
                function start(n: number, ignored: U): T { return end(n); }
                return startHere;
                function startHere(n: number): T { return start(n, other); }
              }
            }
            function loop<T>(x: T): T {
              const go: (n: number) => T = (n: number): T => n === 0 ? x : go(n - 1);
              return go(3);
            }
            function named<T>(x: T): T {
              const f = function again(n: number): T { return n === 0 ? x : again(n - 1); };
              return f(2);
            }
            function enclosing<T>(x: T): T {
              function local<U>(arg: U, n: number): T { return n === 0 ? x : local(arg, n - 1); }
              return local(42, 2);
            }
            const number = new Source(7).choose("other");
            const word = new Source("word").choose(false);
            console.log(number(3), word(2), number(1), loop("ok"), named(42), enclosing("done"));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("7 word 7 ok 42 done\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task EachUnionArmSuppliesTheSlotOfAForwardedClassConstraint()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type EventValue = { readonly type: "write"; value: number } | { readonly type: "end"; code: string };
            function tag<E extends { readonly type: string }>(event: E): string { return event.type; }
            class Reader<E extends { readonly type: string }> {
              readonly event: E;
              constructor(event: E) { this.event = event; }
              get text(): string { return tag(this.event); }
            }
            function read(event: EventValue): string { return new Reader<EventValue>(event).text; }
            console.log("events", read({type: "write", value: 3}), read({type: "end", code: "ok"}));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("events write end\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task ReadonlyAliasArmsKeepTheValueAcrossAJoinAndReturn()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type Maybe<T> = { readonly kind: "yes"; readonly value: T } | { readonly kind: "no" };
            function some<T>(x: T): Maybe<T> { return { kind: "yes", value: x }; }
            function none<T>(): Maybe<T> { return { kind: "no" }; }
            function maybe<T>(x: T | undefined): Maybe<T> { return x === undefined ? none() : some(x); }
            function widen(x: Maybe<number>): Maybe<number | undefined> { return x; }
            function show(x: Maybe<number | undefined>): string {
              return x.kind === "no" ? "no" : x.value === undefined ? "absent" : String(x.value);
            }
            console.log("maybe", show(widen(maybe(0))), show(maybe<number>(undefined)), show(some(undefined)));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("maybe 0 no absent\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task AnOverloadInfersTheImplementationsOwnBinders()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function first<X>(x: X): X;
            function first<X, Y>(x: X, y: Y): X;
            function first<A, B>(x: A, y?: B): A { return x; }
            console.log("first", first<string>("a"), first(42, false));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("first a 42\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Theory]
    [InlineData("type U = {type: 'a'} | {n: number}; function tag<T extends {readonly type: string}>(x: T): string { return x.type; } function read(e: U): string { return tag<U>(e); }", "constraint")]
    [InlineData("type U = {type: string} | {readonly type: string; n: number}; function write<E extends {type: string}>(e: E): void { e.type = 'x'; } function apply(x: U): void { write<U>(x); }", "readonly")]
    [InlineData("type U = {type: 'a'} | {type: 'b'}; function write<E extends {type: string}>(e: E): void { e.type = 'c'; } function apply(e: U): void { write<U>(e); }", "in what the type parameter asks for, where it can be written")]
    [InlineData("function choose<T>(x: T): () => number; function choose<A,B>(x: A, y?: B): () => string | number { return () => 'bad'; } console.log(choose(1)());", "Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.")]
    [InlineData("type M<T> = {kind: 'v'; value: T} | {kind: 'n'}; function widen(x: M<'a'>): M<string> { return x; }", "Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'M<\"a\">' and the destination is 'M<string>' at 'value'. Expose a readonly view or copy the fields.")]
    public async Task RefusalsIdentifyTheFailedProof(string source, string message)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains(message, StringComparison.Ordinal));
    }

    // spec: CMP-HIL-013(3,4)
    [Fact]
    public async Task AGenericLocalFunctionChecksItsForwardReadWhenCalled()
    {
        const string definition = "function f<T>(x: T): T { function get(): T { return saved; } const early = get(); const saved = x; return early; }";
        var unused = await Toolchain.RunLevel4Async(definition);
        Assert.Equal((0, "", ""), (unused.ExitCode, unused.StandardOutput, unused.StandardError));

        var run = await Toolchain.CompileAndRunAsync(definition + " console.log(f(1));", expectedTrap: "NullDeref");
        Assert.Equal(1, run.ExitCode);
        Assert.Empty(run.StandardOutput);
        Assert.StartsWith("trap NullDeref: program.ts:1:46: FirstValue before declaration of saved", run.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnIntersectionCanReadItsKnownFieldWithoutATypedLayout()
    {
        const string source = "function both<A,B>(x: A & B & { n: number }): number { return x.n; }";
        var run = await Toolchain.CompileAndRunAsync(source + " console.log(both({ n: 7 }));");
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("7\n", run.StandardOutput);

        var diagnostics = await CompileDiagnostics.CheckAsync(source);
        Assert.True(diagnostics.HasErrors);
        Assert.Contains(diagnostics.Items, d => d.Message.Contains("of several type parameters and an object type", StringComparison.Ordinal));
    }

    // A function constraint is called, passed on
    // and stored as the function it names.
    [Fact]
    public async Task AFunctionConstraintIsCalledThroughItsTypeParameter()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function apply<T extends (a: number) => number>(f: T): number { return f(1); }
            const triple = (a: number) => a * 3;
            console.log(apply(x => x + 1), apply(triple), apply(() => 5));
            function outer<G extends (a: number) => number>(f: G): number { return apply(f); }
            console.log(outer(x => x + 8));
            function once<F extends () => void>(f: F): F { f(); return f; }
            once(() => console.log("called"));
            function maybe<F extends (a: number) => number>(f?: F): number { return f !== undefined ? f(2) : 0; }
            console.log(maybe(), maybe(x => x * 2));
            function each<F extends (a: number) => number>(f: F): string { return [1, 2].map(f).join(); }
            console.log(each(x => x + 10));
            function stored<F extends (a: number) => number>(f: F): (a: number) => number { const held: (a: number) => number = f; return held; }
            console.log(stored(x => x - 1)(1));
            class Holder<F extends (text: string) => string> { constructor(readonly f: F) {} run(text: string): string { return this.f(text); } }
            console.log(new Holder((text: string) => text + "!").run("hey"));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("2 3 5\n9\ncalled\n0 4\n11,12\n0\nhey!\n", run.StandardOutput);
    }

    [Fact]
    public async Task AFunctionCanReturnANarrowerResultThanItsConstraint()
    {
        var run = await Toolchain.RunLevel4Async("""
            function apply<T extends (a: number) => number | string>(f: T): number | string { return f(1); }
            console.log(apply((a: number) => a + 1));
            """);
        Assert.Equal((0, "2\n"), (run.ExitCode, run.StandardOutput));
    }

    // Concat copies the elements of an array held as a type parameter.
    [Fact]
    public async Task ConcatReadsAnArrayHeldAsATypeParameter()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Animal { kind = "animal"; }
            class Dog extends Animal { name = "rex"; }
            function numbers<T extends readonly number[]>(xs: T): number[] { return [0].concat(xs, [9], xs); }
            console.log(numbers([1, 2]).join(), numbers([]).join());
            function animals<T extends readonly Animal[]>(xs: T): Animal[] { return [new Animal()].concat(xs); }
            console.log(animals([new Dog()]).length);
            function mixed<T extends readonly (number | string)[]>(xs: T): (number | string)[] { const all: (number | string)[] = []; return all.concat(xs); }
            console.log(mixed([1, "a"]).length);
            function grown<T extends number[]>(xs: T): T { console.log([0].concat(xs).length); xs.push(1); return xs; }
            console.log(grown([1]).length);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("0,1,2,9,1,2 0,9\n2\n2\n2\n2\n", run.StandardOutput);
    }
}
