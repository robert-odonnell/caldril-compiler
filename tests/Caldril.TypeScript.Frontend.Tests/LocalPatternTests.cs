namespace Caldril.TypeScript.Frontend.Tests;

public sealed class LocalPatternTests
{
    // Void return evaluates the call before returning.
    [Fact]
    public async Task VoidForwarding()
    {
        await Check("""
            function done(): void { console.log("done"); }
            function forward(): void { return done(); }
            forward();
            """, "done\n",
            """function done(): void {} function f(): number { return done(); }""", "not assignable");
    }

    // String += evaluates the target once and prints the selected member.
    [Fact]
    public async Task PrintableAppend()
    {
        await Check("""
            function add(value: number | string | undefined): void {
                const target = ["x"];
                let i = 0;
                target[i++] += value;
                console.log(`${target[0]} ${i}`);
            }
            add(undefined);
            add(7);
            """, "xundefined 1\nx7 1\n",
            """let s = ""; s += { x: 1 };""", "Implicitly converting an object to text or a number is not in Caldril at level 4.");
    }

    // Optional chaining skips arguments on an absent receiver.
    [Fact]
    public async Task OptionalNumberMethod()
    {
        await Check("""
            let calls = 0;
            function digits(): number { calls++; return 1; }
            function format(n?: number): void {
                console.log(`${n?.toFixed(digits())} ${calls}`);
            }
            format();
            format(2);
            """, "undefined 0\n2.0 1\n",
            """function f(n?: number) { return n?.toFixed("1"); }""", "not assignable");
    }

    // Named object assignments interleave reads and writes.
    [Fact]
    public async Task ObjectAssignment()
    {
        await Check("""
            let x = 0;
            let rest = { c: 0 };
            const o = { a: 2, b: 3, c: 4 };
            ({ a: o.b, b: x, ...rest } = o);
            console.log(x, rest.c);
            """, "2 4\n",
            """const x = 1; ({x} = {x: 2});""", "constant");
    }

    // A pattern assignment returns the original RHS.
    [Fact]
    public async Task AssignmentResult()
    {
        await Check("""
            const a: [number, string] = [3, "ok"];
            let n = 0;
            let text = "";
            const result = ([n, text] = a);
            console.log(result === a, n, text);
            """, "true 3 ok\n",
            """let n = 0; const bad: string = ([n] = [1]);""", "not assignable");
    }

    // A field target writes through the checked mutable view.
    [Fact]
    public async Task ShapeTarget()
    {
        await Check("""
            interface Cell { n: number }
            function set(cell: Cell): void { [cell.n] = [9]; }
            const cell = { n: 0 };
            set(cell);
            console.log(cell.n);
            """, "9\n",
            """function f(c: { readonly n: number }) { [c.n] = [9]; }""", "read-only");
    }

    // A missing or absent position selects its default before conversion.
    [Fact]
    public async Task ArrayAssignmentDefault()
    {
        await Check("""
            function pick(xs: (number | undefined)[]) {
                let n = 0;
                [n = 7] = xs;
                console.log(n);
            }
            pick([undefined]);
            pick([2]);
            """, "7\n2\n",
            """let n = 0; [n = "x"] = [undefined];""", "not assignable");
    }

    // Each loop turn assigns the current object to the head.
    [Fact]
    public async Task ObjectLoopTarget()
    {
        await Check("""
            let n = 0;
            for ({n} of [{n: 3}, {n: 4}]) console.log(n);
            """, "3\n4\n",
            """const n = 0; for ({n} of [{n: 2}]) {}""", "constant");
    }

    // Map and Set assignment heads store the current live entry.
    [Fact]
    public async Task CollectionLoopTarget()
    {
        await Check("""
            let k = "";
            let v = 0;
            const m = new Map<string, number>();
            m.set("x", 3);
            for ([k, v] of m) console.log(`${k} ${v}`);
            for (v of new Set<number>([4])) console.log(v);
            """, "x 3\n4\n",
            """let n = 0; for (n of new Set<string>()) {}""", "not assignable");
    }

    // A whole nested default is evaluated only on absence.
    [Fact]
    public async Task WholePatternDefault()
    {
        await Check("""
            let calls = 0;
            function fallback(): { q: number } { calls++; return { q: 8 }; }
            function pick(o: { p?: { q: number } }) {
                const { p: { q } = fallback() } = o;
                console.log(q, calls);
            }
            pick({});
            pick({ p: { q: 3 } });
            """, "8 1\n3 1\n",
            """function f(o: {p?: {q: number}}) { const {p: {q} = 1} = o; console.log(q); }""", "does not exist");
    }

    // String patterns consume one Unicode code point per position.
    [Fact]
    public async Task StringPattern()
    {
        await Check("""
            const [a, b, ...tail] = "a🚀xy";
            console.log(`${a} ${b} ${tail.join("")}`);
            """, "a 🚀 xy\n",
            """const [n]: number[] = "abc";""", "Type 'string' is not assignable to type 'number[]'.");
    }

    // A Map entry exposes its two typed positions to defaults and rest.
    [Fact]
    public async Task MapEntryPattern()
    {
        await Check("""
            const m = new Map<string, number | undefined>();
            m.set("a", undefined);
            for (const [k, v = 2] of m) console.log(`${k} ${v}`);
            for (const [k, ...rest] of m) console.log(rest.length);
            for (const { 0: key, length } of m) console.log(`${key} ${length}`);
            """, "a 2\n1\na 2\n",
            """const m = new Map<string, number>(); for (const [k,v,w] of m) {}""", "Tuple type '[string, number]' of length '2' has no element at index '2'.");
    }

    // Rest copies the remaining fields of the selected tagged arm.
    [Fact]
    public async Task TaggedRest()
    {
        await Check("""
            type U = { k: "a", x: number } | { k: "b", y: string };
            function show(u: U) {
                const { k, ...r } = u;
                if ("x" in r) console.log(`${k} ${r.x}`);
                else console.log(`${k} ${r.y}`);
            }
            show({ k: "a", x: 3 });
            show({ k: "b", y: "s" });
            """, "a 3\nb s\n",
            """function f(u: {a:number} | {b:number} | {c:number} | {d:number} | {e:number}) { const {...r} = u; }""", "Copying properties missing from the declared type is not in Caldril at level 4.");
    }

    // Empty object rest produces a fresh zero-field object.
    [Fact]
    public async Task EmptyRest()
    {
        await Check("""
            const o = { x: 1 };
            const { x, ...a } = o;
            const { x: y, ...b } = o;
            console.log(a === b, x, y);
            """, "false 1 1\n",
            """const {x,...r} = {x:1}; console.log(r.x);""", "does not exist");
    }

    private static async Task Check(string source, string expected, string invalid, string diagnostic)
    {
        var result = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal(expected, result.StandardOutput.Replace("\r\n", "\n"));
        var rejected = await Toolchain.CompileAsync(invalid);
        Assert.False(rejected.Succeeded);
        Assert.Contains(diagnostic, string.Join("\n", rejected.Diagnostics.Items.Where(item => item.IsError)
            .Select(item => item.Message)), StringComparison.OrdinalIgnoreCase);
    }
}
