namespace Caldril.TypeScript.Frontend.Tests;

// The promised type reaches a call's argument as in TypeScript: the checker infers
// from `T | PromiseLike<T>` through `then`, and the library's Promise declarations have TypeScript's own results.
public sealed class PromisedContextTests
{
    // spec: TS-ASYNC-014(2), CMP-HIL-009(3)
    [Theory]
    [InlineData("PromiseLike<readonly (number | string)[]>", "Promise.resolve(numbers)")]
    [InlineData("Promise<readonly (number | string)[]> | undefined", "Promise.resolve(numbers)")]
    [InlineData("Promise<readonly (number | string)[]>", "new Promise<readonly (number | string)[]>(resolve => resolve(Promise.resolve(numbers)))")]
    public async Task TheWiderPromiseSharesTheOriginalList(string type, string initializer)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level2.Value, $$"""
            const numbers = [1];
            const p: {{type}} = {{initializer}};
            async function read() {
                const a = await p;
                numbers.push(7);
                console.log(a === numbers, a?.join());
            }
            void read();
            """);
        Assert.Equal((0, "true 1,7\n"), (run.ExitCode, run.StandardOutput));
    }

    private const string Declarations = """
        interface X { x: "x"; }
        const show = (value: X) => console.log(value.x);

        """;

    // The awaited type of an async function's return is the context of the call it returns.
    [Fact]
    public async Task AnAsyncReturnGivesTheCallItsPromisedType()
    {
        await Runs("""
            async function resolved(): Promise<X> { return Promise.resolve({ x: "x" }); }
            async function made(): Promise<X> { return new Promise(resolve => resolve({ x: "x" })); }
            async function awaited(): Promise<X> { return await new Promise(resolve => { resolve({ x: "x" }); }); }
            const arrow = async (): Promise<X> => Promise.resolve({ x: "x" });
            const typed: () => Promise<X> = async () => { return new Promise(resolve => resolve({ x: "x" })); };
            async function map(): Promise<Map<string, X>> { return Promise.resolve(new Map([["a", { x: "x" }]])); }
            async function letter(): Promise<"a" | "b"> { return Promise.resolve("a"); }
            async function maybe(): Promise<X | undefined> { return new Promise(resolve => resolve(undefined)); }
            async function nothing(): Promise<void> { return new Promise(resolve => resolve()); }
            async function add(): Promise<(n: number) => number> { return Promise.resolve(n => n + 1); }
            async function either(fail: boolean): Promise<X> { return fail ? Promise.reject(new Error("no")) : Promise.resolve({ x: "x" }); }
            for (const make of [resolved, made, awaited, arrow, typed]) show(await make());
            show((await map()).get("a")!);
            console.log(await letter(), await maybe() === undefined, (await add())(1));
            await nothing();
            show(await either(false));
            """, "x\nx\nx\nx\nx\nx\na true 2\nx\n");
    }

    [Fact]
    public async Task AFunctionReturningAPromiseGivesTheCallItsPromisedType()
    {
        await Runs("""
            function made(): Promise<X> { return new Promise(resolve => resolve({ x: "x" })); }
            function resolved(): Promise<X> { return Promise.resolve({ x: "x" }); }
            const constant: Promise<X> = new Promise(resolve => resolve(Promise.resolve({ x: "x" })));
            show(await made());
            show(await resolved());
            show(await constant);
            """, "x\nx\nx\n");
    }

    [Fact]
    public async Task AReactionsHandlerIsGivenThePromisedType()
    {
        await Runs("""
            const one = Promise.resolve(1);
            const failed = (): Promise<X> => Promise.reject(new Error("no"));
            async function thenAsync(): Promise<X> { return one.then(() => ({ x: "x" })); }
            async function thenPromise(): Promise<X> { return one.then(() => Promise.resolve({ x: "x" })); }
            async function thenMade(): Promise<X> { return one.then(() => new Promise(resolve => resolve({ x: "x" }))); }
            async function thenBody(): Promise<X> { return one.then(async () => ({ x: "x" })); }
            async function caught(): Promise<X> { return failed().catch(() => Promise.resolve({ x: "x" })); }
            async function caughtAsync(): Promise<X> { return await failed().catch(() => ({ x: "x" })); }
            async function rejected(): Promise<X> { return failed().then(v => v, () => ({ x: "x" })); }
            for (const make of [thenAsync, thenPromise, thenMade, thenBody, caught, caughtAsync, rejected])
                show(await make());
            """, string.Concat(Enumerable.Repeat("x\n", 7)));
    }

    [Fact]
    public async Task PromiseAllIsGivenThePromisedElementType()
    {
        await Runs("""
            async function mapped(): Promise<X[]> { return Promise.all([1, 2].map(async n => ({ x: "x" }))); }
            async function settle(): Promise<void> {}
            async function settled(): Promise<void[]> { return Promise.all([1, 2].map(() => settle())); }
            const none: number[] = await Promise.all([]);
            none.push(5);
            console.log((await mapped()).length, (await mapped())[1]!.x, (await settled()).length, none.join());
            """, "2 x 2 5\n");
    }

    // The array that Promise.all makes, and the array literal given to Promise.resolve, are new: each is
    // built at the type that the task goes to, so it holds whatever that type admits.
    [Fact]
    public async Task APromisedArrayIsBuiltAtItsDestination()
    {
        await Runs("""
            interface Shape { area(): number; }
            class Circle implements Shape { constructor(readonly r: number) {} area() { return this.r; } }
            class Square implements Shape { constructor(readonly s: number) {} area() { return this.s * this.s; } }
            async function none(): Promise<number[]> { return Promise.all([]); }
            async function empty(): Promise<string[]> { return Promise.resolve([]); }
            async function shapes(): Promise<Shape[]> {
                const circle = Promise.resolve(new Circle(2)), square = Promise.resolve(new Square(3));
                return Promise.all([circle, square]);
            }
            function plain(): Promise<string[]> { return Promise.all([]); }
            const mixed: (number | string)[] = await Promise.resolve([1]);
            const a = await none(), b = await empty(), c = await shapes(), d = await plain();
            a.push(1);
            b.push("b");
            c.push(new Circle(1));
            d.push("d");
            mixed.push("m");
            console.log(a.join(), b.join(), c.map(shape => shape.area()).join(), d.join(), mixed.join());
            """, "1 b 2,9,1 d 1,m\n");
    }

    // A literal returned is built at the promised type, as an ordinary function's is.
    [Fact]
    public async Task AReturnedLiteralIsBuiltAtThePromisedType()
    {
        await Runs("""
            interface R { a: number | string; xs: (number | string)[]; m: { q: number | null }; }
            async function record(): Promise<R> { return { a: 1, xs: [1], m: { q: 1 } }; }
            async function list(first: boolean): Promise<(number | string)[]> { return first ? [1] : ["a"]; }
            const arrow = async (): Promise<Record<string, number | string>> => ({ a: 1 });
            async function maybe(ok: boolean): Promise<R | null> { return ok ? { a: 1, xs: [1], m: { q: 1 } } : null; }
            const r = await record(), l = await list(true), d = await arrow(), held = await maybe(true);
            held?.xs.push("w");
            r.a = "s";
            r.xs.push("t");
            r.m.q = null;
            l.push("u");
            d.b = "v";
            console.log(r.a, r.xs.join(), r.m.q, l.join(), d.a, d.b, held === null ? "" : held.xs.join(), await maybe(false) === null);
            """, "s 1,t null 1,u 1 v 1,w true\n");
    }

    // Promise.resolve and Promise.all give `Awaited<T>` for an open T, which is stored as T.
    [Fact]
    public async Task AnOpenAwaitedResultIsStoredAsItsParameter()
    {
        await Runs("""
            function wrap<T>(value: T): Promise<T> { return Promise.resolve(value); }
            async function both<A, B>(a: Promise<A>, b: Promise<B>): Promise<[A, B]> { return Promise.all([a, b]); }
            async function twice<T>(values: Promise<T>[]): Promise<T[]> {
                const all = await Promise.all(values);
                all.push(all[0]!);
                return all;
            }
            async function inferred<T>(value: Promise<T>) { return Promise.all([value]); }
            const [n, s] = await both(wrap(1), wrap("two"));
            console.log(n + 1, s.length, (await twice([wrap(3)])).join(), (await inferred(wrap(4)))[0] + 1);
            """, "2 3 3,3 5\n");
    }

    [Theory]
    [InlineData("""async function f(): Promise<X> { return Promise.resolve({ x: "y" }); }""", "is not assignable to type 'X'")]
    [InlineData("""async function f(): Promise<X> { return new Promise(resolve => resolve({ x: "y" })); }""", "is not assignable to type '\"x\"'")]
    [InlineData("""async function f(p: Promise<number>): Promise<X> { return p.then(() => ({ x: "y" })); }""", "is not assignable to type 'X'")]
    [InlineData("""async function f(): Promise<X[]> { return Promise.all([Promise.resolve({ x: "y" })]); }""", "is not assignable to type")]
    // TypeScript infers these literals before the promised type reaches them.
    [InlineData("""async function f(): Promise<X> { return Promise.race([Promise.resolve({ x: "x" })]); }""", "is not assignable to type 'X'")]
    [InlineData("""const p: PromiseLike<number> = 1;""", "is not assignable to type 'PromiseLike<number>'")]
    public async Task AWrongPromisedValueIsRefused(string program, string message)
    {
        var compilation = await Toolchain.CompileAsync(Declarations + program);
        Assert.False(compilation.Succeeded);
        Assert.Contains(message, string.Join("\n", compilation.Diagnostics.Items.Select(static d => d.Message)));
    }

    private static async Task Runs(string program, string output)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Declarations + program);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(output, run.StandardOutput);
    }

    // spec: CMP-HIL-006(12)
    [Theory]
    [InlineData("const own = [1]; async function f(): Promise<(number | string)[][]> { return Promise.resolve([own]); }",
        "'number[][]' and the destination is '(string | number)[][]' at '[]'")]
    [InlineData("const own = { a: 1 }; async function f(): Promise<{ a: number | string }> { return own; }",
        "'{ a: number; }' and the destination is '{ a: string | number; }' at 'a'")]
    public async Task ASharedPromisedValueCannotAcquireAWiderWritableType(string source, string types)
    {
        var compilation = await Toolchain.CompileAsync(Declarations + source);
        Assert.False(compilation.Succeeded);
        var error = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal(Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.Equal("Giving one object two incompatible writable types is not in Caldril at level 4. The source type is " +
            types + ". Expose a readonly view or copy the fields.", error.Message);
    }

    // spec: CMP-HIL-020(1,3)
    [Fact]
    public async Task AwaitedOfAPromiseTakesTheResultType()
    {
        var run = await Toolchain.RunLevel4Async("function f<T>(value: Awaited<T>): void { console.log(value); } f<Promise<number>>(1);");
        Assert.Equal((0, "1\n"), (run.ExitCode, run.StandardOutput));
    }

    private const string Promise = "const p: Promise<number> = Promise.resolve(3); ";

    // spec: CMP-HIL-020(3,5)
    [Theory]
    [InlineData("function f<T>(v: T) { return Promise.resolve(v); } console.log(await f(p));")]
    [InlineData("async function f<T>(v: T): Promise<number> { const x: unknown = await Promise.resolve(v); return typeof x === 'number' ? x : -1; } console.log(await f(p));")]
    [InlineData("function f<T>(v: T) { return Promise.resolve(v); } const e = p as Promise<number> | number; console.log(await f(e));")]
    [InlineData("function f<T>(v: T) { return Promise.resolve(v); } function g<T>(v: T) { return f(v); } console.log(await g(p));")]
    [InlineData("async function f<T>(v: T): Promise<T> { return v; } console.log(await f(p));")]
    [InlineData("class Base<T> { constructor(readonly v: T) {} async get(): Promise<T> { return this.v; } } class D extends Base<Promise<number>> { constructor() { super(p); } } console.log(await new D().get());")]
    public async Task ResolvingAGenericPromiseAdoptsTheResult(string source)
    {
        var run = await Toolchain.RunLevel4Async(Promise + source);
        Assert.Equal((0, "3\n"), (run.ExitCode, run.StandardOutput));
    }

    // spec: CMP-HIL-020(1)
    [Fact]
    public async Task AnExplicitPromiseOfAPromiseIsRefused()
    {
        const string source = "class Box<T> { constructor(readonly v: T) {} get(): Promise<T> { return Promise.resolve(this.v); } } console.log(await new Box(p).get());";
        var compilation = await Toolchain.CompileAsync(Promise + source);
        Assert.False(compilation.Succeeded);
        var error = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal(Caldril.Diagnostics.DiagnosticCode.HirLoweringError, error.Code);
        Assert.Equal("Caldril cannot yet compile nested promises. Use a Promise with one explicit result type and return a value without a custom then method.", error.Message);
    }

    [Fact]
    public async Task GenericCodeHoldsAPromiseItDoesNotPromise()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function hold<T>(v: T): T[] { return [v]; }
            class Queue<T> { items: T[] = []; add(v: T): this { this.items.push(v); return this; } }
            function either<T>(v: T | Promise<T>): Promise<T> { return Promise.resolve(v); }
            async function all<T>(ps: Promise<T>[]): Promise<T[]> { return Promise.all(ps); }
            const p: Promise<number> = Promise.resolve(3);
            const q = new Queue<Promise<number>>().add(p).add(Promise.resolve(5));
            console.log(await hold(p)[0]!, (await all(q.items)).join(), await either(p), await either(7));
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("3 3,5 3 7\n", run.StandardOutput);
    }
}
