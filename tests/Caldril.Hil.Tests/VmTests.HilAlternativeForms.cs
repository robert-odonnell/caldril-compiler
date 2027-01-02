using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-006(41)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesNewComparisons(int level)
    {
        const string source = """
            function equal(a: string | number | null, b: string | number | undefined) {
                console.log(a == b, a != b);
            }
            equal("01", "1");
            equal("01", 1);
            equal(0, "");
            equal(null, undefined);
            equal(null, 0);
            equal("", undefined);
            equal(NaN, NaN);
            function one(a: number | string) { return a == 1; }
            console.log(one("1"), one(0));
            function same(a: object | null, b: object | undefined) { console.log(a == b, a != b); }
            const value = { x: 1 };
            same(value, value);
            same(value, { x: 1 });
            same(null, undefined);
            const a = [1]; const b = a; const c = [1];
            console.log(a == b, a != c);
            """;
        await CheckRewrite(level, source,
            "false true\ntrue false\ntrue false\ntrue false\nfalse true\nfalse true\nfalse true\ntrue false\ntrue false\nfalse true\ntrue false\ntrue true\n");
    }

    // spec: CMP-HIL-006(41)
    [Fact]
    public async Task HilAlternativesNewComparisonEvaluatesBothSidesOnce()
    {
        const string source = """
            function pick(side: string, value: number | boolean | string | undefined) {
                console.log(side); return value;
            }
            console.log(pick("left", "01") == pick("right", true));
            console.log(pick("left", undefined) != pick("right", 0));
            """;
        await CheckRewrite(4, source, "left\nright\ntrue\nleft\nright\ntrue\n");
    }

    // spec: CMP-HIL-006(42)
    [Theory]
    [InlineData("var a = 1, b = 2; var { c } = { c: 3 }; var [d] = [4]; console.log(a, b, c, d);", "1 2 3 4\n")]
    [InlineData("var a: number; a = 4; console.log(a);", "4\n")]
    [InlineData("{ var x = 1; } console.log(x);", "1\n")]
    [InlineData("var x = 1; var x = 2; console.log(x);", "2\n")]
    [InlineData("for (var i=0; i<2; i++) { const f = () => i; console.log(f()); }", "0\n1\n")]
    [InlineData("for(var {a} of [{a:1},{a:2}])console.log(a);", "1\n2\n")]
    [InlineData("async function* g(){yield 1} for await(var x of g())console.log(x);", "1\n")]
    public async Task HilAlternativesNewLocals(string source, string expected) =>
        await CheckRewrite(4, source, expected);

    // spec: CMP-HIL-006(42)
    [Theory]
    [InlineData("for(var i=0;i<3;i++) fs.push(()=>i);", "3,3,3\n")]
    [InlineData("for(let i=0;i<3;i++){var x=i;fs.push(()=>x)}", "2,2,2\n")]
    [InlineData("for(var x of [1,2,3])fs.push(()=>x);", "3,3,3\n")]
    [InlineData("function f(){for(var {a} of [{a:1},{a:2}])fs.push(()=>a)} f();", "2,2\n")]
    public async Task HilAlternativesNewSharedLocals(string source, string expected) =>
        await CheckRewrite(3, "const fs:(()=>number)[]=[];" + source + "console.log(fs.map(f=>f()).join());", expected);

    // spec: CMP-HIL-006(43)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesNewKeyLoops(int level)
    {
        const string source = """
            function total(dict: Record<string, number>) {
                var sum = 0, count = 0;
                for (var k in dict) { sum += dict[k]; count++; }
                console.log(sum, count);
            }
            const obj = { z: 3, 23: 4, b: 5, 1: 2 };
            for (let name in obj) console.log(name);
            total(obj);
            total({});
            function items() { console.log("once"); return [5, 6]; }
            for (const i in items()) console.log(i, typeof i);
            const xs = [3, 2, 1];
            for (const j in xs) console.log(j, xs[j]);
            """;
        await CheckRewrite(level, source, "1\n23\nz\nb\n14 4\n0 0\nonce\n0 string\n1 string\n0 3\n1 2\n2 1\n");
    }

    // spec: CMP-HIL-006(22,43)
    [Fact]
    public async Task HilAlternativesNewDeletedKeysDoNotReachTheLoopBinding()
    {
        const string source = """
            function collect() {
                const bag: Record<string, number> = { first: 4, second: 2, last: 6 };
                const alias = bag;
                let key = "empty";
                for (key in bag) {
                    console.log(key, bag[key]);
                    delete alias.second;
                    delete alias.last;
                    bag.added = 7;
                }
                console.log(key, Object.keys(alias).join());
            }
            collect();
            """;
        await CheckRewrite(4, source, "first 4\nfirst first,added\n");
    }

    // spec: CMP-HIL-006(42,43)
    [Fact]
    public async Task HilAlternativesNewKeyLoopsKeepSharedAndPerTurnCaptures()
    {
        const string source = """
            const shared: (() => string)[] = [], fresh: (() => string)[] = [];
            const obj = { a: 1, b: 2, c: 3 };
            for (var name in obj) shared.push(() => name);
            for (const key in obj) fresh.push(() => key);
            console.log(shared.map(f => f()).join(), fresh.map(f => f()).join());
            const a = [1, 2, 3];
            for (const key in a) { console.log(key); a.pop(); }
            """;
        await CheckRewrite(4, source, "c,c,c a,b,c\n0\n1\n");
    }

    // spec: CMP-HIL-006(40,42)
    [Fact]
    public async Task HilAlternativesNewNestedCountersAtLevelTwo()
    {
        const string source = """
            outer: for (var i = 0; i < 3; i++) {
                for (var j = 0; j < 3; j++) { if (j === 1) continue outer; if (i === 2) break outer; }
            }
            console.log(i, j);
            """;
        await CheckRewrite(2, source, "2 0\n");
    }

    // spec: CMP-HIL-006(42)
    [Fact]
    public async Task HilAlternativesNewLocalsKeepInitializerOrderAndOneDeclaration()
    {
        const string source = """
            function f(choose: boolean) {
                let i = 0;
                if (choose) { var count = ++i; } else { var count = i++; }
                console.log(count, i);
                var count: number;
                console.log(count, i);
            }
            f(true); f(false);
            """;
        var recording = new HilRecording();
        var app = ImageOf(Rewritten(4, source, recording));
        var method = recording.Program!.Modules[^1].Functions.Single(f => f.Name == "f");
        var declaration = Assert.Single(Program.Walk(method.Body),
            op => op is { Kind: OpKind.Declare, Variable.Name: "count" });
        Assert.Equal(VariableKind.Let, declaration.Variable!.Kind);
        Assert.Contains(declaration, method.Body);
        Assert.Equal(2, Program.Walk(method.Body).Count(op => op.Kind == OpKind.Store && op.Variable == declaration.Variable));
        await CheckLinkedOutput(app, "1 1\n1 1\n0 1\n0 1\n");
    }

    // spec: CMP-HIL-006(44)
    [Fact]
    public async Task HilAlternativesNewObservationsKeepMissingValues()
    {
        const string source = """
            function show(items: number[], dict: Record<string, number>, start: number) {
                let i = start;
                const first = items[i++];
                const other = dict["other"];
                console.log(first, other, i);
                console.log(items[i++], dict["present"], i);
            }
            show([3, 4], { present: 7 }, 0);
            show([], { present: 0, other: 5 }, -1);
            """;
        await CheckRewrite(4, source, "3 undefined 1\n4 7 2\nundefined 5 0\nundefined 0 1\n");
    }

    // spec: CMP-HIL-006(44)
    [Fact]
    public async Task HilAlternativesNewAssertionAliasesPreserveActualValues()
    {
        const string source = """
            function show(value?: string) {
                const alias = value!;
                console.log(alias, typeof alias);
            }
            function field(value?: { n: number }) {
                const saved = value!;
                console.log("before");
                try { console.log(saved.n); } catch { console.log("caught"); }
            }
            show(); show("hello");
            field(); field({ n: 7 });
            """;
        await CheckRewrite(4, source, "undefined undefined\nhello string\nbefore\ncaught\nbefore\n7\n");
    }

    // spec: CMP-HIL-006(45)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task HilAlternativesNewArgumentsCountSuppliedValues(int level)
    {
        const string source = """
            function show(a: string, b?: string) {
                console.log(arguments.length, arguments[0], arguments[1]);
                return arguments.length;
            }
            function arg() { console.log("once"); return "z"; }
            console.log(show("a"), show("b", undefined), show("c", arg()));
            """;
        await CheckRewrite(level, source, "1 a undefined\n2 b undefined\nonce\n2 c z\n1 2 2\n");
    }

    // spec: CMP-HIL-006(44,45)
    [Theory]
    [InlineData("function f(a: number[]) { const x = a[5]; return x.toFixed(); }")]
    [InlineData("function f(o: Record<string,number>, k: string) { console.log(o[k]); }")]
    [InlineData("function f(x?: string) { const alias = x!; return alias; }")]
    [InlineData("export function f(x?: number) { return arguments.length; } f(1);")]
    [InlineData("function f(x?: number) { return arguments.length; } const g = f; console.log(g());")]
    [InlineData("function f(x: number) { x++; console.log(arguments[0]); } f(1);")]
    [InlineData("function f(x=2) { console.log(arguments[0]); } f();")]
    [InlineData("function f(x?: string) { console.log(arguments); } f();")]
    public void HilAlternativesNewUnprovedObservationsAndCallsStayRefused(string source)
    {
        var result = Rewritten(4, source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile);
    }

    // spec: CMP-HIL-006(46)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task HilAlternativesNewWritableViewsShareIdentity(int level)
    {
        const string source = """
            const first: { name: string; n: number } = { name: "Ada", n: 3 };
            const other: { name: string | number; n: number } = first;
            other.name = 42;
            first.n++;
            console.log(first === other, first.name, other.name, other.n);
            first.name = "Bob";
            console.log(first !== other, other.name);
            """;
        await CheckRewrite(level, source, "true 42 42 4\nfalse Bob\n");
    }

    // spec: CMP-HIL-006(46)
    [Theory]
    [InlineData("unknown")]
    [InlineData("any")]
    public async Task HilAlternativesNewLocalObjectEvidence(string type)
    {
        var source = $$"""
            const raw: {{type}} = { id: 3, title: "Ada", hidden: true };
            const item = raw as { id: number; title: string; extra?: string };
            const also = raw as { title: string; missing: number };
            console.log(item.id + 1, item.extra, also.missing, item.title.toUpperCase());
            console.log(Object.keys(also).join());
            """;
        await CheckRewrite(4, source, "4 undefined undefined ADA\nid,title,hidden\n");
    }

    // spec: CMP-HIL-006(47)
    [Fact]
    public async Task HilAlternativesNewSpreadsCopyHiddenFieldsInOrder()
    {
        const string source = """
            interface Shown { a: number; }
            const original = { a: 1, secret: "s" };
            const p: Shown = original;
            const one = { first: 2, ...p, last: 3 };
            const two = { ...p, a: 5 };
            one.a = 9;
            original.a = 7;
            console.log(one.a, two.a, original.a, one !== p);
            console.log(Object.keys(one).join(), Object.keys(two).join());
            """;
        await CheckRewrite(4, source, "9 5 7 true\nfirst,a,secret,last a,secret\n");
    }

    // spec: CMP-HIL-006(46,47)
    [Fact]
    public async Task HilAlternativesNewPrivateCallsRespectActualFields()
    {
        const string source = """
            interface Shown { a: number }
            function copy(x: Shown) {
                const obj = { ...x, added: "yes" };
                console.log(Object.keys(obj).join(), obj.a, obj.added);
            }
            function id(value: unknown) { return (value as { id: number }).id + 1; }
            const original = { a: 1, secret: "s" };
            copy(original);
            console.log(id({ id: 4 }), id({ id: 6, label: "ok" }));
            """;
        await CheckRewrite(4, source, "a,secret,added 1 yes\n5 7\n");
    }

    // spec: CMP-HIL-006(46,47)
    [Theory]
    [InlineData("export function g(x: unknown) { return (x as { id: number }).id + 1; }")]
    [InlineData("function g(x: unknown) { return (x as { id: number }).id + 1; } g({ id: 1 }); g({ id: 'no' });")]
    [InlineData("function g(x: unknown) { return (x as { id: number }).id + 1; } const a = { get id() { return 2; } }; g(a);")]
    [InlineData("const raw: unknown = { name: 2 }; console.log((raw as {name: string}).name.toUpperCase());")]
    [InlineData("const a = { x: 3 }; const b: {x: string | number} = a; b.x = 's'; console.log(a.x.toFixed());")]
    [InlineData("export function copy(x: {a: number}) { return { ...x, b: 2 }; }")]
    [InlineData("const a = { x: 1, get y() { return 2; } }; const b: {x: number} = a; console.log(Object.keys({ ...b }));")]
    public void HilAlternativesNewRecordProofStopsAtUnprovedInputs(string source)
    {
        var result = Rewritten(4, source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile);
    }

    // spec: CMP-HIL-006(41)
    [Fact]
    public async Task HilAlternativesNewOptionalComparisons()
    {
        const string source = """
            function compare(x: number | null | undefined, y: number | string | undefined) {
                console.log(x == y, x != y);
            }
            compare(null, undefined);
            compare(undefined, "0");
            compare(0, "");
            compare(0, "no");
            """;
        await CheckRewrite(4, source, "true false\nfalse true\ntrue false\nfalse true\n");
    }

    // spec: CMP-HIL-006(47)
    [Fact]
    public async Task HilAlternativesNewSpreadKeepsOverwrittenKeyPosition()
    {
        const string source = """
            const data = { x: 1, hidden: "actual" };
            const known: { x: number } = data;
            const result = { hidden: 42, ...known, end: true };
            console.log(result.hidden, Object.keys(result).join());
            """;
        await CheckRewrite(4, source, "actual hidden,x,end\n");
    }

    // spec: CMP-HIL-003(4), CMP-HIL-006(44)
    [Theory]
    [InlineData("function f(input: string): string { for (const c of input.split(\",\")) { const [a, b, o] = c.split(\"-\"); console.log(a, b === \"true\", o === \"undefined\" ? undefined : o); } return \"\"; } f(\"x-true-undefined,y-no-z\");", "x true undefined\ny false z\n")]
    public async Task HilAlternativesNewDestructuringKeepsBindingsInScope(string source, string expected) =>
        await CheckRewrite(4, source, expected);

    // spec: CMP-HIL-003(4), CMP-HIL-006(44)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesMissingBindingsAtEveryLevel(int level)
    {
        const string source = """
            function f(xs: string[]): boolean { const [flag] = xs; return flag === "true"; }
            function second(input: string) { const [, flag] = input.split(";"); return !flag || flag === "undefined"; }
            function numberFlag(xs: number[]) { const [, y] = xs; return y === 1; }
            console.log(f([]), f(["true"]), f(["false"]));
            console.log(second("a"), second("a;undefined"), second("a;b"), numberFlag([]), numberFlag([0, 1]));
            """;
        const string expected = "false true false\ntrue true false false true\n";
        await CheckLinkedOutput(ImageOf(AtLevel(level, source)), expected);
        const string branch = """
            function option(input: string) {
                const [, value] = input.split("-");
                console.log(value === "undefined" ? undefined : value);
            }
            option("a"); option("a-undefined"); option("a-yes");
            """;
        var recording = new HilRecording();
        var image = ImageOf(Rewritten(level, source + "\n" + branch, recording));
        var ops = recording.Program!.Modules[^1].Functions.SelectMany(f => Program.Walk(f.Body));
        Assert.Empty(ops.SelectMany(op => Bans.Refusals(op, level)));
        await CheckLinkedOutput(image, expected + "undefined\nundefined\nyes\n");
    }

    // spec: CMP-HIL-005(1,3), CMP-HIL-006(44)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesMissingBindingObservedByConsole(int level)
    {
        const string source = """
            function show(xs: string[]) {
                const [first, second] = xs;
                console.log(first, second === "skip" ? undefined : second);
            }
            show([]); show(["a"]); show(["b", "skip"]); show(["c", "kept"]);
            """;
        const string expected = "undefined undefined\na undefined\nb undefined\nc kept\n";
        var original = AtLevel(level, source);
        if (level < 4) await CheckLinkedOutput(ImageOf(original), expected);
        else Assert.Null(original.Image);
        await CheckLinkedOutput(ImageOf(Rewritten(level, source)), expected);
    }

    // spec: CMP-HIL-005(1,3), CMP-HIL-006(44)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesRequiredBindingsStillNeedAnItem(int level)
    {
        const string source = """
            function f(xs: string[]) { const [flag] = xs; return flag.toUpperCase(); }
            console.log(f([]));
            """;
        foreach (var result in new[] { AtLevel(level, source), Rewritten(level, source) })
        {
            if (level == 4) Assert.Null(result.Image);
            else await CheckLinkedOutput(ImageOf(result), "", expectedTrap: "InvalidArray");
        }
    }

    // spec: CMP-HIL-006(43)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesFreshAssignedKeys(int level)
    {
        const string source = """
            const base = { a: 1 };
            const alias = Object.assign({ b: 2 }, base);
            for (const k in alias) console.log(k);
            const data = { z: 4, 2: 8 };
            const more = Object.assign({ "5": 1, first: 1 }, data);
            const other = more;
            for (const k in other) console.log(k);
            for (const k in Object.assign({ a: 3, b: 4 }, { a: 1, c: 2 })) console.log(k);
            """;
        await CheckRewrite(level, source, "b\na\n2\n5\nfirst\nz\na\nb\nc\n");
    }

    // spec: CMP-HIL-006(46,47)
    [Fact]
    public async Task HilAlternativesNewPrivateEnumerationsUseActualKeys()
    {
        const string source = """
            interface Shown { p: number }
            function list(value: Shown) {
                console.log(Object.values(value).join(), Object.entries(value).length);
            }
            const a = { p: 1, more: 3 };
            const b = { extra: 2, p: 4, another: 5 };
            list(a); list(b);
            """;
        await CheckRewrite(4, source, "1,3 2\n2,4,5 3\n");
    }

    // spec: CMP-HIL-006(46,47)
    [Fact]
    public async Task HilAlternativesReturnedSpreadsKeepLastWriterAndFirstPosition()
    {
        const string source = """
            interface A { a: number }
            interface B { b: number }
            function merge(x: A, y: B) { return { first: "x", ...x, shared: 3, ...y, after: 7 }; }
            const x = { a: 1, shared: 8, left: true, 8: 5 };
            const y = { b: 2, shared: 6, a: 4, 3: 1 };
            const result = merge(x, y);
            console.log(result.a, result.b, result.shared, Object.keys(result).join());
            """;
        await CheckRewrite(4, source, "4 2 6 3,8,first,a,shared,left,b,after\n");
    }

    // spec: CMP-HIL-006(46,47)
    [Fact]
    public async Task HilAlternativesReturnedFreshAssignmentKeepsHiddenFields()
    {
        const string source = """
            function clone(x: { a: number }) { return Object.assign({}, x); }
            const a = { a: 1, hidden: "s" };
            const b = { b: 2, a: 3 };
            const left = clone(a);
            const right = clone(b);
            left.a = 9;
            console.log(left.a, a.a, Object.keys(left).join(), Object.keys(right).join());
            """;
        await CheckRewrite(4, source, "9 1 a,hidden b,a\n");
    }

    // spec: CMP-HIL-006(46,47)
    [Fact]
    public async Task HilAlternativesReturnedCopiesHaveSeparateStorage()
    {
        const string source = """
            function copy(x: {id: number}) { return { ...x, seen: x.id }; }
            const v = { id: 1, extra: 2 };
            const a = copy(v);
            const b = copy(v);
            a.id = 4;
            console.log(a.id, b.id, a.seen, v.id, a !== b, Object.keys(a).join());
            """;
        await CheckRewrite(4, source, "4 1 1 1 true id,extra,seen\n");
    }

    // spec: CMP-HIL-006(22,46,47)
    [Fact]
    public async Task HilAlternativesReturnedCopyAfterDeleteIsPlainData()
    {
        const string source = """
            function prune(x: { id:number, extra?:string }) { const clone = {...x}; delete clone.extra; return clone; }
            const first = { id: 4, extra: "remove", other: true };
            const changed = prune(first);
            console.log(first.extra, changed.id, changed.extra, Object.keys(changed).join());
            """;
        await CheckRewrite(4, source, "remove 4 undefined id,other\n");
    }

    // spec: CMP-HIL-006(22,46,47)
    [Theory]
    [InlineData("function copy(x:{a:number}) {return { n:3, ...x };} const a={a:1, n:'oops'}; console.log(copy(a).n.toFixed());")]
    [InlineData("function copy(x:{a:number}) {return { n:3, ...x };} const a={a:1, n:4}; const b={a:2,n:'oops'}; copy(a); copy(b);")]
    [InlineData("function copy(x:{a:number}) {return {...x};} const a={a:1, get b(){return 2;}}; console.log(Object.keys(copy(a)));")]
    [InlineData("export function copy(x:{a:number}) {return Object.assign({}, x);} copy({a:1});")]
    [InlineData("function copy(x:{a:number}) {return {...x};} const a={a:1}; const other=copy; console.log(other(a).a);")]
    [InlineData("function pass(x:{a:number}) {return x;} function copy(x:{a:number}) {return {...x};} const a={a:1}; pass(a); console.log(copy(a));")]
    [InlineData("function f(){const a:{x?:number}={x:1}; const get=()=>a; delete a.x; return get();} f();")]
    [InlineData("function f(){const a:{x?:number}={x:1}; try {return a;} finally {delete a.x;}} console.log(f().x);")]
    [InlineData("function f(){const a={x:1};const b:{x?:number}=a; delete b.x; return a;} console.log(f().x.toFixed());")]
    [InlineData("export function f(obj:{a:number}) { const x=Object.assign({b:2},obj); for(const k in x) console.log(k); }")]
    [InlineData("function f(x:{a:number}) {const c={...x}; return Object.values(c).map(v=>v.toFixed());} const a={a:1,s:'bad'}; f(a);")]
    [InlineData("function f(x:{a:number},y:{a:number}) { y.a=4; return {...x}; } const a={a:1}; f(a,a);")]
    public void HilAlternativesReturnedRecordsRejectUnprovedUses(string source)
    {
        var result = Rewritten(4, source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile);
    }

    // spec: CMP-HIL-006(21,47)
    [Fact]
    public void HilAlternativesNewShapeBudgetKeepsOnlyTheUnprovedCopies()
    {
        const string source = """
            interface Visible { id: number }
            export function external(x: Visible) { return { ...x }; }
            function local(x: Visible) { return { ...x }; }
            const data = { id: 1, hidden: 2 };
            local(data);
            console.log("a" == "a");
            """;
        var (program, analysis) = HilCompiler.Analyzed("App", [new("main.ts", source)], HilTests.Library.Value,
            null!, HilCompiler.Ordinary, static _ => true, TestContext.Current.CancellationToken);
        List<string> forced = [];
        foreach (var (function, op) in program.Ops)
        {
            if (op is not { Kind: OpKind.Object, Relies: Relies.AllShown, Result: { } result }) continue;
            op.Result = result with { Type = result.Type with { Shape = new(() =>
            {
                forced.Add(function.Name);
                throw new Caldril.Shapes.Pause(Caldril.Shapes.Pending.Budget, "The types keep growing.");
            }) } };
        }
        HilAlternatives.Rewrite(program, 4, "main.ts", analysis.Language, null, false);
        Assert.Equal(["local"], forced);
        Assert.Empty(Verifier.Check(program));
        Assert.Equal(2, program.Ops.Count(step => Bans.Refusals(step.Op, 4).Any(b => b.Name == "copying what the type does not show")));
        Assert.Contains(program.Ops, step => step.Op is { Kind: OpKind.Same, Name: "===" });
    }

    // spec: CMP-HIL-006(21,47). A hidden field is not of the copy's own
    // type. The place that takes the copy can name it, with another type.
    [Theory]
    [InlineData("function g(p: R): P { return { ...p }; } console.log(g(h).b);")]
    [InlineData("const g = (p: R): P => ({ ...p }); console.log(g(h).b);")]
    [InlineData("function g(p: R): P { const c: P = { ...p }; return c; } console.log(g(h).b);")]
    [InlineData("function use(x: P) { return x.b; } function g(p: R) { return use({ ...p }); } console.log(g(h));")]
    [InlineData("function g(p: R) { const l: P[] = [{ ...p }]; return l[0]?.b; } console.log(g(h));")]
    [InlineData("function g(p: R, k: boolean): P { return k ? { ...p } : { a: 2 }; } console.log(g(h, true).b);")]
    [InlineData("function g(p: R): P { const { a, ...r } = p; return { a, ...r }; } console.log(g(h).b);")]
    public void HilAlternativesHiddenFieldsMustFitWhereTheCopyGoes(string source) =>
        Assert.Null(Rewritten(4, "interface P { a: number; b?: string } interface R { a: number } const h = { a: 1, b: 5 }; " + source, null).Image);

    // spec: CMP-HIL-006(47)
    [Fact]
    public async Task HilAlternativesHiddenFieldsThatFitCanBeNamedByThePlace() => await CheckRewrite(4, """
        interface P { a: number; b?: string } interface R { a: number }
        function g(p: R): P { return { ...p }; }
        const h = { a: 1, b: "five", c: 2 };
        const t = g(h);
        console.log(t.b === undefined ? 0 : t.b.length, JSON.stringify(t));
        """, "4 {\"a\":1,\"b\":\"five\",\"c\":2}\n");

    // spec: CMP-HIL-006(22,47). The levels that allow the copy allow what is deleted from it.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesACopyCanLoseAFieldAtEveryLevel(int level) => await CheckRewrite(level, """
        interface P { a: number }
        function d(p: P) { const c: { a?: number } = { ...p }; delete c.a; return c; }
        const x = { q: 4, a: 1 };
        console.log(JSON.stringify(d(x)), x.a, "a" in d(x));
        """, "{\"q\":4} 1 false\n");

    private static async Task CheckRewrite(int level, string source, string expected)
    {
        Assert.Null(AtLevel(level, source).Image);
        var recording = new HilRecording();
        var image = ImageOf(Rewritten(level, source, recording));
        var ops = recording.Program!.Modules[^1].Functions.SelectMany(f => Program.Walk(f.Body)).ToArray();
        Assert.Empty(ops.SelectMany(op => Bans.Refusals(op, level)));
        await CheckLinkedOutput(image, expected);
    }
}
