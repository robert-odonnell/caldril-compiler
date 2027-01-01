namespace Caldril.TypeScript.Frontend.Tests;

// `{ m: undefined }` for `m?()`: the method reads as undefined.
public sealed class UndefinedMethodTests
{
    // spec: CMP-OWNERSHIP-003(1), CMP-OWNERSHIP-003(2)
    [Theory]
    [InlineData("interface O { m?(): number }\nconst o: O = { m: undefined };\nconsole.log(o.m === undefined);", "true\n")]
    // A value that may be undefined.
    [InlineData("""
        interface O { a: number; m?(): number }
        function f(o: O): number { return o.m?.() ?? o.a; }
        console.log(f({ a: 1, m: undefined }), f({ a: 1, m: () => 4 }), f({ a: 1 }), f({ a: 1, m() { return 7; } }));
        const g: (() => number) | undefined = Math.max(1, 2) > 1 ? () => 9 : undefined;
        console.log(f({ a: 1, m: g }));
        """, "1 4 1 7\n9\n")]
    // Evaluation order, a presence test, a shorthand and a spread.
    [InlineData("""
        interface O { a: number; m?(): number; p?: () => number }
        let log = "";
        function note(s: string): undefined { log += s; return undefined; }
        const o: O = { a: 1, m: note("x"), p: undefined };
        console.log(o.m === undefined, o.p === undefined, "m" in o, o.m?.() ?? "none", typeof o.m, log);
        const full: O = { a: 1, m: () => 5 };
        console.log("m" in full, full.m!(), typeof full.m);
        const m = undefined;
        const s: O = { ...{ a: 3 }, m };
        console.log(s.a, s.m === undefined);
        const twice: O = { ...{ a: 3 }, m: () => 8 };
        console.log(twice.m?.());
        """, "true true true none undefined x\ntrue 5 function\n3 true\n8\n")]
    // A generic method.
    [InlineData("""
        interface G { id?<T>(x: T): T; n: number }
        const g: G = { id: undefined, n: 1 };
        console.log(g.id === undefined, g.id?.(3) ?? "none");
        const h: G = { id<T>(x: T): T { return x; }, n: 1 };
        console.log(h.id?.(3) ?? "none", h.id === undefined);
        """, "true none\n3 false\n")]
    // Adapted functions, in generic code too.
    [InlineData("""
        interface C<T> { v: T; m?(x: T, y: number): T; w?(x: T): void }
        function make<T>(v: T, f: ((x: T) => T) | undefined): C<T> { return { v, m: f, w: undefined }; }
        const a = make(2, x => x + 1), b = make("s", undefined), c = make("q", x => x + "!");
        console.log(a.m?.(4, 0), b.m?.("z", 0), c.m?.("z", 0), a.w === undefined);
        function pick(on: boolean): { m?(a: number, b: number): number | string } { return { m: on ? (a: number) => a * 2 : undefined }; }
        console.log(pick(true).m?.(4, 1), pick(false).m?.(4, 1), pick(false).m === undefined);
        """, "5 undefined z! true\n8 undefined true\n")]
    // Present, whatever it holds, as an optional property is; a class has only the methods it implements.
    [InlineData("""
        interface O { n: number; m?(): number }
        class K implements O { n = 1; m() { return 3; } }
        class L implements O { n = 1; declare m?: () => number; }
        const none: (() => number) | undefined = Math.max(1, 2) > 5 ? () => 9 : undefined;
        const os: O[] = [{ n: 2, m: undefined }, { n: 3 }, { n: 4, m: () => 6 }, { n: 5, m: none }, new K(), new L()];
        console.log(os.map(o => "m" in o).join(), os.map(o => o.m === undefined).join());
        interface P { m?(): number; p?: number }
        const p: P = { m: undefined }, q: P = { p: undefined };
        console.log("m" in p, "p" in p, "m" in q, "p" in q);
        function has(x: O | { other: string }): boolean { return "m" in x; }
        console.log(has({ n: 1, m: undefined }), has({ n: 1 }), has({ other: "" }));
        """, "true,false,true,true,true,false true,true,false,true,false,true\ntrue false false true\ntrue false false\n")]
    // Beside classes, and called through a stored view.
    [InlineData("""
        interface O { n: number; m?(): number }
        const o: O = { n: 5, m() { return this.n; } };
        console.log(o.m?.());
        class K implements O { n = 1; m() { return 3; } }
        class L implements O { n = 1; declare m?: () => number; }
        const os: O[] = [new K(), new L(), { n: 2, m: undefined }, { n: 3 }, { n: 4, m: () => 6 }];
        console.log(os.map(x => x.m ? x.m() : -1).join(","));
        class Box { constructor(public opts: { on?(e: string): void }) {} fire(e: string) { this.opts.on?.(e); } }
        new Box({ on: undefined }).fire("a"); new Box({ on: e => console.log(e) }).fire("b");
        """, "5\n3,-1,-1,-1,6\nb\n")]
    public async Task AnOptionalMethodCanBeWrittenAsUndefined(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected, run.StandardOutput);
        Assert.Equal(0, run.ExitCode);
    }
}
