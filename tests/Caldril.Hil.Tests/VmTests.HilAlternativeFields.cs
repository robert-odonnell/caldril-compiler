using Caldril.Diagnostics;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-006(48)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesFieldsSeeTheActualInput(int level)
    {
        const string source = """
            interface Base { id: number }
            interface Named extends Base { name: string }
            function show(a: Base) {
                const x = a as Named;
                const y = x;
                console.log(x === a, y.id + 1, x.name, typeof y.name, Object.keys(x).join());
            }
            const withName = {id:1, name:"one"};
            const other = {id:2, name:4};
            show(withName); show(other); show({id:3}); show(withName);
            """;
        await CheckRewrite(level, source,
            "true 2 one string id,name\ntrue 3 4 number id,name\ntrue 4 undefined undefined id\ntrue 2 one string id,name\n");
    }

    // spec: CMP-HIL-006(48)
    [Fact]
    public async Task HilAlternativesFieldsProveEachRequiredRead()
    {
        const string source = """
            interface Base { id: number }
            interface Named extends Base { name: string, tag: string }
            function size(a: Base) { const x = a as Named; return x.id + x.name.length; }
            export function id(a: Base) { return (a as Named).id + 1; }
            const first = {id:2, name:"hello"};
            const second = {name:"x", id:8};
            console.log(size(first), size(second), id({id:5}));
            """;
        await CheckRewrite(4, source, "7 9 6\n");
    }

    // spec: CMP-HIL-006(49)
    [Fact]
    public async Task HilAlternativesFieldsUseTheOriginalWritableSlot()
    {
        const string source = """
            interface Loose { n: number | string }
            export function set(a: {n:number}, next: number) {
                const x: Loose = a;
                const alias = x;
                alias.n = next;
                console.log(a.n + 1, alias.n, a === x);
            }
            const a = {n:2};
            set(a, 9);
            console.log(a.n);
            """;
        await CheckRewrite(4, source, "10 9 true\n9\n");
    }

    // spec: CMP-HIL-006(48,49)
    [Theory]
    [InlineData("export function f(a:{id:number}){return (a as {id:number,name:string}).name.length;}")]
    [InlineData("function f(a:{id:number}){return (a as {id:number,name:string}).name.length;} f({id:2});")]
    [InlineData("function f(a:{id:number}){return (a as {id:number,name:string}).name.length;} const x={id:1,name:2};f(x);")]
    [InlineData("export function f(a:{n:number}){const x:{n:number|string}=a; x.n='no';}")]
    [InlineData("export function f(a:{n:number}){const x:{n:number|string}=a; return x;}")]
    [InlineData("export function f(a:{n:1}){const x:{n:number}=a; x.n=2;}")]
    [InlineData("export function f(a:{readonly n:number}){const x:{n:number}=a; x.n=2;}")]
    public void HilAlternativesFieldsKeepUnverifiedUses(string source)
    {
        var result = Rewritten(4, source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile);
    }

    // spec: CMP-HIL-006(22,49)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesFieldsPrivateArgumentsHaveOneIdentity(int level)
    {
        const string source = """
            interface Base { n: number }
            interface Loose { n: string | number }
            function write(a: Base, value: string) {
                const orig = a;
                const w: Loose = orig;
                console.log(a.n, w === a);
                w.n = value;
                console.log(typeof orig.n, w.n, a.n);
            }
            const first = { n: 1 };
            write(first, "A");
            write({n:2}, "B");
            """;
        await CheckRewrite(level, source, "1 true\nstring A A\n2 true\nstring B B\n");
    }

    // spec: CMP-HIL-006(49)
    [Theory]
    [InlineData("const a = {n:2}; write(a); console.log(a.n);")]
    [InlineData("const a = {n:2}; for (let i=0; i<2; ++i) write(a);")]
    [InlineData("const a = {n:2}; write(a); write(a);")]
    [InlineData("const a = {n:2}; const b = a; write(a); console.log(b.n);")]
    [InlineData("const a = {n:2}; const f = write; f(a);")]
    public void HilAlternativesFieldsDoNotCopySharedParameters(string calls)
    {
        var result = Rewritten(4, """
            function write(a:{n:number}) {
                const w: { n:string|number } = a;
                w.n = "x";
                console.log(a.n);
            }
            """ + calls);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile);
    }

    // spec: CMP-HIL-006(46,47,48)
    [Fact]
    public async Task HilAlternativesFieldsFollowAllIncomingCalls()
    {
        const string source = """
            interface Base { id: number }
            interface Named extends Base { name: string }
            function size(a: Base) { return (a as Named).name.length; }
            function pass(a: Base) { const alias = a; return size(alias); }
            function outer(a: Base) { return pass(a); }
            const item = { id: 1, name: "alpha" };
            console.log(outer(item), outer(item));
            const second = { id: 2, name: "beta", extra: true };
            console.log(pass(second));
            """;
        await CheckRewrite(4, source, "5 5\n4\n");
    }

    // spec: CMP-HIL-006(46,47,48,49)
    [Fact]
    public async Task HilAlternativesFieldsCopiesHoldShallowReferences()
    {
        const string source = """
            function copy(a: {id:number}) { return {...a}; }
            function forward(a: {id:number}) { return copy(a); }
            const child = {n:3};
            const original = {id:2, name:"two", child, codes:[3,4]};
            const a = forward(original);
            original.id = 5;
            const b = forward(original);
            console.log(a.id, b.id, Object.keys(a).join(), Object.keys(b).join());
            console.log(a === b);
            """;
        await CheckRewrite(4, source, "2 5 id,name,child,codes id,name,child,codes\nfalse\n");
    }

    // spec: CMP-HIL-006(46,48)
    [Theory]
    [InlineData("const b={id:2, name:4}; next(b);")]
    [InlineData("const b={id:2, get name(){return 'two';}}; next(b);")]
    [InlineData("const escaped=next; escaped(a);")]
    [InlineData("function leak(x:{id:number}){return x;} leak(a);")]
    [InlineData("export { next };")]
    public void HilAlternativesFieldsCheckEveryEdge(string more)
    {
        var result = Rewritten(4, """
            interface Base {id:number}
            interface Named extends Base {name:string}
            function size(a: Base) { return (a as Named).name.length; }
            function next(a: Base) { return size(a); }
            const a={id:1,name:"one"}; next(a);
            """ + more);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile);
    }

    // spec: CMP-HIL-006(47,48). A declared destination can occur after
    // an inferred binding or on the caller side of the return edge.
    [Theory]
    [InlineData("function copy(p:R):P { const t={...p}; const alias=t; return alias; } console.log(copy(h).b);")]
    [InlineData("function copy(p:R) { return {...p}; } const t:P=copy(h); console.log(t.b);")]
    [InlineData("function send(x:R):P {return x;} function copy(p:R) {return send({...p});} console.log(copy(h).b);")]
    [InlineData("function copy(p:R):P { const t={...p}; const x:P=t; return x; } console.log(copy(h).b);")]
    [InlineData("function copy(p:R):P|undefined {return {...p};} console.log(copy(h)?.b);")]
    [InlineData("function copy(p:R):R|{a:number,b:string} {return {...p};} const v=copy(h); if ('b' in v) console.log(v.b.length);")]
    [InlineData("function copy(p:R):P {return { ...p, a: 5 };} console.log(copy(h).b);")]
    public void HilAlternativesHiddenFieldsFollowDestinations(string body)
    {
        const string types = "interface R {a:number} interface P {a:number, b?:string} const h={a:1,b:5}; ";
        var result = Rewritten(4, types + body);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile);
    }

    // spec: CMP-HIL-006(47,48)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesHiddenFieldsFollowCompatibleReturns(int level)
    {
        const string source = """
            interface R {a:number}
            interface P {a:number, readonly b?:string}
            function copy(p:R):P { const result = {...p}; const alias = result; return alias; }
            const h = {a:1, b:"five", c:5};
            const v = copy(h);
            console.log(v.b === undefined ? -1 : v.b.length, Object.keys(v).join());
            """;
        await CheckRewrite(level, source, "4 a,b,c\n");
    }

    // spec: CMP-HIL-006(47,48,49)
    [Theory]
    [InlineData("function g(p:R):P {const c={...p}; const d=c; return d;} const bad={a:1,b:5}; const t=g(bad);")]
    [InlineData("function g(p:R) {const c={...p}; return c;} const t:P=g(h);")]
    [InlineData("function g(p:R) {return {...p};} const t:P=g(h);")]
    [InlineData("function keep(x:R){return x;} function g(p:R):P{const c={...p}; keep(c); return c;} const t=g(h);")]
    [InlineData("function g(p:R):P{const c={...p}; const get=()=>c; return c;} const t=g(h);")]
    [InlineData("function g(p:R):P{const c={...p}; const d=c; c.a=2; return d;} const t=g(h);")]
    [InlineData("function g(p:R):P{const c={...p}; const box={c}; return c;} const t=g(h);")]
    public void HilAlternativesHiddenFieldsRequireAPrivateReturn(string body)
    {
        const string setup = "interface R {a:number} interface P {a:number,b?:string} const h={a:1,b:'five'}; ";
        var result = Rewritten(4, setup + body);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile);
    }
}
