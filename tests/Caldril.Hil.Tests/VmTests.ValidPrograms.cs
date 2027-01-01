namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-012(3,4)
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task MethodCallsKeepTheirReceiver(int level)
    {
        var app = ImageOf(AtLevel(level, """
            class C { static read(){return 1;} }
            const key="read" as const;
            const sizes=new Map([["a",2]]);
            const nameOfGet="get";
            console.log(C[key](),sizes[nameOfGet]("a"));
            console.log(["a","b"].map(sizes.get,sizes).join());
            class E extends Error { override toString(){return super.toString()+"!";} }
            console.log(String(new E("failed")));
            """));
        await CheckLinkedOutput(app, "1 2\n2,\nError: failed!\n");
    }

    // spec: CMP-HIL-012(4)
    [Fact]
    public void DetachedCallbacksStillRequireTheirReceiver()
    {
        const string setup = "const sizes=new Map([['a',1]]);";
        OutOfProfile(4, setup + "['a'].map(sizes.get)", "receiver");
        OutOfProfile(4, setup + "['a'].map(sizes.get,new Set(['a']))", "receiver");
        OutOfProfile(4, setup + "const get=sizes.get; get('a')", "receiver");
    }

    // spec: CMP-HIL-012(1,6), CMP-HIL-005(4)
    [Fact]
    public async Task ValuesKeepTheirActualStorageUntilConsumed()
    {
        var app = ImageOf(AtLevel(4, """
            function size<T extends number[]>(t:[string,...T]){const [,...tail]=t;return tail.join();}
            function five<T extends object|undefined>(v:T){return v&&5;}
            class Base { none?():number; }
            const {none=()=>9}=new Base();
            console.log(size<number[]>(["a",1,2]),five(undefined),five({}),none());
            const g=globalThis;
            const object={globalThis};
            console.log(g.Math.PI,object.globalThis.Math.PI);
            """));
        await CheckLinkedOutput(app, "1,2 undefined 5 9\n3.141592653589793 3.141592653589793\n");
    }

    // spec: CMP-HIL-005(1,4,7)
    [Fact]
    public async Task MissingKeysCanReachAnOptionalResult()
    {
        var app = ImageOf(AtLevel(4, """
            function get<T>(d:Record<string,T>, k:string):T {return d[k];}
            function missing(d:Record<string,string>){const text=d.a?.trim();return text===undefined;}
            console.log(get<string|undefined>({a:"x"},"b"),missing({}));
            """));
        await CheckLinkedOutput(app, "undefined true\n");
        const string lookup = "function get<T>(d:Record<string,T>, k:string):T {return d[k];}";
        Assert.Null(AtLevel(4, lookup + "get<string|undefined>({},'x');get<string>({},'x')").Image);
        Assert.Null(AtLevel(4, lookup + "const alias=get;get<string|undefined>({},'x');alias<number>({},'x')").Image);
    }

    // spec: CMP-HIL-006(12,16)
    [Fact]
    public async Task FreshArraysCanReceiveWiderElements()
    {
        var app = ImageOf(AtLevel(3, """
            export {};
            const xs=["a"];
            const wide:(string|number)[]=xs.concat`b`;
            wide.push(5);
            const mixed:(number|string)[]=await Promise.resolve([1]);
            mixed.push("m");
            console.log(xs.length,wide.length,typeof wide[0],typeof wide[2],mixed.join());
            """));
        await CheckLinkedOutput(app, "1 3 string number 1,m\n");
        Assert.Null(AtLevel(3, """
            export {};
            const task=Promise.resolve([1]);
            const mixed:(number|string)[]=await task;
            mixed.push("m");
            console.log((await task)[1]+1);
            """).Image);
        Assert.Null(AtLevel(3, """
            const a:number[]=[1]; const xs:number[][]=[a];
            const ys:(number|string)[][]=xs.concat([a]);ys[0].push("x");console.log(a.join());
            """).Image);
    }

    // spec: CMP-HIL-011(3,4), CMP-HIL-006(12)
    [Fact]
    public async Task IterableUnionRetainsItsElementContract()
    {
        const string loop = "function f(xs:number[]|Iterable<number>){for(const x of xs)console.log(x);}";
        var app = ImageOf(AtLevel(3, loop + "function* g(){yield 2;} f(new Set([1]));f(g());"));
        await CheckLinkedOutput(app, "1\n2\n");
        Assert.Null(AtLevel(3, loop + "f(new Set(['x']));").Image);
        Assert.Null(AtLevel(3, """
            function f(xs:(number|string)[][]|Iterable<(number|string)[]>){for(const x of xs)x.push('bad');}
            const a=[1]; f(new Set([a])); console.log(a[1]+1);
            """).Image);
    }

    // spec: CMP-HIL-006(12)
    [Fact]
    public async Task DeclaredAccessorsUseTheReceiverOnEveryRead()
    {
        var app = ImageOf(AtLevel(4, """
            interface Current {get value():number|string;}
            class Counter implements Current {next=0;get value():number{return ++this.next;}}
            function read(c:Current){console.log(c.value,c.value);}
            read(new Counter());
            interface S {get size():number;set size(n:number);}
            class Square {n=0;get size(){return this.n;}set size(n:number){this.n=n;}}
            function write(s:S){s.size=6;console.log(s.size);}
            write(new Square());
            """));
        await CheckLinkedOutput(app, "1 2\n6\n");
        const string getter = "class C{get n(){return 1;}}";
        OutOfProfile(4, getter + "function f(x:{n:number}){x.n=2;} f(new C());", "readonly");
        OutOfProfile(4, getter + "function f(x:{readonly n:number}){console.log(x.n);} f(new C());", "accessor");
    }

    // spec: CMP-HIL-012(1), INTRINSIC-011(1)
    [Fact]
    public async Task OperatorsRespectOperandOrderAndAbruptCompletion()
    {
        var app = ImageOf(AtLevel(4, """
            const huge=9_007_199_254_740_993n;
            console.log(9007199254740992<huge,huge>9007199254740992,NaN<=huge,NaN>huge);
            function fail():never{console.log("fail");throw new Error();}
            try {console.log(1+fail());} catch {}
            """));
        await CheckLinkedOutput(app, "true true false false\nfail\n");
        Assert.Null(AtLevel(4,"const a=1n;console.log(a+1);").Image);
    }

    // spec: CMP-HIL-012(9,10)
    [Fact]
    public async Task ConversionsAndInstanceChecksUseTheActualValue()
    {
        var app = ImageOf(AtLevel(4, """
            function f(x:Function){return String(x).length>0 && String.raw`a${x}`.length>1;}
            function* gen(){yield 1;}
            class Label {toString():number{return 123;}}
            console.log(f(()=>1),String(gen()),String.raw`a${gen()}`,String(new Label()),`${new Label()}`);
            class Point {static [Symbol.hasInstance](v:unknown):boolean{return true;}}
            class Other {static ["[Symbol.hasInstance]"](v:unknown){return true;}}
            console.log({} instanceof Point,{} instanceof Other);
            """));
        await CheckLinkedOutput(app, "true [object Generator] a[object Generator] 123 123\ntrue false\n");
    }

    // spec: CMP-HIL-005(1)
    [Fact]
    public async Task SparseTypedArrayInputsReadTheDeclaredLength()
    {
        var app = ImageOf(AtLevel(4, """
            console.log(new Uint8Array({length:1,1:3}).join(),Uint8Array.from({length:1,1:3}).join());
            console.log(Uint32Array.from({length:3},(v:number)=>v).join(),Uint32Array.from({length:3,1:9},v=>v).join());
            """));
        await CheckLinkedOutput(app, "0 0\n0,0,0 0,9,0\n");
    }

    // spec: CMP-HIL-010(4), VM-LAYOUT-011(5)
    [Fact]
    public async Task DiscardedResultsAndReadOnlyArraysPreserveIdentity()
    {
        var app = ImageOf(AtLevel(3, """
            function* g():Generator<(x:number)=>void>{yield x=>console.log(x);}
            const h:Generator<(x:1)=>number|void>=g();
            const step=h.next();
            if(!step.done){const callback=step.value;callback(1);}
            function f(x:unknown){if(Array.isArray(x)){
                const ys=[x]; const y=(()=>x)();console.log(ys[0]===x,y===x);
            }}
            f([2]);
            """));
        await CheckLinkedOutput(app, "1\ntrue true\n");
        Assert.Null(AtLevel(3, """
            function* g():Generator<(x:1)=>void>{yield x=>console.log(x);}
            const h:Generator<(x:number)=>void>=g();
            const s=h.next();if(!s.done){const f=s.value;f(2);}
            """).Image);
    }

    // spec: CMP-HIL-011(3), CMP-HIL-006(12)
    [Fact]
    public async Task SetPatternsReadItemsAndCheckEachDestination()
    {
        var app = ImageOf(AtLevel(3, """
            let a=0;({s:[a]}={s:new Set([3])});
            const {s:[{n}]}={s:new Set([{n:1}])};
            console.log(a,n);
            """));
        await CheckLinkedOutput(app, "3 1\n");
        Assert.Null(AtLevel(3, """
            let a:(number|string)[]=[];const ns=[1];
            ({s:[a]}={s:new Set([ns])});a.push("x");console.log(ns[1]+1);
            """).Image);
        Assert.Null(AtLevel(4,"const {s:[x]}={s:new Set<number>()};console.log(x+1);").Image);
    }

    // spec: CMP-HIL-011(3,4)
    [Fact]
    public async Task IteratorCloseCallsTheOriginalCursor()
    {
        var app = ImageOf(AtLevel(4, """
            class Cursor {
                n=0;
                next():IteratorResult<number>{return {value:++this.n};}
                return():IteratorResult<number>{console.log("closed");return {done:true,value:0};}
            }
            class Source {[Symbol.iterator]():Iterator<number>{return new Cursor();}}
            function first(source:Iterable<number>){for(const n of source){console.log(n);break;}}
            first(new Source());
            """));
        await CheckLinkedOutput(app, "1\nclosed\n");
        Assert.Null(AtLevel(4, """
            class Bad {next():IteratorResult<string>{return {value:"bad"};}}
            class Source {[Symbol.iterator]():Iterator<number>{return new Bad();}}
            for(const n of new Source())console.log(n+1);
            """).Image);
    }

    // spec: CMP-HIL-013(2)
    [Fact]
    public async Task AnExportedClosureUsesTheEnclosingTypeArgument()
    {
        var parts = LibraryOf(AtLevel(3, """
            export function closure<T extends readonly string[]>(x:T){const f=()=>x[0];return f();}
            """, true));
        var app = ImageOf(AtLevel(3, """
            import { closure } from "Parts/file";
            console.log(closure(["a","b"]));
            """, false, parts));
        await CheckLinkedOutput(app, "a\n");
    }

    // spec: CMP-HIL-012(1)
    [Fact]
    public async Task AnArrayFallbackKeepsItsOwnElementType()
    {
        var app = ImageOf(AtLevel(4, """
            function lengthOf(n:number[]|null){return (n??["a"]).length;}
            console.log(lengthOf(null),lengthOf([1,2]));
            """));
        await CheckLinkedOutput(app, "1 2\n");
    }

    // spec: CMP-HIL-006(12,16)
    [Fact]
    public async Task AGenericProducerCanBuildForItsDestination()
    {
        var app = ImageOf(AtLevel(3, """
            function wrap<T>(a:T):T[]{return [a];}
            interface P {a:number;b?:string}
            const r:P[]=wrap({a:1});
            r[0].b="x";
            console.log(r[0].a,r[0].b);
            """));
        await CheckLinkedOutput(app, "1 x\n");
        app = ImageOf(AtLevel(4, """
            function make<T>(a:T):Map<string,T>{const m=new Map<string,T>();m.set("a",a);return m;}
            const r:Map<string,number|string>=make(1);
            r.set("b","x");console.log(r.size,r.get("a"));
            """));
        await CheckLinkedOutput(app, "2 1\n");
        Assert.Null(AtLevel(3, """
            function wrap<T>(a:T):T[]{return [a];}
            const a=[1]; const r:(number|string)[][]=wrap(a);
            r[0].push("x");console.log(a[1]+1);
            """).Image);
        Assert.Null(AtLevel(4, """
            let saved:unknown;
            function make<T>(a:T):Map<string,T>{const m=new Map<string,T>();m.set("a",a);saved=m;return m;}
            const r:Map<string,number|string>=make(1);
            r.set("b","x");console.log(saved===r);
            """).Image);
    }

    // spec: CMP-HIL-006(12)
    [Fact]
    public async Task ReturnedPromiseAllOwnsOnlyTheOuterArray()
    {
        var app = ImageOf(AtLevel(3, """
            export {};
            async function make():Promise<(number|string)[]>{return Promise.all([1,2]);}
            const r=await make();r.push("x");console.log(r.join());
            """));
        await CheckLinkedOutput(app, "1,2,x\n");
        Assert.Null(AtLevel(3, """
            export {};
            const a=[1];
            async function make():Promise<(number|string)[][]>{return Promise.all([a]);}
            const r=await make();r[0].push("x");console.log(a[1]+1);
            """).Image);
    }

    // spec: CMP-HIL-015(1,4)
    [Fact]
    public async Task SpreadReadsHiddenOwnFieldsAcrossAView()
    {
        var parts = LibraryOf(AtLevel(3, """
            export interface A {readonly a?:number}
            class C {a=1;b=6;}
            export function instance():A{return new C();}
            """, true));
        var app = ImageOf(AtLevel(3, """
            import {instance} from "Parts/file";
            const o:{readonly a?:number;readonly b:number}={b:1,...instance()};
            console.log(o.a,o.b);
            """, false, parts));
        await CheckLinkedOutput(app, "1 6\n");
    }
}
