namespace Caldril.TypeScript.Frontend.Tests;

// The gaps closed by wave 7's sweep of the expression and statement refusals
// (engineering/typescript-evolution/phase-3/30-gap-sweep-expressions-and-statements.html).
// Expected output follows Caldril's TypeScript profile.
public sealed class GapSweepExpressionsTests
{
    private static async Task<string> RunAsync(string source)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    private static async Task<string> RefusalAsync(string source)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.False(compilation.Succeeded);
        return string.Join("\n", compilation.Diagnostics.Items.Select(static diagnostic => diagnostic.Message));
    }

    private static string Probe(string relative)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "engineering", "typescript-evolution", "phase-2-capture-study", "data", "probes", relative);
            if (File.Exists(candidate))
                return File.ReadAllText(candidate);
        }
        throw new FileNotFoundException($"The probe '{relative}' was not found.");
    }

    // Increments, decrements and assignments as values

    // The phase-2 identity probes that stopped on these two gaps: a compound assignment through
    // a non-null assertion, and `++n` as a closure's value.
    [Fact]
    public async Task ThePhaseTwoIdentityProbesRun()
    {
        Assert.Equal("true 8\n", await RunAsync(Probe("60-identity/i02-one-object-two-bindings.ts")));
        Assert.Equal("1 2\n", await RunAsync(Probe("70-lifetime/l01-sync-counter.ts")));
    }

    // `x++` is the old value and `++x` the new one, for a local, a captured variable, a module
    // binding read in a function, a field of `this` and of another object, and an element.
    [Fact]
    public async Task IncrementsAndDecrementsAreValues()
    {
        var output = await RunAsync("""
            let counter = 10;
            function next(): number { return counter++; }
            function before(): number { return --counter; }
            class Ids {
              last = 0;
              take(): number { return this.last++; }
              skip(): number { return ++this.last; }
            }
            function run(): void {
              let i = 0;
              const a = i++;
              const b = ++i;
              const c = i--;
              const d = --i;
              console.log(a, b, c, d, i);
              let n = 0;
              const bump = () => ++n;
              const late = () => n--;
              console.log(bump(), bump(), late(), n);
              console.log(next(), next(), before(), counter);
              const ids = new Ids();
              console.log(ids.take(), ids.take(), ids.skip(), ids.last);
              const other = new Ids();
              const box = { ids: other };
              console.log(box.ids.last++, ++box.ids.last, other.last);
              const xs = [5, 6, 7];
              let k = 0;
              console.log(xs[k++]++, xs[k++]--, ++xs[k], xs.join(","), k);
            }
            run();
            """);
        Assert.Equal("0 2 2 0 0\n1 2 2 1\n10 11 11 11\n0 1 3 3\n0 2 2\n5 6 8 6,5,8 2\n", output);
    }

    // The value of `x = v` is v, and of `x op= v` the new value; a chain assigns right to left,
    // and an assignment in a condition reads what it assigned.
    [Fact]
    public async Task AssignmentsAreValues()
    {
        var output = await RunAsync("""
            class Node {
              value: number;
              next: Node | null;
              constructor(value: number, next: Node | null) { this.value = value; this.next = next; }
            }
            class Cache { value = ""; fill(): string { return (this.value = "filled"); } }
            let a = 0;
            let b = 0;
            a = b = 7;
            console.log(a, b);
            let total = 1;
            const doubled = (total *= 2);
            const joined = (total += 3);
            console.log(doubled, joined, total);
            let s = "x";
            console.log(`${(s += "y") + "!"} ${s}`);
            let list: Node | null = new Node(1, new Node(2, new Node(3, null)));
            let sum = 0;
            let current: Node | null;
            while ((current = list) !== null) {
              sum += current.value;
              list = current.next;
            }
            console.log(sum);
            const cache = new Cache();
            console.log(`${cache.fill()} ${cache.value}`);
            const xs = [0, 0];
            const v = (xs[1] = 4);
            console.log(v, xs.join(","));
            """);
        Assert.Equal("7 7\n2 5 5\nxy! xy\n6\nfilled filled\n4 0,4\n", output);
    }

    // A compound assignment or increment whose object is any expression: the object is
    // evaluated once, before the value, and the member read and written on it.
    [Fact]
    public async Task ACompoundAssignmentEvaluatesItsObjectOnce()
    {
        var output = await RunAsync("""
            class Counter { count = 0; }
            interface Tally { total: number }
            const counters = [new Counter(), new Counter()];
            let calls = 0;
            function pick(i: number): Counter { calls++; return counters[i]; }
            pick(0).count += 5;
            pick(1).count++;
            pick(1).count -= 10;
            console.log(counters[0].count, counters[1].count, calls);
            const maybe: Counter | null = counters[0];
            maybe!.count *= 3;
            console.log(counters[0].count);
            const tallies: Tally[] = [{ total: 1 }, { total: 2 }];
            let at = 0;
            tallies[at++].total += 10;
            tallies[at].total++;
            console.log(tallies[0].total, tallies[1].total, at);
            function tally(): Tally { calls++; return tallies[1]; }
            const was = tally().total++;
            console.log(was, tallies[1].total, calls);
            """);
        Assert.Equal("5 -9 3\n15\n11 3 1\n3 4 4\n", output);
    }

    // Functions declared in a block or function

    // A function declared in a function body, a block, a loop body, a method, a constructor, a
    // closure and a case clause: it reaches its block's bindings and parameters, recurses,
    // calls another one declared after it, is used as a value, and is a new closure on each turn.
    [Fact]
    public async Task FunctionsDeclaredInABlockAreClosures()
    {
        var output = await RunAsync("""
            function outer(base: number): number {
              const step = 2;
              return twice(base);
              function twice(n: number): number { return once(once(n)); }
              function once(n: number): number { return n + step; }
            }
            console.log(outer(1));
            function fact(n: number): number {
              function go(k: number, acc: number): number { return k <= 1 ? acc : go(k - 1, acc * k); }
              return go(n, 1);
            }
            console.log(fact(5));
            function isEven(n: number): boolean {
              function even(k: number): boolean { return k === 0 ? true : odd(k - 1); }
              function odd(k: number): boolean { return k === 0 ? false : even(k - 1); }
              return even(n);
            }
            console.log(isEven(10), isEven(7));
            const makers: (() => number)[] = [];
            for (let i = 0; i < 3; i++) {
              function make(): number { return i * 10; }
              makers.push(make);
            }
            console.log(makers.map(f => f()).join(","));
            class Greeter {
              name: string;
              constructor(name: string) {
                function shout(s: string): string { return s + "!"; }
                this.name = shout(name);
              }
              greet(times: number): string {
                let text = "";
                function add(piece: string): void { text = text + piece; }
                for (let i = 0; i < times; i++) add(this.name);
                return text;
              }
            }
            console.log(new Greeter("hi").greet(2));
            const run = (x: number): number => {
              function inc(): number { return ++x; }
              inc();
              return inc();
            };
            console.log(run(5));
            function pick(k: number): string {
              switch (k) {
                case 1: {
                  function one(): string { return "one"; }
                  return one();
                }
                default:
                  function other(): string { return "other " + k; }
                  return other();
              }
            }
            console.log(`${pick(1)} ${pick(3)}`);
            {
              let count = 0;
              function tick(): number { return ++count; }
              tick();
              console.log(tick(), count);
            }
            function withDefaults(): string {
              function label(n: number, unit: string = "cm", note?: string): string { return n + unit + (note ?? ""); }
              return label(3) + " " + label(4, "mm") + " " + label(5, "m", "!");
            }
            console.log(withDefaults());
            """);
        Assert.Equal("5\n120\ntrue false\n0,10,20\nhi!hi!\n7\none other 3\n2 2\n3cm 4mm 5m!\n", output);
    }

    // A named function expression sees its own name, and only its body does.
    [Fact]
    public async Task ANamedFunctionExpressionCallsItself()
    {
        var output = await RunAsync("""
            const fact = function go(n: number): number { return n <= 1 ? 1 : n * go(n - 1); };
            const fib: (n: number) => number = function fib(n: number): number { return n < 2 ? n : fib(n - 1) + fib(n - 2); };
            console.log(fact(6), fib(10), [1, 2, 3].map(function sq(x: number): number { return x * x; }).join(","));
            """);
        Assert.Equal("720 55 1,4,9\n", output);
    }

    // A function that uses a `const` declared later in its block is created after it, so a use
    // before that point is refused; a use after it runs.
    [Fact]
    public async Task AFunctionThatUsesALaterDeclarationChecksItAtTheCall()
    {
        var output = await RunAsync("""
            function area(w: number): number {
              const h = 3;
              function compute(): number { return w * h * scale; }
              const scale = 2;
              return compute();
            }
            console.log(area(4));
            """);
        Assert.Equal("24\n", output);
        var early = await Toolchain.RunAtLevelAsync(Toolchain.Level4.Value, """
            function area(w: number): number {
              const early = compute();
              const scale = 2;
              function compute(): number { return w * scale; }
              return early;
            }
            console.log(area(4));
            """, expectedTrap: "NullDeref");
        Assert.Equal((1, ""), (early.ExitCode, early.StandardOutput));
        Assert.Contains("FirstValue before declaration of scale", early.StandardError);
    }

    // Keep the receiver at the call. A detached call is covered in MethodValueTests.
    [Fact]
    public async Task ACallbackCallsTheMethodOnTheOriginalObject()
    {
        var output = await RunAsync("""
            class Counter {
              count = 0;
              add(n: number): number { this.count += n; return this.count; }
              describe(): string { return "counter " + this.count; }
            }
            class Loud extends Counter {
              override describe(): string { return "LOUD " + this.count; }
            }
            interface Named { label(prefix: string): string }
            class Item implements Named {
              readonly name: string;
              constructor(name: string) { this.name = name; }
              label(prefix: string): string { return prefix + this.name; }
            }
            const c = new Counter();
            const add = (n: number) => c.add(n);
            add(2);
            add(3);
            console.log(c.count, [1, 2, 3].map(add).join(","));
            const loud: Counter = new Loud();
            const say = () => loud.describe();
            loud.count = 7;
            console.log(say());
            let made = 0;
            function make(): Counter { made++; return new Counter(); }
            const madeOnce = make(), fresh = (n: number) => madeOnce.add(n);
            console.log(fresh(1), fresh(1), made);
            const named: Named = new Item("x");
            const label = (prefix: string) => named.label(prefix);
            const item = new Item("y");
            console.log(`${label("item ")} ${["a", "b"].map(x => item.label(x)).join(" ")}`);
            const { describe } = { describe: () => c.describe() };
            console.log(describe());
            const handlers: (() => string)[] = [describe, say];
            console.log(handlers.map(h => h()).join("; "));
            """);
        Assert.Equal("5 6,8,11\nLOUD 7\n1 2 1\nitem x ay by\ncounter 11\ncounter 11; LOUD 7\n", output);
    }

    // A pattern takes a method from its object as `o.m` does, in a declaration, an
    // assignment, a parameter or a loop: the object is evaluated once, and each read of a method of one object gives the same function.
    [Fact]
    public async Task APatternTakesTheMethodWithoutChangingItsIdentity()
    {
        var output = await RunAsync("""
            interface Moves { m(x: number): number }
            class Base implements Moves {
              constructor(readonly v: number) {}
              m(x: number): number { return x + this.v; }
              id<T>(x: T): T { return x; }
              extra?(x: number): number { return x * this.v; }
              none?(): number;
            }
            class Derived extends Base { override m(x: number): number { return x * 100 + this.v; } }
            const c = new Base(5);
            let made = 0;
            function make(): Base { made++; return new Derived(2); }
            let m = (x: number): number => 0;
            const madeOnce = make();
            ({ m } = madeOnce);
            console.log(m === madeOnce.m);
            console.log(madeOnce.m(1), made);
            const through: Moves = c;
            ({ m } = through);
            console.log(through.m(1), m === c.m);
            const holder = { n: 3, m(x: number): number { return x + this.n; } };
            ({ m } = holder);
            console.log(holder.m(1), m === holder.m);
            function start<T>(x: T): T { return x; }
            let id: <T>(x: T) => T = start;
            ({ id } = c);
            console.log(id("s"), id(1));
            let extra: ((x: number) => number) | undefined = undefined;
            let none = (): number => 1;
            ({ extra, none = () => 9 } = c);
            console.log(extra !== undefined ? c.extra!(2) : "none", none());
            function read({ m }: Base): number { return m === c.m ? c.m(1) : -1; }
            console.log(read(c));
            for (const obj of [c, new Derived(1)]) { ({ m } = obj); console.log(obj.m(1), m === obj.m); }
            function bounded<T extends Moves>(x: T): number { let f = (y: number): number => 0; ({ m: f } = x); return f === x.m ? x.m(1) : -1; }
            console.log(bounded(c));
            """);
        Assert.Equal("true\n102 1\n6 true\n4 true\ns 1\n10 9\n6\n6 true\n101 true\n6\n", output);
    }

    // A generic class method uses the receiver's type arguments.
    [Fact]
    public async Task AGenericMethodCanBeCalledOnACapturedReceiver()
    {
        var output = await RunAsync("""
            class Plain { n = 8; plain(): number { return this.n; } }
            class Cell<T> extends Plain {
              constructor(readonly value: T) { super(); }
              get(): T { return this.value; }
              pair<U>(other: U): U { return other; }
              same(x: T): T { return x; }
              reader(): () => T { return () => this.get(); }
            }
            class Loud<T> extends Cell<T> { override get(): T { console.log("loud"); return super.get(); } }
            const cell: Cell<number> = new Loud(3);
            const f = () => cell.get();
            console.log(f(), typeof f, cell.get === cell.get);
            const { get, pair, plain } = cell;
            console.log(cell.get(), pair("u"), cell.plain(), get === cell.get, plain === cell.plain);
            let held = (): string => "";
            const text = new Cell("s");
            ({ get: held } = { get: () => text.get() });
            console.log(held(), new Cell(true).reader()());
            function both<A, B>(a: Cell<A>, b: Cell<B>): [A, B] { const { same } = a; return [same(a.get()), b.get()]; }
            const [x, y] = both(new Cell(1), new Cell("x"));
            console.log(x, y);
            """);
        Assert.Equal("loud\n3 function true\nloud\n3 u 8 true true\ns true\n1 x\n", output);
    }

    // An error's toString is a method like any other.
    [Fact]
    public async Task AnErrorsToStringNeedsTheErrorAsReceiver()
    {
        var output = await RunAsync("""
            const error = new Error("x"), range = new RangeError("y");
            const text = error.toString;
            const { toString } = range;
            try { text(); } catch (e) { console.log(e instanceof TypeError); }
            try { toString(); } catch (e) { console.log(e instanceof TypeError); }
            console.log(error.toString(), range.toString());
            """);
        Assert.Equal("true\ntrue\nError: x RangeError: y\n", output);
    }

    [Theory]
    [InlineData("const m = u.m;")]
    [InlineData("const { m } = u;")]
    public async Task AUnionMemberCanBeAMethodOrANumber(string read)
    {
        var run = await Toolchain.RunLevel4Async($$"""
            class C { m(): number { return 1; } }
            class D { m = 2; }
            function f(u: C | D) { {{read}} return typeof m === "number" ? m : m(); }
            console.log(f(new C()), f(new D()));
            """);
        Assert.Equal((0, "1 2\n"), (run.ExitCode, run.StandardOutput));
    }

    // Assigning to a method is refused: a method belongs to its class, the same for every
    // object.
    [Fact]
    public async Task AssigningToAMethodIsRefused()
    {
        var refused = await RefusalAsync("""
            class Counter { add(n: number): number { return n; } }
            const c = new Counter();
            c.add = (n: number): number => n + 1;
            console.log(c.add(1));
            """);
        Assert.Contains("Replacing a method at run time is not in Caldril at level 4. Pass the replacement as a callback.", refused);
    }

    // For…of heads and destructuring

    // A `for…of` head may be an assignment target (a variable, a member, an element, an array
    // pattern), and a declaration may destructure an object; patterns nest either way.
    [Fact]
    public async Task ForOfHeadsAndNestedPatterns()
    {
        var output = await RunAsync("""
            interface Point { x: number; y: number }
            class Holder { last = ""; }
            const points: Point[] = [{ x: 1, y: 2 }, { x: 3, y: 4 }];
            let sum = 0;
            for (const { x, y } of points) sum += x * y;
            console.log(sum);
            let p = 0;
            for (p of [5, 6, 7]) { if (p === 6) continue; console.log(p); }
            console.log(p);
            const h = new Holder();
            for (h.last of ["a", "b"]) console.log(`${h.last}`);
            const slots = [0, 0];
            let i = 0;
            for (slots[i++] of [8, 9]) {}
            console.log(`${slots.join(",")} ${i}`);
            let a = 0;
            let b = 0;
            for ([a, b] of [[1, 10], [2, 20]]) console.log(a, b);
            let c = "";
            for (c of "hé") console.log(`${c}`);
            interface Segment { from: Point; to: Point }
            const segments: Segment[] = [{ from: { x: 0, y: 0 }, to: { x: 2, y: 1 } }];
            for (const { from: { x: x0 }, to: { x: x1, y: y1 } } of segments) console.log(x0, x1, y1);
            class Path { pts: number[] = [4, 5]; }
            const { pts: [q0, q1] } = new Path();
            console.log(q0, q1);
            const [{ x: px }, { y: py }] = points;
            console.log(px, py);
            outer: for (const n of [1, 2, 3]) {
              for (const m of [10, 20]) {
                if (m === 20) continue outer;
                if (n === 3) break outer;
                console.log(n, m);
              }
            }
            """);
        Assert.Equal("14\n5\n7\n7\na\nb\n8,9 2\n1 10\n2 20\nh\né\n0 2 1\n4 5\n1 4\n1 10\n2 10\n", output);
    }

    // Small forms

    // A string literal's escapes, the ordering of strings by code point, `satisfies`, unary
    // `+` of a number, `new C` without arguments, a parenthesized assignment target and an
    // interface declared `declare`.
    [Fact]
    public async Task SmallFormsAreLowered()
    {
        var output = await RunAsync("""
            declare interface Named { name: string }
            class Box { size = 3; }
            console.log("a\x41\u00e9\u{1F600}\uD83D\uDE00|tab\tend|q\"q\\");
            const words = ["pear", "Apple", "fig", "apple"];
            words.sort((a, b) => a < b ? -1 : a > b ? 1 : 0);
            console.log(`${words.join(",")} ${"a" <= "a"} ${"b" >= "c"} ${"é" > "z"}`);
            const p = { name: "p" } satisfies Named;
            console.log(p.name);
            const n = 4;
            console.log(+n, -+n);
            const box = new Box;
            console.log(box.size);
            let x = 1;
            (x) = 5;
            console.log(x);
            """);
        Assert.Equal("aAé😀😀|tab\tend|q\"q\\\nApple,apple,fig,pear true false true\np\n4 -4\n3\n5\n", output);
    }

    [Theory]
    [InlineData("const p = /a+/g; console.log(p.test('aaa'));", "true")]
    [InlineData("function f(): void { throw \"bad\"; } try { f(); } catch (e) { console.log(e); }", "bad")]
    [InlineData("const bad = \"\\uD800\"; console.log(bad.length, bad.charCodeAt(0));", "1 55296")]
    public async Task ExpressionsPreserveTheJavaScriptValue(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("var v = 1; console.log(v);", "A var declaration is not in Caldril at level 4. Use let or const and declare the binding before its first use.")]
    [InlineData("for (var i = 0; i < 1; i++) {}", "A var declaration is not in Caldril at level 4. Use let or const and declare the binding before its first use.")]
    [InlineData("function k(n: number): number { switch (n) { case 0: const z = 1; return z; default: { const f = (): number => z; return f(); } } }", "Using 'z' from another switch clause is not in Caldril at level 4. Declare it before the switch or give each clause its own block and binding.")]
    [InlineData("declare const ambient: number; console.log(ambient);", "Using unbound 'ambient' is not in Caldril at level 4. Supply an implementation or import a declared binding.")]
    [InlineData("class P { x = 1; } const p = new P(); console.log(`${p}`);", "Implicitly converting an object to text or a number is not in Caldril at level 4. Read a field or call a conversion method explicitly.")]
    public async Task TheProfileRefusalsNameTheirRule(string source, string message)
    {
        var refused = await RefusalAsync(source);
        Assert.Contains(message, refused);
        Assert.DoesNotContain("yet.", refused.Replace("not in the profile yet", "", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ARestCopyAfterADynamicKeyIsRefusedAtLevelFour() =>
        Assert.Contains("Copying properties missing from the declared type is not in Caldril at level 4.",
            await RefusalAsync("const f = (o: { x: number; y: number }, k: \"x\" | \"y\") => { const { [k]: v, ...rest } = o; return rest; }; f({ x: 1, y: 2 }, \"x\");"));

    // A shorthand property reads the variable it names (`{ x }`), and a closure that reads one
    // that way shares the binding, as any other read does.
    [Fact]
    public async Task AShorthandPropertyReadsItsVariable()
    {
        var output = await RunAsync("""
            const x = 3;
            const o = { x };
            console.log(o.x);
            let n = 0;
            function f(): number { const read = () => ({ n }); n = 5; return read().n; }
            console.log(f());
            function g(): number { let m = 1; const read = () => ({ m }); m = 7; return read().m; }
            console.log(g());
            """);
        Assert.Equal("3\n5\n7\n", output);
    }
}
