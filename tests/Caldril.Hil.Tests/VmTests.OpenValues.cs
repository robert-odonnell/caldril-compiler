namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-009(1)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task ProofOnAssignedUnknown(int level)
    {
        var app = ImageOf(AtLevel(level, """
            let r: unknown;
            r = JSON.parse('{"tests":{"failed":2}}');
            if (typeof r === "object" && r !== null && "tests" in r) console.log(typeof r.tests);
            """));
        await CheckLinkedOutput(app, "object\n");
    }

    // spec: CMP-HIL-011(2)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task CopyAfterAnd(int level)
    {
        var app = ImageOf(AtLevel(level, """
            interface U { id: string; nick?: string; mail: string | null }
            const us: U[] = [{ id: "a", mail: null }, { id: "b", nick: "x", mail: "m" }];
            function get(id: string): U | undefined { const u = us.find(c => c.id === id); return u && { ...u }; }
            console.log(get("a")?.id ?? "none", get("b")?.nick ?? "none", get("c") === undefined);
            """));
        await CheckLinkedOutput(app, "a x true\n");
    }

    // spec: CMP-HIL-005(3), CMP-HIL-011(2)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task PredicateOnParsedData(int level)
    {
        var app = ImageOf(AtLevel(level, """
            interface City { name: string; zip?: string }
            interface User { id: number; name: string; tags: string[]; home: City; friends: User[] }
            function isUser(x: unknown): x is User { return typeof x === "object" && x !== null && "id" in x; }
            const x: unknown = JSON.parse('{"id":1,"name":"Ada","tags":["a"],"home":{"name":"X"},"friends":[{"id":2,"name":"Bo","tags":[],"home":{"name":"Y","zip":"9"},"friends":[]}],"extra":5}');
            if (!isUser(x)) throw new Error("no");
            function label(u: { name: string }): string { return u.name; }
            console.log(x.id + 1, x.tags.join(), x.home.zip === undefined, x.friends[0]?.home.zip, label(x));
            x.name = "Eve"; x.tags.push("b");
            const { id, ...rest } = x;
            console.log(id, rest.name, JSON.stringify(x.tags), Object.keys(x).length);
            const rows: unknown = JSON.parse('[{"id":3,"name":"C","tags":[],"home":{"name":"Z"},"friends":[]}, 4]');
            if (Array.isArray(rows)) console.log(rows.filter(isUser).map(u => u.home.name).join());
            """));
        await CheckLinkedOutput(app, "2 a true 9 Ada\n1 Eve [\"a\",\"b\"] 6\nZ\n");
    }

    // spec: CMP-HIL-005(3)
    [Theory]
    [InlineData("{\"id\":\"text\",\"tags\":[]}")]
    [InlineData("{\"id\":1,\"tags\":[1]}")]
    [InlineData("{\"id\":1}")]
    public async Task WrongPredicateTraps(string text)
    {
        var app = ImageOf(AtLevel(2, $$"""
            interface U { id: number; tags: string[] }
            function isU(x: unknown): x is U { return typeof x === "object" && x !== null && "id" in x; }
            const x: unknown = JSON.parse('{{text}}');
            if (isU(x)) console.log(x.id, x.tags.length);
            """));
        await CheckLinkedOutput(app, "", "PredicateHolds");
    }

    // spec: CMP-HIL-009(1)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task TestedLookupInArithmetic(int level)
    {
        var app = ImageOf(AtLevel(level, """
            const p: Record<string, number> = { a: 2 };
            let t = 0;
            for (const k of ["a", "b"]) { const v = p[k]; if (v === undefined) continue; t += v * 3; }
            console.log(t);
            """));
        await CheckLinkedOutput(app, "6\n");
    }

    // spec: CMP-HIL-005(3)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task NullForMissing(int level)
    {
        var app = ImageOf(AtLevel(level, """
            const r: Record<string, number> = {}, xs: number[] = [];
            console.log(JSON.stringify({ b: r["b"] ?? null, c: xs[3] ?? null }));
            const v: number | null = r["b"] ?? null; const o = { b: v }; console.log(JSON.stringify(o));
            """));
        await CheckLinkedOutput(app, "{\"b\":null,\"c\":null}\n{\"b\":null}\n");
    }

    // spec: CMP-HIL-009(1)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task ListIntoRecursiveUnion(int level)
    {
        var app = ImageOf(AtLevel(level, """
            type J = string | number | boolean | null | J[] | { [key: string]: J };
            class Node { constructor(public readonly key: string) {} }
            function emit(value: J | Node): void { console.log(value instanceof Node ? value.key : JSON.stringify(value)); }
            const a = []; a.push(1); emit({ a });
            """));
        await CheckLinkedOutput(app, "{\"a\":[1]}\n");
    }

    // spec: CMP-HIL-005(3), TS-ASSIGN-011(9)
    [Theory]
    [InlineData("{\"price\":{\"a\":1.5,\"b\":2},\"users\":{\"u\":{\"n\":3}},\"at\":[1,\"z\"]}", null)]
    [InlineData("{\"price\":{\"a\":\"x\"},\"users\":{},\"at\":[1,\"z\"]}", "PredicateHolds")]
    [InlineData("{\"price\":{},\"users\":{\"u\":{\"n\":\"3\"}},\"at\":[1,\"z\"]}", "PredicateHolds")]
    public async Task PredicateWithTypedDictionaries(string text, string? trap)
    {
        var app = ImageOf(AtLevel(2, $$"""
            interface P { price: Record<string, number>; users: Record<string, { n: number }>; at: [number, string] }
            function isP(x: unknown): x is P { return typeof x === "object" && x !== null && "price" in x; }
            const x: unknown = JSON.parse('{{text}}');
            if (!isP(x)) throw new Error("no");
            x.price["c"] = 4;
            console.log(Object.values(x.price).join(), x.users["u"]?.n, x.at[0] + 1, x.at[1]);
            """));
        await CheckLinkedOutput(app, trap == null ? "1.5,2,4 3 2 z\n" : "", trap);
    }

    // spec: CMP-HIL-005(4,7,9)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task VariableHoldsMissingEntry(int level)
    {
        var app = ImageOf(AtLevel(level, """
            const p: Record<string, number> = { a: 2 };
            const later: (() => number)[] = [];
            for (const k of ["a", "b"]) {
              let v = p[k]; if (v === undefined) { console.log("no", v, `${v}`); v = 0; } v += 1; v++; console.log(v * 3);
              let w = p[k]; w ??= 5; console.log(w * 2);
              let y = p[k]; if (y !== undefined) { y -= 1; console.log(y); } else console.log(y);
              const c = p[k]; if (c === undefined) continue; later.push(() => c + 1);
            }
            console.log(later.map(f => f()).join());
            """));
        await CheckLinkedOutput(app, "12\n4\n1\nno undefined undefined\n6\n10\nundefined\n3\n");
    }

    // spec: CMP-HIL-005(7)
    [Theory]
    [InlineData("let v = p['b']; v += 1; console.log(v);")]
    [InlineData("let v = 1; v = 2; { let v = p['b']; console.log(v * 2); }")]
    [InlineData("let v = p['b']; if (p['a'] === undefined) v = 1; console.log(v * 2);")]
    public async Task UntestedMissingEntryTraps(string use)
    {
        var app = ImageOf(AtLevel(2, "const p: Record<string, number> = { a: 2 }; " + use));
        await CheckLinkedOutput(app, "", "KeyPresent");
        OutOfProfile(4, "const p: Record<string, number> = { a: 2 }; " + use, "key exists");
    }

    // spec: CMP-HIL-005(4,7,9)
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task VariableHoldsNullForMissing(int level)
    {
        var app = ImageOf(AtLevel(level, """
            const list: number[] = [4, 5], r: Record<string, string> = { y: "why" };
            const u = r.z ?? null; console.log(u, r.y ?? null);
            let m = list[7] ?? null; console.log(typeof m, `${m}`, m ?? "d", m == null);
            function pick(k: string): string { let s = r[k] ?? null; if (s === null) s = "none:" + k; return s; }
            function add(i: number): number { const n = list[i] ?? null; if (n !== null) { const f = () => n + 1; return f(); } return -1; }
            console.log(pick("y"), pick("z"), add(0), add(9));
            """));
        await CheckLinkedOutput(app, "null why\nobject null d true\nwhy none:z 5 -1\n");
    }

    // spec: CMP-HIL-005(1,7)
    [Fact]
    public async Task DictionaryMemberTakesANullDefault()
    {
        var app = ImageOf(AtLevel(3, """
            function emit(v: unknown) { console.log(JSON.stringify(v)); }
            const r: Record<string, number> = { y: 1 }; emit({ n: r.x ?? null, m: r.y ?? null });
            """));
        await CheckLinkedOutput(app, "{\"n\":null,\"m\":1}\n");
    }

    // spec: CMP-HIL-005(1,7,11)
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task AMemberTakesASavedNullDefault(int level)
    {
        var app = ImageOf(AtLevel(level, """
            const list: number[] = [4], r: Record<string, string> = { k: "v" };
            const n = list[3] ?? null, s = r.z ?? null, first = list[0] ?? null;
            console.log(JSON.stringify({ n, first, deep: { second: n }, rows: [{ s }] }));
            let m = r.x ?? null; m = r.k ?? null; console.log(m); m = r.y ?? null; console.log(m);
            """));
        await CheckLinkedOutput(app, "{\"n\":null,\"first\":4,\"deep\":{\"second\":null},\"rows\":[{\"s\":null}]}\nv\nnull\n");
    }

    // spec: CMP-HIL-005(1,11)
    [Fact]
    public async Task AnInferredObjectTakesASavedNullDefault()
    {
        var app = ImageOf(AtLevel(3, """
            const list: number[] = [4]; interface Row { n: number | null }
            const n = list[3] ?? null; const box = { n }; console.log(box.n === null);
            const row: Row = { n }; console.log(row.n);
            function last() { const q = list[9] ?? null; return { q }; } console.log(JSON.stringify(last()));
            console.log(JSON.stringify(list.map(x => { return { p: list[x] ?? null }; })), JSON.stringify(list.map(x => { const p = list[x] ?? null; return { p }; })));
            """));
        await CheckLinkedOutput(app, "true\nnull\n{\"q\":null}\n[{\"p\":null}] [{\"p\":null}]\n");
    }

    // spec: TS-ARRAY-012(7)
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task AnyObjectWithALengthGivesItsItems(int level)
    {
        var app = ImageOf(AtLevel(level, """
            class Source { [i: number]: unknown; reads = 0; get length() { this.reads++; return 3; } }
            const s = new Source(); console.log(Array.from(s, (_, i) => i).join(), s.reads, Array.from(s).length);
            interface Sized { [i: number]: unknown; readonly length: number; name: string }
            function count(v: Sized): string { return Array.from(v, (_, i) => i * 2).join(); }
            const named = { length: 2, name: "x" }; console.log(count({ length: 2, name: "x" }), Array.from(named, (_, i) => i).join());
            class Both { get length() { return 9; } *[Symbol.iterator]() { yield 1; yield 2; } }
            console.log(Array.from(new Both()).join(), Array.from(new Both(), x => x * 2).join());
            """));
        await CheckLinkedOutput(app, "0,1,2 1 3\n0,2 0,1\n1,2 2,4\n");
    }

    // spec: CMP-HIL-015(4)
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task AVariableWithoutATypeHoldsACopiedDictionary(int level)
    {
        var app = ImageOf(AtLevel(level, """
            const d: Record<string, number> = { a: 1, b: 2 }; const key = "k" + Object.keys({ x: 0 }).length;
            let e; e = { ...d }; e["z"] = 3; console.log(JSON.stringify(e), JSON.stringify(d));
            let f; f = { ...{ p: 1 }, [key]: 2 }; console.log(JSON.stringify(f));
            """));
        await CheckLinkedOutput(app, "{\"a\":1,\"b\":2,\"z\":3} {\"a\":1,\"b\":2}\n{\"p\":1,\"k1\":2}\n");
    }

    // The rest function takes the packed items, the other one its own places.
    // spec: TS-FUNCTION-011(3)
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task AnOptionalAndARestParameterAreCalledThroughOneValue(int level)
    {
        var app = ImageOf(AtLevel(level, """
            const a = (n?: number): string => typeof n, b = (...n: number[]): string => "n" + n.length;
            const show = (f: typeof a | typeof b): string => f() + f(5); console.log(show(a), show(b));
            const c = (s: string, m = 2): string => s + m, e = (s: string, ...m: number[]): string => s + "/" + m.length;
            const two = (f: typeof c | typeof e): string => f("x") + f("y", 7); console.log(two(c), two(e));
            class Far { def(n = 1): number { return n; } } class Near { def(...n: number[]): string { return "n" + n.length; } }
            const read = (v: Far | Near): string => { const f = v.def; return `${f()}${f(4)}`; }; console.log(read(new Far()), read(new Near()));
            """));
        await CheckLinkedOutput(app, "undefinednumber n0n1\nx2y7 x/0y/1\n14 n0n1\n");
    }

    // spec: CMP-HIL-005(11)
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task ANestedObjectTakesANullDefaultBesideAListOfObjects(int level)
    {
        var app = ImageOf(AtLevel(level, """
            const list: number[] = [4], r: Record<string, string> = {}; const n = list[3] ?? null;
            console.log(JSON.stringify({ deep: { first: list[3] ?? null, rows: [{ s: 1 }] } }));
            console.log(JSON.stringify({ a: { n, b: { c: r.x ?? null, rows: [{ s: { t: r.y ?? null, u: [{ v: 1 }] } }] } } }));
            """));
        await CheckLinkedOutput(app, "{\"deep\":{\"first\":null,\"rows\":[{\"s\":1}]}}\n" +
            "{\"a\":{\"n\":null,\"b\":{\"c\":null,\"rows\":[{\"s\":{\"t\":null,\"u\":[{\"v\":1}]}}]}}}\n");
    }

    // spec: CMP-HIL-005(9,11)
    [Fact]
    public async Task ANullDefaultInANestedObjectIsTested()
    {
        const string start = "const list: number[] = [4]; const w = { o: { first: list[3] ?? null, z: list[0] ?? null } }; ";
        await CheckLinkedOutput(ImageOf(AtLevel(3, start + """
            console.log(w.o.first === null, w.o.z === null, w.o.z === 4, typeof w.o.first);
            const { o } = w; if (o.first === null) console.log("none"); if (o.z !== null) console.log(o.z + 1);
            """)), "true false true object\nnone\n5\n");
        await CheckLinkedOutput(ImageOf(AtLevel(3, start + "console.log(w.o.first + 1);")), "", "expected Number");
    }

    // The null must not pass for a number or for undefined.
    // spec: CMP-HIL-005(3,4)
    [Theory]
    [InlineData("const u: number | undefined = m; console.log(u);")]
    [InlineData("if (m !== undefined) console.log(m + 1);")]
    [InlineData("if (typeof m === 'object') console.log(m + 1);")]
    [InlineData("const row: { m: number } = { m }; console.log(row.m);")]
    public async Task ANullDefaultUsedAsANumberTraps(string use)
    {
        const string start = "const list: number[] = []; let m = list[0] ?? null; ";
        await CheckLinkedOutput(ImageOf(AtLevel(3, start + use)), "", "InRange");
        OutOfProfile(4, start + use, "position exists");
    }

    // TypeScript still takes the variable for null after the callback wrote it.
    // spec: CMP-HIL-005(3,4)
    [Fact]
    public async Task AMethodTakesAVariableThatACallbackChanged()
    {
        const string start = "let n: number | null = null; [1].forEach(x => n = x); ";
        await CheckLinkedOutput(ImageOf(AtLevel(3, """
            class A { emit(value: number | null): void { console.log("a", value); } }
            class B extends A { override emit(value: number | null): void { console.log("b", value); } }
            const all: A[] = [new A(), new B()];
            const it: { emit(value: number | string | null): void } = { emit(v) { console.log("i", v); } };
            """ + "\n" + start + """
            for (const a of all) a.emit(n);
            it.emit(n); console.log(JSON.stringify(n), JSON.stringify(n, null, 2));
            """)), "a 1\nb 1\ni 1\n1 1\n");
        await CheckLinkedOutput(ImageOf(AtLevel(3, "class N { only(value: null): void { console.log(value); } } " + start + "new N().only(n);")),
            "", "Unchanged for null");
    }

    // A literal that goes straight into a call holds what the variable holds now, where the call takes that.
    // spec: CMP-HIL-005(3,4)
    [Fact]
    public async Task ALiteralGivenToACallTakesAVariableThatACallbackChanged()
    {
        const string start = "let n: number | null = null; [1].forEach(x => { n = x; }); ";
        await CheckLinkedOutput(ImageOf(AtLevel(3, """
            class R { emit(v: unknown): void { console.log(JSON.stringify(v)); } }
            function exact(v: { n: number | null }): void { const m = v.n; console.log(m === null ? "null" : m + 1); }
            function list(v: (number | null)[]): void { for (const m of v) console.log(m === null ? "null" : m + 1); }
            const r = new R();
            """ + "\n" + start + """
            r.emit({ n }); r.emit([n]); r.emit({ a: { n }, b: [n, n], c: 5 }); exact({ n }); list([n]);
            console.log(JSON.stringify({ n }), [n]);
            """)), "{\"n\":1}\n[1]\n{\"a\":{\"n\":1},\"b\":[1,1],\"c\":5}\n2\n2\n{\"n\":1} [1]\n");
        // Kept first, or given to a callback that only shows it, the literal holds it at its declared type.
        await CheckLinkedOutput(ImageOf(AtLevel(3, start + """
            function emit(v: unknown): void { console.log(JSON.stringify(v)); } const o = { n }; emit(o);
            function run<T>(v: T, f: (v: T) => void): void { f(v); } run([n], v => { console.log(v[0]); });
            """)), "{\"n\":1}\n1\n");
        // Each of these asks for null itself.
        foreach (var use in new[]
        {
            "function only(v: { n: null }): void { console.log(v.n); } only({ n });",
            "function id<T>(v: T): T { return v; } const k: null = id({ n }).n; console.log(k);",
            "function inner<T>(v: { a: T }): T { return v.a; } const k: null = inner({ a: n }); console.log(k);",
        })
            await CheckLinkedOutput(ImageOf(AtLevel(3, start + use)), "", "Unchanged for null");
    }

    // A value that a callback changed is never read back at the type an earlier test gave the variable: not from a
    // local literal, and not from a generic call. Showing, comparing and copying it is fine.
    // spec: CMP-HIL-005(3,4)
    [Fact]
    public async Task AVariableThatACallbackChangedIsNotReadBackAtItsOldType()
    {
        const string start = "let n: number | null = null; [1].forEach(x => { n = x; }); function id<T>(v: T): T { return v; } ";
        await CheckLinkedOutput(ImageOf(AtLevel(3, start + """
            function show<T>(v: T): void { console.log(v); }
            function same<T>(a: T, b: T): boolean { return a === b; }
            class Box<T> { constructor(public v: T) {} set(v: T): T { this.v = v; return v; } }
            const o = { n, s: "x", z: null }; const s: string = o.s; const z: null = o.z; const { n: copy } = o;
            console.log(o.n, o.n === null, s, z, copy); const deep = { a: { n } }; console.log(deep.a.n);
            console.log(o.n ?? "none", id(n) ?? "none");
            show(n); console.log(id(n), id(n) === null, same<number | null>(n, 1));
            const r = id<number | null>(n); console.log(r === null ? "null" : r + 1);
            const b = new Box<number | null>(null); const k = b.set(n); console.log(k === null ? "null" : k + 1);
            """)), "1 false x null 1\n1\n1 1\n1\n1 false true\n2\n2\n");
        foreach (var use in new[]
        {
            "const o = { n }; const k: null = o.n; console.log(k);",
            "const o = { n }; const p = o; const c = p.n; const k: null = c; console.log(k);",
            "const o = { a: { n } }; const k: null = o.a.n; console.log(k);",
            "const a = [n]; const k: null = a[0]; console.log(k);",
            "const o = { n }; const k: string = o.n ?? \"none\"; console.log(k);",
            "const k: null = id(n); console.log(k);",
            "const c = n; const k: null = id(c); console.log(k);",
            "function f<T>(v: T, g: (v: T) => void): void { g(v); } f(n, v => { const k: null = v; console.log(k); });",
            "class Box<T> { constructor(public v: T) {} set(v: T): void { this.v = v; } } const b = new Box(null); b.set(n); console.log(b.v);",
        })
            await CheckLinkedOutput(ImageOf(AtLevel(3, start + use)), "", "Unchanged for null");
        // Another text of the union is as wrong as a missing one.
        const string text = "let m: \"a\" | \"b\" | null = \"a\"; [1].forEach(() => { m = \"b\"; }); function id<T>(v: T): T { return v; } ";
        foreach (var use in new[] { "const o = { m } as const; const k: \"a\" = o.m; console.log(k);", "const k: \"a\" = id(m); console.log(k);" })
            await CheckLinkedOutput(ImageOf(AtLevel(3, text + use)), "", "Unchanged for \"a\"");
    }

    // A null that a callback may have replaced keeps the declared type of its variable wherever it is put. Only a use
    // that asks for null itself has the read checked.
    // spec: CMP-HIL-005(3,4)
    [Fact]
    public async Task AChangedNullIsStoredAtTheDeclaredTypeOfItsVariable()
    {
        const string start = "let n: number | null = null; let w: string | null = null; let u: number | undefined; u = undefined; " +
            "[1].forEach(x => { n = x; w = \"w\"; u = x; }); function emit(v: unknown): void { console.log(JSON.stringify(v)); } ";
        await CheckLinkedOutput(ImageOf(AtLevel(3, start + """
            const o = { n, w, u }; emit(o); const list = [n, n]; list.push(null); emit(list); emit({ ...{ a: { b: [n] } }, z: 1 });
            const record: Record<string, number | null> = { n }; emit(record); const wide: { n: number | null } = { n }; emit(wide.n === null ? "no" : wide.n + 1);
            if (o.n === null) emit("null"); else emit("set");
            const a = n; emit(a); let b = n; emit(b); emit(a === null); const { k, r } = { k: n, r: [n] }; emit([k, r]);
            const c = list.length > 0 ? n : w; emit({ c }); emit([...new Map([["a", n]]).values()]); emit([{ n }].map(v => v.n));
            const f = () => { let m: number | null = null; [5].forEach(x => { m = x; }); return { m }; }; emit(f()); emit(f().m);
            class Cache { v: number | null = null; fill(): void { this.v = 4; } get() { this.v = null; this.fill(); return { v: this.v }; } } emit(new Cache().get());
            class Field { k = n; } emit(new Field());
            let box: { a: number } | null = null; [1].forEach(x => { box = { a: x }; }); emit({ box });
            """)), """
            {"n":1,"w":"w","u":1}
            [1,1,null]
            {"a":{"b":[1]},"z":1}
            {"n":1}
            2
            "set"
            1
            1
            false
            [1,[1]]
            {"c":1}
            [1]
            [1]
            {"m":5}
            5
            {"v":4}
            {"k":1}
            {"box":{"a":1}}

            """.ReplaceLineEndings("\n"));
        foreach (var use in new[]
        {
            "function only(v: { n: null }): void { emit(v.n); } only({ n });",
            "const r: Record<string, null> = { n }; emit(r);",
            "const o = { n }; const q: { n: null } = o; emit(q);",
            "const o: { a: { n: null } } = { a: { n } }; emit(o);",
            "const a = [n].filter(x => x !== null); const t: string[] = a; emit(t.map(s => s.length));",
            "const o = { n }; const t: null = o.n && 5; emit(t);",
            "function no(z: never): void { emit(z); } const a = n; if (a !== null) no(a);",
            "const q = (<T extends null>(x: T): T => x)(n); emit(q);",
        })
            await CheckLinkedOutput(ImageOf(AtLevel(3, start + use)), "", "Unchanged for");
    }

    // A library says null where it publishes an inferred type, and its readers rely on that.
    // spec: CMP-HIL-005(3,4)
    [Fact]
    public async Task ALibraryKeepsAChangedNullToItselfUnlessItsTypeSaysMore()
    {
        const string start = "let n: number | null = null; [1].forEach(x => { n = x; }); ";
        var wide = LibraryOf(AtLevel(3, start + "export function made(): { n: number | null } { const o = { n }; return o; }", true));
        await CheckLinkedOutput(ImageOf(AtLevel(3, "import { made } from \"Parts/file\"; console.log(made().n);", false, wide)), "1\n");
        var narrow = LibraryOf(AtLevel(3, "export function made() { " + start + "const o = { n }; return o; }", true));
        await CheckLinkedOutput(ImageOf(AtLevel(3, "import { made } from \"Parts/file\"; const k: null = made().n; console.log(k);", false, narrow)), "", "Unchanged for null");
    }

    // The size of a collection held in a union is read by testing each closed collection of the program. Map<K, V> itself,
    // which an open key test adds to the program, is not one of them.
    // spec: TS-LINK-011(2)
    [Fact]
    public async Task ASizeReadLeavesOutTheOpenCollections() =>
        await CheckLinkedOutput(ImageOf(AtLevel(3, """
            function size(v: Map<string, number> | (() => number)): number { return typeof v === "function" ? v() : v.size; }
            console.log(size(new Map([["a", 1]])), size(() => 5));
            const held: Record<string, { n: number }> = {};
            const found = held["q"] ?? {};
            console.log("n" in found);
            """)), "1 5\nfalse\n");

    // A callback field first holds the function of its literal, and can be given any function of its declared type later,
    // whatever holds the object.
    // spec: TS-VALUE-011(21)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task ACallbackFieldTakesAnyFunctionOfItsDeclaredType(int level) =>
        await CheckLinkedOutput(ImageOf(AtLevel(level, """
            interface Cell { value: (n: number, i: number) => string }
            const sum = (n: number, i: number) => String(n + i);
            const one = { value: (n: number) => String(n) };
            const cell: Cell = one; cell.value = sum; console.log(cell.value(5, 6));
            const listed: Cell[] = [{ value: n => String(n) }]; listed[0]!.value = sum; console.log(listed[0]!.value(5, 6));
            const spread: Cell[] = [...[{ value: (n: number) => String(n) }]]; spread[0]!.value = sum; console.log(spread[0]!.value(5, 6));
            listed.push({ value: n => "p" + n }); console.log(listed[1]!.value(1, 2)); listed[1]!.value = sum; console.log(listed[1]!.value(1, 2));
            const map = new Map<string, Cell>(); map.set("a", { value: n => String(n) }); map.get("a")!.value = sum; console.log(map.get("a")!.value(5, 6));
            const named: Record<string, Cell> = { z: { value: n => "z" + n } }; console.log(named["z"]!.value(1, 2)); named["z"]!.value = sum; console.log(named["z"]!.value(1, 2));
            class Holder { cell: Cell = { value: n => String(n) }; } const holder = new Holder(); holder.cell.value = sum; console.log(holder.cell.value(5, 6));
            const done: { run: () => void } = { run: () => 1 }; done.run = () => "s"; done.run(); console.log("done");
            const text: { of: () => number | string } = { of: () => 1 }; console.log(text.of()); text.of = () => "s"; console.log(text.of());
            """)), "11\n11\n11\np1\n3\n11\nz1\n3\n11\ndone\n1\ns\n");

    // The same object under its first type refuses a function that it cannot call.
    // spec: TS-VALUE-011(21)
    [Fact]
    public async Task ACallbackOfAnotherTypeStopsUnderTheFirstType() =>
        await CheckLinkedOutput(ImageOf(AtLevel(3, """
            interface Cell { value: (n: number, i: number) => string }
            const one = { value: (n: number) => String(n) };
            const cell: Cell = one; cell.value = (n, i) => String(n + i);
            console.log(cell.value(5, 6)); console.log(one.value(5));
            """)), "11\n", "expected Function");

    // A getter that implements an abstract field is found by every kind of read: by name, by key and through unknown. A
    // class elsewhere that has only a setter of that name sends the read by name through the same lookup.
    // spec: TS-CLASS-008(5)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task AnAbstractFieldDoesNotHideItsGetter(int level) =>
        await CheckLinkedOutput(ImageOf(AtLevel(level, """
            abstract class A { abstract v: number; w = 1; }
            class Get extends A { get v(): number { return 2; } }
            class Both extends A { #n = 5; get v(): number { return this.#n; } set v(x: number) { this.#n = x * 2; } }
            class Plain extends A { v = 3; }
            class Under extends Get { override get v(): number { return super.v + 10; } }
            class Only { set v(x: number) { console.log("set", x); } }
            function read(o: unknown): unknown { return typeof o === "object" && o !== null && "v" in o ? o.v : "none"; }
            console.log(new Get().v, new Both().v, new Plain().v, new Under().v);
            console.log([new Get(), new Both(), new Plain(), new Under()].map(read).join());
            const g = new Get(); for (const k of ["v", "w"] as const) console.log(g[k]);
            const b = new Both(); b.v = 4; console.log(b.v, read(b)); new Only().v = 1;
            """)), "2 5 3 12\n2,5,3,12\n2\n1\n8 8\nset 1\n");

    // A callback wrote the variable after TypeScript took it for absent, or for present. A place that takes both
    // the value and the default gets the one that is there.
    // spec: CMP-HIL-005(3,4)
    [Theory]
    [InlineData("number | undefined", "undefined", "2", "emit(x ?? \"none\");", "2")]
    [InlineData("number | undefined", "7", "undefined", "emit([x ?? null]);", "[null]")]
    [InlineData("number | undefined", "7", "undefined", "const ys: (number | undefined)[] = [x]; emit(ys.map(y => y ?? \"none\"));", "[\"none\"]")]
    [InlineData("string | null", "\"a\"", "null", "const ys: (string | null)[] = [x]; emit(ys.map(y => y ?? \"none\"));", "[\"none\"]")]
    [InlineData("number | undefined", "undefined", "2", "const y = x ?? \"none\"; emit(y); emit({ y, z: [y] });", "2\n{\"y\":2,\"z\":[2]}")]
    [InlineData("number | undefined", "undefined", "2", "const s: string | number = x ?? \"none\"; emit(`${s}${x ?? \"none\"}`);", "\"22\"")]
    [InlineData("number | undefined", "undefined", "2", "const o: { q: string | number } = { q: x ?? \"none\" }; emit(o);", "{\"q\":2}")]
    [InlineData("number | undefined", "undefined", "2", "let w: number | undefined = undefined; emit(w ?? x ?? \"none\");", "2")]
    [InlineData("{ a: number } | null", "{ a: 1 }", "null", "emit(x ?? \"none\");", "\"none\"")]
    [InlineData("{ a: number } | null", "null", "{ a: 2 }", "emit([x ?? \"none\", x && \"some\"]);", "[{\"a\":2},\"some\"]")]
    [InlineData("number | undefined", "1", "undefined", "const y = x; emit([y ?? null]);", "[null]")]
    [InlineData("string | null", "\"a\"", "null", "const y: string | null = x; emit([y ?? null]);", "[null]")]
    [InlineData("number | undefined", "undefined", "2", "const s: string | number = x ?? \"none\"; emit([s]);", "[2]")]
    public async Task DefaultAfterCallbackWrite(string type, string first, string later, string use, string expected)
    {
        foreach (var level in (int[])[2, 3])
        {
            var app = ImageOf(AtLevel(level, $$"""
                const emit = (v: unknown): void => console.log(JSON.stringify(v));
                let x: {{type}} = {{first}};
                [1].forEach(() => { x = {{later}}; });
                {{use}}
                """));
            await CheckLinkedOutput(app, expected + "\n");
        }
    }

    // A place that takes only the default's type still refuses the value.
    // spec: CMP-HIL-005(3)
    [Theory]
    [InlineData("const s: string = x ?? \"none\"; console.log(s.length);")]
    [InlineData("const s = x ?? \"none\"; console.log(s.length);")]
    [InlineData("const s: string | number = x ?? \"none\"; console.log(s.length);")]
    public async Task DefaultOfOneTypeTraps(string use)
    {
        var app = ImageOf(AtLevel(3, $$"""
            let x: number | undefined = undefined;
            [1].forEach(() => { x = 2; });
            {{use}}
            """));
        await CheckLinkedOutput(app, "", "expected String");
    }

    // TypeScript takes the variable for the literal that its value had before the callback ran.
    // spec: CMP-HIL-005(3)
    [Theory]
    [InlineData("const y: \"a\" | \"b\" = x ?? \"b\"; console.log(take(y));", "")]
    [InlineData("const y: \"a\" | \"b\" | null = x; console.log(take(y));", "")]
    [InlineData("const y: \"a\" | \"b\" = x ?? \"b\"; const z: \"a\" = y; console.log(z);", "")]
    [InlineData("const y: \"a\" | \"b\" = x ?? \"b\"; console.log(y, y === \"a\", JSON.stringify([y]));", "b false [\"b\"]\n")]
    [InlineData("const y: \"a\" | \"b\" = x ?? \"b\"; switch (y) { case \"a\": console.log(1); break; default: console.log(2); }", "2\n")]
    public async Task AChangedLiteralIsCheckedWhereItIsUsed(string use, string printed)
    {
        foreach (var level in (int[])[2, 3])
        {
            var app = ImageOf(AtLevel(level, $$"""
                let x: "a" | "b" | null = "a";
                [1].forEach(() => { x = "b"; });
                const take = (v: "a"): string => v;
                {{use}}
                """));
            await CheckLinkedOutput(app, printed, printed.Length == 0 ? "Unchanged for \"a\"" : null);
        }
    }

    // Both lists are the same one, and so are the tables in them.
    // spec: TS-COLLECTION-002(3)
    [Theory]
    [InlineData("const l: Map<string, number | string>[] = [1, 2].map(q => new Map([[\"a\", q]])); console.log([...l[1]].map(([k, v]) => k + v).join());", "a2\n")]
    [InlineData("const l: Set<number | string>[] = [1, 2].map(q => new Set([q])); console.log([...l[0]].join());", "1\n")]
    [InlineData("const l: Map<string, Map<string, number | string>>[] = [1, 2].map(q => new Map([[\"a\", new Map([[\"b\", q]])]])); console.log(l[1].get(\"a\")?.get(\"b\"));", "2\n")]
    [InlineData("const ms = [new Map([[\"a\", 1]])]; const l: readonly ReadonlyMap<string, number | string>[] = ms; ms[0].set(\"c\", 4); for (const m of l) for (const [k, v] of m) console.log(k, v);", "a 1\nc 4\n")]
    public async Task AListOfTablesIsReadAtAWiderValueType(string source, string printed) =>
        await CheckLinkedOutput(ImageOf(AtLevel(3, source)), printed);

    // No type is declared for the results, so each return gives a literal of its own layout.
    // spec: TS-ASSIGN-016(5)
    [Theory]
    [InlineData("ok: false as const, error: \"zero\"", "ok: true as const, n", "r.ok ? r.n : r.error")]
    [InlineData("error: \"zero\"", "n", "\"error\" in r ? r.error : r.n")]
    [InlineData("ok: false, error: \"zero\"", "ok: true, n", "r.error ?? r.n")]
    public async Task AReassignedResultIsNarrowedToEachOfItsLiterals(string none, string some, string read)
    {
        foreach (var level in (int[])[2, 3, 4])
        {
            var app = ImageOf(AtLevel(level, $$"""
                function make(n: number) {
                    if (n === 0) return { {{none}} };
                    return { {{some}} };
                }
                let r = make(4);
                console.log({{read}});
                r = make(0);
                console.log({{read}});
                """));
            await CheckLinkedOutput(app, "4\nzero\n");
        }
    }

    // spec: CMP-HIL-011(2), TS-ASSIGN-006(4)
    [Theory]
    [InlineData("has(v: T): v is T & { b: string }")]
    [InlineData("has(v: T): v is { a: number; b: string }")]
    [InlineData("has<X extends { b?: string }>(v: X): v is X & { b: string }")]
    [InlineData("has<X extends { b?: string }>(v: X): v is X & Required<Pick<X, \"b\">>")]
    public async Task AGuardProvesThatAnOptionalMemberIsThere(string guard)
    {
        foreach (var level in (int[])[2, 3])
        {
            var app = ImageOf(AtLevel(level, $$"""
                type T = { a: number; b?: string };
                function {{guard}} { return v.b !== undefined; }
                const all: T[] = [{ a: 1 }, { a: 2, b: "two" }, { a: 3, b: undefined }];
                for (const one of all) console.log(has(one) ? one.b.length : "-");
                """));
            await CheckLinkedOutput(app, "-\n3\n-\n");
        }
    }
}
