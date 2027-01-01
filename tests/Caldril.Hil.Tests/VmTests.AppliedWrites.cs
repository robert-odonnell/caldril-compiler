namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-006(12,13,15)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void AppliedStoresRespectTheOriginalSlot(int level)
    {
        OutOfProfile(level, """
            function put<T extends {k:string}>(a:T){a.k="z"}
            function next<U extends {k:string}>(a:U){put(a)}
            function outer<V extends {k:string}>(a:V){next(a)}
            const a:{k:"a"}={k:"a"};outer(a);
            """, "original type");
        OutOfProfile(level, """
            const s:{readonly a:number}={a:1};
            function f({p=s}:{p?:{a:number}}){p.a=2}
            f({});
            """, "writable copy");
        OutOfProfile(level, """
            function change<T>(x:T,k:keyof T,v:T[keyof T]){x[k]=v}
            change({n:1,s:"ok"},"s",4);
            """, "one writable key");
        OutOfProfile(level, """
            type Row<T> = {[K in keyof T]: T[K][]};
            class Table<T extends Readonly<Record<string,unknown>>> {
              constructor(readonly r:Row<T>){}
              set<K extends keyof T>(key:K, value:T[K][]) { this.r[key]=value; }
            }
            new Table<Readonly<Record<string,number>>>({a:[1]}).set("a",[2]);
            """, "writable copy");
        OutOfProfile(level, """
            function* later(a:number[]){yield a[0]}
            const x=[];x.push(1);const it=later(x);x.push("a");console.log(it.next().value);
            """, "explicit array type");
        OutOfProfile(level, """
            async function later(a:number[]){await Promise.resolve(0);return a.length}
            const x=[];x.push(1);const it=later(x);x.push("a");console.log(await it);export {};
            """, "explicit array type");
        OutOfProfile(level, """
            function set(a:Uint8Array|BigInt64Array,i:number){a[i]=3}
            """, "fits every member");
        OutOfProfile(level, """
            function other():string|number{return "q"}
            function keep<T extends readonly (string|number)[]>(a:T){
              const out:T[number][]=[];const y=other();out.push(y);return out;
            }
            function forward<U extends readonly (string|number)[]>(a:U){return keep(a)}
            console.log(forward([1]).at(0));
            """, "element type");
        OutOfProfile(level, """
            function other():string|number{return "q"}
            function keep<T extends readonly (string|number)[]>(xs:T){
              const out:T[number][]=[];
              for(const x of xs)out.push(x);
              if(out.length>0)out[0]=other();
              return out;
            }
            console.log(keep([3]).at(0));
            """, "element type");
        OutOfProfile(level, """
            function other():string|number{return "q"}
            function keep<T extends readonly (string|number)[]>(a:T){
              const out=new Map<string,T[number]>();
              for(let y of a){if(y===1)y=other();out.set("a",y)}return out;
            }
            console.log(keep([1]).get("a"));
            """, "element type");
    }

    // spec: CMP-HIL-006(12,13)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task AppliedReadsAndCopies(int level)
    {
        var program = ImageOf(AtLevel(level, """
            function read<T extends {k:string}>(a:T){return a.k}
            function put<T extends {k:string}>(a:T){a.k="z";return a.k}
            const a:{readonly k:"a"}={k:"a"};
            console.log(read(a),put({k:"b"}),a.k);
            function f({p=a}:{p?:{k:string}}){return p.k}
            const v:{readonly k:string}=a;
            console.log(f({}),v.k);
            function change<T>(x:T,k:keyof T,v:T[keyof T]){x[k]=v}
            const b={x:1,y:2};change(b,"x",4);console.log(b.x);
            function store(xs:Uint8Array|BigInt64Array){
              if(xs instanceof Uint8Array && xs.length>0)xs[0]=3;
              console.log(xs.at(0));
            }
            function make(f:boolean):Uint8Array|BigInt64Array{return f?new Uint8Array(1):new BigInt64Array(1)}
            store(make(true));
            function* items(xs:number[]){for(const item of xs)yield item}
            const x=[];x.push(1);const it=items(x);x.push(2);console.log([...it].join());
            function keep<T extends readonly (string|number)[]>(xs:T){
              const m=new Map<string,T[number]>();const a:T[number][]=[];
              for(const value of xs){m.set("a",value);a.push(value)}
              xs.forEach(x=>{if(a.length>0)a[0]=x});
              console.log(a.at(0),m.get("a"));
            }
            keep([7]);
            """));
        await CheckLinkedOutput(program, "a z a\na a\n4\n3\n1,2\n7 7\n");
    }

    // spec: CMP-HIL-006(12,13)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task ReturnedTuplesKeepTheirLength(int level)
    {
        const string source = """
            function fold<T,A>(xs:T[],a:A,step:(b:A,x:T)=>A):A {
              for(const x of xs)a=step(a,x);return a;
            }
            const xs:[number,number][]=[[1,5]];
            """;
        OutOfProfile(level, source + "const last=fold(xs,[1,0],(a,x)=>x);last.push(3);", "original type");
        OutOfProfile(level, source + """
            function select(flag:boolean){
              const last=fold(xs,[1,0],(a,x)=>flag?x:a);
              last.push(3);
            }
            select(true);
            """, "original type");
        const string held = "const step:(a:number[],x:[number,number])=>number[]=(a,x)=>x;";
        OutOfProfile(level, source + held + "const last=fold(xs,[1,0],step);last.push(3);", "original type");
        var program = ImageOf(AtLevel(level, source + held + """
            const last=fold(xs,[1,0],step);
            const fresh:(a:number[],x:[number,number])=>number[]=(a,x)=>[...x];
            const copy=fold(xs,[1,0],fresh);copy.push(3);
            console.log(last.length,copy.length,xs[0].length);
            function select(flag:boolean){
              const safe=fold(xs,[1,0],(a,x)=>flag?[...x]:a);
              safe.push(3);console.log(safe.length,xs.at(0)?.length);
            }
            select(true);
            """));
        await CheckLinkedOutput(program, "2 3 2\n3 2\n");
    }

    // spec: CMP-HIL-006(4)
    [Theory]
    [InlineData("flag ? ({kind:'some',child} as const) : other")]
    [InlineData("(flag ? undefined : other) || ({kind:'some',child} as const)")]
    [InlineData("(flag ? undefined : other) ?? ({kind:'some',child} as const)")]
    public async Task JoinedReadonlyChild(string expression)
    {
        string Program(string use) => $$"""
            type Row = {kind:'some',child:{x:number} } | {kind:'none'};
            function pick(flag:boolean,other:Row,child:{readonly x:number}){
              const r={{expression}};
              if(r.kind==='some'){ {{use}} }
            }
            const child:{readonly x:number}={x:9};
            pick(true,{kind:'none'},child);console.log(child.x);
            """;
        var bad = AtLevel(4, Program("r.child.x=1;"));
        Assert.Null(bad.Image);
        Assert.Contains(bad.Diagnostics.Items, d => d.ExternalCode == "TS2540");
        var app = ImageOf(AtLevel(4, Program("console.log(r.child.x);")));
        await CheckLinkedOutput(app, "9\n9\n");
    }

    // spec: CMP-HIL-006(13)
    [Fact]
    public async Task BorrowEndsBeforeSuspension()
    {
        var app = ImageOf(AtLevel(4, """
            async function read(a:number[]){const n=a.length;await Promise.resolve(0);return n}
            const x=[];x.push(1);const it=read(x);x.push("a");console.log(await it);export {};
            """));
        await CheckLinkedOutput(app, "1\n");
    }

    // spec: CMP-HIL-006(4,12)
    [Theory]
    [InlineData("flag ? s : {a:1}")]
    [InlineData("opt || s")]
    [InlineData("opt ?? s")]
    public async Task SharedAlternatives(string expression)
    {
        const string start = """
            const s:{readonly a:number}={a:1};
            function pick(flag:boolean,opt?:{a:number}){
            """;
        OutOfProfile(4, start + $"const v:{{a:number}}={expression};v.a=2;}}pick(true);", "writable copy");
        var app = ImageOf(AtLevel(4, start + $$"""
            const v:{readonly a:number}={{expression}};
            const copy={a:v.a};copy.a=2;console.log(v.a,copy.a);
            }pick(true);
            """));
        await CheckLinkedOutput(app, "1 2\n");
    }

    // spec: CMP-HIL-006(12,15)
    [Fact]
    public async Task MutableMappedSlots()
    {
        var app = ImageOf(AtLevel(4, """
            type Row<T> = {[K in keyof T]: T[K][]};
            class Table<T extends Readonly<Record<string,unknown>>> {
              constructor(readonly r:Row<T>){}
              set<K extends keyof T>(key:K, value:T[K][]) { this.r[key]=value; }
            }
            const t=new Table<Record<string,number>>({a:[1]});
            t.set("a",[2]);console.log(t.r.a?.join());
            """));
        await CheckLinkedOutput(app, "2\n");
    }

    // spec: CMP-HIL-006(15)
    [Fact]
    public async Task SameKeySelectsCorrespondingValues()
    {
        var app = ImageOf(AtLevel(4, """
            function copy<T>(a:T,b:T,k:keyof T){a[k]=b[k]}
            function set<T>(a:T,k:keyof T,v:T[keyof T]){a[k]=v}
            const a={id:1,name:"a"};
            copy(a,{id:2,name:"b"},"name");set(a,"id",4);
            console.log(a.id,a.name);
            """));
        await CheckLinkedOutput(app, "4 b\n");
        var optional = ImageOf(AtLevel(4, """
            function derive<T>(a:Partial<T>,b:{[K in keyof T]?:{get:()=>T[K]}},k:keyof T){
              a[k]=b[k]?.get();
            }
            const a:{n?:number;s?:string}={};
            derive<{n:number;s:string}>(a,{n:{get:()=>4}},"n");console.log(a.n);
            """));
        await CheckLinkedOutput(optional, "4\n");
        OutOfProfile(4, """
            function copy<T>(a:T,k:keyof T,j:keyof T){a[k]=a[j]}
            const a={id:1,name:"a"};copy(a,"name","id");
            """, "one writable key");
    }

    // spec: CMP-HIL-006(12)
    [Fact]
    public async Task LinkedWriteAndReadonlyConstraint()
    {
        var parts = LibraryOf(AtLevel(4, """
            export function set<T extends {k:string}>(x:T){x.k="b"}
            export function read<T extends {readonly k:string}>(x:T){return x.k}
            """, true));
        const string declarations = """
            import {set,read} from "Parts/file";
            const a:{k:"a"}={k:"a"};
            """;
        var bad = AtLevel(4, declarations + "function wrap<U extends {k:string}>(u:U){set(u)}wrap(a);", false, parts);
        Assert.Null(bad.Image);
        Assert.Contains(bad.Diagnostics.Items, d => d.Message.Contains("where it can be written", StringComparison.Ordinal));
        var app = ImageOf(AtLevel(4, declarations + """
            const b:{k:string}={k:"a"};
            set(b);console.log(read(a),b.k);
            """, false, parts));
        await CheckLinkedOutput(app, "a b\n");
    }

    // spec: CMP-HIL-012(4)
    [Fact]
    public async Task LinkedGetterOverride()
    {
        var parts = LibraryOf(AtLevel(4, """
            export class C { get n(){return 1} read(){return this.n} }
            """, true));
        var app = ImageOf(AtLevel(4, """
            import {C} from "Parts/file";
            class D extends C {override get n(){return 9}}
            console.log(new C().read(),new D().read());
            """, false, parts));
        await CheckLinkedOutput(app, "1 9\n");
    }

    // spec: VM-EXEC-017(6)
    [Fact]
    public async Task LinkedCallbackArguments()
    {
        var parts = LibraryOf(AtLevel(4, """
            export function keep(make:()=> (x:number)=>number):(x:number)=>number{return make()}
            """, true));
        var app = ImageOf(AtLevel(4, """
            import {keep} from "Parts/file";
            const add=(x:number,y?:number):number=>x+(y??100);
            const f:(x:number)=>number=add;
            console.log([1,2].map(keep(()=>f)).join());
            """, false, parts));
        await CheckLinkedOutput(app, "1,3\n");
    }

    // spec: CMP-HIL-007(5), CMP-HIL-022(1)
    [Fact]
    public async Task LinkedConversionFunctions()
    {
        var parts = LibraryOf(AtLevel(4, """
            export const text=String;
            export const held={number:Number};
            export function choose(){return String}
            export function same(n:(x:string)=>number,s:(x:string)=>string,b:(x:string)=>boolean){
              return n===Number && s===String && b===Boolean;
            }
            """, true));
        var app = ImageOf(AtLevel(4, """
            import {text,held,choose,same} from "Parts/file";
            console.log(same(Number,String,Boolean),same(x=>1,String,Boolean));
            console.log(text(4),held.number("3"),choose()(null),text===String);
            """, false, parts));
        await CheckLinkedOutput(app, "true false\n4 3 null true\n");
    }

    // spec: CMP-HIL-006(15). Copying member by member under one key keeps every member's type.
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task OneKeyCopiesMembersOfAnyType(int level)
    {
        var app = ImageOf(AtLevel(level, """
            interface S { n: number; s: string }
            interface O { n: number; s: string; o?: boolean }
            const make = (n: number, s: string): S => ({ n, s });
            const show = (x: S): void => console.log(x.n + 1, x.s);
            function copy<T extends object>(from: T, to: T, keys: (keyof T)[]): void { for (const k of keys) to[k] = from[k]; }
            function each<T extends object>(from: T, to: T, keys: (keyof T)[]): void { keys.forEach(k => { to[k] = from[k]; }); }
            function over<T extends object>(base: T, part: Partial<T>, to: T, keys: (keyof T)[]): void { for (const k of keys) to[k] = part[k] ?? base[k]; }
            function choose<T extends object>(x: T, y: T, to: T, keys: (keyof T)[], first: boolean): void { for (const k of keys) to[k] = first ? x[k] : y[k]; }
            function same<U>(v: U): U { return v; }
            function through<T extends object>(from: T, to: T, keys: (keyof T)[]): void { for (const k of keys) to[k] = same(from[k]); }
            const a = make(1, "a"); copy(make(2, "b"), a, ["n", "s"]); show(a);
            each(make(3, "c"), a, ["n", "s"]); show(a);
            over(make(4, "d"), { n: 9 }, a, ["n", "s"]); show(a);
            choose(make(5, "e"), make(6, "f"), a, ["n", "s"], false); show(a);
            through(make(7, "g"), a, ["n", "s"]); show(a);
            const p: O = { n: 1, s: "a" }; const q: O = { n: 2, s: "b", o: true };
            copy(q, p, ["n", "s", "o"]); console.log(p.n, p.s, p.o);
            """));
        await CheckLinkedOutput(app, "3 b\n4 c\n10 d\n7 f\n8 g\n2 b true\n");

        void Crossed(string helper, string value) => OutOfProfile(level, $$"""
            interface S { n: number; s: string }
            const a: S = { n: 1, s: "a" }; const b: S = { n: 2, s: "b" };
            {{helper}}
            function cross<T extends object>(from: T, to: T, keys: (keyof T)[], j: keyof T): void { for (const k of keys) to[k] = {{value}}; }
            cross(b, a, ["n", "s"], "s"); console.log(a.n + 1);
            """, "one writable key");
        Crossed("", "from[j]");
        Crossed("", "from[k] ?? from[j]");
        Crossed("function same<U>(v: U, w: U): U { return w; }", "same(from[k], from[j])");
        Crossed("function last<U>(v: U, ...w: U[]): U { return w.at(-1) ?? v; }", "last(from[k], from[j])");
        Crossed("function last<U>(v: U, w: U[]): U { return w.at(-1) ?? v; }", "last(from[k], [from[j]])");
        // The next turn of the loop reads the array after the await.
        OutOfProfile(level, """
            async function later(a:number[]){for(let i=0;i<2;++i){console.log(a.length);await Promise.resolve(0)}}
            const x=[];x.push(1);const it=later(x);x.push("a");await it;export {};
            """, "explicit array type");
    }

    // spec: CMP-HIL-006(12,15). An array made for the call has no other holder.
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task WritesToTheCallsOwnArrayStayIn(int level)
    {
        var app = ImageOf(AtLevel(level, """
            function set<T extends unknown[]>(...rest: T): number { if (rest.length > 0) rest[0] = "x"; return rest.length; }
            function fill<T extends number[]>(a: T): number { a.push(1); if (a.length > 0) a[0] = 5; return a.length; }
            console.log(set(1, true), fill([]), fill([7]));
            """));
        await CheckLinkedOutput(app, "2 1 2\n");
        OutOfProfile(level, """
            function set<T extends unknown[]>(...rest: T): T { if (rest.length > 0) rest[0] = "x"; return rest; }
            const r: [number] = set(1); console.log(r[0] + 1);
            """, "that member's type");
        OutOfProfile(level, """
            function set<T extends unknown[]>(seen: (all: T) => void, ...rest: T): void { if (rest.length > 0) rest[0] = "x"; seen(rest); }
            set((all: [number]) => console.log(all[0] + 1), 1);
            """, "that member's type");
    }

    // spec: CMP-HIL-015(1), CMP-HIL-022(8,9)
    [Fact]
    public async Task EnumKeysAndNumberReceivers()
    {
        var app = ImageOf(AtLevel(3, """
            enum E { Z="z",A="a",M="m",Q="q" }
            const e:{readonly M:string;readonly A:string}=E;
            console.log(Object.keys(e).join(),e.M);
            console.log((9007199254740992).toString(3),(1.5).toString(2));
            console.log(Infinity.toPrecision(0),NaN.toFixed(2),NaN.toExponential(1.5));
            console.log(Infinity.toExponential(),NaN.toPrecision(999),(-Infinity).toExponential(-1));
            console.log((0.000002).toExponential(),(10200).toExponential());
            """));
        await CheckLinkedOutput(app, "Z,A,M,Q m\n1121202011211211122211100012101112 1.1\nInfinity NaN NaN\nInfinity NaN -Infinity\n2e-6 1.02e+4\n");
    }
}
