namespace Caldril.Hil.Tests;

// An object that a program names first and uses as a dictionary afterwards, and other values that reach one.
public sealed partial class VmTests
{
    // spec: CMP-HIL-011(2)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task AGenericClassKeepsAMappedField(int level)
    {
        var app = ImageOf(AtLevel(level, """
            class Store<T extends object> {
              items: { [K in keyof T]?: T[K][] } = {};
              add<K extends keyof T>(key: K, value: T[K]) { (this.items[key] ??= []).push(value); }
              count<K extends keyof T>(key: K): number { return this.items[key]?.length ?? 0; }
            }
            const a = new Store<{ x: number }>(); const b = new Store<{ x: number }>();
            a.add("x", 1); a.add("x", 2);
            console.log(a.items === b.items, a.count("x"), b.count("x"));
            """));
        await CheckLinkedOutput(app, "false 2 0\n");
    }

    // spec: CMP-HIL-011(2)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task AParsedRecordCanLackTheTestedMember(int level)
    {
        var app = ImageOf(AtLevel(level, """
            function count(text: string): number {
              const parsed: unknown = JSON.parse(text);
              if (parsed === null || typeof parsed !== "object" || Array.isArray(parsed)) return -1;
              const value = "n" in parsed ? parsed : { n: undefined };
              const { n } = value;
              console.log(typeof value["n"] === "number", typeof n === "number", value.n == null);
              return typeof value["n"] === "number" ? value["n"] : 0;
            }
            console.log(count("{\"n\":3}"), count("{}"), count("[]"));
            """));
        await CheckLinkedOutput(app, "true true false\nfalse false true\n3 0 -1\n");
    }

    // spec: CMP-HIL-011(2)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task ADictionaryMeetsAPredicate(int level)
    {
        var app = ImageOf(AtLevel(level, """
            interface P { a: number }
            function isP(x: unknown): x is P { return typeof x === "object" && x !== null && "a" in x; }
            const d: Record<string, number> = { a: 5 };
            const u: unknown = d; if (isP(u)) console.log(u.a + 1);
            """));
        await CheckLinkedOutput(app, "6\n");
    }

    // spec: TS-ARRAY-007(1)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task AUnionOfListsHasTheirMethods(int level)
    {
        var app = ImageOf(AtLevel(level, """
            function f(x: readonly string[] | string[] | undefined): string { return x === undefined ? "undefined" : x.join("-"); }
            function g(x: readonly number[] | number[]): string { return x.join() + x.slice(1).join() + x.includes(1) + x.map(n => n + 1).join(); }
            console.log(f(["a", "b"]), f(undefined), g([1, 2]));
            """));
        await CheckLinkedOutput(app, "a-b undefined 1,22true2,3\n");
    }

    // spec: TS-ARRAY-007(1)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task AUnionOfCollectionsHasTheirMethods(int level)
    {
        var app = ImageOf(AtLevel(level, """
            function f(x: string[] | number[]): string { return x.join("-") + String(x.length) + x.slice(1).join(); }
            function g(x: ReadonlySet<string> | Set<string>): boolean { return x.has("a") && x.size === 1; }
            function h(x: ReadonlyMap<string, number> | Map<string, number>): number { return (x.get("a") ?? 0) + [...x.keys()].length; }
            console.log(f(["a", "b"]), f([1]), g(new Set(["a"])), h(new Map([["a", 1]])));
            """));
        await CheckLinkedOutput(app, "a-b2b 11 true 2\n");
    }

    // spec: CMP-HIL-009(6)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task AClassStandsBesideADictionary(int level)
    {
        var app = ImageOf(AtLevel(level, """
            class Opt { a = 1; }
            function f(x: Record<string, number> | Opt): string { return x instanceof Opt ? "opt" + x.a : Object.keys(x).join(); }
            const r: Record<string, number> = { a: 5 }; console.log(f(r), f({ b: 1 }));
            function g(x: { [k: string]: number } | Opt | null): string { if (x === null) return "null"; if (x instanceof Opt) return "opt"; x["z"] = 1; return Object.keys(x).join(); }
            console.log(g(new Opt()), g(r), g(null));
            """));
        await CheckLinkedOutput(app, "a b\nopt a,z null\n");
    }

    // spec: CMP-HIL-009(4)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task ANamedLiteralEntersAUnionWithADictionary(int level)
    {
        var app = ImageOf(AtLevel(level, """
            class Opt { a = 1; }
            function f(x: Record<string, number> | Opt): string { return x instanceof Opt ? "opt" + x.a : Object.keys(x).join() + String(x["a"]); }
            const r = { a: 5 };
            console.log(f(r), f({ a: 6, b: 7 }), f(new Opt()));
            """));
        await CheckLinkedOutput(app, "a5 a,b6 opt1\n");
    }

    // spec: CMP-HIL-009(4)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task ANamedLiteralIsADictionary(int level)
    {
        var app = ImageOf(AtLevel(level, """
            function keys(x: Record<string, unknown>): string { return Object.keys(x).join(); }
            function sum(x: Record<string, number>): number { let n = 0; for (const v of Object.values(x)) n += v; return n; }
            const r = { a: 1, b: 2 };
            r.a = 10; const s = r; s.b = 20;
            console.log(keys(r), sum(r), r.a + r.b, JSON.stringify(r), "a" in r, s === r);
            """));
        await CheckLinkedOutput(app, "a,b 30 30 {\"a\":10,\"b\":20} true true\n");
    }

    // spec: CMP-HIL-009(4)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task ANestedLiteralIsADictionary(int level)
    {
        var app = ImageOf(AtLevel(level, """
            const routes = { home: { path: "/", tags: ["a"] }, about: { path: "/about", tags: [] as string[] } };
            type Route = { path: string; tags: string[] };
            function list(r: Record<string, Route>): string { return Object.entries(r).map(([k, v]) => `${k}=${v.path}:${v.tags.length}`).join(); }
            console.log(list(routes), Object.keys(routes).length, routes.about.path); routes.home.tags.push("b"); console.log(list(routes));
            """));
        await CheckLinkedOutput(app, "home=/:1,about=/about:0 2 /about\nhome=/:2,about=/about:0\n");
    }

    // spec: CMP-HIL-009(4)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task ANamedLiteralKeepsItsIdentity(int level)
    {
        var app = ImageOf(AtLevel(level, """
            function pick<T extends Record<string, unknown>>(t: T): T { return Object.keys(t).length > 0 ? t : t; }
            const o = { a: 1, b: "x" }; const p = pick(o); console.log(p.a + 1, p.b, p === o);
            """));
        await CheckLinkedOutput(app, "2 x true\n");
    }

    // spec: CMP-HIL-009(4)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task ADictionaryLiteralStandsBesideAnInstance(int level)
    {
        var app = ImageOf(AtLevel(level, """
            function keys(x: Record<string, unknown>): string { return Object.keys(x).join(); }
            class A { a = 7; } 
            const r = { a: 1 }; console.log(keys(r));
            function show(v: { a: number }): number { return v.a; }
            console.log(show(r), show(new A()), show({ a: 9 }));
            let q: { a: number } = r; q = new A(); console.log(q.a);
            const c = true as boolean; const j = c ? r : { a: 3 }; console.log(j.a, keys(j));
            """));
        await CheckLinkedOutput(app, "a\n1 7 9\n7\n1 a\n");
    }

    // spec: CMP-HIL-009(4)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task ANamedLiteralIsCopied(int level)
    {
        var app = ImageOf(AtLevel(level, """
            function keys(x: Record<string, unknown>): string { return Object.keys(x).join(); }
            const r = { n: 1, inner: { deep: true }, f: (x: number) => x + 1 }; console.log(keys(r), r.f(r.n), r.inner.deep);
            const { n, ...rest } = r; console.log(n, rest.inner.deep); const copy = { ...r }; copy.n = 5; console.log(r.n, copy.n, copy === r);
            const m = Object.assign({}, { z: 1 }); console.log(m.z);
            """));
        await CheckLinkedOutput(app, "n,inner,f 2 true\n1 true\n1 5 false\n1\n");
    }

    // spec: CMP-HIL-009(4)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task ANamedLiteralAnswersOtherViews(int level)
    {
        var app = ImageOf(AtLevel(level, """
            function count(x: Record<string, number>): number { return Object.keys(x).length; }
            interface Opt { a?: number; b?: number }
            function opt(o: Opt): string { return `${o.a ?? "-"} ${o.b ?? "-"}`; }
            const r = { a: 1 }; console.log(count(r), opt(r)); 
            function gen<T extends { a: number }>(t: T): T { return t; } console.log(gen(r).a, gen(r) === r);
            const xs = [r, { a: 2 }]; console.log(xs.map(x => x.a).join(), xs.length); const mm = new Map([["k", r]]); console.log(mm.get("k")?.a);
            """));
        await CheckLinkedOutput(app, "1 1 -\n1 true\n1,2 2\n1\n");
    }

    // spec: CMP-HIL-009(4)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task ANamedLiteralIsAWritableField(int level)
    {
        var app = ImageOf(AtLevel(level, """
            class Holder { constructor(readonly table: Record<string, string>) {} size(): number { return Object.keys(this.table).length; } }
            const words = { x: "1", y: "2", z: "3" };
            const h = new Holder(words); words.x = "one"; console.log(h.size(), h.table["x"] ?? "?", words.z.length);
            """));
        await CheckLinkedOutput(app, "3 one 1\n");
    }

    // spec: CMP-HIL-009(4)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task ALocalLiteralIsADictionaryAcrossAWait(int level)
    {
        var app = ImageOf(AtLevel(level, """
            function render(params: Record<string, string | number>): string { return Object.entries(params).map(([k, v]) => k + "=" + String(v)).join("&"); }
            const q = { page: 1, sort: "name" }; console.log(render(q)); q.page = 2; q.sort = "z"; console.log(render(q));
            async function main(): Promise<void> { const p = { id: 4 }; await Promise.resolve(); console.log(render(p), p.id); } await main();
            """));
        await CheckLinkedOutput(app, "page=1&sort=name\npage=2&sort=z\nid=4 4\n");
    }

    // spec: CMP-HIL-005(7)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task ATableOfHandlersCanLackAKey(int level)
    {
        var app = ImageOf(AtLevel(level, """
            function apply(h: Record<string, (n: number) => number>, k: string, n: number): number { const f = h[k]; return f === undefined ? -1 : f(n); }
            const handlers = { double: (n: number) => n * 2, inc: (n: number) => n + 1 };
            function names(h: Record<string, (n: number) => number>): string { return Object.keys(h).join(); }
            console.log(names(handlers), apply(handlers, "inc", 4), apply(handlers, "no", 4), handlers.double(5));
            """));
        await CheckLinkedOutput(app, "double,inc 5 -1 10\n");
    }

    // spec: CMP-HIL-005(7)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task AnObjectReadByKeyCanLackIt(int level)
    {
        var app = ImageOf(AtLevel(level, """
            function get(h: Record<string, number>, k: string): number { const f = h[k]; return f === undefined ? -1 : f; }
            function row(h: Record<string, { n: number }>, k: string): number { const f = h[k]; return f === undefined ? -1 : f.n; }
            function list(h: Record<string, number[]>, k: string): number { const f = h[k]; return f === undefined ? -1 : f.length; }
            const a = { x: 1 }; const b = { x: { n: 2 } }; const c = { x: [1, 2, 3] };
            console.log(get(a, "x"), get(a, "z"), row(b, "x"), row(b, "z"), list(c, "x"), list(c, "z"));
            """));
        await CheckLinkedOutput(app, "1 -1 2 -1 3 -1\n");
    }

    // spec: CMP-HIL-005(7)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task AnObjectReadByKeyCanLackAnyKind(int level)
    {
        var app = ImageOf(AtLevel(level, """
            class P { constructor(readonly n: number) {} }
            function let1(h: Record<string, string>, k: string): string { let f = h[k]; if (f === undefined) f = "d"; return f; }
            function or(h: Record<string, string>, k: string): string { return h[k] ?? "or"; }
            function cls(h: Record<string, P>, k: string): number { const p = h[k]; if (!p) return 0; return p.n; }
            function both(h: Record<string, boolean>, k: string): string { const p = h[k]; return p === undefined ? "?" : p ? "y" : "n"; }
            function opt(h: Record<string, { q: string }>, k: string): string { return h[k]?.q ?? "oq"; }
            const s = { a: "A" }; const p = { a: new P(4) }; const b = { a: false }; const o = { a: { q: "Q" } };
            console.log(or(s, "a"), or(s, "b"), cls(p, "a"), cls(p, "b"), both(b, "a"), both(b, "b"), opt(o, "a"), opt(o, "b"));
            """));
        await CheckLinkedOutput(app, "A or 4 0 n ? Q oq\n");
    }

    // spec: TS-LIBRARY-011(26)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task ADictionaryPrintsPlainNamesWithoutQuotes(int level)
    {
        var app = ImageOf(AtLevel(level, """
            const d: Record<string, unknown> = { a: 1, "b-c": "x", 2: [1], $n_1: { z: 1 }, "": 0 };
            console.log(d); console.log({ a: 1, "b-c": "x" });
            """));
        await CheckLinkedOutput(app, "{ \"2\": [1], a: 1, \"b-c\": \"x\", $n_1: { z: 1 }, \"\": 0 }\n{ a: 1, \"b-c\": \"x\" }\n");
    }
}
