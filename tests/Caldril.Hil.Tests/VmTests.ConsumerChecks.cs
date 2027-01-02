namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-005(3,9)
    [Fact]
    public async Task AConditionalCopyChecksItsTypeAtTheConsumer()
    {
        const string source = """
            let cur:string|null="a";
            const reset=():void=>{cur=null;};
            reset();
            const y=[1].length>0?cur:"b";
            console.log(y);
            """;
        var app = ImageOf(AtLevel(3, source + "console.log(y.length);"));
        await CheckLinkedOutput(app, "null\n", expectedTrap: "Unchanged for string");
    }

    // spec: CMP-HIL-005(3,4)
    [Fact]
    public async Task TextConversionUsesTheSelectedReceiver()
    {
        const string source = """
            class P {toString(){return "p";}}
            const ps=[new P()], ns=[1];
            """;
        var app = ImageOf(AtLevel(3, source + """
            console.log(`${ps[0]??"-"} ${ps[1]??"-"} ${ns[1]??new P()}`);
            """));
        await CheckLinkedOutput(app, "p - p\n");
    }

    // spec: CMP-HIL-022(1), CMP-HIL-005(3)
    [Fact]
    public async Task AStoredConstructorRetainsItsStaticMembers()
    {
        var app = ImageOf(AtLevel(4, """
            const s=String,n=Number;
            function read<T extends typeof Number>(value:T){return value.EPSILON;}
            console.log(s.fromCodePoint(65),"EPSILON" in n,read(n)===Number.EPSILON);
            for(const {EPSILON} of [n])console.log(EPSILON===Number.EPSILON);
            """));
        await CheckLinkedOutput(app, "A true true\ntrue\n");
        Assert.Null(AtLevel(4, "const s=String;s.fromCodePoint('bad');").Image);
        Assert.Null(AtLevel(4, "const n:{EPSILON:number}=Number;n.EPSILON=5;").Image);
    }

    // spec: CMP-HIL-009(6), CMP-HIL-006(12)
    [Fact]
    public async Task FreshDictionaryEntriesHaveTheSelectedStorage()
    {
        const string source = "const d:Record<string,number>={a:1}; const rows=[d,{}];";
        var app = ImageOf(AtLevel(3, source + """
            rows[1]["b"]=2;
            const nested:Record<string,Record<string,number>>={a:{}};
            console.log(JSON.stringify(rows),JSON.stringify([nested,{y:{q:2}}]));
            """));
        await CheckLinkedOutput(app, "[{\"a\":1},{\"b\":2}] [{\"a\":{}},{\"y\":{\"q\":2}}]\n");
        Assert.Null(AtLevel(3, source + "rows[1]['a']='bad';").Image);
        Assert.Null(AtLevel(3, source + "const other:Record<string,number|string>[]=rows;other[0]['a']='bad';").Image);
    }

    // spec: CMP-GENERICS-014(2), CMP-HIL-005(3)
    [Fact]
    public async Task AGenericDispatchUsesTheIntroducingSlot()
    {
        var parts = LibraryOf(AtLevel(4, """
            export class Choice { pick<U>(a:U,b:U):U {return a;} }
            export class Right extends Choice {override pick<U>(a:U,b:U):U{return b;}}
            export function choose(x:Choice){return x.pick<number>(1,2);}
            export function test(){console.log(choose(new Choice()),choose(new Right()));}
            """, true));
        const string source = "import {test,Choice} from 'Parts/file';";
        var app = ImageOf(AtLevel(4, source + "test();", false, parts));
        await CheckLinkedOutput(app, "1 2\n");
        Assert.Null(AtLevel(4, source + "new Choice().pick<number>(1,'bad');", false, parts).Image);
    }

    // spec: CMP-HIL-005(3), VM-LAYOUT-011(5)
    [Fact]
    public async Task SharedArrayReadsUseTheDeclaredConstraint()
    {
        var parts = LibraryOf(AtLevel(3, """
            export function value<T extends readonly number[]>(x:T) {return Math.max(...x)+x[0];}
            """, true));
        const string source = "import {value} from 'Parts/file';";
        var app = ImageOf(AtLevel(3, source + "console.log(value([2,1]));", false, parts));
        await CheckLinkedOutput(app, "4\n");
        Assert.Null(AtLevel(3, source + "value(['2']);", false, parts).Image);
        Assert.Null(AtLevel(3, source + "const a=[1];const b:(number|string)[]=a;b.push('s');value(a);", false, parts).Image);
    }

    // spec: CMP-HIL-006(12,16)
    [Fact]
    public async Task ReturningAnArrayDoesNotMakeItFresh()
    {
        const string source = """
            function keep<T>(x:T[]):T[]{return x;}
            type List=(number|string)[];
            """;
        var app = ImageOf(AtLevel(4, source + "const a:List=keep([1,2]);a.push('s');console.log(a.join());"));
        await CheckLinkedOutput(app, "1,2,s\n");
        Assert.Null(AtLevel(4, source + "const a=[1];const b:List=keep(a);b.push('s');").Image);
        Assert.Null(AtLevel(4, source + "const a=[1];const b:List[]=keep([a]);b.push(['s']);").Image);
        Assert.Null(AtLevel(4, source + "const b:List=keep([true]);").Image);
    }

    // spec: VM-LAYOUT-011(5), CMP-HIL-005(3)
    [Fact]
    public async Task AnOptionalArrayKeepsItsItemsThroughIteration()
    {
        var parts = LibraryOf(AtLevel(3, """
            export function read<T extends readonly string[]>(a:T|null|undefined){
                let s=""; for(const x of a??[])s+=x;
                const [first="none"]=a??[]; return s+first;
            }
            """, true));
        const string source = "import {read} from 'Parts/file';";
        var app = ImageOf(AtLevel(3, source + "console.log(read(['a']),read(null));", false, parts));
        await CheckLinkedOutput(app, "aa none\n");
        Assert.Null(AtLevel(3, source + "read([2]);", false, parts).Image);
    }

    // spec: CMP-HIL-011(1,2)
    [Fact]
    public async Task AMethodReturningARecordKeepsItsOpenResultView()
    {
        var parts = LibraryOf(AtLevel(3, """
            export interface Field<T>{read(x:string):{value:T}}
            export function get(field:Field<number>){return field.read("ok").value+1;}
            """, true));
        const string source = "import {get,type Field} from 'Parts/file';";
        var app = ImageOf(AtLevel(3, source + """
            const f:Field<number>={read(x){return {value:x.length};}};
            console.log(get(f));
            """, false, parts));
        await CheckLinkedOutput(app, "3\n");
        Assert.Null(AtLevel(3, source + """
            const f:Field<string>={read(x){return {value:x};}};
            console.log(get(f));
            """, false, parts).Image);
    }

    // spec: CMP-HIL-005(3,4,9)
    [Fact]
    public async Task AGuardTestsTheSavedReceiverBeforeUsingItsType()
    {
        const string setup = """
            let f:((x:number)=>number)|undefined=x=>x;
            const clear=():void=>{f=undefined;};
            """;
        var app = ImageOf(AtLevel(3, setup + """
            if(f){clear(); const n:number|undefined=f?.(2); console.log(n);}
            """));
        await CheckLinkedOutput(app, "undefined\n");
        var bad = ImageOf(AtLevel(3, setup + """
            if(f){clear(); const n:number=f?.(2);console.log(n);}
            """));
        await CheckLinkedOutput(bad, "", expectedTrap: "TypeMismatch");
    }

    // spec: CMP-HIL-005(9)
    [Fact]
    public async Task ADestructuredSnapshotChecksTheExtractedValue()
    {
        var app = ImageOf(AtLevel(3, """
            let s:string|null="ok";
            const clear=():void=>{s=null;};
            clear();
            const [first,second]=[s,"a"];
            const {c}={c:s};
            console.log(first,second.length,c);
            const t:string=first;
            console.log(t);
            """));
        await CheckLinkedOutput(app, "null 1 null\n", expectedTrap: "Unchanged for string");
    }

    // spec: CMP-HIL-006(12,16), CMP-HIL-009(2)
    [Fact]
    public async Task ASpreadTransfersOnlyItsOwnSlots()
    {
        const string setup = """
            function keep<T>(x:T[]):T[]{return x;}
            type List=(number|string)[];
            const a=[1,2];
            """;
        var app = ImageOf(AtLevel(4, setup + """
            const b:List=keep([...a]); b.push("s");
            console.log(a.join(),b.join());
            """));
        await CheckLinkedOutput(app, "1,2 1,2,s\n");
        Assert.Null(AtLevel(4, setup + "const b:List[]=keep([...[a]]);").Image);
    }

    // spec: CMP-HIL-005(3,4,9)
    [Fact]
    public async Task AStaleReadCanSupplyItsDeclaredPrimitiveAlias()
    {
        var app = ImageOf(AtLevel(3, """
            type T=number|undefined;
            let x:number|undefined=undefined;
            [1,2].forEach(v=>{x=v;});
            const y:T=x; const z=x;
            console.log(y??"none",z??"none");
            """));
        await CheckLinkedOutput(app, "2 2\n");
        var required = ImageOf(AtLevel(3, """
            let x:string|null="ok";
            const clear=():void=>{x=null;};
            clear();
            const {c}={c:x};
            console.log(c);
            console.log(c.length);
            """));
        await CheckLinkedOutput(required, "null\n", expectedTrap: "Unchanged for string");
    }

    // spec: CMP-HIL-005(4), VM-LAYOUT-011(5)
    [Fact]
    public async Task ASpreadCanReadTheArrayThatReplacedAbsence()
    {
        var app = ImageOf(AtLevel(3, """
            const h:{v:number[]|undefined}={v:[1]};
            const set=():void=>{h.v=[2];};
            h.v=undefined;
            set();
            console.log(h.v?.[0],[0,...(h.v??[])].join());
            """));
        await CheckLinkedOutput(app, "2 0,2\n");
        Assert.Null(AtLevel(3, """
            const a=[1], h:{v:number[]|undefined}={v:a};
            const b:(number|string)[]=h.v??[]; b.push("bad");console.log(a[1]+1);
            """).Image);
    }

    // spec: CMP-HIL-005(1)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task ATestedItemCanBeMissingInItsConst(int level)
    {
        var app = ImageOf(AtLevel(level, """
            function same(xs: string[]): boolean { const v = xs[1]; return v === "true"; }
            function or(xs: number[], i: number): number { const v = xs[i]; return v === undefined ? -1 : v + 1; }
            function kind(xs: boolean[]): string { const v = xs[1]; return typeof v; }
            function unit(s: string, i: number): string { const c = s[i]; return c === undefined ? "end" : c.toUpperCase(); }
            function byte(b: Uint8Array, i: number): number { const c = b[i]; if (c === undefined) return -1; return c + 1; }
            function row(rows: { n: number }[], i: number): string { const r = rows[i]; if (!r) return "no"; return "n" + r.n; }
            console.log(same(["a"]), same(["a", "true"]), or([4], 0), or([4], 1), kind([true]));
            console.log(unit("ab", 1), unit("ab", 2), byte(new Uint8Array([4]), 0), byte(new Uint8Array([4]), 3));
            console.log(row([{ n: 1 }], 0), row([{ n: 1 }], 1));
            """));
        await CheckLinkedOutput(app, "false true 5 -1 undefined\nB end 5 -1\nn1 no\n");
    }

    // spec: CMP-HIL-005(1)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task ATestedItemOfAPatternCanBeMissing(int level)
    {
        var app = ImageOf(AtLevel(level, """
            function same(xs: string[]): boolean { const [flag] = xs; return flag === "true"; }
            function second(xs: number[]): number { const [, b] = xs; if (b === undefined) return -1; return b + 1; }
            function row([...rows]: { n: number }[]): string { const [r, q] = rows; return (r ? "n" + r.n : "no") + (q === undefined); }
            function rest(rows: { n: number }[]): string { const [r, q] = rows; return (r ? "n" + r.n : "no") + (q === undefined); }
            console.log(same([]), same(["true"]), second([1]), second([1, 2]), row([]), row([{ n: 3 }]), rest([]));
            """));
        await CheckLinkedOutput(app, "false true -1 3 notrue n3true notrue\n");
    }

    // spec: CMP-HIL-005(1)
    [Theory]
    [InlineData("function f(xs: string[]): boolean { const [flag] = xs; return flag === \"true\"; } console.log(f([\"true\"]), f([]));", "true false\n")]
    [InlineData("export {}; function f(input: string): string { const [name, flag] = input.split(\";\"); return flag === \"true\" ? name : \"no\"; } console.log(f(\"a;true\"), f(\"a;x\"));", "a no\n")]
    [InlineData("const o = (input: string): boolean => { const [, flag] = input.split(\";\"); return !flag || flag === \"undefined\"; }; console.log(o(\"a;undefined\"), o(\"a\"), o(\"a;b\"));", "true true false\n")]
    [InlineData("function f(input: string): boolean { const [name, flag] = input.split(\";\"); return flag === \"true\"; } console.log(f(\"a;true\"), f(\"a\"));", "true false\n")]
    public async Task ATestedNameOfAPatternNeedsNoRewrite(string source, string expected)
    {
        foreach (var level in new[] { 2, 3, 4 }) await CheckLinkedOutput(ImageOf(AtLevel(level, source)), expected);
    }

    // spec: CMP-HIL-005(1,3)
    [Fact]
    public async Task AnUnknownReturnCanCarryMissingText()
    {
        var app = ImageOf(AtLevel(4, """
            function show(x:unknown):unknown { return JSON.stringify(x); }
            console.log(show(undefined),show(3));
            """));
        await CheckLinkedOutput(app, "undefined 3\n");
        Assert.Null(AtLevel(4, "function text(x:unknown):string{return JSON.stringify(x);}").Image);
        Assert.Null(AtLevel(4, "function size(x:unknown){return JSON.stringify(x).length;}").Image);
    }

    // spec: CMP-HIL-005(5), CMP-HIL-011(1)
    [Fact]
    public async Task GenericPositionsKeepTheSelectedDomain()
    {
        var parts = LibraryOf(AtLevel(3, """
            class Count {
                size<T extends readonly string[]>(a:T|undefined){return a ? a.length : 0;}
            }
            export const count=new Count();
            export function present<T>(xs:T[]):NonNullable<T>[] {
                const result:NonNullable<T>[]=[];
                for (const x of xs) if (x!=null) result.push(x);
                return result;
            }
            """, true));
        const string source = "import {count,present} from 'Parts/file';";
        var app = ImageOf(AtLevel(3, source + """
            const xs=["a","b"];
            const ys=present([1,undefined,3]);
            ys.push(4);
            console.log(count.size(xs),count.size(undefined),ys.join());
            """, false, parts));
        await CheckLinkedOutput(app, "2 0 1,3,4\n");
        foreach (var bad in new[] {
            "count.size([1]);",
            "const a=present([1,undefined]); a.push(undefined);",
            "const a=present([1,undefined]); const b:(number|string)[]=a; b.push('bad');"
        })
            Assert.Null(AtLevel(3, source + bad, false, parts).Image);
    }

    // spec: CMP-HIL-005(1,3,9), CMP-HIL-006(12)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task ARecordDefaultKeepsItsOwnMembers(int level)
    {
        const string choice = """
            const rows:{s:string;n:number}[]=[];
            const item=rows[0]??{s:"y"};
            """;
        var app = ImageOf(AtLevel(level, choice + """
            const alias=item;
            const n=alias.n;
            console.log(item.s,n,"n" in item);
            console.log(n+1);
            """));
        await CheckLinkedOutput(app, "y undefined false\n", expectedTrap: "Unchanged for number");
        var parts = LibraryOf(AtLevel(level, """
            export class Builder {
                build(rows:{s:string;n:number}[]) {
                    const item=rows[0]??{s:"y"};
                    const n=item.n;
                    console.log(n);
                    return {s:item.s};
                }
            }
            export function run() {
                const b=new Builder();
                console.log(b.build([]).s,b.build([{s:"a",n:2}]).s);
            }
            """, true));
        var client = ImageOf(AtLevel(level, """
            import {run} from "Parts/file";
            run();
            """, false, parts));
        await CheckLinkedOutput(client, "undefined\n2\ny a\n");
        // A write reaches the literal alone, and a function that needs the member stops at its read.
        foreach (var (use, output, trap) in new[] {
            ("item.n=1; console.log(item.n, rows.length);", "1 0\n", null),
            ("const a=item; a.n=1; console.log(item.n);", "1\n", null),
            ("function need(v:{s:string;n:number}){return v.n+1;} console.log(need(item));", "", "TypeMismatch"),
        })
            await CheckLinkedOutput(ImageOf(AtLevel(level, choice + use)), output, expectedTrap: trap);
    }

    // spec: CMP-HIL-005(11). A value that is shown, copied or passed on
    // has the ordinary layout, in which the missing member is absent.
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task ARecordDefaultCanBeShownAndPassedOn(int level)
    {
        var app = ImageOf(AtLevel(level, """
            const list: { n: number; k: string }[] = [{ n: 1, k: "z" }];
            const none = list[3] ?? { k: "none" };
            const wide: { readonly n?: number; readonly k: string } = none;
            const key = (row: { readonly k: string }) => row.k;
            const has = (row: { n: number; k: string }) => "n" in row;
            console.log(JSON.stringify(none), Object.keys(none).join(), wide.n, key(none), has(none));
            const xs = [none]; console.log(xs[0]!.k, none);
            """));
        await CheckLinkedOutput(app, "{\"k\":\"none\"} k undefined none false\nnone { k: \"none\" }\n");
        var required = ImageOf(AtLevel(level, """
            const list: { n: number; k: string }[] = [];
            const none = list[0] ?? { k: "none" };
            const next = (row: { n: number; k: string }) => row.n + 1;
            console.log(next(none));
            """));
        await CheckLinkedOutput(required, "", expectedTrap: "TypeMismatch");
    }

    // spec: CMP-HIL-005(3,8,9)
    [Fact]
    public async Task AnIncompatibleDefaultCannotSupplyANumber()
    {
        var wrong = ImageOf(AtLevel(3, """
            const rows:{s:string;n:number}[]=[];
            const item=rows[0]??{s:"y",n:"bad"};
            const n:number=item.n;
            console.log(n);
            """));
        await CheckLinkedOutput(wrong, "", expectedTrap: "TypeMismatch");
    }

    // spec: CMP-HIL-005(1,3,4,7,9,10)
    [Fact]
    public async Task ConsumersCanObserveTheOriginalValue()
    {
        var app = ImageOf(AtLevel(3, """
            let cur:number|undefined=1;
            const reset=():void=>{cur=undefined;};
            reset();
            const saved=cur;
            console.log(saved,(saved??4)+1);
            const r:Record<string,number>={};
            const find=(n:number)=>[1,2].find(x=>x===n);
            const v:number=(r.x??find(9))??2;
            const m="a".match(/(a)(b)?/)!;
            const text=m[2]??null;
            const seen:Record<string,boolean>={t:true,f:false};
            console.log(v,text,["x","t","f"].filter(k=>seen[k]).join());
            class X { f:number|undefined=1; set(){this.f=2;} }
            const x=new X(); x.f=undefined; x.set();
            const y=x.f;
            console.log("v"+x.f,y);
            let value:number|undefined=undefined;
            const refill=()=>{value=5;}; refill();
            const held:{v?:number}={v:value};
            console.log(held.v);
            """));
        await CheckLinkedOutput(app, "undefined 5\n2 null t\nv2 2\n5\n");
    }

    // spec: CMP-HIL-005(3,4,7,9,10)
    [Fact]
    public async Task ARequiredConsumerStillChecksTheSnapshot()
    {
        var app = ImageOf(AtLevel(3, """
            let cur:string|null="a";
            const reset=()=>{cur=null;}; reset();
            const y=cur;
            console.log(y??"gone");
            console.log(y.length);
            """));
        await CheckLinkedOutput(app, "gone\n", expectedTrap: "Unchanged for string");
        var required = ImageOf(AtLevel(3, """
            const seen:Record<string,boolean>={};
            console.log(["x"].filter((k):boolean=>seen[k]).join());
            """));
        await CheckLinkedOutput(required, "", expectedTrap: "KeyPresent");
        var wrong = ImageOf(AtLevel(3, """
            let cur:number|undefined=undefined;
            const set=()=>{cur=2;}; set();
            const y=cur;
            const z:undefined=y;
            console.log(z);
            """));
        await CheckLinkedOutput(wrong, "", expectedTrap: "Unchanged for undefined");
    }

    // spec: CMP-HIL-010(4,5), CMP-HIL-012(3)
    [Fact]
    public async Task AStoredCallbackMayProduceUndefined()
    {
        var app = ImageOf(AtLevel(3, """
            type F=(x:number)=>number|void;
            function* g():Generator<F>{yield x=>{console.log("v",x)}; yield x=>x+1;}
            function use(f:F){console.log(f(2));}
            for(const f of g()) use(f);
            const a:F[]=[x=>{console.log("a",x)}]; use(a[0]);
            const m=new Map<string,F>(); m.set("k",x=>{console.log("m",x)}); use(m.get("k")!);
            const o:{f:F}={f:x=>{console.log("o",x)}};use(o.f);
            use(x=>{console.log("p",x)});
            """));
        await CheckLinkedOutput(app, "v 2\nundefined\n3\na 2\nundefined\nm 2\nundefined\no 2\nundefined\np 2\nundefined\n");
        Assert.Null(AtLevel(3, "const a:((n:number)=>number)[]=[n=>{}];").Image);
        Assert.Null(AtLevel(3, "function* g():Generator<(x:number)=>number|void>{yield (x:1)=>{};}").Image);
        Assert.Null(AtLevel(3, "const m=new Map<string,(n:number)=>number|void>();m.set('x',n=>'bad');").Image);
    }

    // spec: CMP-HIL-015(1), CMP-HIL-012(3)
    [Fact]
    public async Task ALinkedDispatchReadsTheSelectedFunction()
    {
        var parts = LibraryOf(AtLevel(3, """
            export type Handlers<M> = { readonly [K in keyof M]: (payload:M[K])=>string };
            export function dispatch<M,K extends keyof M>(h:Handlers<M>, k:K, p:M[K]):string {
                const f=h[k]; return f(p);
            }
            """, true));
        const string jobs = """
            import {dispatch} from "Parts/file";
            type Jobs={print:string;count:number};
            const h={print:(s:string)=>s.toUpperCase(),count:(n:number)=>String(n+1)};
            """;
        var app = ImageOf(AtLevel(3, jobs + """
            console.log(dispatch<Jobs,"print">(h,"print","sent"),dispatch<Jobs,"count">(h,"count",2));
            """, false, parts));
        await CheckLinkedOutput(app, "SENT 3\n");
        Assert.Null(AtLevel(3, jobs + """dispatch<Jobs,"count">(h,"count","wrong");""", false, parts).Image);
        Assert.Null(AtLevel(3, jobs + """dispatch<Jobs,"print">({...h,print:h.count},"print","x");""", false, parts).Image);
    }

    // spec: CMP-HIL-006(12), CMP-HIL-009(1), CMP-HIL-012(6)
    [Fact]
    public async Task ALinkedCallPacksItsOwnTupleAndPreservesAbsence()
    {
        var parts = LibraryOf(AtLevel(3, """
            export function count<A extends unknown[]>(...all:A):number{all.push(1);return all.length;}
            export function change<A extends unknown[]>(all:A):number{all.push(1);return all.length;}
            export function size<T extends readonly string[]>(a?:T){return a?a.length:0;}
            """, true));
        const string setup = """
            import {count,change,size} from "Parts/file";
            const pair:[number,string]=[1,"a"];
            """;
        var app = ImageOf(AtLevel(3, setup + """
            console.log(count(1,"a"),count(),count(...pair),pair.length,pair[1]);
            console.log(size(["x"]),size());
            """, false, parts));
        await CheckLinkedOutput(app, "3 1 3 2 a\n1 0\n");
        Assert.Null(AtLevel(3, setup + "change(pair);", false, parts).Image);
        Assert.Null(AtLevel(3, setup + "change();", false, parts).Image);
        Assert.Null(AtLevel(3, setup + "size([1]);", false, parts).Image);
    }

    // spec: CMP-HIL-006(12,16), CMP-HIL-009(1)
    [Fact]
    public async Task OnlyFreshNestedValuesAcquireTheirDestinationStorage()
    {
        const string setup = """
            interface P { a:number; b?:string }
            function wrap<T>(a:T):T[]{return [a];}
            function build<T>(n:number,f:(i:number)=>T):T[]{
                const o:T[]=[];for(let i=0;i<n;i++)o.push(f(i));return o;
            }
            function rows<T extends number[][]>(a:T):number{a.push([1]);a[0].push(2);return a[0].length;}
            const yes=Math.max(1,2)>1;
            """;
        var app = ImageOf(AtLevel(3, setup + """
            const r:P[]=wrap(yes?{a:1}:{a:2});r[0].b="x";console.log(r[0].a,r[0].b);
            const s:P[]=build(2,i=>({a:i}));s[1].b="x";console.log(s[1].a,s[1].b);
            const t:(number|string)[][]=wrap(wrap(1));t[0].push("x");console.log(t[0].join());
            console.log(rows([]),rows([[]]));
            """));
        await CheckLinkedOutput(app, "1 x\n1 x\n1,x\n2 1\n");
        Assert.Null(AtLevel(3, setup + "const row:never[]=[]; rows([row]);").Image);
        Assert.Null(AtLevel(3, setup + """
            const a=[1]; const t:(number|string)[][]=wrap(yes?a:[1]);
            t[0].push("x");console.log(a[1]+1);
            """).Image);
        Assert.Null(AtLevel(3, setup + """
            const a=[1]; const t:(number|string)[][]=build(1,i=>a);
            t[0].push("x");console.log(a[1]+1);
            """).Image);
        Assert.Null(AtLevel(3, setup + """
            const a=[1];const t:(number|string)[][][]=wrap(wrap(a));
            t[0][0].push("x");console.log(a[1]+1);
            """).Image);
    }

    // spec: CMP-HIL-007(4)
    [Fact]
    public async Task PublishedAccessorsKeepTheirPrivateStorage()
    {
        var parts = LibraryOf(AtLevel(3, """
            export class Gauge { accessor level=3; accessor label="low"; }
            """, true));
        const string setup = """
            import {Gauge} from "Parts/file";
            const a=new Gauge(), b=new Gauge();
            """;
        var app = ImageOf(AtLevel(3, setup + """
            a.level*=4; b.label="high";
            console.log(a.level,b.level,a.label,b.label);
            """, false, parts));
        await CheckLinkedOutput(app, "12 3 low high\n");
        Assert.Null(AtLevel(3, setup + "a.level='bad';", false, parts).Image);
        Assert.Null(AtLevel(3, setup + "const v:{level:number|string}=a; v.level='bad';", false, parts).Image);
        Assert.Null(AtLevel(3, setup + "a['<accessor:level>']=0;", false, parts).Image);
    }

    // spec: CMP-HIL-006(12), CMP-HIL-011(4,6)
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task MembershipSelectsTheReceiverForAWritableField(int level)
    {
        const string setup = """
            class Item {count=1;}
            interface Row {readonly tag:string;readonly item:Item}
            """;
        var app = ImageOf(AtLevel(level, setup + """
            function use(value:Item|Row):Item {
                if("tag" in value){value.item.count=9; return value.item;}
                return value;
            }
            const n=new Item(); const row:Row={tag:"x",item:n};
            console.log(use(row)===n,use(n)===n,n.count);
            """));
        await CheckLinkedOutput(app, "true true 9\n");
        Assert.Null(AtLevel(level, setup + """
            class Other extends Item { tag="x"; item={count:"s"}; }
            function use(value:Item|Row) { if("tag" in value)value.item.count=5; }
            const other=new Other();const n:Item=other;
            use(n); console.log(other.item.count.toUpperCase());
            """).Image);
        Assert.Null(AtLevel(level, setup + """
            interface Wider {readonly tag:string;readonly item:{count:number|string}}
            function use(value:Item|Wider) { if("tag" in value)value.item.count="bad"; }
            const n=new Item(); const row={tag:"x",item:n};
            use(row); console.log(n.count+1);
            """).Image);
        Assert.Null(AtLevel(level, setup + """function f(x:Item|Row){if("tag" in x)x.item.count="bad";}""").Image);
        Assert.Null(AtLevel(level, setup + """function f(x:Item|Row){if("tag" in x)x.item.count=1;x.item.count=2;}""").Image);
    }

    // spec: CMP-HIL-005(1,4,7)
    [Fact]
    public async Task AnAbsentFallbackCanReachATruthTest()
    {
        const string source = """
            const d:Record<string,number[]>={};
            const m=[[1]].find(x=>x.length>1);
            """;
        var app = ImageOf(AtLevel(3, source + """
            if (d.x??m) console.log("there"); else console.log("gone");
            """));
        await CheckLinkedOutput(app, "gone\n");
        var required = ImageOf(AtLevel(3, source + "const r:number[]=d.x??m; console.log(r.length);"));
        await CheckLinkedOutput(required, "", expectedTrap: "KeyPresent");
    }
}
