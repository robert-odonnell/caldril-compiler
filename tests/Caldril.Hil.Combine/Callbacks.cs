namespace Caldril.Hil.Combine;

internal sealed partial record Block
{
    private static IEnumerable<Block> Callbacks()
    {
        foreach (var method in new[] { "find", "findIndex", "findLast", "findLastIndex" })
            yield return new(method, $$"""
                const a = [n, 2];
                console.log(a.{{method}}(v => { console.log("visit", v); a.pop(); @ return v === undefined; }));
                n += a.length;
                """);
        foreach (var method in new[] { "map", "forEach", "filter", "some", "every" })
            yield return new(method, $$"""
                const a = [n, 2];
                a.{{method}}(function(this: { step: number }, x) {
                    console.log("visit", x); a.push(x); @ n += this.step; return x;
                }, { step: 1 });
                console.log(a.join());
                """);
        foreach (var items in new[] { "[undefined, n]", "[3, n, 1]", "new Uint8Array([3,n,1])" })
            foreach (var method in new[] { "sort", "toSorted" })
                yield return new(method + (items[0] == 'n' ? "-typed" : items[1] == 'u' ? "-absent" : ""), $$"""
                    const a = {{items}};
                    const b = a.{{method}}((x,y) => { console.log(x, y); @ n++; return (x ?? 0) - (y ?? 0); });
                    console.log(a.join(), b.join());
                    """);
        yield return new("close", """
            function* stream() {
                try { console.log("start"); yield n; yield 2; }
                finally { console.log("closed"); n++; }
            }
            for (const v of stream()) { console.log(v); break; }
            """);
        yield return new("using", """
            outer: for (const i of [1, 2]) {
                try {
                    using resource = { [Symbol.dispose]() { console.log("dispose", i); @ n++; } };
                    if (i === 1) continue outer;
                    break outer;
                } finally { console.log("finally", i); }
            }
            """);
        yield return new("label", """
            outer: for (const x of [n, 2]) {
                try { for (const y of [1, 2]) { console.log(x, y); if (x === 2) break outer; continue outer; } }
                finally { console.log("finally"); n++; }
            }
            """);
        yield return new("then-get", """
            class Then { get then() { console.log("then"); @ return n; } }
            const x: object = new Then();
            const p = Promise.resolve(x);
            console.log("created", await p === x);
            """);
        yield return new("then-value", """
            const key: string = "then";
            const value: object = { [key]: (done: (x:number) => void) => { console.log("then"); @ done(n); } };
            console.log(typeof await Promise.resolve(value));
            """);
        yield return new("then-map", """
            const value: Record<string,unknown> = {};
            value["then"] = (done: (x:number) => void) => { console.log("then"); @ done(n); };
            console.log(typeof await Promise.resolve(value));
            """);
        yield return new("void", """
            const call: () => void = () => { console.log("handler"); @ return n + 1; };
            console.log(await Promise.resolve(n).then(call));
            """);
        yield return new("reaction", """
            const call: () => void = () => { console.log("resolve"); @ return Promise.resolve(n); };
            console.log(await Promise.reject("rejected").catch(call));
            """);
    }
}
