using Caldril.Diagnostics;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-014(9)
    [Fact]
    public void InheritedConstructionArguments()
    {
        const string make = "class A{static make(){return new this()}}";
        OutOfProfile(4, make + "class B extends A{constructor(n:number){super()}} B.make();", "incompatible constructor");
        ImageOf(AtLevel(4, make + "class B extends A{constructor(n=2){super()}} B.make();"));
        const string pass = "class A{constructor(n:number){}static make(n:number){return (()=>new this(n))()}}";
        OutOfProfile(4, pass + "class B extends A{constructor(n:1){super(n)}} B.make(2);", "incompatible constructor");
        ImageOf(AtLevel(4, pass + "class B extends A{constructor(n:number|string){super(1)}} B.make(2);"));
    }

    // spec: CMP-HIL-006(12)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void GeneratorInputView(int level)
    {
        const string source = "function* g():Generator<number,void,number>{const n=yield 1;console.log(n)}";
        OutOfProfile(level, source + "const v:Generator<number,void,number|string>=g();v.next();v.next('bad');", "exposed signature");
        ImageOf(AtLevel(level, source + "const v:Generator<number,void,1>=g();v.next();v.next(1);"));
    }

    // spec: CMP-HIL-005(3), CMP-HIL-007(5)
    [Fact]
    public void IndexedSpreadUsesSynthesizedConstraint()
    {
        var library = LibraryOf(Project(new("Lib", [new("event.ts", """
            export class Events<E extends Record<string,readonly unknown[]>> {
              call<K extends keyof E>(f:(...a:E[K])=>void,...args:E[K]):void { f(...args); }
            }
            """)], null, [])));
        var bad = Project(new("App", [new("main.ts", """
            import { Events } from 'Lib/event';
            new Events<{n:[number]}>().call<'n'>(x=>console.log(x),'bad');
            """)], "main.ts", [library]));
        Assert.Contains(bad.Diagnostics.Items, d => d.Message.Contains("number", StringComparison.Ordinal));
    }

    // spec: CMP-HIL-007(5)
    [Fact]
    public async Task CallbackBinderStorage()
    {
        LibraryOf(Project(new("Lib", [new("record.ts", """
            export interface Group<K>{key:K}
            export function group<K>(k:K):()=>Generator<Group<K>>{return function*(){yield {key:k}};}
            """)], null, [])));
        var nested = LibraryOf(Project(new("Lib", [new("nested.ts", """
            export function pass<T>(x:T):T{return x}
            export function use<A>(a:A):()=>A[]{return function(){return pass<A[]>([a])}}
            """)], null, [])));
        await CheckLinkedOutput(ImageOf(Project(new("App", [new("main.ts",
            "import {use} from 'Lib/nested'; console.log(use(3)().join(),use('a')().length);")], "main.ts", [nested]))), "3 1\n");
    }

    // spec: CMP-HIL-006(12,16), CMP-HIL-008(4), CMP-HIL-009(3)
    [Fact]
    public async Task FreshFactoryFieldStorage()
    {
        const string wrap = "function wrap<T>(a:T):T[]{return [a]}";
        var app = ImageOf(AtLevel(3, wrap + """
            const a:Record<string,number>[] = wrap({u:1});
            a[0]['v']=2;
            const b:{v:(number|string)[]}[] = wrap({v:[1]});
            b[0].v.push('x');
            console.log(Object.keys(a[0]).join(), b[0].v.join());
            """));
        await CheckLinkedOutput(app, "u,v 1,x\n");
        OutOfProfile(3, wrap + "const v=[1]; const a:{v:(number|string)[]}[]=wrap({v}); a[0].v.push('bad');", "original type");
        Assert.False(AtLevel(3, wrap + "const a:Record<string,number>[]=wrap({u:'bad'});").Succeeded);
    }

    // spec: CMP-HIL-009(8), CMP-HIL-006(12)
    [Fact]
    public async Task ReadonlyTableField()
    {
        const string source = """
            interface Wide { readonly v:ReadonlyMap<string,number|string> }
            class Narrow implements Wide { v=new Map<string,number>([['k',1]]) }
            function read(w:Wide){return w.v.get('k')}
            const n=new Narrow();
            """;
        await CheckLinkedOutput(ImageOf(AtLevel(4, source +
            "console.log(read(n));n.v.set('k',2);console.log(read(n));")), "1\n2\n");
        OutOfProfile(4, "class N{v=new Map<string,number>()} function put(w:{v:Map<string,number|string>}){w.v.set('k','bad')} put(new N());", "type");
    }

    // spec: CMP-HIL-006(15), CMP-HIL-011(2)
    [Theory]
    [InlineData("set(r,'v',3);console.log(Object.keys(r).join(),r['v']??-1);", "u,v 3\n")]
    [InlineData("console.log(get(r,'u'));", "1\n")]
    public async Task PublishedDictionaryKey(string call, string expected)
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", KeyedLibrary)], null, [])));
        const string use = "import {get,set} from 'Parts/lib'; const r:Record<string,number>={u:1};";
        await CheckLinkedOutput(ImageOf(Project(new("App", [new("main.ts", use + call)], "main.ts", [parts]))), expected);
        Assert.False(Project(new("App", [new("main.ts", use + "set(r,'x','bad');")], "main.ts", [parts])).Succeeded);
    }

    // spec: CMP-GENERICS-014(4), CMP-HIL-005(3)
    [Fact]
    public async Task LinkedGenericReceiverResult()
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", """
            export class Base<T>{
              items:T[]=[];constructor(first:T){this.items.push(first)}
              add(x:T):this{this.items.push(x);return this}
              count(){return this.items.length}
            }
            """)], null, [])));
        const string use = "import {Base} from 'Parts/lib';class Leaf extends Base<string>{last='z'} const l=new Leaf('p');";
        await CheckLinkedOutput(ImageOf(Project(new("App", [new("main.ts", use +
            "console.log(l.add('q').last,l.count(),l.items.join());")], "main.ts", [parts]))), "z 2 p,q\n");
        Assert.False(Project(new("App", [new("main.ts", use + "l.add(42);")], "main.ts", [parts])).Succeeded);
    }

    // spec: CMP-HIL-006(15), CMP-HIL-008(3)
    [Fact]
    public async Task PublishedDictionaryStillChecksKeys()
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", KeyedLibrary)], null, [])));
        var bad = Project(new("App", [new("main.ts", """
            import {set} from 'Parts/lib';
            const r:Readonly<Record<string,number>>={u:1};
            set(r,'v',2);
            """)], "main.ts", [parts]));
        Assert.Contains(bad.Diagnostics.Items, d => d.Message.Contains("Treating a readonly member as writable", StringComparison.Ordinal));
        var missing = ImageOf(Project(new("App", [new("main.ts", """
            import {get} from 'Parts/lib';
            const r:Record<string,number>={u:1};
            console.log(get(r,'absent'));
            """)], "main.ts", [parts])));
        await CheckLinkedOutput(missing, "", expectedTrap: "TypeMismatch");
    }

    // spec: CMP-HIL-006(16)
    [Theory]
    [InlineData("const d:D=new C()")]
    [InlineData("const d:D=true?new C():{x:1}")]
    [InlineData("const d:D|null=new C()")]
    [InlineData("const d:D[]=[new C()]", Narrowed)]
    [InlineData("const d:{item:D}={item:new C()}", Narrowed)]
    [InlineData("function f():D{return new C()}", Narrowed)]
    [InlineData("const d:()=>D=()=>new C()")]
    [InlineData("const d:Promise<D>=Promise.resolve(new C())")]
    [InlineData("function f(d:D){} f(new C())")]
    public void ClassIsNotAnEmptyOptionalSlot(string use, string reason = "undeclared optional member") =>
        OutOfProfile(4, "class C{x=1} type D={x:number,y?:string};" + use, reason);

    private const string Narrowed = "Keeping a narrowed object type";

    [Fact]
    public void RecordHasEmptyOptionalSlot() =>
        ImageOf(AtLevel(4, "type D={x:number,y?:string};const d:D=true?{x:1}:{x:2}; d.y='b';"));

    // spec: CMP-HIL-005(3)
    [Fact]
    public async Task GenericOrderByCall()
    {
        await CheckLinkedOutput(ImageOf(AtLevel(4, """
            function less<T>(a:T,b:T){return a<b}
            console.log(less(1,2),less("9","10"),less(2n,10n),less<1|2>(2,1))
            """)), "true false true false\n");
        await CheckLinkedOutput(ImageOf(AtLevel(4, """
            export function le<T extends number>(a:T,b:T){return a<=b}
            export function narrow<T>(a:T,b:T){return typeof a==="string" && typeof b==="string" && a>=b}
            console.log(le(1,1),narrow("b","a"))
            """)), "true true\n");
    }

    [Theory]
    [InlineData("f(true,false)")]
    [InlineData("f({},{})")]
    [InlineData("f<string|number>('x',1)")]
    [InlineData("f<1|'a'>(1,'a')")]
    [InlineData("const g=f; g(true,false)")]
    [InlineData("export {f}")]
    public void GenericOrderNeedsKnownKind(string use) =>
        OutOfProfile(4, "function f<T>(x:T,y:T){return x<y} f(1,2);" + use, "Arithmetic");

    // spec: CMP-HIL-009
    [Fact]
    public async Task UnwrittenStringJoin() =>
        await CheckLinkedOutput(ImageOf(AtLevel(4, """
            function f(n:number){return new Array<string>(n).join("-")}
            console.log(f(4),new Array<string>(3).join(),f(0).length,f(1).length)
            let x=3;
            function sep(){x=10;return "!"}
            console.log(new Array<string>(x).join(sep()),x);
            console.log(new Array<string>(3).join(undefined),new Array<string>(100000).join("").length);
            try{console.log(new Array<string>(-1).join("x"))}catch(e){console.log("negative")}
            """)), "--- ,, 0 0\n!! 10\n,, 0\nnegative\n");

    [Theory]
    [InlineData("console.log(new Array<string>(3)[0])")]
    [InlineData("console.log(new Array<string>(3).at(1))")]
    [InlineData("console.log([...new Array<string>(3)])")]
    [InlineData("for(const s of new Array<string>(3)) console.log(s)")]
    [InlineData("console.log(new Array<number>(3).join())")]
    [InlineData("console.log(new Array<'x'>(3).join())")]
    [InlineData("const a=['x']; a.length=3")]
    public void UnwrittenSlotIsNotAnItem(string source) => OutOfProfile(4, source, "hole");

    // spec: CMP-HIL-005(3)
    [Fact]
    public async Task GenericOrderByKey()
    {
        const string less = "function less<T>(a:T,b:T,k:keyof T){return a[k]<b[k]}";
        const string values = "const a={q:'A',b:false};const b={q:'B',b:true};";
        await CheckLinkedOutput(ImageOf(AtLevel(4, less + values + "console.log(less(a,b,'q'))")), "true\n");
        OutOfProfile(4, less + values + "less(a,b,'q');less(a,b,'b')", "Arithmetic");
        const string forwarded = "function f<T>(a:T,b:T){return a>b} function g<U>(a:U,b:U){return f(a,b)}";
        await CheckLinkedOutput(ImageOf(AtLevel(4, forwarded + "console.log(g(2,1))")), "true\n");
        OutOfProfile(4, forwarded + "g(2,1);g(true,false)", "Arithmetic");
    }

    // spec: CMP-HIL-006(12), CMP-HIL-010(4)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task UnknownPositionOfRest(int level)
    {
        await CheckLinkedOutput(ImageOf(AtLevel(level, """
            function first(x:unknown){console.log(typeof x,x)}
            const f:(...args:unknown[])=>void=first;
            f(1,2);f('a');f();
            const g:(...args:unknown[])=>string=x=>typeof x;
            console.log(g(),g([]),g(1,'x'))
            """)), "number 1\nstring a\nundefined undefined\nundefined object number\n");
        OutOfProfile(level, "const f:(...args:number[])=>void=(x:number)=>console.log(x);", "requires more arguments");
    }

    // spec: CMP-HIL-006(12,16), CMP-HIL-005(3)
    [Fact]
    public async Task DestinationResultsThroughCallbacks()
    {
        const string source = """
            type M=(number|string)[]
            function wrap<T>(x:T):T[]{return [x]}
            function show(x:M){x.push("x"); console.log(x.join())}
            """;
        await CheckLinkedOutput(ImageOf(AtLevel(4, source + """

            const r:M[]=[1,2].map(x=>wrap(x));show(r[0]);
            const f:()=>M=()=>wrap(1);show(f());
            async function later<T>(x:T):Promise<T[]>{return [x]}
            const p:Promise<M>=later(1);show(await p);
            const g:()=>Promise<M>=async()=>wrap(1);show(await g());
            """)), "1,x\n1,x\n1,x\n1,x\n");
        const string map = "\nconst r:M[]=[1,2].map(x=>wrap(x));";
        OutOfProfile(4, source + map + "show(r[2]);", "indexed read");
        OutOfProfile(4, source + map + "r.pop();show(r[1]);", "indexed read");
        OutOfProfile(4, source + map + "const a=r;a.pop();show(r[1]);", "indexed read");
        OutOfProfile(4, source + "\nconst a=[1];const f:()=>M=()=>a;show(f());", "incompatible type");
        OutOfProfile(4, source + "\nconst a=[1];async function later<T>(x:T[]){return x}const p:Promise<M>=later(a);show(await p);", "incompatible type");
    }

    // spec: CMP-HIL-006(12,16)
    [Fact]
    public async Task RestExcludesOnlyRemovedKeys()
    {
        const string source = "type D={b:number,a?:string};const o={a:1,b:2};const {a,...rest}=o;";
        await CheckLinkedOutput(ImageOf(AtLevel(4, source +
            "console.log(Object.keys(rest).join(),rest.b);const d:D=rest;console.log('a' in d,d.b);d.a='s';console.log(Object.keys(d).join(),d.a)")), "b 2\nfalse 2\nb,a s\n");
        OutOfProfile(4, source + "const d:{b:number,c?:string}=rest;", "another reference");
        OutOfProfile(4, source + "rest.b=3;const d:D=rest;", "another reference");
        OutOfProfile(4, source + "const old=rest;const d:D=rest;", "another reference");
        OutOfProfile(4, source + "function keep(x:object){} keep(rest);const d:D=rest;", "another reference");
        OutOfProfile(4, source + "const d:{b:number|string,a?:string}=rest;d.b='x';", "incompatible type");
    }

    // spec: CMP-SOURCE-009(1), CMP-HIL-007(2)
    [Fact]
    public void JsonAdviceOnCheckerError()
    {
        const string text = "class S{id=1}const item=new S();const data:JsonValue={rows:[{item}]};";
        var error = Assert.Single(AtLevel(4, text).Diagnostics.Items);
        Assert.Equal("TS2322", error.ExternalCode);
        var note = Assert.Single(error.Notes, n => n.Message.Contains("rows[].item", StringComparison.Ordinal));
        Assert.Equal(text.LastIndexOf("item", StringComparison.Ordinal), note.Span.Start);
        Assert.Contains("item.id", note.Message);
        ImageOf(AtLevel(4, text.Replace("[{item}]", "[{item:{id:item.id}}]", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task JsonAdviceCopiesOnlyFreshItems()
    {
        const string text = "function emit(v:JsonValue){console.log(JSON.stringify(v))}const xs=[1];const ks=['a'];";
        await CheckLinkedOutput(ImageOf(AtLevel(4, text +
            "emit({rows:xs.map(n=>({tags:[...ks]}))})")), "{\"rows\":[{\"tags\":[\"a\"]}]}\n");
        Assert.Null(AtLevel(4, text + "emit({rows:xs.map(n=>({tags:ks}))})").Image);
    }

    [Fact]
    public void APatternWritesAMemberOfALinkedType()
    {
        var parts = LibraryOf(AtLevel(3, "export interface Batch{items:Iterable<number>}export function run<T>(f:()=>T){return f()}", true));
        const string program = """
            import type {Batch} from 'Parts/file.ts';
            export function f(b:Batch,xs:number[][]){[b.items]=xs;for(b.items of xs){}}
            """;
        ImageOf(AtLevel(3, program, false, parts));
    }

    // spec: CMP-HIL-017(1,2,4)
    [Fact]
    public async Task ErasedArrayLoopReadsLiveSlots()
    {
        const string source = """
            function sum(xs:Iterable<number>,a:number[]){
                let n=0;
                for(const x of xs){
                    if(x===1){a.push(3);continue}
                    if(x===4)break;
                    n+=x;
                }
                return n;
            }
            const a=[1,2];
            function* g(){try{yield 2;yield 4;yield 9}finally{console.log('closed')}}
            console.log(sum(a,a),sum(new Set([2,3,4,9]),a),sum(g(),a));
            function shrink(xs:Iterable<number>,a:number[]){
                for(const x of xs){console.log(x);a.pop()}
            }
            const b=[6,7,8];shrink(b,b);
            """;
        await CheckLinkedOutput(ImageOf(AtLevel(4, source)), "closed\n5 5 2\n6\n7\n");
        Assert.Null(AtLevel(4, source + "\nsum(['bad'],a)").Image);
    }
}
