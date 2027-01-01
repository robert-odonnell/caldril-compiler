namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-006(12). The same object is writable through a result or callback parameter.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void SharedViewsResults(int level)
    {
        const string result = "const d:number[]=[1]; const f=():number[]=>d; const q:()=>(number|null)[]=f;";
        OutOfProfile(level, result + "q().push(null);", "original type");
        OutOfProfile(level, "const p=Promise.resolve([1]);const q:Promise<(number|null)[]>=p;(await q).push(null);", "original type");
        OutOfProfile(level, "const f=():Record<string,number> => ({});const q:()=>Record<string,number|null>=f; q()['x']=null;", "original type");
        const string promised = "const d=Promise.resolve<Record<string,number>>({a:7});const e:Promise<Record<string,number|null>>=d;";
        OutOfProfile(level, promised + "(await e)['x']=null;", "original type");
        OutOfProfile(level, promised + "e.then(v=>{v['x']=null});", "original type");
        ImageOf(AtLevel(level, promised + "console.log((await e).a??0,(await e)===(await d));"));
        const string field = "interface R{readonly amount:number} interface W{amount:number} const r:R={amount:2};";
        OutOfProfile(level, field + "const get:()=>W=()=>r;", "writable copy");
        OutOfProfile(level, field + "function get(ok:boolean):W|undefined{return ok?r:undefined}", "writable copy");
        if (level == 4)
            OutOfProfile(level, "const f=():Record<string,number> => ({});const q:()=>Record<string,number|null>=f;", "readonly view");
        ImageOf(AtLevel(level, "const d=[1];const f=()=>d;const q:()=>readonly (number|null)[]=f; console.log(q().length);"));
        ImageOf(AtLevel(level, "const p=Promise.resolve([1]);const q:Promise<readonly (number|null)[]>=p;"));
        ImageOf(AtLevel(level, "const d=[1]; const f=()=>d;const q:()=>number[]=f;q().push(2);"));
        ImageOf(AtLevel(level, "const f:()=>(number|string)[]=()=>[1];f().push('x');"));
        ImageOf(AtLevel(level, "const f=(ok:boolean):(number|string)[]=>ok?[1]:[2];f(true).push('x');"));
        OutOfProfile(level, "const d:Record<string,number[]>={}; const q:Record<string,(number|string)[]>=d;q.a?.push('q')", "original type");
        if (level == 4) OutOfProfile(level, result, "readonly view");
        else ImageOf(AtLevel(level, result));
    }

    // spec: CMP-HIL-006(12)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void SharedViewsCallbacks(int level)
    {
        OutOfProfile(level, """[{a:1}].forEach((n:{a:number|string})=>{n.a="q"});""", "original type");
        OutOfProfile(level, """const f=(n:{a:number|string})=>{n.a="q"}; [{a:1}].map(f);""", "original type");
        OutOfProfile(level, """new Map([["k",{a:1}]]).forEach((n:{a:number|string})=>{n.a="q"});""", "original type");
        OutOfProfile(level, """function g<T extends {a:number}>(xs:T[]){xs.forEach((n:{a:number|string})=>{n.a="q"})}""", "original type");
        OutOfProfile(level, "Promise.resolve({a:1}).then((n:{a:number|string})=>{n.a='q'})", "original type");
        OutOfProfile(level, "function apply(f:(n:{a:number})=>void){f({a:1})} apply((n:{a:number|string})=>{n.a='q'})", "original type");
        ImageOf(AtLevel(level, "const f=(n:{a:number|string})=>1; [{a:1}].map(f);"));
        ImageOf(AtLevel(level, "class P{a=1} [new P()].forEach((n:{a:number|string})=>{n.a;});"));
        ImageOf(AtLevel(level, "class P{a=1} class Q{a='q'} const xs:(P|Q)[]=[new P(),new Q()];xs.map((n:{a:number|string})=>n.a);"));
        ImageOf(AtLevel(level, "function g<T extends {a:number}>(xs:T[]){return xs.map((n:{a:number|string})=>1).length} g([{a:1}]);"));
        ImageOf(AtLevel(level, "new Map([['k',{a:1}]]).forEach((n:{a:number|string})=>{n.a;});"));
    }

    // spec: CMP-HIL-006(12). All possible callees must preserve the argument.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void SharedViewsUnionMethod(int level)
    {
        const string types = "class A{a(v:number[]){return v.length}} class B{a(v:(number|string)[]){";
        const string call = "return v.length}} function f(x:A|B,v:number[]){return x.a(v)}";
        OutOfProfile(level, types + "v.push('s');" + call, "original type");
        ImageOf(AtLevel(level, types + call));
        ImageOf(AtLevel(level, "class A{a(x:number[]){return 1}} class B{a(x:(number|string)[]){return 2}} function f(x:A|B){return x.a([1])}"));
    }

    // spec: CMP-HIL-006(13). An overload cannot promise narrower elements than the body writes.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void SharedViewsOverloads(int level)
    {
        const string f = "function f(xs:number[]):number;function f(xs:(number|string)[]):number{";
        OutOfProfile(level, f + "xs.push('q');return xs.length} const a=[1];f(a);", "every overload");
        OutOfProfile(level, f + "const a=xs;a[0]='q';return xs.length}", "every overload");
        OutOfProfile(level, "class A{x=1} class D extends A{y=2} class C{static update(xs:D[]):void;static update(xs:A[]):void{xs.push(new A())}}", "every overload");
        OutOfProfile(level, f + "function put(a:(number|string)[]){a.push('s')}put(xs);return xs.length}", "every overload");
        OutOfProfile(level, "class C{constructor(a:number[]);constructor(a:(number|string)[]){a.push('x')}}new C([1])", "every overload");
        ImageOf(AtLevel(level, f + "xs=[];xs.push('s');return xs.length}"));
        ImageOf(AtLevel(level, f + "return xs.length}"));
        ImageOf(AtLevel(level, f + "xs.push(2);return xs.length} f([1]);"));
        ImageOf(AtLevel(level, "function f(xs:string[]):number;function f(xs:(string|number)[]):number{return xs.length} console.log(f(['a']));"));
        ImageOf(AtLevel(level, "class X{a=1} class Y extends X{} function f(x:Y[]):number;function f(x:string):number;function f(x:X[]|string):number{return typeof x==='string'?0:x.length} console.log(f([new Y()]));const ys:Y[]=[new Y()];console.log(f(ys));"));
        ImageOf(AtLevel(level, "class C{constructor(a:number[]);constructor(a:string);constructor(a:(number|string)[]|string){}} new C([1]);"));
    }

    // spec: CMP-HIL-006(13)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void SharedViewsUnionWrite(int level)
    {
        const string members = "class A{v=1}class B{v='2'}function put(t:A|B,w:number|string){";
        OutOfProfile(level, members + "t.v=w}", "Narrow the receiver");
        OutOfProfile(level, members + "t['v']='s'}", "Narrow the receiver");
        OutOfProfile(level, "type A={x:number,a:number};type B={x:string,b:number};function set(u:A|B,v:number|string){u.x=v}", "Narrow the receiver");
        ImageOf(AtLevel(level, members + "if(t instanceof A)t.v=1;else t.v='s'}"));
        ImageOf(AtLevel(level, "class A{v=1;a=1}class B{v=2;b=1} function f(t:A|B){t.v=3}"));
        ImageOf(AtLevel(level, "function f(t:{v:number}|{v:number|string}){t.v=3}"));
        ImageOf(AtLevel(level, "class A{v=1;a=1} class B{v=2;b=1} const f=(u:A|B)=>{[u.v]=[3]};"));
        ImageOf(AtLevel(level, "function f(x:number[]|{length:number}):void{x.length=1}"));
        ImageOf(AtLevel(level, "class A{length=1} function f(u:A|number[]){u.length=0} f(new A())"));
        ImageOf(AtLevel(level, "class A{length:number=3} function f(x:number[]|A):void{x.length=0}"));
    }

    // spec: CMP-HIL-006(13). Spreading copies elements, while an alias keeps the same storage.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void SharedViewsEvolving(int level)
    {
        OutOfProfile(level, "const l=[];l.push(1);const f=()=>{l.push('s')};f();console.log(l.map(n=>n+1).join())", "explicit array type");
        OutOfProfile(level, "function f(){let x=[];x.push(5);let y=x;x.push('s');y.push(6)} f()", "explicit array type");
        OutOfProfile(level, "const list=[];list.push(1);const box={list};list.push('a');console.log(box)", "explicit array type");
        OutOfProfile(level, "const l=[];l.push(1);const f=()=>{l.push('s')};f()", "explicit array type");
        ImageOf(AtLevel(level, "const l=[];l.push(1);const f=()=>{l.push(2)};f()"));
        ImageOf(AtLevel(level, "const l=[];l.push(1);const copy=[...l];l.push('s');console.log(copy.join(),l.length)"));
        ImageOf(AtLevel(level, "const l=[];l.push(1);const alias=l;l.push(2);alias.push(3);"));
        ImageOf(AtLevel(level, "const l:(number|string)[]=[];l.push(1);const f=()=>{l.push('s')};f()"));
    }

    // spec: CMP-HIL-006(12)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void SharedViewsOptional(int level)
    {
        const string types = "interface Mid{c:number} interface Narrow{c:number;readonly a?:string} class Wide{c=1;readonly a:number=2;}";
        const string callback = "=[new Wide()];all.forEach((m:Narrow)=>console.log(m.a?.length))";
        OutOfProfile(level, types + "const all:(Mid|Narrow)[]" + callback, "Declare the optional member");
        OutOfProfile(level, types + "const all:Mid[]" + callback, "Declare the optional member");
        OutOfProfile(level, types + "function f(m:Mid|string):Narrow|undefined{return typeof m==='string'?undefined:m}", "Declare the optional member");
        ImageOf(AtLevel(level, "interface Mid{c:number;readonly a?:string} interface Narrow{c:number;readonly a?:string} class Wide{c=1;readonly a='q'} const all:Mid[]" + callback));
        ImageOf(AtLevel(level, "interface N{c:number;readonly a?:string} const all:N[]=[{c:1}];all.forEach((m:N)=>console.log(m.a))"));
    }

    // spec: CMP-HIL-006(13). Position-preserving operations and copies remain legal.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void SharedViewsTuple(int level)
    {
        const string pair = "const t:[string,number]=['a',1];";
        OutOfProfile(level, pair + "t.reverse()", "toReversed()");
        OutOfProfile(level, "const t:[number,string?]=[1]; t.reverse()", "toReversed()");
        OutOfProfile(level, pair + "t.sort(()=>0)", "toSorted()");
        OutOfProfile(level, pair + "t.fill(1)", "each position");
        OutOfProfile(level, pair + "t.copyWithin(0,1)", "each position");
        OutOfProfile(level, "function f(t:[string,...number[]],i:number){t[i]=1}", "known position");
        ImageOf(AtLevel(level, pair + "t[1]=2; t.toReversed();t.toSorted(()=>0);"));
        ImageOf(AtLevel(level, "function f(t:[number,number],i:number){t[i]=1;t.sort((a,b)=>a-b);t.reverse();t.fill(1);t.copyWithin(0,1)}"));
        ImageOf(AtLevel(level, pair + "t.fill(1,1);t.copyWithin(0,0);"));
    }

    // spec: CMP-HIL-006(13)
    [Fact]
    public void SharedViewsSpread()
    {
        const string rest = "function g(...xs:number[]){return xs.length} ";
        const string list = "const a:any[]=[1,'x']; ";
        foreach (var source in new[] {
            rest + list + "g(...a)", rest + "function f(v:any){g(...v)}", rest + list + "g(...[...a])",
            list + "const n:number[]=[];n.push(...a)", list + "const n:number[]=[0,...a]",
        })
        {
            OutOfProfile(4, source, "Check each element");
            ImageOf(AtLevel(2, source));
            ImageOf(AtLevel(3, source));
        }
        ImageOf(AtLevel(4, rest + "const a:unknown[]=[1,'x'];const b:number[]=[];for(const v of a)if(typeof v==='number')b.push(v);g(...b)"));
        ImageOf(AtLevel(4, list + "const u:unknown[]=[...a];"));
    }
}
