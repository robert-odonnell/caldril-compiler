namespace Caldril.TypeScript.Frontend.Tests;

// The library's declarations have TypeScript's own types, and no rule of the profile
// changes what the checker infers from them. Where Caldril differs, the program is refused.
public sealed class LibraryDeclarationTests
{
    private static async Task Prints(string source, params string[] lines)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal("", run.StandardError);
        Assert.Equal(string.Join("\n", lines) + "\n", run.StandardOutput);
    }

    private static async Task Refused(string source, string expected)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.IsError && d.Message.Contains(expected));
        Assert.DoesNotContain(result.Diagnostics.Items, static d => d.Message.Contains("Internal error"));
    }

    private const string Classes = """
        interface S { area(): number }
        class C implements S { area() { return 1; } }
        class D implements S { area() { return 2; } }
        const task = async <T>(value: T): Promise<T> => value;

        """;

    // The call's type is the tuple of the tasks' values; the array it makes is stored at the type of the array it goes to.
    [Fact]
    public Task PromiseAllBuildsTheArrayItsResultGoesTo() => Prints(Classes + """
        async function returned(): Promise<(number | string)[]> { return Promise.all([task(1), task("x")]); }
        const count = (xs: (number | null)[]) => { xs.push(null); return xs.length; };
        async function main() {
            const [a, b] = await Promise.all([task(1), task("x")]);
            console.log(a + 1, b.length);
            const numbers: number[] = await Promise.all([task(1), task(2)]);
            numbers.push(3); console.log(numbers.join());
            const shapes: S[] = await Promise.all([task<S>(new C()), task<S>(new D())]);
            shapes.push(new C()); console.log(shapes.map(s => s.area()).join());
            const wide: (number | string)[] = await Promise.all([task<number | string>(1), task<number | string>(2)]);
            wide[0] = "y"; console.log(wide.join());
            const mixed = await returned(); mixed.push("z"); console.log(mixed.join());
            interface Row { a: number }
            const records: Row[] = await Promise.all([task<Row>({ a: 1 }), task<Row>({ a: 2 })]);
            records.push({ a: 3 }); console.log(records.map(r => r.a).join());
            console.log(count(await Promise.all([task<number | null>(1), task<number | null>(2)])));
        }
        await main();
        """, "2 1", "1,2,3", "1,2,1", "y,2", "1,x,z", "1,2,3", "3");

    [Theory]
    [InlineData("const t = await Promise.all([Promise.resolve(1), Promise.resolve(2)]); const xs: (number | string)[] = t; xs.push('x');", "Writing or deleting a field through an incompatible type is not in Caldril at level 4.")]
    [InlineData("const xs: string[] = await Promise.all([Promise.resolve(1), Promise.resolve(2)]);", "is not assignable to type 'string[]'")]
    [InlineData("interface P { a: number; b?: string } const xs: P[] = await Promise.all([Promise.resolve({ a: 1 }), Promise.resolve({ a: 2, b: 'x' })]);", "The source type is '{ a: number; }[]' and the destination is 'P[]' at '[].b'.")]
    public Task AJoinedArrayIsNotViewedAtAnotherElementType(string body, string expected) =>
        Refused("async function main() { " + body + " } await main();", expected);

    // `Symbol` in parentheses is TypeScript's `symbol`, which names no member; a declaration `const key = Symbol()` is unique.
    [Fact]
    public async Task SymbolCallsHaveTypeScriptsTypes()
    {
        await Prints("""
            const key = Symbol(); const other = (Symbol)("x");
            class K { [key]: number = 1 }
            console.log(new K()[key], typeof other);
            """, "1 symbol");
        await Refused("const key: unique symbol = (Symbol)();", "Type 'symbol' is not assignable to type 'unique symbol'");
        await Prints("const key = Symbol.for('x'); console.log(key === Symbol.for('x'), Symbol.keyFor(key));", "true x");
    }

    // A method that TypeScript declares to return `this` keeps the receiver's own type: a tuple, a parameter's type.
    [Fact]
    public Task MethodsReturnTheirReceiversType() => Prints("""
        const pair: [number, number] = [2, 1];
        const sorted: [number, number] = pair.sort((a, b) => a - b);
        console.log(sorted[0], sorted === pair, pair.reverse()[0], pair.fill(4)[1]);
        function put<M extends Map<string, number>>(m: M): M { return m.set("a", 1); }
        const m = new Map<string, number>();
        console.log(put(m) === m, m.set("b", 2).set("c", 3).size);
        function add<A extends Set<number>>(s: A): A { return s.add(4).add(6); }
        console.log(add(new Set<number>()).size);
        const flip = <A extends number[]>(xs: A): number[] => xs.reverse();
        console.log(flip([1, 2]).join());
        const wide: (number | string)[] = [...[2, 1].sort((a, b) => a - b)];
        wide.push("x"); console.log(wide.join());
        """, "1 true 2 4", "true 3", "2", "2,1", "1,2,x");

    [Fact]
    public Task BooleanIsAValue() => Prints("""
        const test: (value: unknown) => boolean = Boolean;
        console.log(test(0), Boolean("a"), globalThis.Boolean(""), typeof Boolean, Boolean === Boolean);
        console.log([0, 1, 2].filter(Boolean).length, ["", "a"].map(Boolean).join());
        """, "false true false function true", "2 false,true");

    // spec: CMP-HIL-006(12)
    [Theory]
    [InlineData("const q: Record<string, number | string> = r; console.log(q === r);")]
    [InlineData("const q: Readonly<Record<string, number | string>> = r; console.log(q === r);")]
    [InlineData("const f = (q: Record<string, number | string>) => console.log(q === r); f(r);")]
    [InlineData("const q = r as Record<string, number | string>; console.log(q === r);")]
    [InlineData("const q: Record<string, number | null> = Math.random() > 0.5 ? r : r; console.log(q === r);")]
    [InlineData("const q: Record<string, number | null> | undefined = r; console.log(q === r);")]
    public async Task AReadOnlyUseKeepsTheDictionary(string body)
    {
        var run = await Toolchain.RunLevel4Async("const r: Record<string, number> = { a: 1 };\n" + body);
        Assert.Equal((0, "true\n"), (run.ExitCode, run.StandardOutput));
    }

    private const string WritableView = "Giving one object two incompatible writable types is not in Caldril at level 4.";

    [Theory]
    [InlineData("const h: { q: Record<string, number | null> } = { q: r };")]
    [InlineData("const h: Record<string, number | null>[] = []; h.push(r);")]
    [InlineData("const h: { q: Record<string, number | null> }[] = [{ q: r }];")]
    [InlineData("const h = new Map<string, Record<string, number | null>>(); h.set('a', r);")]
    [InlineData("const f = (): Record<string, number | null> => r;")]
    [InlineData("const q: Record<string, number | null> = Math.random() > 0.5 ? r : r; q['b'] = null;", "Writing or deleting a field through an incompatible type is not in Caldril at level 4.")]
    public Task ADictionaryKeepsItsValueType(string body, string expected = WritableView) =>
        Refused("const r: Record<string, number> = { a: 1 };\n" + body, expected);

    [Theory]
    [InlineData("const xs: Record<string, number>[] = []; const q: Record<string, number | null>[] = xs;", WritableView)]
    [InlineData("const r: Record<string, number> = {}; const q: Record<string, number | null>[] = [r];", WritableView)]
    [InlineData("const m = new Map<string, Record<string, number>>(); const q: Map<string, Record<string, number | null>> = m;", "Assigning a method that accepts fewer values than callers may pass is not in Caldril at level 4.")]
    [InlineData("const f = (): Record<string, number> => ({}); const q: () => Record<string, number | null> = f;", WritableView)]
    [InlineData("class A { r: Record<string, number> = {}; } const q: { r: Record<string, number | null> } = new A();", "'r'")]
    [InlineData("class B<T> { r: Record<string, T> = {}; } const q: B<number | null> = new B<number>();", "B<number>")]
    [InlineData("const p = Promise.resolve<Record<string, number>>({}); const q: Promise<Record<string, number | null>> = p; (await q)['a'] = null;", "Writing or deleting a field through an incompatible type is not in Caldril at level 4.")]
    [InlineData("const t: [Record<string, number>] = [{}]; const q: [Record<string, number | null>] = t;", WritableView)]
    [InlineData("const f = (r: Record<string, number>) => {}; const q: (r: Record<string, number | null>) => void = f;", "Record<string, number")]
    public Task ADictionaryInsideAnotherTypeKeepsItsValueType(string source, string expected) => Refused(source, expected);

    // A cursor reads its collection at each step: what is added while it is suspended is visited, what is deleted is not.
    [Theory]
    [InlineData("m", "k", "a c")]
    [InlineData("m.entries()", "k", "a c")]
    [InlineData("m.keys()", "", "a c")]
    [InlineData("m.values()", "", "1 3")]
    [InlineData("s", "", "a c")]
    [InlineData("s.entries()", "k", "a c")]
    public Task YieldStarWalksTheLiveCollection(string source, string pair, string expected) => Prints($$"""
        const m = new Map<string, number>([["a", 1], ["b", 2]]);
        const s = new Set<string>(["a", "b"]);
        function* all() { yield* {{source}}; }
        const seen: (string | number)[] = [];
        for (const {{(pair == "" ? "k" : "[k]")}} of all()) {
            if (seen.length === 0) { m.delete("b"); m.set("c", 3); s.delete("b"); s.add("c"); }
            seen.push(k);
        }
        console.log(seen.join(" "));
        """, expected);

    [Fact]
    public Task YieldStarOverBuiltInIteratorsFollowsTheIteratorProtocol() => Prints("""
        function* twice(s: Set<number>): Generator<number, string> { for (let i = 0; i < 2; i++) yield* s.values(); return "end"; }
        console.log([...twice(new Set([1, 2]))].join());
        const it = twice(new Set([1]));
        console.log(it.next().value, it.return("stop").value, it.next().done);
        function* indexes(xs: string[]) { yield* xs.keys(); for (const [i, x] of xs.entries()) yield* [i, x]; }
        console.log([...indexes(["p", "q"])].join());
        async function* later(m: Map<string, number>) { yield* m.keys(); yield* m.values(); }
        async function main() { for await (const x of later(new Map([["a", 1]]))) console.log(x); }
        await main();
        """, "1,2,1,2", "1 stop true", "0,1,0,p,1,q", "a", "1");

    [Fact]
    public Task IteratorsAreConsumedWhereTheyAreMade() => Prints("""
        const m = new Map<string, number>([["a", 1], ["b", 2]]);
        const [[k, v], ...others] = m.entries();
        const [first] = m.keys(); let last = ""; [, last] = m.keys();
        const [[i, x]] = ["q"].entries();
        const [none = ["z", 0]] = new Map<string, number>().entries();
        console.log(k, v, others.length, first, last, i, x, none[0]);
        function* pairs(): Generator<[string, number]> { yield ["g", 5]; }
        console.log(Object.fromEntries(m)["b"], Object.fromEntries(m.entries())["a"], Object.fromEntries(pairs())["g"]);
        const wide: Record<string, number | null> = Object.fromEntries(m);
        wide["c"] = null; console.log(Object.keys(wide).join());
        """, "a 1 1 a b 0 q z", "2 1 5", "a,b,c");

    [Theory]
    [InlineData("const it = m[Symbol.iterator];", "Caldril cannot yet compile a computed property of a collection.")]
    [InlineData("console.log(m.entries().length);", "Property 'length' does not exist")]
    [InlineData("const xs: [string, number][] = m.entries();", "is missing the following properties from type '[string, number][]'")]
    public Task AnIteratorIsNoArrayAndItsMethodIsNoValue(string source, string expected) =>
        Refused("const m = new Map<string, number>([['a', 1]]);\n" + source, expected);

    [Fact]
    public Task AnIteratorsReturnCanBeCalled() => Prints("""
        const m = new Map<string, number>([["a", 1]]);
        const it = m.entries();
        console.log(it.next().value?.[0], it.return?.(undefined), it.next().done);
        """, "a undefined true");

    [Fact]
    public async Task APromiseOfADictionaryCanBeReadMoreWidely() => await Prints("""
        const p = Promise.resolve<Record<string, number>>({ a: 1 });
        const q: Promise<Record<string, number | null>> = p;
        console.log((await q)["a"]);
        """, "1");

    [Fact]
    public Task AnArrayMadeByLengthIsWrittenBeforeItIsRead() => Prints("""
        class A { x = 1 }
        const make = <T>(n: number, value: T): T[] => new Array<T>(n).fill(value);
        const shared = new Array<A>(2).fill(new A()); shared[0].x = 5;
        const wide: (number | string)[] = new Array<number | string>(2).fill(1); wide.push("x");
        console.log(shared[1].x, wide.join(), make(2, "a").join());
        const n = 4;
        const squares = new Array<number>(n);
        for (let i = 0; i < n; i++) squares[i] = i * i;
        const sums = new Array<number>(n + 1);
        for (let i = 0; i < n + 1; ++i) { sums[i] = i; if (i > 0) sums[i] += 1; }
        const flags = new Array<boolean>(2);
        flags.fill(true);
        console.log(squares.join(), sums.join(), flags.join());
        console.log(new Array<string>(4).join("-"), [...new Array<number>(3).keys()].join(), new Array<number>(3).length);
        const maybe = new Array<number | undefined>(2);
        console.log(maybe[0] === undefined, maybe.length, new Array<number>(0).length);
        """, "5 1,1,x a,a", "0,1,4,9 0,2,3,4,5 true,true", "--- 0,1,2 3", "true 2 0");

    // JavaScript reads undefined from a slot nothing wrote, where the element type has none.
    [Theory]
    [InlineData("const a = new Array<number>(3); console.log(a[0]);")]
    [InlineData("console.log(new Array<number>(3).join());")]
    [InlineData("console.log(new Array<number>(3).fill(7, 1).join());")]
    [InlineData("class C { xs: number[] = new Array<number>(3); }")]
    [InlineData("const f = (): number[] => new Array(3);")]
    [InlineData("class A {} const a = new Array<A>(3); for (let i = 0; i < 3; i++) a[i] = new A();")]
    [InlineData("const a = new Array<number>(4); for (let i = 1; i < 4; i++) a[i] = 1;")]
    [InlineData("const a = new Array<number>(4); for (let i = 0; i < 2; i++) a[i] = 1;")]
    [InlineData("const a = new Array<number>(4); for (let i = 0; i < 4; i++) a[i] = a[3];")]
    [InlineData("const a = new Array<number>(4); for (let i = 0; i < 4; i++) { a[i] = 1; if (i > 1) break; }")]
    [InlineData("const a = new Array<number>(4); for (let i = 0; i < 4; i++) { a[i] = 1; i++; }")]
    [InlineData("const a = new Array<number>(4); function last() { return a[3]; } for (let i = 0; i < 4; i++) a[i] = last();")]
    [InlineData("const f = (n: number) => { const a = new Array<number>(n); for (let i = 0; i < n; i++) { a[i] = 1; n = 2; } return a; };")]
    public Task AnUnwrittenSlotIsNotRead(string source) => Refused(source, "An array operation that can leave a hole is not in Caldril at level 4.");

    [Fact]
    public Task CallbacksOverUnwrittenSlotsAreRefused() =>
        Refused("const a = new Array<number | undefined>(3).map((_, i) => i);", "An array operation that can leave a hole is not in Caldril at level 4.");

    [Fact]
    public Task AThisArgumentMayNameTheObjectOfTheMethod() => Prints("""
        class A { constructor(public k: number) { } m(x: number) { return x * this.k; } go(ys: number[]) { return ys.map(this.m, this); } }
        const a = new A(3);
        console.log([1].map(a.m, a).join(), a.go([2]).join(), ["1"].map(Number, undefined).join());
        """, "3 6 1");

    [Theory]
    [InlineData("console.log(xs.map(x => x, 1).join());", "1,2")]
    [InlineData("console.log(xs.find(function (x) { return x > 1; }, 1));", "2")]
    [InlineData("console.log(xs.flatMap(f, 1).join());", "1,2")]
    [InlineData("xs.forEach(x => console.log(f(x)), 1);", "1\n2")]
    [InlineData("console.log(xs.map(Number, 1).join());", "1,2")]
    [InlineData("new Map([[1, 2]]).forEach(v => { console.log(v); }, 1);", "2")]
    [InlineData("new Set([1]).forEach(v => { console.log(v); }, 1);", "1")]
    [InlineData("console.log(Array.from(xs, x => x + 1, 1).join());", "2,3")]
    [InlineData("console.log(new Uint8Array([1]).map(x => x, 1).join());", "1")]
    [InlineData("console.log(Uint8Array.from([1], x => x + 1, 1).join());", "2")]
    public Task AThisArgumentWithoutEffectPreservesTheResult(string use, string expected) =>
        Prints("const f = (x: number): number => x; const xs = [1, 2]; " + use, expected);

    [Fact]
    public Task FromPassesTheReceiverAndIndexToEachMappingCall() => Prints("""
        class Offset {
            constructor(readonly n: number) {}
            add(x: number, i: number): number { return this.n + x + i; }
        }
        const read = new Offset(100).add;
        const context = new Offset(5);
        console.log(Array.from([1, 2], read, context).join());
        console.log(Array.from(new Set([3, 4]), read, context).join());
        console.log(Array.from(new Uint8Array([5, 6]), read, context).join());
        console.log(Uint8Array.from([7, 8], read, context).join());
        """, "6,8\n8,10\n10,12\n12,14");

    [Theory]
    [InlineData("[1].map(a.m, b);")]
    [InlineData("const each = (f: (x: number) => number) => [1].map(f, b); each(a.m);")]
    [InlineData("const pair: [(x: number) => number, A] = [a.m, b]; [1].map(...pair);")]
    public Task AThisArgumentThatMayMatterIsRefused(string use) => Refused(
        "class A { constructor(public k: number) { } m(x: number) { return x * this.k; } } const a = new A(1); const b = new A(2); " + use, "Taking a method that uses `this` off its receiver is not in Caldril at level 4.");

    [Fact]
    public Task APredicateMayReturnWhatAConditionTests() => Prints("""
        interface T { n: string; next?: T }
        const a: T = { n: "a" }, b: T = { n: "b", next: a };
        const xs = [a, b];
        console.log(xs.filter(x => x.next).length, xs.some(x => x.next && x.next.n === "a"), xs.every(x => x.next), xs.findIndex(x => x.next), xs.find(x => x.next)?.n);
        console.log(["a1", "b"].filter(s => s.match(/\d/)).join(), new Uint8Array([1, 2]).filter(x => x > 1 ? xs : undefined).length);
        const pick = (ys: number[], test?: (y: number) => boolean) => ys.filter(test ?? (y => y > 1)).join();
        console.log(pick([1, 2]), pick([1, 2], y => y < 2), [1].filter(() => null).length);
        console.log([""].some(x => x), ["", "a"].some(x => x));
        """, "1 true false 1 b", "a1 1", "2 1 0", "false true");

    [Theory]
    [InlineData("console.log([0, 1].filter(x => x).join());", "1")]
    [InlineData("const xs: (string | undefined)[] = [\"\"]; console.log(xs.some(x => x));", "false")]
    [InlineData("console.log([{ n: 1 }].some(x => x && x.n));", "true")]
    [InlineData("const f = (x: number): unknown => x; console.log([0].every(f));", "false")]
    [InlineData("console.log([1].filter(x => { console.log(x); }).length);", "1\n0")]
    public Task ACallbackResultIsTestedForTruth(string source, string expected) => Prints(source, expected);

    [Fact]
    public Task FindNarrowsByItsGuard() => Prints("""
        class A { a = 1 } class B extends A { b = 2 }
        type S = { k: "c"; r: number } | { k: "s"; w: number };
        const as: A[] = [new A(), new B()]; const shapes: S[] = [{ k: "s", w: 1 }, { k: "c", r: 2 }];
        const mixed: (string | number | undefined)[] = [undefined, 4, "ab"];
        console.log(as.find(x => x instanceof B)?.b, shapes.find(x => x.k === "c")?.r, shapes.findLast(x => x.k === "s")?.w);
        console.log(mixed.find(x => typeof x === "string")?.length, mixed.find(x => typeof x === "number")! + 1);
        const pick = <T, U extends T>(xs: readonly T[], g: (x: T) => x is U): U | undefined => xs.find(g);
        console.log(pick(as, (x): x is B => x.a === 5) === undefined);
        """, "2 2 1", "2 5", "true");

    // The predicate can prove an element null, and the literal of an array one object or nothing.
    [Fact]
    public Task AnElementCanBeProvedNull() => Prints("""
        const xs: (string | null)[] = [null, "a"];
        console.log(xs.find(x => x === null) == null, xs.findLast((x): x is null => x === null) == null, xs.filter(x => x === null).length);
        const rows: ({ a: number } | null)[] = [{ a: 1 }, null];
        console.log(rows.filter(x => x === null).length, rows.find(x => x !== null)?.a);
        const inferred = [null, { a: 2 }];
        for (const row of inferred) console.log(row && row.a);
        console.log(xs.find(x => x === null) === null, xs.find(x => x === "b") === undefined);
        const three: (string | null | undefined)[] = [undefined, null, "a"];
        console.log(three.filter(x => x === null).length, three.filter(x => x !== undefined).length, three.findLast(x => x !== "a"));
        """, "true true 1", "1 1", "null", "2", "true true", "1 2 null");

    [Fact]
    public Task ADictionarysFunctionIsCalledByName() => Prints("""
        const handlers: Record<string, (n: number) => number> = { twice: n => n * 2 };
        console.log(handlers.twice(4), handlers["twice"](5));
        """, "8 10");

    // An unwritten slot is undefined in JavaScript, which `string | null` does not have.
    [Fact]
    public async Task ASlotThatMayBeNullIsWrittenBeforeItIsRead()
    {
        await Refused("const xs = new Array<string | null>(2); console.log(xs[0] === null);", "An array operation that can leave a hole is not in Caldril at level 4.");
        await Prints("""
            const xs = new Array<string | null>(2).fill(null);
            const ys = new Array<string | null>(2);
            for (let i = 0; i < 2; i++) ys[i] = i === 0 ? null : "a";
            console.log(xs[0] === null, ys.join("-"), ys[0]);
            """, "true -a null");
    }
}
