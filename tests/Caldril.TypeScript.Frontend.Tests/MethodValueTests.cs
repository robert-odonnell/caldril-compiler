namespace Caldril.TypeScript.Frontend.Tests;

// A detached method loses its receiver. An arrow can retain it explicitly.
public sealed class MethodValueTests
{
    private static async Task RunsAsync(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        Assert.Equal(expected, run.StandardOutput.Replace("\r\n", "\n"));
    }

    private static async Task<Caldril.Diagnostics.Diagnostic> RefusedAsync(string source)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        return Assert.Single(result.Diagnostics.Items, static d => d.IsError);
    }

    [Theory]
    [InlineData("const add = new Set<string>().add; add('x');")]
    [InlineData("const map = [1, 2].map; map(x => x + 1);")]
    [InlineData("const { has } = new Set([1]); has(1);")]
    [InlineData("const get = new Map<string, number>().get; get('x');")]
    [InlineData("const trim = ' x '.trim; trim();")]
    [InlineData("const resolve: (x: number) => Promise<number> = Promise.resolve; await resolve(3);")]
    [InlineData("class C { k = 1; pad(x = 0) { return this.k + x; } } const f = new C().pad; f();")]
    [InlineData("class C { k = 1; pick<T>(x: T) { this.k++; return x; } } const f: (x: string) => string = new C().pick; f('s');")]
    [InlineData("class C { k = 1; m?(): number { return this.k; } } const f = new C().m; f?.();")]
    [InlineData("class C { k = 1; m() { return this.k; } } class D { m() { return 0; } } function call(x: C | D) { const f = x.m; f(); } call(new C());")]
    [InlineData("class C { k = 1; tag(s: TemplateStringsArray) { return this.k; } } const tag = new C().tag; tag`x`;")]
    [InlineData("class B { static make() { return new this(); } } class D extends B {} const { make } = D; make();")]
    [InlineData("class Cell<T> { constructor(readonly value: T) {} get(): T { return this.value; } } const { get } = new Cell(1); get();")]
    [InlineData("const { toString } = new RangeError('y'); toString();")]
    public async Task ADetachedMethodThatNeedsItsReceiverThrows(string source)
    {
        await RunsAsync("try { " + source + " console.log('returned'); } catch (error) { console.log(error instanceof TypeError); }", "true\n");
    }

    // The library's methods, with their own signature: optional parameters stay optional, and a rest
    // parameter takes any number of arguments.
    [Fact]
    public async Task ACallbackCanKeepALibraryReceiver() => await RunsAsync("""
        const set = new Set<string>();
        const add = (x: string) => set.add(x);
        add("x");
        add("y");
        console.log(set.size, ["x", "y", "z"].map(x => set.has(x)).join());
        const xs: number[] = [];
        const push = (...items: number[]) => xs.push(...items);
        console.log(push(1, 2), push(3), xs.join());
        const map = new Map([["a", 1], ["b", 2]]);
        console.log(["a", "b", "c"].map(x => map.get(x)).map(x => x ?? -1).join());
        const trim = () => " hi ".trim();
        const slice = (from?: number, to?: number) => "hello".slice(from, to);
        console.log(trim() + "|", slice(1), slice(1, 3), slice());
        const date = new Date(0), time = () => date.toISOString();
        const re = /a+/, test = (s: string) => re.test(s);
        const fixed = (n?: number) => 12.5.toFixed(n);
        const utc = Date.UTC;
        console.log(time(), test("baa"), fixed(2), fixed(), utc(1970, 0));
        const bytes = new Uint8Array(3);
        const fill = (n: number) => bytes.fill(n);
        fill(7);
        console.log(bytes.join(), xs.push === xs.push, typeof xs.push);
        """, "2 true,true,false\n2 3 1,2,3\n1,2,-1\nhi| ello el hello\n1970-01-01T00:00:00.000Z true 12.50 13 0\n7,7,7 true function\n");

    // An overloaded or generic method, one with optional parameters and console.log take the parameters
    // of the function expected where they are read, as many as they have.
    [Fact]
    public async Task ALibraryMethodTakesTheSignatureTheContextAsksFor() => await RunsAsync("""
        const xs = [1, 2, 3];
        const map: (f: (x: number) => string) => string[] = f => xs.map(f);
        const filter: (f: (x: number) => boolean) => number[] = f => xs.filter(f);
        console.log(map(x => "n" + x).join(), filter(x => x > 1).join());
        console.log([3, 9].map((x, i) => xs.indexOf(x, i)).join(), ["he", "lo", "lo"].map((x, i) => "hello".indexOf(x, i)).join());
        const replace: (from: string, to: string) => string = (a, b) => "a-b".replace(a, b);
        const of: (a: number, b: number) => number[] = Array.of;
        console.log(replace("-", "+"), of(4, 5).join());
        const values: (d: Record<string, number>) => number[] = Object.values;
        const same: (a: number, b: number) => boolean = Object.is;
        console.log(values({ a: 1, b: 2 }).join(), same(0, -0));
        function each(f: (text: string, index: number) => void): void { ["a", "b"].forEach((text, index) => f(text, index)); }
        each(console.log);
        const holder: { log: (text: string) => void } = { log: console.log };
        holder.log("held");
        const then: (f: (x: number) => void) => Promise<void> = f => Promise.resolve(3).then(f);
        await then(x => console.log(x));
        """, "n1,n2,n3 2,3\n2,-1 0,3,3\na+b 4,5\n1,2 false\na 0\nb 1\nheld\n3\n");

    // The object is evaluated once, at the read, also through a pattern and an optional chain, and in
    // generic, async and generator code.
    [Fact]
    public async Task ALibraryMethodsObjectIsEvaluatedAtTheRead() => await RunsAsync("""
        let made = 0;
        function make(): Set<number> { made++; return new Set([1, 2]); }
        function reader(s: Set<number>) { return (x: number) => s.has(x); }
        const has = reader(make());
        console.log(has(1), has(3), made, [1, 2, 3].filter(reader(make())).join(), made);
        const table = new Map<string, number>();
        const { get, set } = { get: (k: string) => table.get(k), set: (k: string, v: number) => table.set(k, v) };
        set("k", 4);
        let push = (x: number): number => x;
        const xs = [1];
        ({ push } = { push: (x: number) => xs.push(x) });
        console.log(get("k") ?? 0, push(5), xs.join());
        function trimmer(text: string | undefined): (() => string) | undefined { return text === undefined ? undefined : () => text.trim(); }
        const trim = trimmer(" a ");
        console.log(trim !== undefined ? trim() : "none", trimmer(undefined) === undefined);
        class Bag<T> { items: T[] = []; adder(): (x: T) => number { return x => this.items.push(x); } }
        const bag = new Bag<string>();
        bag.adder()("q");
        function swap<K, V>(m: Map<K, V>, key: K, value: V): V | undefined { m.set(key, value); return m.get(key); }
        console.log(bag.items.join(), swap(new Map([[1, "a"]]), 1, "b") ?? "");
        async function later(ys: number[]): Promise<number> { const p = (x: number) => ys.push(x); await Promise.resolve(0); return p(3); }
        console.log(await later([1]));
        """, "true false 1 1,2 2\n4 2 1,5\na true\nq b\n2\n");

    [Theory]
    [InlineData("const f = [1].map;", "[1].map", "Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.")]
    [InlineData("const { filter } = [1];", "filter", "Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.")]
    [InlineData("const f = Number.parseInt;", "Number.parseInt", "Caldril cannot yet compile `Number.parseInt`.")]
    [InlineData("const f = \"a\".localeCompare;", "\"a\".localeCompare", "Taking a method that uses `this` off its receiver is not in Caldril at level 4.")]
    public async Task ALibraryMethodWhoseCallIsNotSettledIsRefused(string source, string at, string message)
    {
        var error = await RefusedAsync(source);
        Assert.Equal(source.IndexOf(at, StringComparison.Ordinal), error.Span.Start);
        Assert.StartsWith(message, error.Message);
    }

    [Fact]
    public async Task AConsoleCallbackReceivesElementIndexAndArray() => await RunsAsync("""
        class A { private toString(): string { return "a"; } }
        const items = [new A()];
        items.map(console.log);
        """, "a 0 [a]\n");

    // The overload is chosen with its type arguments inferred, not taken for `any`.
    [Fact]
    public async Task AnOverloadedGenericMethodIsAValueOfOneSignature() => await RunsAsync("""
        const text: (x: string) => Promise<string> = x => Promise.resolve(x);
        const number: (x: number | Promise<number>) => Promise<number> = x => Promise.resolve(x);
        await text("a").then(v => console.log(v));
        await number(3).then(v => console.log(v));
        """, "a\n3\n");

    // A default is the method's own, evaluated at each call, and an argument the place passes reaches its parameter.
    [Fact]
    public async Task AMethodWithOptionalParametersUsesItsReceiver() => await RunsAsync("""
        class C {
          k = 10;
          pad(n: number, by: number = 1): number { return n + by + this.k; }
          opt(n: number, s?: string): string { return n + (s ?? "-"); }
          #own(n: number, by: number = 2): number { return n * by; }
          own(): (n: number) => number { return this.#own; }
        }
        class D extends C { override pad(n: number, by: number = 5): number { return n + by; } }
        const c = new C();
        const pad = (n: number, by?: number) => c.pad(n, by);
        console.log(pad(1), pad(1, 2), [1, 2].map(pad).join(), c.own()(4));
        const d: C = new D();
        const { pad: over, opt } = d;
        let late = (n: number): number => 0;
        ({ pad: late } = d);
        console.log(over(1), over(1, 2), late(1), opt(1), opt(1, "z"));
        interface I { m(x: number, y?: number): number }
        const view: I = { m(x: number, y: number = 3): number { return x + y; } };
        function first<T extends I>(t: T): number { const m = t.m; return m(1); }
        console.log([1, 2].map(view.m).join(), first(view));
        class Box<T> { constructor(readonly value: T) {} or(x?: T): T { return x ?? this.value; } }
        function open<U>(u: U): U { const box = new Box(u); return box.or(); }
        const box = new Box("s"), or = (x?: string) => box.or(x);
        console.log(or(), or("t"), open(4));
        """, "12 13 11,13 8\n6 3 6 1- 1z\n1,3 4\ns t 4\n");

    // An overloaded method, and a generic one where a function type without type parameters is expected.
    [Fact]
    public async Task AMethodWithSeveralCallsTakesTheSignatureTheContextAsksFor() => await RunsAsync("""
        class C {
          calls = 0;
          over(a: number): number;
          over(a: string): string;
          over(a: number | string): number | string { return a; }
          pick<T>(xs: T[], n: number = 0): T { this.calls++; return xs[n]; }
        }
        const c = new C();
        const text: (a: string) => string = c.over;
        const count: (a: number) => number = c.over;
        const pick: (xs: string[]) => string = xs => c.pick(xs);
        console.log(text("x"), count(2), pick(["s"]), [[1], [2, 3]].map((xs, i) => c.pick(xs, i)).join(), c.calls);
        """, "x 2 s 1,3 3\n");

    // Test the optional method before calling it on its receiver.
    [Fact]
    public async Task AnOptionalMethodWithOptionalParametersIsCalledWherePresent() => await RunsAsync("""
        class C { v = 2; m?(x: number, y?: number): number; }
        class E extends C { override m(x: number, y: number = 1): number { return x + y + this.v; } }
        const c: C = new E();
        const m = c.m;
        const { m: none } = new C();
        console.log(m !== undefined ? c.m!(1) : -1, none === undefined, c.m?.(4) ?? 0, new C().m?.(4) ?? -1);
        if (c.m) { const sure = (x: number, y: number) => c.m!(x, y); console.log(sure(1, 1)); }
        interface I { m?(x: number, y?: number): number }
        const i: I = { m(x: number, y?: number): number { return x + (y ?? 7); } };
        const empty: I = {};
        const im = i.m;
        console.log(im?.(1) ?? 0, empty.m === undefined);
        """, "4 true 7 -1\n4\n8 true\n");

    [Fact]
    public async Task AnOverloadedMethodCanBeTakenWithoutAContextualSignature() => await RunsAsync("""
        class C { m(a: number): void; m(a: string): string; m(a: number | string): string | undefined { return typeof a === "string" ? a : undefined; } }
        const f = new C().m;
        console.log(f(1), f("s"));
        """, "undefined s\n");

    [Fact]
    public async Task AMethodOfAnUnnarrowedUnionUsesTheActualReceiver() => await RunsAsync("""
        class C { m(x: number): number { return x; } only?(): number; }
        class D { k = 5; m(x: number): number { return x * this.k; } only(): number { return this.k; } }
        let made = 0;
        function make(): C | D { made++; return made === 1 ? new C() : new D(); }
        function use(u: C | D): string {
          const m = (x: number) => u.m(x);
          const { m: n } = { m };
          const o = u.only;
          return `${m(2)} ${n(3)} ${[1, 2].map(m).join()} ${o !== undefined ? u.only!() : -1}`;
        }
        console.log(use(make()), use(make()));
        const obj = make(), once = (x: number) => obj.m(x);
        console.log(once(1), once(1), made);
        interface A { kind: "a"; go(n: number): string }
        interface B { kind: "b"; go(): number }
        function go(u: A | B): string { const g: (n: number) => string | number = u.go; return `${g(1)}`; }
        const a: A = { kind: "a", go(n: number): string { return "a" + n; } };
        const b: B = { kind: "b", go(): number { return 7; } };
        console.log(go(a), go(b));
        function tail(xs: number[] | string): string { const s: (from: number) => number[] | string = from => xs.slice(from); const r = s(1); return typeof r === "string" ? r : r.join("+"); }
        console.log(tail([1, 2, 3]), tail("abc"));
        """, "2 3 1,2 -1 10 15 5,10 5\n5 5 3\na1 7\n2+3 bc\n");

    // A union can contain a library method that needs its receiver.
    [Fact]
    public async Task AUnionCannotDetachALibraryMethodAtLevelFour()
    {
        var error = await RefusedAsync("class C { map(n: number): number { return n; } } function f(u: C | number[]): void { const g = u.map; }");
        Assert.StartsWith("Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.", error.Message);
    }

    private static Task<TypeScriptLibrary> ShapesAsync() => TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("lib.ts", """
        export class Plain {
          constructor(readonly n: number) {}
          get(): number { return this.n; }
          add(a: number, b: number = 10): number { return this.n + a + b; }
          static make(): Plain { return new Plain(1); }
        }
        export class Sub extends Plain { override get(): number { return this.n * 100; } }
        export class Many {
          over(a: number): number;
          over(a: string): string;
          over(a: number | string): number | string { return a; }
          first<T>(xs: T[]): T { return xs[0]; }
        }
        export class Cell<T> { constructor(readonly value: T) {} get(): T { return this.value; } or(x?: T): T { return x ?? this.value; } }
        export class Base { constructor(readonly n: number) {} get(): number { return this.n; } }
        export interface Sized { size(scale: number): number; name?(): string }
        export function sized(k: number): Sized { return { size(scale: number): number { return k * scale; } }; }
        """));

    [Fact]
    public async Task DetachingAnImportedMethodLosesItsReceiver()
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [await ShapesAsync()], [("app.ts", """
            import { Sub } from "Lib/lib.ts";
            const p = new Sub(3);
            const get = p.get;
            const { add } = p;
            try { console.log(get()); } catch (e) { console.log(e instanceof TypeError); }
            try { console.log(add(1)); } catch (e) { console.log(e instanceof TypeError); }
            """)]);
        Assert.Equal((0, "true\ntrue\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task ArrowsRetainImportedReceiversAndDispatchToOverrides()
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [await ShapesAsync()], [("app.ts", """
            import { Sub, Many, Cell, Base, sized } from "Lib/lib.ts";
            import type { Plain, Sized } from "Lib/lib.ts";
            const p: Plain = new Sub(3);
            const get = () => p.get();
            const add = (a: number, b?: number) => p.add(a, b);
            let late = (): number => 0;
            late = get;
            console.log(get(), add(1), add(1, 1), late(), [1, 2].map(add).join());
            const word = new Cell("a"), count = new Cell(5);
            const text = (x?: string) => word.or(x);
            const held = () => count.get();
            console.log(text(), text("z"), held());
            const over: (a: string) => string = new Many().over;
            const first: (xs: number[]) => number = new Many().first;
            console.log(over("k"), first([8]));
            const s: Sized = sized(3);
            const name = s.name;
            console.log([1, 2].map(s.size).join(), name === undefined);
            class Mine extends Base { override get(): number { return this.n + 70; } both(): number { const g = () => this.get(); return g(); } }
            const mine: Base = new Mine(2);
            const own = () => mine.get();
            const other = new Mine(3);
            const both = () => other.both();
            console.log(own(), both());
            class Other { get(): number { return 6; } }
            function either(u: Plain | Other): number { const g = () => u.get(); return g(); }
            function within<P extends Plain>(x: P): number { const g = () => x.get(); return g() + x.get(); }
            console.log(either(p), either(new Other()), within(p));
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("300 14 5 300 4,6\na z 5\nk 8\n3,6 true\n72 73\n300 6 600\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // A library's class publishes the presence of its optional method: a read, a pattern and `?.()` test it, and
    // an override in another project makes the method present to the library's own code.
    [Fact]
    public async Task AnotherProjectsOptionalMethodIsBoundWhereItIsPresent()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Opt", [], ("lib.ts", """
            export class Plain { opt?(): number; run(): number { return this.opt?.() ?? -1; } }
            export class Full extends Plain { override opt(): number { return 6; } }
            export class Box<T> { constructor(readonly v: T) {} peek?(x: T): T; seen(x: T): T { const p = this.peek; return p !== undefined ? p(x) : this.v; } }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { Plain, Full, Box } from "Opt/lib.ts";
            const full: Plain = new Full();
            const opt = full.opt;
            const { opt: none } = new Plain();
            console.log(opt?.() ?? -1, none === undefined, full.opt?.() ?? -1, new Plain().opt?.() ?? -1);
            class Own extends Plain { override opt(): number { return 8; } }
            console.log(new Own().run(), new Plain().run());
            class Twice extends Box<number> { override peek(x: number): number { return x * 2; } }
            class Same<T> extends Box<T> { override peek(x: T): T { return x; } }
            const box: Box<number> = new Twice(1);
            const peek = box.peek;
            console.log(peek?.(4) ?? -1, box.seen(3), new Same("a").seen("b"), new Box("s").seen("t"), new Box("s").peek === undefined);
            """)]);
        Assert.Equal("6 true 6 -1\n8 -1\n8 6 b s true\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // A generic class's optional method, at each instantiation: present in the class that implements it, generic
    // or closed, and in those below it; seen through an interface; and in generic code.
    [Fact]
    public async Task AGenericClassesOptionalMethodIsPresentWhereAClassImplementsIt() => await RunsAsync("""
        class B<T> { constructor(readonly v: T) {} m?(x: T): T; n?(): T { return this.v; } }
        class D<T> extends B<T> { override m(x: T): T { return x; } }
        class E extends B<string> { override m(x: string): string { return x + "!"; } }
        class F extends B<number> {}
        class G extends D<number> { override m(x: number): number { return x * 3; } }
        function use<T>(b: B<T>, x: T): T {
          const m = b.m;
          const { m: taken } = b;
          return m !== undefined && taken !== undefined ? taken(m(x)) : b.v;
        }
        console.log(use(new B(1), 2), use(new D(1), 2), use(new E("q"), "z"), use(new F(3), 4), use(new G(1), 2));
        const b: B<string> = new E("a");
        console.log(b.m?.("w") ?? "no", new B("a").m?.("w") ?? "no", b.n?.() ?? "x", new F(9).n?.() ?? 0);
        if (b.m) { const sure = b.m; console.log(sure("in"), b.m("out")); }
        class A { m?(): number; }
        class Over<T> extends A { constructor(readonly t: T) { super(); } override m(): number { return 5; } }
        const a: A = new Over("s");
        const am = a.m;
        console.log(am?.() ?? -1, new A().m === undefined);
        """, "1 2 z!! 3 18\nw! no a 9\nin! out!\n5 true\n");

    [Fact]
    public async Task AGenericClassesOptionalMethodIsTestedThroughAnInterface() => await RunsAsync("""
        class B<T> { m?(x: T): T; }
        class D<T> extends B<T> { override m(x: T): T { return x; } }
        class E extends B<string> { override m(x: string): string { return x + "!"; } }
        interface V { m?(x: string): string }
        const views: V[] = [new B<string>(), new D<string>(), new E()];
        console.log(views.map(v => v.m?.("v") ?? "-").join());
        """, "-,v,v!\n");

    // A tag and its substitutions can both invoke methods.
    [Fact]
    public async Task AMethodIsATagOrATagsArgument() => await RunsAsync("""
        class C { k = 10; tag(s: TemplateStringsArray, n: number = 1): string { return s.join("|") + (n + this.k); } static mark(s: TemplateStringsArray, n = 2): string { return s[0] + n; } add(n: number, by: number = 2): number { return n + by + this.k; } }
        const c = new C();
        function apply(s: TemplateStringsArray, f: (n: number) => number): number { return f(s.length); }
        const seen = new Set<string>();
        function put(s: TemplateStringsArray, f: (x: string) => void): void { f(s[0]); }
        console.log(c.tag`a${5}b`, c.tag`x`, apply`p${(n: number) => c.add(n)}q`);
        put`word${(x: string) => seen.add(x)}`;
        const tag: (s: TemplateStringsArray, n: number) => string = (s, n) => c.tag(s, n);
        console.log(seen.has("word"), tag`y${1}`, C.mark`z`);
        """, "a|b15 x11 14\ntrue y|11 z2\n");

    // A static method with optional or default parameters keeps its own signature, or takes the one
    // expected; an overloaded or generic one takes the one expected.
    [Fact]
    public async Task AStaticMethodWithSeveralCallsIsAValue() => await RunsAsync("""
        class C {
          static show(a: number, b?: number): string { return a + ":" + (b ?? "-"); }
          static add(a: number, b = 5): number { return a + b; }
          static #twice(a: number, by = 2): number { return a * by; }
          static both(a: number): number;
          static both(a: string): string;
          static both(a: number | string): number | string { return typeof a === "number" ? a + 1 : a + "!"; }
          static same<T>(x: T, n?: number): T { return x; }
          static all(xs: number[]): string { const own = this.#twice; return xs.map(this.show).join() + " " + own(4) + own(4, 3); }
          static held = C.add;
        }
        const show = C.show;
        const add = C.add;
        console.log(show(1), show(1, 2), add(1), add(1, 1), add(1, undefined), C.held(2));
        const one: (a: number) => number = C.add;
        const number: (a: number) => number = C.both;
        console.log(one(1), [7, 8].map(C.add).join(), number(1), ["x", "y"].map<string>(C.both).join());
        function each<T>(xs: T[]): T[] { const f = C.add; f(1); return xs.map(C.same); }
        console.log(C.all([1, 2]), each(["a", "b"]).join());
        """, "1:- 1:2 6 2 6 7\n6 7,9 2 x!,y!\n1:0,2:1 812 a,b\n");

    // Every read of a static method with the same function type is one value, through a derived class too.
    [Fact]
    public async Task AStaticMethodsValueKeepsItsIdentity() => await RunsAsync("""
        class B { static m(a: number, b = 2): number { return a + b; } static o(a: number): number; static o(a: string): string; static o(a: number | string): number | string { return a; } }
        class D extends B {}
        const f = B.m;
        const o: (a: number) => number = B.o;
        const again: (a: number) => number = D.o;
        console.log(f === B.m, f === D.m, new Set([B.m, D.m]).size, o === again);
        """, "true true 1 true\n");

    // `this` in a static method that is read through a derived class is that class, by a name or in a pattern.
    [Fact]
    public async Task AStaticMethodCalledThroughADerivedClassHasThatClassAsThis() => await RunsAsync("""
        class B { constructor(readonly n: number) {} static make(n = 3): B { return new this(n); } static one(n: number): B { return new this(n); } }
        class D extends B {}
        const f = (n?: number) => B.make(n);
        const g = (n?: number) => D.make(n);
        const { make, one } = { make: g, one: (n: number) => D.one(n) };
        console.log(f() instanceof D, g() instanceof D, make(4) instanceof D, one(5) instanceof D, f(1).n, g().n, make(4).n, one(5).n);
        """, "false true true true 1 3 4 5\n");

    // A pattern takes from a class what a read of the member by name gives, in the pattern's order, and
    // does not need the class to be a value.
    [Fact]
    public async Task APatternTakesStaticMembersOfAClass() => await RunsAsync("""
        abstract class C {
          static fixed(a: number): number { return a; }
          static add(a: number, b = 5): number { return a + b; }
          static both(a: number): number;
          static both(a: string): string;
          static both(a: number | string): number | string { return typeof a === "number" ? a + 1 : a + "!"; }
          static same<T>(x: T): T { return x; }
          static count = 1;
          static readonly at = { x: 3 };
          static limit?: number;
          static get first(): string { console.log("first"); return "f"; }
          static get second(): string { console.log("second"); return "s"; }
          static own(): number { const { add } = this; return add(1, 1); }
        }
        class D extends C {}
        const { fixed, add: plus, same, count, at: { x }, limit = 9 } = C;
        C.count = 2;
        console.log(fixed(1), plus(1), plus(1, 1), same("t"), count, x, limit, C.own());
        const { second, first } = C;
        const { add } = D;
        console.log(second, first, fixed === C.fixed, plus === C.add, add === plus);
        let both: (a: string) => string = a => a;
        let now = 0;
        ({ both, count: now } = C);
        console.log(both("q"), now);
        const K = C;
        const { fixed: held } = K;
        console.log(held === fixed);
        """, "1 6 2 t 1 3 9 2\nsecond\nfirst\ns f true true true\nq! 2\ntrue\n");

    [Fact]
    public async Task APatternTakesTheOverloadedStaticMethod() => await RunsAsync("""
        class C {
          static o(a: number): void;
          static o(a: string): string;
          static o(a: number | string): string | undefined { return typeof a === "string" ? a : undefined; }
        }
        const { o } = C;
        console.log(o(1), o("s"));
        """, "undefined s\n");

    // `(C.m)(1)` is the call `C.m(1)`, and keeps its receiver.
    [Fact]
    public async Task AParenthesisedCalleeIsTheCallWithoutParentheses() => await RunsAsync("""
        class C {
          constructor(readonly n: number) {}
          static add(a: number, b = 5): number { return a + b; }
          static both(a: number): number;
          static both(a: string): string;
          static both(a: number | string): number | string { return typeof a === "number" ? a + 1 : a + "!"; }
          static #twice(a: number, by = 2): number { return a * by; }
          static twice(a: number): number { return (this.#twice)(a); }
          plus(a = 1): number { return this.n + a; }
        }
        class D extends C { override plus(a = 5): number { return (super.plus)() + a; } }
        class E { plus(a = 2): number { return a; } }
        function add(a: number, b = 3): number { return a + b; }
        const of = (o: C | E): number => (o.plus)();
        console.log((C.add)(1), ((C.add))(1, 1), (C["add"])(2), (C.both)(1), (C.both)("s"), C.twice(4));
        console.log((new C(1).plus)(), (new D(1).plus)(), of(new C(4)), of(new E()), (add)(1), (C.add)?.(1));
        """, "6 2 7 2 s! 8\n2 7 5 2 4 6\n");
}
