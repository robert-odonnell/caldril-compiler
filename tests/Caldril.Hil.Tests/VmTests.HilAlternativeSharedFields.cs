namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    private const string Boxes = """
        class Box<T> { item: T; constructor(item: T) { this.item = item; } }
        interface Event { box: Box<any> }
        function reset(b: Box<any>) { b.item = "x"; }
        function notify(f: (e: Event) => void, b: Box<number>) { f({ box: b }); }

        """;

    private const string Errors = """
        interface Problem { code: number | string }
        interface Core extends Problem { code: number }
        interface Context { onError: (p: Problem) => void }
        function run(c: Context) { const e: Core = { code: 3 }; c.onError(e); }
        function warn(c: Context) { const other: Problem = { code: 1 }; other.code = "old"; c.onError(other); }

        """;

    private const string Updates = """
        interface Options<T> { initialData: T }
        class Query<T> { options: Options<T>; constructor(item: T) { this.options = { initialData: item }; } }
        interface Event { query: Query<any>; type: "updated" }
        function reset(b: Query<any>) { b.options.initialData = "x"; }
        function notify(f: (e: Event) => void, b: Query<number>) { f({ query: b, type: "updated" }); }

        """;

    // spec: CMP-HIL-006(52)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesSharedEventKeepsTheOriginalReceiver(int level) => await CheckRewrite(level, Boxes + """
        notify(e => { console.log(e.box.item === undefined); }, new Box<number>(1));
        const s = new Box<string>("a");
        reset(s);
        console.log(s.item);
        """, "false\nx\n");

    // spec: CMP-HIL-006(52)
    [Fact]
    public async Task HilAlternativesSharedWritesIgnoreUnrelatedReceivers() => await CheckRewrite(4, """
        class Box<T> { constructor(public item: T) {} }
        function reset(b: Box<any>) { b.item = "x"; }
        function size(b: Box<any>) { console.log(b.item === undefined); }
        const n = new Box<number>(1); size(n);
        const s = new Box<string>("a"); reset(s); console.log(s.item);
        """, "false\nx\n");

    // spec: CMP-HIL-006(52)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesSharedWritesFitEachOriginalField(int level) => await CheckRewrite(level, """
        class Box<T> { item: T; constructor(item: T) { this.item = item; } }
        function setText(b: Box<any>) { const alias = b; alias.item = "done"; }
        function setNumber(b: Box<any>) { b.item = 42; }
        const s = new Box<string>("old");
        const n = new Box<number>(0);
        setText(s); setNumber(n);
        console.log(s.item, n.item);
        """, "done 42\n");

    // spec: CMP-HIL-006(52)
    [Fact]
    public async Task HilAlternativesSharedFieldsFollowNestedReadsAndWrites() => await CheckRewrite(4, Updates + """
        notify(e => { console.log(e.type, e.query.options.initialData === undefined); }, new Query<number>(1));
        const s = new Query<string>("a");
        reset(s);
        console.log(s.options.initialData);
        """, "updated false\nx\n");

    // spec: CMP-HIL-006(52)
    [Fact]
    public async Task HilAlternativesSharedFieldsAcceptKnownCallbacks() => await CheckRewrite(4, Errors + """
        const c: Context = { onError: p => { console.log(String(p.code)); } };
        run(c);
        warn(c);
        """, "3\nold\n");

    // spec: CMP-HIL-006(52)
    [Fact]
    public async Task HilAlternativesSharedFieldsCheckLiteralWrites() => await CheckRewrite(4, """
        interface State { state: "on" | "off" }
        interface Loose { state: string }
        function patch(x: Loose) { x.state = "on"; }
        const s: State = { state: "off" };
        patch(s);
        console.log(s.state);
        """, "on\n");

    // spec: CMP-HIL-006(52)
    [Theory]
    [InlineData("reset(new Box<number>(1));")]
    [InlineData("notify(e => { e.box.item = 'wrong'; }, new Box<number>(1));")]
    [InlineData("notify(e => { const a = e.box; a.item = 'wrong'; }, new Box<number>(1));")]
    [InlineData("notify(e => console.log(e.box.item), new Box<number>(1)); notify(e => { e.box.item = 'wrong'; }, new Box<number>(2));")]
    [InlineData("const keep:Event[] = []; notify(e => { keep.push(e); }, new Box<number>(1));")]
    [InlineData("const keep:Box<any>[] = []; notify(e => { keep.push(e.box); }, new Box<number>(1));")]
    [InlineData("function bad(v:Box<any>) { const f = () => { v.item = 'wrong'; }; f(); } bad(new Box<number>(1));")]
    [InlineData("export { notify }; notify(e => console.log(e.box.item === undefined), new Box<number>(1));")]
    public void HilAlternativesSharedFieldsRejectUnknownCallsEscapesAndWrites(string body) =>
        RefusesSharedView(4, Boxes + body);

    // spec: CMP-HIL-006(52)
    [Theory]
    [InlineData("notify(e => { e.query.options.initialData = 'wrong'; }, new Query<number>(1));")]
    [InlineData("const kept:Options<any>[] = []; notify(e => { kept.push(e.query.options); }, new Query<number>(1));")]
    public void HilAlternativesSharedFieldsRejectAccessToNestedAliases(string body) =>
        RefusesSharedView(4, Updates + body);

    // spec: CMP-HIL-006(52)
    [Theory]
    [InlineData("c.onError = p => { p.code = 'wrong'; }; run(c);")]
    [InlineData("function change(x:Context) { x.onError = p => {p.code = 'wrong';}; } change(c); run(c);")]
    [InlineData("const held: Context[] = []; held.push(c); run(c);")]
    [InlineData("const other:Context = {onError: p => {p.code = 'bad';}}; run(c); run(other);")]
    [InlineData("export {run}; run(c);")]
    public void HilAlternativesSharedFieldsRequireAllHandlers(string body) =>
        RefusesSharedView(4, Errors + "const c:Context = { onError: p => { console.log(String(p.code)); } }; " + body);

    // spec: CMP-HIL-006(52)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void HilAlternativesSharedWritesDoNotCorruptTheOriginal(int level)
    {
        RefusesSharedView(level, """
            interface Named { name: string }
            interface Loose { name: string | number }
            function set(w: Loose) { w.name = 1; }
            const n: Named = { name: "a" }; set(n); console.log(n.name.length);
            """);
        RefusesSharedView(level, """
            interface S { id: string; state: "on" | "off" }
            interface Any { id: string; state: string }
            const list: Any[] = [];
            function add(x: Any) { list.push(x); }
            const s: S = { id: "1", state: "on" };
            add(s);
            for (const x of list) x.state = "other";
            console.log(s.state);
            """);
    }

    // spec: CMP-HIL-006(51,52). A value allowed by a constraint can
    // still be outside the type chosen by a particular caller.
    [Theory]
    [InlineData("class Box<T>{ constructor(public item:T){} } function set(x:Box<any>){x.item='wrong';} function f<T extends string|number>(v:Box<T>){set(v);} f(new Box<number>(1));")]
    [InlineData("interface Box<T>{item:T} function f<T extends number|string>(v:Box<T>){const l:Box<any>=v;l.item='no';}const s:Box<number>={item:1}; f(s);")]
    [InlineData("interface Q {item:`hi ${string}`} interface Any {item:any} export const q:Q={item:'hi a'}; const l:Any=q; l.item='wrong';")]
    [InlineData("interface Q {item:`hi ${string}`, n:number} interface W {item:string} function f(a:W[]){const x=a.pop();if(x)x.item='wrong';} const xs:Q[]=[{item:'hi a',n:1}]; f(xs);")]
    [InlineData("interface B<T>{outer:T} interface W{outer:{item:any}}function set(v:W){v.outer.item='no';}function run<T extends {item:string|number}>(p:B<T>){set(p);} run({outer:{item:1}});")]
    public void HilAlternativesSharedFieldsKeepRefinements(string source) => RefusesSharedView(4, source);

    // spec: CMP-HIL-006(51,52)
    [Fact]
    public void HilAlternativesSharedFieldsRejectWritingThroughAPoppedConstraint() => RefusesSharedView(4, """
        interface Box<T> { item: T; tag: string }
        interface W { item: string | number }
        function modify(w: W[]) {
            const n = w.pop();
            if (n !== undefined) n.item = "oops";
        }
        function run<T extends string | number>(w: Box<T>[]) { modify(w); }
        const b: Box<number> = { item: 1, tag: "a" };
        run([b]);
        console.log(b.item);
        """);

    // spec: CMP-HIL-006(49,52)
    [Fact]
    public async Task HilAlternativesSharedFieldsPrivateMapHasNoTypedAlias() => await CheckRewrite(4, """
        interface Q { item: `hi ${string}` }
        interface Any { item: any }
        const q: Q = { item: "hi a" };
        const alias: Any = q;
        alias.item = "changed";
        console.log(q.item);
        """, "changed\n");

    // spec: CMP-HIL-006(52)
    [Fact]
    public async Task HilAlternativesSharedFieldsCanKeepARequiredMember() => await CheckRewrite(4, """
        interface Has { n: number }
        interface Maybe { n?: number }
        function set(b: Maybe) { b.n = 2; }
        const h: Has = { n: 1 };
        set(h);
        console.log(h.n);
        """, "2\n");

    // spec: CMP-HIL-006(52)
    [Theory]
    [InlineData("b.n = undefined;")]
    [InlineData("delete b.n;")]
    public void HilAlternativesSharedFieldsKeepRequiredMembersRequired(string change)
    {
        var result = Rewritten(4, $$"""
            interface Has { n: number }
            interface Maybe { n?: number }
            function remove(b: Maybe) { {{change}} }
            const h: Has = { n: 1 };
            remove(h);
            console.log(h.n);
            """);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile);
    }
}
