using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// Conditions, presence checks and the stricter rules for selecting a value.
public sealed class TruthinessTests
{
    private const string Node = "class N { constructor(public v: number, public next: N | null = null) {} go(): string { return `go ${this.v}`; } }\n";

    private static Task Prints(string source, params string[] lines) => PrintsAt(Toolchain.Level3.Value, source, lines);

    private static async Task PrintsAt(TypeScriptLevel level, string source, params string[] lines)
    {
        var run = await Toolchain.RunAtLevelAsync(level, source);
        Assert.Equal("", run.StandardError);
        Assert.Equal(string.Join("\n", lines) + "\n", run.StandardOutput);
    }

    [Fact]
    public Task CountsTextAndOptionalBooleansHavePlainTests() => PrintsAt(Toolchain.Level2.Value, """
        function show(xs: number[], text: string, flag?: boolean) {
            const set = new Set(xs);
            const map = new Map<string, number>();
            if (text) map.set(text, 1);
            console.log(!!xs.length, !!set.size, !!map.size, !text, flag ? 1 : 0);
            if (xs.length && text && flag) console.log("all");
        }
        show([], "");
        show([0], "0", false);
        show([1], "yes", true);
        console.log(["", "a"].filter(x => x).join(), [[1], []].filter(x => x.length).length);
        const texts = ["", " ", "a"];
        console.log(texts.filter(s => s && s.trim()).join(), texts.filter(s => s.trim() || s.length).length);
        """, "false false false true 0", "true true true false 0", "true true true false 1", "all", "a 1", "a 2");

    [Fact]
    public Task EveryConditionTestsPresence() => Prints(Node + """
        function f(n?: N) {
            if (n) console.log("if"); else console.log("else");
            console.log(n ? "yes" : "no", !n, !!n);
            let k = n;
            while (k) { console.log(k.v); k = k.next ?? undefined; }
            for (let i = n; i; i = undefined) console.log("for");
            do { k = undefined; } while (k);
        }
        f(); f(new N(1, new N(0)));
        const always = new N(3);
        if (always) console.log("always"); console.log(!always, always ? 1 : 2);
        type Mode = "on" | "off";
        const mode = (m?: Mode, yes?: true) => (m ? m : "none") + (yes ? "!" : "");
        console.log(mode(), mode("off", true));
        """, "else", "no true false", "if", "yes false true", "1", "0", "for", "always", "false 1", "none off!");

    // The value is the operand JavaScript selects, 0, -0 and NaN included, never the test's.
    [Fact]
    public Task LogicalOperatorsGiveTheSelectedOperand() => Prints(Node + """
        const and = (n?: N) => n && n.v;
        const zero = and(new N(-0)), nan = and(new N(NaN));
        console.log(and() === undefined, zero !== undefined && Object.is(zero, -0), nan !== undefined && Number.isNaN(nan));
        const or = (n?: N) => (n || new N(9)).v;
        console.log(or(), or(new N(0)));
        const chain = (flag: boolean, n: N | null) => flag && n && n.v;
        console.log(chain(false, new N(1)), chain(true, null), chain(true, new N(0)));
        const either = (flag: boolean, n: N | null) => (flag && n || new N(7)).v;
        console.log(either(false, new N(1)), either(true, null), either(true, new N(2)));
        const list = (xs?: number[]) => { const ys = xs || []; ys.push(1); return ys.length; };
        console.log(list(), list([5]), ("ab".match(/\d/g) || []).length);
        const call = (g?: (x: number) => number) => (g || (x => x * 2))(4);
        console.log(call(), call(x => x));
        const generic = <T extends object>(t: T | undefined, d: T): T => t || d;
        console.log(generic(undefined, { a: 1 }).a);
        """, "true true true", "9 0", "false null 0", "7 7 2", "1 2 0", "8 4", "1");

    [Fact]
    public Task AnOperandIsEvaluatedOnceAndTheRightOnlyWhenSelected() => Prints(Node + """
        let calls = 0;
        const get = (there: boolean): N | undefined => { calls++; return there ? new N(1) : undefined; };
        get(true) && get(false); console.log(calls); calls = 0;
        get(false) && get(true); console.log(calls); calls = 0;
        const a = get(true) || get(true); console.log(calls); calls = 0;
        const b = get(false) || get(false); console.log(calls, a !== undefined, b === undefined); calls = 0;
        if (!(get(true) && get(false)) || get(true)) console.log(calls);
        """, "2", "1", "1", "2 true true", "2");

    [Fact]
    public Task AnUnusedLogicalIsAStatement() => Prints(Node + """
        const run = (g?: () => void, quiet = false) => { g && g(); quiet || console.log("loud"); };
        run(); run(() => console.log("called"), true);
        """, "loud", "called");

    [Fact]
    public Task LogicalAssignmentStoresOnlyWhenItAssigns() => Prints(Node + """
        class Box { n?: N; flag = false; }
        let made = 0, reads = 0;
        const make = () => new N(++made);
        const box = new Box(), at = () => { reads++; return box; };
        at().n ||= make(); at().n ||= make(); console.log(box.n?.v, made, reads);
        at().n &&= make(); console.log(box.n?.v, made, reads);
        const empty = new Box(); empty.n &&= make(); console.log(empty.n === undefined, made);
        const flag = (b: Box) => b.flag; box.flag ||= true; console.log(flag(box));
        """, "1 1 2", "2 2 3", "true 2", "true");

    // The binding is tested as it is stored, though TypeScript still takes it as narrowed.
    [Fact]
    public Task AStaleNarrowingIsTestedAsItIs() => Prints(Node + """
        let n: N | null = new N(1);
        const clear = () => { n = null; };
        n = new N(2); clear();
        if (n) console.log("there"); else console.log("gone");
        """, "gone");

    [Fact]
    public Task AGuardedSpreadCopiesItsFieldsOrNothing() => Prints("""
        interface Options { a?: number; b: number }
        const f = (on: boolean): Options => ({ b: 1, ...(on && { a: 2 }) });
        const g = (o?: { a: number }) => ({ b: 1, ...(o && { a: o.a }) });
        console.log(f(true).a, f(false).a, f(false).b, g({ a: 3 }).a, g().a);
        """, "2 undefined 1 3 undefined");

    // The spelled-out test answers as JavaScript's truthiness does, a shadowed Number notwithstanding.
    [Fact]
    public Task TheSuggestedTestIsJavaScripts() => Prints("""
        function f(n?: number, s?: string, b?: boolean) {
            const Number = 1;
            const number = (n !== undefined && n !== 0 && n === n) ? n : -1;
            const text = (s !== undefined && s !== "") ? s : "none";
            return `${number} ${text} ${b === true} ${Number}`;
        }
        console.log(f()); console.log(f(0, "", false)); console.log(f(NaN)); console.log(f(-0)); console.log(f(2, "x", true));
        """, "-1 none false 1", "-1 none false 1", "-1 none false 1", "-1 none false 1", "2 x true 1");

    [Theory]
    [InlineData("function f(x?: string) { if (x) return 1; return 0; } console.log(f(''), f('a'), f());", "0 1 0")]
    [InlineData("function f(x: string | null) { return !x; } console.log(f(''), f(null), f('x'));", "true true false")]
    [InlineData("function f(x?: number) { return x && x + 1; } console.log(f(0), f(1), f(NaN), f());", "0 2 NaN undefined")]
    [InlineData("function f(x?: number) { x ||= 5; return x; } console.log(f(0), f(3), f());", "5 3 5")]
    [InlineData("function f(x?: boolean) { return x || true; } console.log(f(false), f(true), f());", "true true true")]
    [InlineData("function f(x: string) { return x && 1; } console.log(f('').toString().length, f('a'));", "0 1")]
    [InlineData("function f(x: { length: number }) { return !x.length; } console.log(f({length: 0}), f({length: 1}));", "true false")]
    [InlineData("function f(n: number) { return ['a'].filter(s => s && n); } console.log(f(0).length, f(1).length);", "0 1")]
    [InlineData("function f(x?: bigint) { return x ? 1 : 2; } console.log(f(0n), f(1n), f());", "2 1 2")]
    [InlineData("function f(x: string | number | null | undefined) { return x ? 1 : 2; } console.log(f(''), f(0), f(NaN), f(null), f(undefined), f('x'));", "2 2 2 2 2 1")]
    [InlineData("function f(on: boolean, y: { a: number }) { const x = on && y; return x ? 1 : 2; } console.log(f(false, {a:1}), f(true, {a:1}));", "2 1")]
    [InlineData("function f<T>(x: T | undefined) { return x ? 1 : 2; } console.log(f(''), f(0), f(undefined), f(1));", "2 2 2 1")]
    [InlineData("function f(x: 0 | 1) { return x ? 1 : 2; } console.log(f(0), f(1));", "2 1")]
    [InlineData("function f(g?: () => void) { return [g && g()]; } console.log(f().length, f(() => {})[0] === undefined);", "1 true")]
    [InlineData("function f<T extends object | undefined>(t: T) { return t && 5; } console.log(f(undefined), f({}));", "undefined 5")]
    public async Task ConditionsAndJoinsUseJavaScriptTruth(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task ADefaultOnANumberReplacesZeroToo()
    {
        const string source = "function f(x?: number) { return x || 5; } console.log(f(0), f(1), f(NaN), f());";
        foreach (var level in new[] { Toolchain.Level2, Toolchain.Level3 })
        {
            var run = await Toolchain.RunAtLevelAsync(level.Value, source);
            Assert.Equal((0, "5 1 5 5\n"), (run.ExitCode, run.StandardOutput));
        }
    }

    [Fact]
    public async Task TruthOfAnyIsRefusedFromLevelTwo()
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, "function f(x: any) { const y = x || 1; }");
        Assert.Null(result.Image);
        Assert.Equal("Testing the truth of an `any` value is not in Caldril at level 2. Narrow the value and test the result explicitly.",
            Assert.Single(result.Diagnostics.Items).Message);
    }

    // spec: CMP-HIL-005(4). A condition can test the actual value.
    [Theory]
    [InlineData("if (lists['x']) console.log('bad'); if (!lists.x) console.log('a'); console.log(rows[5] ? 1 : 2, !rows[-1], !!lists['x']);", "a\n2 true false\n")]
    [InlineData("for (const id of ['t', 'f', 'x']) console.log(!seen[id], seen[id] || false, seen[id] || seen['q'] || id === 'f');", "false true true\ntrue false true\ntrue false false\n")]
    [InlineData("let i = 0; while (flags[i]) i++; do { i++; } while (flags[i]); for (let j = 0; flags[j]; j++) i += 10; console.log(i);", "12\n")]
    [InlineData("console.log((lists['x'] || [7]).join(), (lists['x'] || lists['y'] || [8]).join(), (rows[5] || [1, 2]).length);", "7 8 2\n")]
    [InlineData("if (lists['x'] && lists['x'].length > 0) console.log('bad'); if (seen['x'] || lists['x']) console.log('bad'); lists['x'] && console.log('bad'); console.log('ok');", "ok\n")]
    [InlineData("console.log((lists['x'] && lists['x'].length > 0) || false, ((seen['x'] && rows[0]) || [1, 2, 3]).length);", "false 3\n")]
    [InlineData("if (lists['x']) console.log(1); else if (lists['x']) console.log(2); else if (!lists['x']) console.log(3);", "3\n")]
    [InlineData("let calls = 0; const key = () => { calls++; return 'x'; }; if (lists[key()]) calls = 9; console.log((lists[key()] || []).length, calls);", "0 2\n")]
    [InlineData("async function f() { if (seen['x'] || await Promise.resolve(false)) return 1; return (rows[5] || await Promise.resolve([4]))[0]; } console.log(await f());", "4\n")]
    [InlineData("const read = (k: string) => seen[k]; lists['x'] ||= [1]; seen['x'] ||= true; seen['f'] ||= true; seen['q'] &&= true; console.log(lists['x'].length, read('x'), Object.keys(seen).join(), read('f'));", "1 true t,f,x true\n")]
    [InlineData("const v: number[] | null = lists['x'] ?? null; if (v) console.log('bad'); console.log(!v, (v || [1, 2]).length);", "true 2\n")]
    public async Task AConditionTestsTheRead(string source, string expected)
    {
        var result = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, ReadsThatFindNothing + source);
        Assert.Equal(expected, result.StandardOutput);
    }

    // The body of an arrow written as the predicate is a condition.
    [Theory]
    [InlineData("console.log(keys.filter(k => seen[k]).join(), keys.some(k => seen[k]), keys.every(k => seen[k]), keys.find(k => seen[k]), keys.findIndex(k => seen[k]), keys.findLast(k => seen[k]));", "t true false t 1 t\n")]
    [InlineData("lists['t'] = []; console.log(keys.filter(k => lists[k]).join(), keys.filter(k => !lists[k]).join(), keys.filter(k => k !== 'f' && lists[k]).join(), keys.filter(k => seen[k] || lists[k]).join());", "t x,f t t\n")]
    [InlineData("const count = <T,>(xs: T[], m: Record<string, T[]>) => xs.filter(x => m['t']).length; console.log(count([1], {}), count([1], { t: [] }), [0, 1].filter(i => rows[i]).join());", "0 1 0\n")]
    public async Task APredicatesBodyTestsTheRead(string source, string expected)
    {
        var result = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, ReadsThatFindNothing + "const keys = ['x', 't', 'f']; " + source);
        Assert.Equal(expected, result.StandardOutput);
    }

    // `r[k] && x` gives undefined to a place that is declared to hold it.
    [Theory]
    [InlineData("const v: number | undefined = lists['x'] && lists['x'].length; console.log(v === undefined, v ?? 5);", "true 5\n")]
    [InlineData("const f = (k: string): number[] | undefined => lists[k] && rows[0]; console.log(f('x') === undefined); lists['x'] = []; console.log(f('x') === undefined);", "true\nfalse\n")]
    [InlineData("const v: boolean | undefined = seen['x'] && true; const w: boolean | undefined = seen['f'] && true; console.log(v, w);", "undefined false\n")]
    [InlineData("const o: { n: number | undefined } = { n: lists['x'] && lists['y'] && lists['y'].length }; console.log(o.n);", "undefined\n")]
    public async Task ADeclaredPlaceTakesTheAbsentLeft(string source, string expected)
    {
        var result = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, ReadsThatFindNothing + source);
        Assert.Equal(expected, result.StandardOutput);
    }

    [Fact]
    public Task ATestedReadOfAMissingElementIsAbsent() => Prints(Node + """
        const d: Record<string, N> = { a: new N(1) };
        const xs = [new N(5)];
        const [a, z] = ["a", "z"];
        if (d[z]) console.log("there"); else console.log("missing");
        console.log(!d[z], !!d.a, d[z] ? 1 : 2, xs[3] ? 1 : 2, !xs[-1], !xs[0.5]);
        console.log((d[z] || new N(7)).v, (d[a] || new N(7)).v, (d[z] || d[a]).v, (d[z] || d.y || xs[4] || new N(8)).v);
        console.log(((d[z] && d[z].next) || new N(3)).v, d[z] && d[z].v > 0 ? "yes" : "no", d[a] && d[a].v > 0 && !d[z] ? "yes" : "no");
        const grid = [[true], [false, true]];
        const at = (y: number, x: number) => grid[y] && x < grid[y].length && grid[y][x] ? "#" : ".";
        console.log(at(0, 0), at(1, 1), at(1, 0), at(5, 0), at(0, 9));
        const found = (k: string): N | undefined => d[z] && d[k];
        console.log(found("a") === undefined);
        d[z] ||= new N(9);
        d[a] ||= new N(10);
        d.q &&= new N(11);
        console.log(Object.keys(d).join());
        console.log(d[z].v, d[a].v);
        let n = 0;
        while (xs[n]) n++;
        for (let i = 0; xs[i]; i++) n += 10;
        console.log(n);
        """, "missing", "true true 2 2 true true", "7 1 1 8", "3 no yes", "# # . . .", "true", "a,z", "9 1", "11");

    // `&&` gives the operand's own null or undefined, and `||` what stands on its right.
    [Fact]
    public Task TheOperandsOwnAbsentValueIsKept() => Prints(Node + """
        const and = (n: N | null | undefined) => n && n.v;
        console.log(and(null), and(undefined), and(null) === null, and(undefined) === undefined, typeof and(null));
        const next = (n: N | null) => n && n.next;
        console.log(next(null) === null, next(new N(1)) === null);
        const or = (n: N | undefined, m: N | null) => n || m;
        console.log(or(undefined, null) === null);
        const mixed = (flag: boolean, n: N | null | undefined) => flag && n;
        console.log(mixed(false, null) === false, mixed(true, null) === null, mixed(true, undefined) === undefined);
        let kept: N | null | undefined = null;
        kept &&= new N(2);
        console.log(kept === null);
        const generic = <T extends object>(t: T | null | undefined) => t && "x";
        console.log(generic(null), generic(undefined));
        """, "null undefined true true object", "true true", "true", "true true true", "true", "null undefined");

    // The absent value would come out of an expression whose type has none.
    [Theory]
    [InlineData("const v = lists['x'] && lists['x'].length; console.log(v);", "TypeMismatch", "KeyPresent")]
    [InlineData("const v = rows[5] && rows[5].length; console.log(v);", "InvalidArray", "InRange")]
    [InlineData("const v: boolean = flags[0] && seen['x']; console.log(v);", "TypeMismatch", "KeyPresent")]
    [InlineData("const v: number | null = lists['x'] && lists['x'].length; console.log(v);", "TypeMismatch", "KeyPresent")]
    [InlineData("const v = (lists['x'] &&= [1]); console.log(v.length);", "TypeMismatch", "KeyPresent")]
    [InlineData("rows[5] ||= [2]; console.log(rows.length);", "InvalidArray", "NoHoles")]
    [InlineData("console.log(['x'].filter(k => { return seen[k]; }).length);", "TypeMismatch", "KeyPresent")]
    [InlineData("const has = (k: string) => seen[k]; console.log(['x'].filter(has).length);", "TypeMismatch", "KeyPresent")]
    public async Task AReadUsedAsTheValueStillTraps(string source, string trap, string message)
    {
        var result = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, ReadsThatFindNothing + source, expectedTrap: trap);
        Assert.Contains("trap " + trap, result.StandardError);
        Assert.Contains(message, result.StandardError);
    }

    // The test found nothing, and TypeScript gives the second read the type 'never': the read is there all the same.
    [Fact]
    public Task AReadThatATestFoundEmptyIsReadAgain() => Prints(ReadsThatFindNothing + "const f = (): number[] => { if (!lists['x']) return lists['x'] || [1]; return []; }; console.log(f().length);", "1");

    private const string ReadsThatFindNothing =
        "const lists: Record<string, number[]> = {}; const rows: number[][] = [[1]]; const flags: boolean[] = [true]; const seen: Record<string, boolean> = { t: true, f: false }; ";

    // `cache[key] && use()` as a value traps at a missing element before the test, so a test written for it says so.
    [Theory]
    [InlineData("const xs = [[1]]; if (xs[5]) console.log(1);", false)]
    [InlineData("const d: { [key: string]: number[] } = {}; const xs = d['a'] || []; console.log(xs.length);", false)]
    [InlineData("const xs = [[1]]; const n = xs[5] && xs[5].length; console.log(n);", true)]
    [InlineData("const d: { [key: string]: number[] } = {}; const n = d['a'] && d['a'].length; console.log(n);", true)]
    [InlineData("const xs = [[1]]; if (xs.at(5)) console.log(1);", false)]
    public async Task AMissingElementUsedAsTheValueWarns(string source, bool warns)
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.True(result.Succeeded);
        Assert.Equal(warns, result.Diagnostics.Items.Any(static d => d.Code == DiagnosticCode.IndexFallbackWarning));
    }
}
