namespace Caldril.Hil.Combine;

internal sealed partial record Block
{
    private static IEnumerable<Block> Library()
    {
        foreach (var name in new[] { "Math.min", "Error", "String", "Promise.resolve", "console.log" })
            yield return new("name-" + name, $"const f = {name}; console.log(f.name, f.length);");
        foreach (var name in new[] { "Number", "String" })
            yield return new("empty-" + name, $$"""
                function invoke(f: () => unknown) { console.log(f()); }
                const convert = {{name}};
                console.log(convert()); invoke(convert);
                """);
        yield return new("omitted", """
            function trim(end?: number, pad?: string) {
                console.log([1, n].slice(0, end).join(), "abc".slice(0, end), "a".padStart(2, pad));
            }
            trim();
            """);
        yield return new("splice", """
            const a = [n,n];
            console.log(a.lastIndexOf(n, undefined), a.toSpliced(0, undefined).length, a.splice(0, undefined).length);
            """);
        yield return new("match", """
            const match = /(?<letter>a)(b)?/.exec("aa")!;
            const alias: string[] = match;
            alias[0] = "z";
            console.log(alias === match, Object.is(alias, match), match[0], match.groups?.letter, match.index);
            """);
        yield return new("regexp", """
            const re = /a/g;
            const open: unknown = re;
            console.log(open, RegExp(re) === re, RegExp(re, undefined) === re, new RegExp(re, undefined).flags);
            console.log("bab".split(re, undefined).join());
            """);
        yield return new("uri", """
            try { console.log(encodeURI(String.fromCharCode(0xd800))); }
            catch (e) { if (e instanceof Error) console.log(e.name, e.message); }
            """);
        yield return new("bigint", """
            for (const width of [1.9, -1, -0.2, n, NaN, Infinity]) {
                try { console.log(BigInt.asUintN(width, -1n)); }
                catch (e) { if (e instanceof Error) console.log(e.name, e.message); }
            }
            """);
        yield return new("offset", """
            const a = new Uint8Array([3,n,2,1]);
            const b = new Uint8Array(a.buffer, 1, 2);
            b[1]++;
            const view: unknown = b;
            console.log(view, a.join(), JSON.stringify(b));
            n = b[0];
            """);
        yield return new("date", """
            const date = new Date(n * 1000);
            const value: unknown = date;
            console.log(date, value, JSON.stringify({ date }));
            """);
        yield return new("error", """
            class Failure extends Error { status = n; }
            const error = new Failure("read");
            console.log(error, Object.keys(error).join(), JSON.stringify(error));
            """);
        yield return new("json", """
            class Box { toJSON(key: string) { console.log("json", key); @ return n++; } }
            console.log(JSON.stringify({ first: new Box(), next: new Box() }));
            """);
        yield return new("entries", """
            const m = new Map<string,number>([["key", n]]);
            console.log(Object.keys(m).join(), Object.values(m), Object.entries(m), "clear" in m, { ...m }, JSON.stringify(m));
            """);
        yield return new("display", """
            function fallback(input?: object) { return input ?? {}; }
            console.log(fallback({ n }), new Error("bad"), JSON.stringify({ pending: Promise.resolve(n) }));
            """);
    }
}
