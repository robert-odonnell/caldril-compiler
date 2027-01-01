using System.Runtime.CompilerServices;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// Async functions, methods and arrow functions, and `await`, from TypeScript source
// (engineering/typescript-evolution/phase-3/18-lowering-async.html), over the backend's async
// IR (08-async.md). Calling an async function runs its body at once, up to its first stop
// (VM-FIBER-006(6)).
//
// `await` suspends the awaiting fiber until the awaited task has settled, and for one turn when
// it already has or the operand is an ordinary value (VM-FIBER-005(5)).
public sealed class AsyncLoweringTests
{
    private static async Task<string> RunAsync(string source, TestLevel level = TestLevel.Level4, [CallerMemberName] string test = "")
    {
        var run = level == TestLevel.Level3
            ? await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, test)
            : await Toolchain.RunLevel4Async(source, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    [Fact]
    public async Task PlainAwaitSuspendsAndUnknownAwaitRecognisesTasks()
    {
        var output = await RunAsync("""
            function mark(): void { console.log("mark"); }
            async function step(v: unknown): Promise<void> {
                const n = await 42;
                console.log(n);
                await mark();
                const value = await v;
                if (typeof value === "string") console.log(value);
            }
            const done = step(Promise.resolve("task"));
            console.log("started");
            await done;
            """);
        Assert.Equal("started\n42\nmark\ntask\n", output);
    }

    // A task of a union (with the unions slice, its result is the union carrier).
    [Fact]
    public async Task ATaskOfAUnionGivesEitherMember()
    {
        var output = await RunAsync("""
            function show(v: number | string): void { if (typeof v === "string") { console.log(v); } else { console.log(v); } }
            async function f(): Promise<number | string> { return 1; }
            async function g(flag: boolean): Promise<number | string> { return flag ? "yes" : 2; }
            show(await f());
            show(await g(true));
            show(await g(false));
            """);
        Assert.Equal("1\nyes\n2\n", output);
    }

    // A result of every kind the profile has: a number, a boolean, a string, an object built in
    // the task, a function value, and nothing.
    [Fact]
    public async Task AwaitGivesTheResultOfEveryKind()
    {
        var output = await RunAsync("""
            class Box { n: number; constructor(n: number) { this.n = n; } }
            async function half(x: number): Promise<number> { return x / 2; }
            async function isEven(x: number) { return x % 2 === 0; }
            async function shout(s: string): Promise<string> { return s + "!"; }
            async function box(n: number) { return new Box(n); }
            async function adder(k: number): Promise<(x: number) => number> { return (x: number) => x + k; }
            async function nothing(): Promise<void> { console.log("void task ran"); }
            async function implicit() { console.log("implicit void"); }
            console.log(await half(21));
            console.log(await isEven(4));
            console.log(await shout("hi"));
            console.log((await box(7)).n);
            console.log((await adder(10))(5));
            await nothing();
            await implicit();
            """);
        Assert.Equal("10.5\ntrue\nhi!\n7\n15\nvoid task ran\nimplicit void\n", output);
    }

    [Fact]
    public async Task TheBodyRunsAtTheCallUpToItsFirstAwait()
    {
        var output = await RunAsync("""
            async function work(name: string): Promise<number> {
              console.log("body of " + name);
              return 1;
            }
            console.log("before call");
            const p = work("a");
            console.log("after call");
            console.log("awaited " + await p);
            """);
        Assert.Equal("before call\nbody of a\nafter call\nawaited 1\n", output);
    }

    // Each task runs at its call, awaited or not.
    [Fact]
    public async Task TasksRunInTheOrderTheyWereStartedAwaitedOrNot()
    {
        var output = await RunAsync("""
            async function tag(name: string): Promise<void> { console.log(name); }
            const a = tag("a");
            const b = tag("b");
            void tag("c");
            console.log("main");
            await b;
            console.log("b done");
            await a;
            console.log("a done");
            void tag("late");
            console.log("main ends");
            """, TestLevel.Level3);
        Assert.Equal("a\nb\nc\nmain\nb done\na done\nlate\nmain ends\n", output);
    }

    // A finished task gives its value to each await of it, however late.
    [Fact]
    public async Task AFinishedTaskCanBeAwaitedAgain()
    {
        var output = await RunAsync("""
            async function tag(name: string): Promise<string> { console.log("ran " + name); return name; }
            const first = tag("first");
            console.log("awaited " + await first);
            const second = tag("second");
            console.log("awaited again " + await first);
            const third = tag("third");
            console.log("then " + await second + " and " + await third);
            """);
        Assert.Equal("ran first\nawaited first\nran second\nawaited again first\nran third\nthen second and third\n", output);
    }

    // Two tasks awaiting a finished task in a loop: each await takes a turn, so they alternate.
    // spec: VM-FIBER-005(5)
    [Fact]
    public async Task AnAwaitOfAFinishedTaskTakesOneTurn()
    {
        var output = await RunAsync("""
            async function ready(): Promise<number> { return 1; }
            const done = ready();
            await done;
            async function worker(name: string, done: Promise<number>, rounds: number): Promise<void> {
              for (let i = 0; i < rounds; i++) {
                await done;
                console.log(name + " " + i);
              }
            }
            const a = worker("a", done, 3);
            const b = worker("b", done, 3);
            await a;
            await b;
            console.log("both done");
            """);
        Assert.Equal("a 0\nb 0\na 1\nb 1\na 2\nb 2\nboth done\n", output);
    }

    // A task a task starts runs at that call, inside its caller's body.
    [Fact]
    public async Task ATaskStartedByATaskRunsAtItsCall()
    {
        var output = await RunAsync("""
            async function tag(s: string): Promise<void> { console.log(s); }
            async function parent(): Promise<void> {
              void tag("child");
              console.log("parent body");
            }
            await parent();
            console.log("main");
            """, TestLevel.Level3);
        Assert.Equal("child\nparent body\nmain\n", output);
    }

    // An async arrow function shares its cells with its caller.
    // Both bodies have run at the first read of count, and the last at its call.
    [Fact]
    public async Task AnAsyncClosureSharesACellWithItsCaller()
    {
        var output = await RunAsync("""
            let count = 0;
            const bump = async (by: number): Promise<number> => { count += by; return count; };
            const p1 = bump(1);
            const p2 = bump(10);
            console.log(count);
            console.log(await p2);
            console.log(await p1);
            console.log(count);
            void bump(100);
            console.log("main ends with " + count);
            """, TestLevel.Level3);
        Assert.Equal("11\n11\n1\n11\nmain ends with 111\n", output);
    }

    // await in loop bodies and conditions, with break and continue, at the top level and in an
    // async function; locals and cells live across each await (the awaiting frame stays on its
    // fiber).
    [Fact]
    public async Task AwaitRunsInLoopBodiesAndConditions()
    {
        var output = await RunAsync("""
            async function square(x: number) { return x * x; }
            async function below(i: number, n: number) { return i < n; }
            let total = 0;
            for (let i = 0; i < 5; i++) total = total + await square(i);
            console.log(total);
            let i = 0;
            while (await below(i, 3)) { console.log(i); i = i + 1; }
            i = 0;
            while (true) {
              i = i + 1;
              if (await below(i, 3)) continue;
              if (await below(5, i)) break;
              console.log(i);
            }
            async function sumTo(n: number): Promise<number> {
              let sum = 0;
              for (let k = 1; k <= n; k++) {
                if (k % 2 === 0) continue;
                sum += await square(k);
                if (sum > 100) break;
              }
              return sum;
            }
            console.log(await sumTo(4));
            console.log(await sumTo(100));
            let read: () => number = () => -1;
            for (let j = 0; j < 3; j++) {
              const v = await square(j);
              if (v === 1) { read = () => j; }
            }
            console.log(read());
            async function tick(): Promise<void> { }
            async function counter(start: number): Promise<number> {
              const bump = () => { start += 1; };
              bump();
              await tick();
              bump();
              return start;
            }
            console.log(await counter(10));
            """);
        Assert.Equal("30\n0\n1\n2\n3\n4\n5\n10\n165\n1\n12\n", output);
    }

    // Async methods run on their receiver, call each other through `this`, and an async
    // override takes its base's slot.
    [Fact]
    public async Task AsyncMethodsDispatchVirtuallyOnTheirReceiver()
    {
        var output = await RunAsync("""
            class Counter {
              total: number = 0;
              async add(by: number): Promise<number> { this.total += by; return this.total; }
              async twice(by: number) { await this.add(by); return await this.add(by); }
            }
            class Loud extends Counter {
              override async add(by: number): Promise<number> {
                console.log("adding " + by);
                this.total += by * 10;
                return this.total;
              }
            }
            class Lazy { task: Promise<number> = new Counter().add(5); }
            const c: Counter = new Counter();
            console.log(await c.add(5));
            console.log(await c.twice(2));
            const l: Counter = new Loud();
            console.log(await l.twice(1));
            console.log(l.total);
            console.log(await new Lazy().task);
            """);
        Assert.Equal("5\n9\nadding 1\nadding 1\n20\n20\n5\n", output);
    }

    // Async arrow functions and function expressions are async closures: with expression and
    // block bodies, passed and returned as function values of type `(n: number) =>
    // Promise<number>`, beside an async function declaration used as one.
    [Fact]
    public async Task AsyncArrowsAndFunctionExpressionsAreAsyncClosures()
    {
        var output = await RunAsync("""
            const double = async (x: number) => x * 2;
            const quad = async (x: number) => await double(await double(x));
            const greet = async function (name: string): Promise<string> { return "hello " + name; };
            const block = async (x: number): Promise<number> => { const y = await double(x); return y + 1; };
            console.log(await quad(3));
            console.log(await greet("caldril"));
            console.log(await block(20));
            function apply(f: (n: number) => Promise<number>, n: number): Promise<number> { return f(n); }
            console.log(await apply(double, 50));
            console.log(await apply(async (n) => n - 1, 50));
            async function named(n: number): Promise<number> { return n * 100; }
            const asValue: (n: number) => Promise<number> = named;
            console.log(await asValue(3));
            function makeCounter(): () => Promise<number> {
              let n = 0;
              return async () => { n += 1; return n; };
            }
            const next = makeCounter();
            await next();
            console.log(await next());
            class Shape { area(): number { return 0; } }
            class Square extends Shape {
              side: number;
              constructor(side: number) { super(); this.side = side; }
              override area(): number { return this.side * this.side; }
            }
            const make: (side: number) => Promise<Shape> = async (side) => new Square(side);
            const makeBlock: (side: number) => Promise<Shape> = async (side) => { return new Square(side + 1); };
            console.log((await make(3)).area() + (await makeBlock(3)).area());
            """);
        Assert.Equal("12\nhello caldril\n41\n100\n49\n300\n2\n25\n", output);
    }

    // `return p` in an async function, for a promise p, adopts it, with a result or
    // without (Promise<void>), from a block body or an arrow's expression body.
    [Fact]
    public async Task AnAsyncFunctionReturningAPromiseAdoptsIt()
    {
        var output = await RunAsync("""
            async function inner(): Promise<number> { console.log("inner"); return 7; }
            async function outer(): Promise<number> { return inner(); }
            async function tag(s: string): Promise<void> { console.log(s); }
            async function relay(): Promise<void> { return tag("relayed"); }
            const outerArrow = async () => inner();
            const relayArrow = async () => tag("relayed by an arrow");
            console.log(await outer());
            await relay();
            console.log(await outerArrow());
            await relayArrow();
            console.log("done");
            """);
        Assert.Equal("inner\n7\nrelayed\ninner\n7\nrelayed by an arrow\ndone\n", output);
    }

    // A promise is a value: held in a variable or a field, passed, compared by identity
    // and awaited more than once for the same result.
    [Fact]
    public async Task PromisesAreValues()
    {
        var output = await RunAsync("""
            class Holder { pending: Promise<number>; constructor(p: Promise<number>) { this.pending = p; } }
            async function value(n: number): Promise<number> { return n; }
            const p = value(3);
            const q = p;
            const h = new Holder(p);
            console.log(p === q);
            console.log(h.pending === p);
            console.log(value(3) === p);
            console.log(await p + await q + await h.pending);
            async function consume(task: Promise<number>): Promise<number> { return (await task) * 2; }
            console.log(await consume(value(21)));
            """);
        Assert.Equal("true\ntrue\nfalse\n9\n42\n", output);
    }

    // A top-level await is an await in the entry point, inside any expression: operands left
    // to right, `||` and `?:` evaluating only what they need.
    [Fact]
    public async Task TopLevelAwaitEvaluatesInOrder()
    {
        var output = await RunAsync("""
            async function num(n: number): Promise<number> { console.log("num " + n); return n; }
            function log(s: string): number { console.log(s); return 1; }
            const sum = log("left") + await num(2);
            console.log(sum);
            const either = (await num(0)) === 0 || (await num(1)) === 1;
            console.log(either);
            const pick = sum > 2 ? await num(10) : await num(20);
            console.log(pick);
            let k = 0;
            while (k < 2) { k = k + await num(1); }
            console.log("k " + k);
            """);
        Assert.Equal("left\nnum 2\n3\nnum 0\ntrue\nnum 10\n10\nnum 1\nnum 1\nk 2\n", output);
    }

    // Async functions recurse and chain; each string is built on its task's fiber.
    [Fact]
    public async Task AsyncFunctionsRecurseAndChain()
    {
        var output = await RunAsync("""
            async function fib(n: number): Promise<number> {
              return n < 2 ? n : (await fib(n - 1)) + (await fib(n - 2));
            }
            console.log(await fib(15));
            async function leaf(s: string) { return s + "1"; }
            async function middle(s: string) { return (await leaf(s)) + "2"; }
            async function top(s: string) { return (await middle(s)) + "3"; }
            const t = top("0");
            console.log(await t);
            console.log(await t);
            """);
        Assert.Equal("610\n0123\n0123\n", output);
    }

    // Awaiting started tasks in turn gives the values `await Promise.all([fetch("a", 1),
    // fetch("b", 2), fetch("c", 3)])` gives.
    [Fact]
    public async Task AwaitingStartedTasksInTurnGivesTheirValues()
    {
        var output = await RunAsync("""
            async function fetch(name: string, n: number): Promise<number> {
              console.log("fetching " + name);
              return n;
            }
            const a = fetch("a", 1);
            const b = fetch("b", 2);
            const c = fetch("c", 3);
            console.log("started");
            const ra = await a;
            const rb = await b;
            const rc = await c;
            console.log(ra + rb + rc);
            """);
        Assert.Equal("fetching a\nfetching b\nfetching c\nstarted\n6\n", output);
    }

    // spec: VM-RELOC-001(2)
    [Fact]
    public async Task AsyncAndOrdinaryFunctionsUseTheSameFlags()
    {
        var withAsync = await Toolchain.CompileAsync("async function f(): Promise<number> { return 1; } console.log(await f());");
        var without = await Toolchain.CompileAsync("function f(): number { return 1; } console.log(f());");
        Assert.Equal(3, ModuleContentDigest.Serialize(Assert.IsType<ModuleImage>(withAsync.Image))[6]);
        Assert.Equal(3, ModuleContentDigest.Serialize(Assert.IsType<ModuleImage>(without.Image))[6]);
    }

    [Theory]
    // Where an await may be: an async function's body or the script's top level (TS1308).
    [InlineData("async function f(): Promise<number> { return 1; } function g(): number { return await f(); }",
        "TS1308: 'await' expressions are only allowed within async functions and at the top levels of modules.")]
    [InlineData("async function f(): Promise<number> { return 1; } async function g() { const h = () => await f(); }", "TS1308")]
    [InlineData("async function f(): Promise<number> { return 1; } class A { x: number = await f(); }", "TS1308")]
    [InlineData("async function f(): Promise<number> { return 1; } class A { n: number; constructor() { this.n = await f(); } }", "TS1308")]
    [InlineData("async function f(): Promise<number> { return 1; } Promise.all(f());",
        "TS2769: No overload matches this call.")]
    // The Promise constructor takes a callable executor.
    [InlineData("const p = new Promise(1);", "TS2345: Argument of type 'number' is not assignable to parameter of type '(resolve:")]
    // The constructor itself still has no lowering as a stored value.
    [InlineData("const p = Promise; console.log(1);", "Caldril cannot yet compile `Promise`. Use a Promise with one explicit result type and return a value without a custom then method.")]
    // T in Promise<T> is covariant (`out T`): a promise of one result is not one of another.
    [InlineData("async function f(): Promise<number> { return 1; } const p: Promise<string> = f();",
        "TS2322: Type 'Promise<number>' is not assignable to type 'Promise<string>'.")]
    [InlineData("async function f(): Promise<number> { return 1; } function g(p: Promise<string>): void { } g(f());",
        "TS2345: Argument of type 'Promise<number>' is not assignable to parameter of type 'Promise<string>'.")]
    // Returns are checked against the promised type.
    [InlineData("async function f(): Promise<number> { return \"s\"; }", "TS2322: Type 'string' is not assignable to type 'number'.")]
    [InlineData("const f = async (): Promise<number> => \"s\";", "TS2322: Type 'string' is not assignable to type 'number'.")]
    [InlineData("async function f(): number { return 1; }",
        "TS1064: The return type of an async function or method must be the global Promise<T> type. Did you mean to write 'Promise<number>'?")]
    // What lowering has no representation for yet.
    [InlineData("async function f(): Promise<number> { return 1; } const p: Promise<void> = f();",
        "TS2322: Type 'Promise<number>' is not assignable to type 'Promise<void>'.")]
    [InlineData("class T { then(f: (v: number) => void): void { f(1); } } async function g() { const x = await new T(); console.log(x); } await g();",
        "Caldril cannot yet compile await on an object whose then method does not match PromiseLike<T>. Implement PromiseLike<T> with both callbacks or wrap the operation in a Promise.")]
    [InlineData("class A { async constructor() { } }", "TS1089: 'async' modifier cannot appear on a constructor declaration.")]
    [InlineData("class A { async x: number = 1; }", "TS1042: 'async' modifier cannot be used here.")]
    public async Task UnsupportedAsyncFormsAreRefusedAtTheirSource(string source, string message)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, diagnostic => diagnostic.Matches(message));
    }

    [Fact]
    public async Task AParameterMayNameANestedPromise()
    {
        var compilation = await Toolchain.CompileAsync("function g(p: Promise<Promise<number>>): void { }");
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
        Assert.NotNull(compilation.Image);
    }

    // ---- errors through tasks ---------------------------------------------------------------
    //
    // An error a task's body throws is thrown again at its await, with its message, so the
    // awaiter's try, catch and finally see it.
    // These need `throw`, `try` and `Error` from TypeScript source, which the exceptions
    // lowering (wave 3, in parallel) brings: until it is merged, they are skipped while the
    // compiler refuses those constructs, and they run once it accepts them. The bodies keep a
    // return after their throws.

    [Fact]
    public async Task AnErrorInATaskIsCaughtByTheAwaitersTry()
    {
        var output = await RunWithExceptionsAsync("""
            async function fails(n: number): Promise<number> {
              console.log("task body runs");
              if (n > 0) throw new Error("no luck");
              return n;
            }
            try {
              await fails(1);
              console.log("not reached");
            } catch (e) {
              if (e instanceof Error) console.log("caught " + e.message);
            } finally {
              console.log("finally");
            }
            console.log("after");
            """);
        Assert.Equal("task body runs\ncaught no luck\nfinally\nafter\n", output);
    }

    [Fact]
    public async Task AnAwaitInALoopCatchesEachTasksError()
    {
        var output = await RunWithExceptionsAsync("""
            async function check(n: number): Promise<number> {
              if (n === 2) throw new Error("bad " + n);
              return n;
            }
            let sum = 0;
            for (let i = 0; i < 4; i++) {
              try {
                sum += await check(i);
              } catch (e) {
                if (e instanceof Error) console.log(e.message);
              }
            }
            console.log(sum);
            """);
        Assert.Equal("bad 2\n4\n", output);
    }

    // An error passes through an async function that awaits without catching, running its
    // finally.
    [Fact]
    public async Task AnErrorPassesThroughAnAwaitingTask()
    {
        var output = await RunWithExceptionsAsync("""
            async function inner(n: number): Promise<number> {
              if (n > 0) throw new Error("deep");
              return n;
            }
            async function middle(): Promise<number> {
              let v = 0;
              try {
                v = await inner(1);
              } finally {
                console.log("middle's finally");
              }
              return v + 1;
            }
            try {
              await middle();
            } catch (e) {
              if (e instanceof Error) console.log("caught " + e.message);
            }
            """);
        Assert.Equal("middle's finally\ncaught deep\n", output);
    }

    // An error nobody catches ends the run at its await.
    [Fact]
    public async Task AnUncaughtErrorEndsTheRunAtItsAwait()
    {
        var compilation = await Toolchain.CompileAsync("""
            async function fails(n: number): Promise<void> {
              if (n > 0) throw new Error("nobody catches this");
            }
            console.log("before");
            await fails(1);
            console.log("not reached");
            """);
        SkipUntilExceptionsAreLowered(compilation);
        Assert.True(compilation.Succeeded, string.Join("\n", compilation.Diagnostics.Items.Select(static d => d.Message)));
        var run = await Toolchain.RunImageAsync(compilation.Image!, nameof(AnUncaughtErrorEndsTheRunAtItsAwait));
        Assert.NotEqual(0, run.ExitCode);
        Assert.Equal("before\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    private static async Task<string> RunWithExceptionsAsync(string source, [CallerMemberName] string test = "")
    {
        var compilation = await Toolchain.CompileAsync(source);
        SkipUntilExceptionsAreLowered(compilation);
        Assert.True(compilation.Succeeded, string.Join("\n", compilation.Diagnostics.Items.Select(static d => d.Message)));
        var run = await Toolchain.RunImageAsync(compilation.Image!, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    // Skips the test while the compiler refuses `throw`, `try` or `Error` (before the
    // exceptions lowering is merged); any other refusal fails it.
    private static void SkipUntilExceptionsAreLowered(TypeScriptCompilation compilation) =>
        Assert.SkipWhen(!compilation.Succeeded && compilation.Diagnostics.Items.Any(static diagnostic =>
                diagnostic.Message.Contains("Cannot find name 'Error'", StringComparison.Ordinal) ||
                diagnostic.Message.Contains("(TryStatement)", StringComparison.Ordinal) ||
                diagnostic.Message.Contains("(ThrowStatement)", StringComparison.Ordinal)),
            "Needs throw, try and Error from TypeScript source: the exceptions lowering (ts-phase3-w3-exceptions).");
}
