namespace Caldril.TypeScript.Frontend.Tests;

// A function value is stored, passed, returned and compared as a function type it is
// callable through, with nothing converted. It may take fewer parameters than the type passes (the
// VM drops the extra arguments) and return a result where the type wants none (the VM discards
// it); each argument and its result keep their representation. So the function stays the same
// value, and `===` holds. Expected output follows Caldril's TypeScript profile.
public sealed class FunctionVarianceTests
{
    private static async Task<string> RunAsync(string source, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    // An event bus whose listeners take fewer parameters than its Listener type passes, one returning a
    // result the type ignores: each is stored as a Listener with nothing converted, so `===` finds it
    // again (`has`, `off`), and an emit calls each with the arguments it takes.
    // spec: VM-EXEC-017(4), VM-EXEC-017(5), VM-EXEC-017(6)
    [Fact]
    public async Task AnEventBusKeepsListenersOfFewerParametersAsTheSameValues()
    {
        var output = await RunAsync("""
            type Listener = (topic: string, payload: number) => void;
            class Bus {
              private listeners: Listener[] = [];
              on(listener: Listener): Listener {
                this.listeners.push(listener);
                return listener;
              }
              off(listener: Listener): boolean {
                const before = this.listeners.length;
                this.listeners = this.listeners.filter((l) => l !== listener);
                return this.listeners.length !== before;
              }
              has(listener: Listener): boolean {
                for (const l of this.listeners) {
                  if (l === listener) return true;
                }
                return false;
              }
              emit(topic: string, payload: number): void {
                for (const l of this.listeners) l(topic, payload);
              }
              count(): number {
                return this.listeners.length;
              }
            }
            const log: string[] = [];
            const bus = new Bus();
            const all = (topic: string, payload: number) => {
              log.push(`all ${topic} ${payload}`);
            };
            const topicOnly = (topic: string) => {
              log.push(`topic ${topic}`);
            };
            const nothing = () => {
              log.push("ping");
            };
            bus.on(all);
            const stored = bus.on(topicOnly);
            bus.on(nothing);
            bus.on((t) => log.push(`pushed ${t}`));
            console.log(stored === topicOnly);
            console.log(bus.has(topicOnly));
            console.log(bus.has(nothing));
            bus.emit("a", 1);
            console.log(bus.off(topicOnly));
            console.log(bus.off(topicOnly));
            console.log(bus.has(topicOnly));
            bus.emit("b", 2);
            console.log(bus.count());
            for (const line of log) console.log(line);
            """);
        Assert.Equal("true\ntrue\ntrue\ntrue\nfalse\nfalse\n3\nall a 1\ntopic a\nping\npushed a\nall b 2\nping\npushed b\n", output);
    }

    // A function that returns a value, stored in a field and passed as a callback whose type is void:
    // the result is discarded, the trailing index dropped, and the field holds the same function.
    // spec: VM-EXEC-017(4), VM-EXEC-017(5)
    [Fact]
    public async Task CallbacksWhoseResultsAreIgnoredAreStoredAndPassed()
    {
        var output = await RunAsync("""
            class Recorder {
              onValue: (x: number) => void = () => {};
              feed(xs: number[]): void {
                for (const x of xs) this.onValue(x);
              }
            }
            function each(xs: number[], visit: (x: number, index: number) => void): void {
              for (let i = 0; i < xs.length; i++) visit(xs[i], i);
            }
            const values: number[] = [];
            const push = (x: number) => values.push(x * 10);
            const recorder = new Recorder();
            recorder.onValue = push;
            recorder.feed([1, 2, 3]);
            console.log(recorder.onValue === push);
            each([4, 5], push);
            each([6], (x, i) => values.push(x + i));
            console.log(values.join(","));
            """);
        Assert.Equal("true\n10,20,30,40,50,6\n", output);
    }

    // A callback taking a base class where one of a derived class is expected (contravariant), one
    // returning a derived class where a base is expected (covariant), and either into a nullable
    // function type: the class reference is passed and returned unchanged, so the value is the same.
    // spec: VM-VER-017(3), VM-EXEC-017(1)
    [Fact]
    public async Task ClassParametersAndResultsRelateWithoutConversion()
    {
        var output = await RunAsync("""
            class Animal {
              name: string;
              constructor(name: string) {
                this.name = name;
              }
            }
            class Dog extends Animal {
              bark(): string {
                return `${this.name} barks`;
              }
            }
            const describe = (a: Animal) => `animal ${a.name}`;
            const forDogs: (d: Dog) => string = describe;
            console.log(forDogs(new Dog("rex")));
            console.log(forDogs === describe);
            const makeDog = () => new Dog("fido");
            const makeAnimal: () => Animal = makeDog;
            console.log(makeAnimal().name);
            const maybe: ((d: Dog) => string) | null = describe;
            if (maybe !== null) console.log(maybe(new Dog("ace")));
            """);
        Assert.Equal("animal rex\ntrue\nfido\nanimal ace\n", output);
    }

    // A generic class calls its callback through `(item: T, index: number) => void`, a function type
    // stamped per instantiation; callbacks that take one parameter or none get the first arguments.
    // spec: VM-VER-017(3), VM-EXEC-017(4)
    [Fact]
    public async Task AGenericClassCallsCallbacksOfFewerParameters()
    {
        var output = await RunAsync("""
            class Pair<T> {
              first: T;
              second: T;
              constructor(first: T, second: T) {
                this.first = first;
                this.second = second;
              }
              each(visit: (item: T, index: number) => void): void {
                visit(this.first, 0);
                visit(this.second, 1);
              }
            }
            const words = new Pair<string>("x", "y");
            words.each((item) => console.log(item));
            let ticks = 0;
            words.each(() => {
              ticks++;
            });
            words.each((item, i) => console.log(`${i}:${item}`));
            console.log(ticks);
            const numbers = new Pair<number>(1.5, 2.5);
            let total = 0;
            numbers.each((n) => {
              total += n;
            });
            console.log(total);
            """);
        Assert.Equal("x\ny\n0:x\n1:y\n2\n4\n", output);
    }

    // A generic function calls its callback through `(x: T, index: number) => void`, stamped per
    // instantiation at a string, a number and a boolean: callbacks of fewer parameters, whose
    // results the type ignores.
    // spec: VM-VER-017(3), VM-EXEC-017(4), VM-EXEC-017(5)
    [Fact]
    public async Task AGenericFunctionCallsCallbacksOfFewerParameters()
    {
        var output = await RunAsync("""
            function twice<T>(x: T, visit: (x: T, index: number) => void): void {
              visit(x, 0);
              visit(x, 1);
            }
            const seen: string[] = [];
            twice("a", (x) => seen.push(x));
            twice(5, () => seen.push("n"));
            twice(true, (b, i) => seen.push(`${b}${i}`));
            console.log(seen.join(","));
            """);
        Assert.Equal("a,a,n,n,true0,true1\n", output);
    }

    // An optional callback of fewer parameters, returning a result, stored in a nullable field.
    // spec: VM-EXEC-017(4), VM-EXEC-017(5)
    [Fact]
    public async Task ACallbackOfFewerParametersFillsANullableFunctionField()
    {
        var output = await RunAsync("""
            class Cache {
              onEvict: ((key: string, value: number) => void) | undefined;
              constructor(onEvict?: (key: string, value: number) => void) {
                this.onEvict = onEvict;
              }
              evict(key: string, value: number): void {
                if (this.onEvict !== undefined) this.onEvict(key, value);
              }
            }
            const evicted: string[] = [];
            const cache = new Cache((key) => evicted.push(key));
            cache.evict("a", 1);
            cache.evict("b", 2);
            const quiet = new Cache();
            quiet.evict("c", 3);
            console.log(evicted.join(" "));
            """);
        Assert.Equal("a b\n", output);
    }

    // Module-level bindings a function reads hold closures of fewer parameters as the declared function
    // type.
    // spec: VM-EXEC-017(4)
    [Fact]
    public async Task ModuleStateHoldsFunctionsOfFewerParameters()
    {
        var output = await RunAsync("""
            const handler: (x: number, y: number) => void = (x) => {
              console.log(`x=${x}`);
            };
            const handlers: ((x: number, y: number) => void)[] = [handler, () => console.log("none"), (x, y) => console.log(`${x}+${y}`)];
            function fire(): void {
              for (const h of handlers) h(1, 2);
              console.log(handlers[0] === handler);
            }
            fire();
            """);
        Assert.Equal("x=1\nnone\n1+2\ntrue\n", output);
    }

    // A union with a function member narrowed by `typeof`: the narrowed read casts to the member's
    // function type, which a closure of fewer parameters is a value of (VM-LAYOUT-010(5)).
    // spec: VM-LAYOUT-010(5), VM-EXEC-017(4)
    [Fact]
    public async Task AUnionNarrowsToAFunctionTypeAClosureIsCallableThrough()
    {
        var output = await RunAsync("""
            function run(a: string | ((n: number) => void)): void {
              if (typeof a === "function") a(5);
              else console.log(a);
            }
            run("text");
            run(() => console.log("zero"));
            run((n) => console.log(n));
            """);
        Assert.Equal("text\nzero\n5\n", output);
    }

    // An async function and an async arrow where a void callback is expected: the task each call
    // returns is discarded, and its body runs at the call.
    // spec: VM-EXEC-017(5)
    [Fact]
    public async Task AnAsyncCallbackRunsWhereAVoidOneIsExpected()
    {
        var output = await RunAsync("""
            let count = 0;
            async function tick(): Promise<void> {
              count++;
            }
            async function other(): Promise<number> {
              return 1;
            }
            function each(f: (n: number) => void): void {
              f(1);
              f(2);
            }
            each(async (n) => {
              count += n;
            });
            const t: () => void = tick;
            t();
            const r = await other();
            console.log(count + r);
            """);
        Assert.Equal("5\n", output);
    }

    // Two object types written alike are one type: a function value taking one is stored as a
    // function type taking the other, as the same closure (ShapeRules.Identical; the views share
    // one key, and so one interface).
    // spec: VM-VER-017(3), VM-EXEC-017(4), VM-EXEC-017(5)
    [Fact]
    public async Task IdenticalObjectTypesInFunctionTypesAreOneType()
    {
        var output = await RunAsync("""
            type Listener = (event: { topic: string; data: string }) => void;
            function onAny(listener: (event: { topic: string; data: string }) => void): Listener {
              return listener;
            }
            const seen: string[] = [];
            const direct = (e: { topic: string; data: string }) => seen.push(`${e.topic}=${e.data}`);
            const l = onAny(direct);
            l({ topic: "a", data: "1" });
            const m = onAny(() => seen.push("any"));
            m({ topic: "b", data: "2" });
            console.log(seen.join(","));
            console.log(l === onAny(direct));
            """);
        Assert.Equal("a=1,any\ntrue\n", output);
    }

    [Fact]
    public async Task AThrowingFunctionExpressionIsBuiltWithItsCallersResult()
    {
        var output = await RunAsync("""
            function attempt<T>(work: (index: number) => T): void {
              try { console.log(work(4) === work(5)); }
              catch (error) { if (error instanceof RangeError) console.log(error.message); }
            }
            function fail(): never { throw new RangeError("called"); }
            attempt<number>(() => fail());
            attempt<number>(function (): never { return fail(); });
            attempt<number>(() => { throw new RangeError("arrow"); });
            attempt<string>(function (index): never { throw new RangeError("function " + index); });
            """);
        Assert.Equal("called\ncalled\narrow\nfunction 4\n", output);
    }

    // A function that the type would need to call through a conversion is held as an adapter that calls it. There is one
    // for a function and a type, and `===` compares the functions.
    [Theory]
    [InlineData("const f = (x: number | string) => { console.log(x); }; const g: (x: number) => void = f; g(1); console.log(g === f);", "1\ntrue\n")]
    [InlineData("const f = (): number => 1; const g: () => number | string = f; console.log(g(), g === f);", "1 true\n")]
    [InlineData("class A { x = 1; } const f = (a: A) => a.x; const g: (a: A) => number | string = f; console.log(g(new A()), g === f);", "1 true\n")]
    [InlineData("function* g(): Generator<() => number | null> { yield one; } const one = (): number => 1; for (const f of g()) console.log(f(), f === one);", "1 true\n")]
    public async Task AFunctionValueIsAdaptedToTheTypeThatCallsIt(string source, string expected) => Assert.Equal(expected, await RunAsync(source));

    // The same where the function goes into a union, or a library function keeps what its callback returns.
    [Theory]
    [InlineData("const u: N | string = f; if (typeof u !== 'string') show(u);")]
    [InlineData("const u: { readonly a: N | string } = { a: f }; if (typeof u.a !== 'string') show(u.a);")]
    [InlineData("const r: (N | null | number)[] = [f]; const u = r[0]; if (typeof u === 'function') show(u);")]
    [InlineData("const b = [1].length > 0; const u: N | string = b ? f : 'a'; if (typeof u !== 'string') show(u);")]
    [InlineData("await new Promise<N>((resolve) => { resolve(f); }).then(show);")]
    [InlineData("await Promise.resolve(1).then<N>(() => f).then(show);")]
    [InlineData("await Promise.resolve(1).then<N>(async () => { return f; }).then(show);")]
    [InlineData("await Promise.resolve(n).then<N, N>(undefined, () => f).then(() => show(f));")]
    [InlineData("const p: Promise<N> = Promise.resolve(1).then(() => f); await p.then(show);")]
    [InlineData("const p: Promise<N> = Promise.reject(new Error('a')).catch(() => f); await p.then(show);")]
    [InlineData("const g = () => f; await Promise.resolve(1).then<N>(g).then(show);")]
    [InlineData("show([1].map<N>(() => f)[0]!);")]
    [InlineData("const a: N[] = [1].map(() => f); show(a[0]!);")]
    [InlineData("const a: N[][] = [1].map(() => [f]); show(a[0]![0]!);")]
    [InlineData("const a: N[] = Array.from([1], () => f); show(a[0]!);")]
    [InlineData("show([1].flatMap<N>(() => [f])[0]!);")]
    [InlineData("const a: N[] = [1].flatMap(() => f); show(a[0]!);")]
    [InlineData("show([1].reduce<N>(() => f, n));")]
    [InlineData("const a = [n, f]; show(a[1]!);")]
    [InlineData("const a = [[n], [f]]; show(a[1]![0]!);")]
    public async Task AFunctionIsAdaptedWhereverItGoes(string source) => Assert.Equal("1\ntrue\n", await RunAsync(
        "type N = (x: number) => void; const f = (x: number | string): void => { console.log(x); }; const n: N = (x) => {}; " +
        "const show = (g: N): void => { g(1); console.log(g === f); }; " + source));

    // A wider context preserves the function object, including through a task or spread.
    [Theory]
    [InlineData("function g(s: (typeof f) | string) { const u: N | string = s; console.log(u === f); } g(f);")]
    [InlineData("async function g(): Promise<N> { return Promise.resolve(1).then(() => f); } console.log(await g() === f);")]
    [InlineData("const p: Promise<N[]> = Promise.all([f]); console.log((await p).includes(f));")]
    [InlineData("const a = [...[n], ...[f]]; console.log(a.includes(f) && a.includes(n));")]
    public async Task AFunctionKeepsItsIdentityInAWiderContext(string source)
    {
        var run = await Toolchain.RunLevel4Async("type N = (x: number) => void; const f = (x: number | string): void => {}; const n: N = (x) => {}; " + source);
        Assert.Equal((0, "true\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task AnArrowFunctionThatCallsAFunctionIsAnotherOne()
    {
        var output = await RunAsync("""
            type N = (x: number) => void;
            const f = (x: number | string): void => { console.log(x); };
            const n: N = (x) => { console.log("n", x); };
            const u: N | string = (x) => f(x);
            if (typeof u !== "string") u(1);
            [1].map<N>(() => (x) => f(x))[0]!(2);
            Array.from([1], (): N => (x) => f(x))[0]!(3);
            for (const each of [n, (x: number) => f(x)]) each(4);
            await Promise.resolve(1).then<N>(() => (x) => f(x)).then((g) => g(5));
            const p: Promise<N> = Promise.reject(new Error("a")).catch(() => (x: number) => f(x));
            await p.then((g) => g(6));
            """);
        Assert.Equal("1\n2\n3\nn 4\n4\n5\n6\n", output);
    }

    // The same closure goes into a union, and through a callback, where its type takes what it is passed.
    [Fact]
    public async Task AFunctionThatIsHeldUnchangedKeepsItsIdentity()
    {
        var output = await RunAsync("""
            type N = (x: string) => void;
            const f = (x: number | string): void => { console.log(x); };
            const n: N = (x) => { console.log("n", x); };
            const u: N | string | undefined = f;
            console.log(u === f, [1].map<N>(() => f)[0] === f, [1].reduce<N>(() => f, n) === f, [n, f][1] === f);
            await Promise.resolve(1).then<N>(() => f).then((g) => console.log(g === f));
            """);
        Assert.Equal("true true true true\ntrue\n", output);
    }
}
