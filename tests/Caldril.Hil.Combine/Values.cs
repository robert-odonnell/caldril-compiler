namespace Caldril.Hil.Combine;

internal sealed record Value(string Name, string Type, string Expression, string Read = "x", string Prelude = "",
    string? Write = null, string? Call = null, string? Iterate = null, string? Copy = null)
{
    private const string Base = "class Base { n = 3; read() { log('read'); return this.n; } }";
    private const string Derived = Base + "\nclass Child extends Base { override read() { log('child'); return super.read() + 1; } }";

    internal static readonly Value[] All =
    [
        new("number", "number", "3"),
        new("text", "string", "'az'", "x.length", Call: "x.toUpperCase()", Iterate: "x"),
        new("boolean", "boolean", "false"),
        new("null", "null", "null"),
        new("undefined", "undefined", "undefined"),
        new("bigint", "bigint", "37n", "x + 1n", Call: "x.toString()"),
        new("symbol", "symbol", "Symbol('s')", "x.description"),
        new("object", "{ n: number; label: string }", "{ n: 2, label: 'a' }", "x.n", Write: "x.n++",
            Copy: "console.log({ ...x })"),
        new("instance", "Base", "new Base()", "x.n", Base, "x.n++", "x.read()", Copy: "console.log({ ...x })"),
        new("subclass", "Base", "new Child()", "x.n", Derived, "x.n++", "x.read()", Copy: "console.log({ ...x })"),
        new("array", "number[]", "[3,1,2]", "x[0]", Write: "x[0]++", Call: "x.join()", Iterate: "x", Copy: "console.log(x.slice())"),
        new("tuple", "[number,string]", "[2,'t']", "x[1]", Write: "x[1] += 'q'", Iterate: "x", Copy: "console.log([...x])"),
        new("typed", "Uint8Array", "new Uint8Array([2,1,3])", "x[0]", Write: "x[0]++", Call: "x.join()", Iterate: "x",
            Copy: "const view = x.subarray(0, 1); log('change'); view[0]++; console.log(x[0])"),
        new("map", "Map<string,number>", "new Map<string,number>([['z',2],['a',1]])", "x.get('z')",
            Write: "x.set('z', 4)", Call: "x.has('a')", Iterate: "x.values()", Copy: "console.log([...x.keys()])"),
        new("set", "Set<number>", "new Set([3,1])", "x.size", Write: "x.add(4)", Call: "x.has(1)", Iterate: "x",
            Copy: "console.log([...x])"),
        new("function", "(a:number) => number", "twice", "x.length",
            "function twice(a:number) { log('call'); return a*2; }", Call: "x(3)"),
        new("closure", "(a:number) => number", "counter(2)", "x.length",
            "function counter(n:number) { return (a:number) => { log('increment'); return n += a; }; }", Call: "x(1), x(2)"),
        new("generator", "Generator<number,void,unknown>", "items()", "x.next().value",
            "function* items() { log('one'); yield 1; log('two'); yield 2; }", Call: "x.next().done", Iterate: "x"),
        new("promise", "Promise<number>", "Promise.resolve(3)", "await x", Call: "await x.then(n => { log('then'); return n+1; })"),
        new("error", "Error", "new Error('bad')", "x.message", Write: "x.message = 'ok'", Call: "x.toString()"),
        new("dictionary", "Record<string,number>", "{ z:3, a:1 }", "x.z", Write: "x.z++", Iterate: "Object.keys(x)",
            Copy: "console.log({ ...x })"),
        new("union", "number | string", "choose(1)", "typeof x === 'number' ? x+1 : x.length",
            "function choose(n:number): number | string { log('choose'); return n ? 'ab' : 7; }"),
        new("generic", "Box<number>", "box(3)", "x.item",
            "interface Box<T> { item: T }\nfunction box<T>(item:T): Box<T> { log('box'); return { item }; }", "x.item++"),
    ];
}
