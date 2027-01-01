namespace Caldril.Hil.Combine;

internal sealed partial record Block
{
    // Vary the concrete type and the observation independently of
    // the order of the blocks. Names in the trace identify each choice.
    internal static Block[] Variants() =>
    [
        new("dates", """
            for (const time of [-8640000000000000, -62167219200000, n * 1000, 253402300800000]) {
                const date = new Date(time);
                console.log(Date.parse(date.toString()) === time, Date.parse(date.toUTCString()) === time);
            }
            console.log(Date.parse("2021-1-2"), Date.parse("12/31/1999"));
            """),
        new("sites", """
            const E = Error;
            const args: string[] = ["failure"];
            const a = new E(...args);
            a.message = "later";
            console.log(a.stack);
            function make(Type: ErrorConstructor) { return new Type("site"); }
            console.log(make(E).stack, new E("again").stack);
            """),
        new("inherited", """
            class Fault extends Error { status = n; constructor() { super("closed"); } }
            const issue = new Fault();
            console.log(JSON.stringify(issue, ["message","stack","status"]));
            """),
        new("matched", """
            const m = /(?<head>a)(b)?/.exec("ab")!;
            const xs: string[] = m;
            xs[0] = "changed";
            console.log(m === xs, Object.is(m,xs), m[0], m.groups?.head);
            """),
        new("names", """
            const abs = Math.abs;
            console.log(abs.name, abs.length);
            """),
        new("union", """
            function last(a: string | string[], end?: number) {
                console.log(a.lastIndexOf("x", end), a.lastIndexOf("x", undefined));
            }
            last(["x","x"]); last("xx");
            """),
        new("proto", """
            function has(a: object, name: string) { return name in a; }
            const d: Record<string,number[]> = { a: [n] };
            const optional: { toString?: () => string } = {};
            console.log(has(d, "constructor"), has(d, "__proto__"), "toString" in optional, Object.hasOwn(optional, "toString"));
            const record = Object.fromEntries([["key", n]]);
            console.log("toString" in record, "key" in record);
            """),
        new("tables", """
            const key = {};
            const cache = new Map<number,object>();
            cache.set(1, { n });
            console.log((cache.get(1) ?? key) === key);
            const weak = new WeakMap<object,object>();
            let item: object = key;
            for (let i = 0; i < 4; ++i) { const next = { i }; weak.set(item, next); item = next; }
            for (let i = 0; i < 1200; ++i) weak.set({}, { i });
            item = key;
            for (let i = 0; i < 4; ++i) item = weak.get(item) ?? key;
            console.log(item);
            """),
        new("subslice", """
            class A { a = n; }
            class B extends A { b = 2; }
            function clone(items: readonly A[]) { return items.slice(0,1); }
            const copy = clone([new B()]);
            copy.push(new A()); n += copy.length;
            """),
        new("forward", """
            function cut(end?: number) { return [n,2].splice(0,end).length; }
            function parts(end?: number) { return "a,b".split(/,/,end).join(":"); }
            function pattern(flags?: string) { return new RegExp("x", flags); }
            console.log(cut(), parts(), parts(1), pattern().source, pattern("ig").flags);
            """),
        new("keys", """
            function keys(input: object) { console.log(Object.keys(input)); }
            keys(new Map([["x", n]])); keys(new Set([n])); keys(new Error("bad")); keys(/a/); keys(new Date(0));
            """),
        new("getter-call", """
            class Token {
                value = n;
                get read() {
                    console.log("lookup");
                    return function(this: Token) { console.log("invoke"); @ return this.value + 1; };
                }
            }
            const box = new Token();
            n = box.read?.();
            """),
        new("resolve", """
            const f: () => void = () => { console.log("then"); @ return n; };
            const task: Promise<void> = Promise.resolve(1).then(f);
            console.log(await task);
            """),
        new("replace", """
            const result = "abcd".replace(/(a)(b)/, (whole, a: string, b: string) => {
                console.log(whole, a, b); @ n++; return b + a;
            });
            console.log(result);
            """),
        new("short-map", """
            const a = [n,2];
            const b = a.map(x => { console.log(x); a.pop(); @ return x; });
            console.log(b.length, b.join(), 1 in b);
            """),
        new("scope", """
            try {
                using resource = { [Symbol.dispose]() { console.log("dispose", n); @ n++; } };
                /*next*/
            } finally { console.log("finally", n); }
            """),
        new("early", """
            function* values() { try { yield n; yield 2; } finally { console.log("close", n); n++; } }
            loop: for (const item of values()) {
                try {
                    console.log(item);
                    /*next*/
                    break loop;
                } finally { console.log("leave", n); }
            }
            """),
    ];
}
