namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: TS-CLASS-010(5), VM-VER-017(3)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task FieldOverridesMethod(int level)
    {
        var app = ImageOf(AtLevel(level, """
            class A { m(){return 1;} t(){return this.m();} }
            class B extends A { m=()=>2; }
            abstract class C { abstract m(n:number):number; t(){return this.m(3);} }
            class D extends C { m=(n:number)=>n+1; }
            const b=new B();
            console.log(b.t(),new D().t());
            b.m=()=>5;
            console.log(b.t());
            """));
        await CheckLinkedOutput(app, "2 4\n5\n");
    }

    // spec: CMP-HIL-007
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task TwoAbsents(int level)
    {
        var parts = LibraryOf(AtLevel(level, """
            export class Part { constructor(public text:string){} }
            """, true));
        const string source = """
            import {Part} from 'Parts/file';
            const size=(x:number|null=5):number|null=>x;
            export function build():string {
                const out:string[]=[];
                out.push(`${size(null) ?? 'null'} ${size() ?? 'null'}`);
                return new Part(out.join(';')).text;
            }
            """;
        var client = LibraryOf(Caldril.TypeScript.Frontend.TypeScriptCompiler.CompileHil(
            new Caldril.TypeScript.Frontend.TypeScriptProject("Client", [new("build.ts", source)], null, [parts])
                { RuntimeLibrary = Runtime }, level, HilTests.Library.Value, TestContext.Current.CancellationToken));
        var app = ImageOf(AtLevel(level, "import {build} from 'Client/build'; console.log(build());", false, client, parts));
        await CheckLinkedOutput(app, "null 5\n");
    }

    // spec: TS-ITERATION-007(14)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task IteratorResultJson(int level)
    {
        var app = ImageOf(AtLevel(level, """
            function* g(){ yield 1; return 3; }
            const it=g();
            console.log(JSON.stringify(it.next()));
            console.log(JSON.stringify(it.next()));
            console.log(JSON.stringify([[2].values().next()]));
            """));
        await CheckLinkedOutput(app, "{\"value\":1,\"done\":false}\n{\"value\":3,\"done\":true}\n[{\"value\":2,\"done\":false}]\n");
    }

    // spec: CMP-HIL-001
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task ArrowAfterTypeArguments(int level)
    {
        var app = ImageOf(AtLevel(level, """
            const f=():Array<number>=>[1];
            const g=():Array<Array<number>>=>[[2]];
            const h=():Array<Array<Array<number>>>=>[[[3]]];
            type Id<T>=T;
            const j=():Id<Id<Id<Id<number>>>>=>4;
            console.log(f().join(),g().join(),h().join(),j());
            """));
        await CheckLinkedOutput(app, "1 2 3 4\n");
    }

    // spec: TS-BYTES-002(13)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task LengthOnlyByteSource(int level)
    {
        var app = ImageOf(AtLevel(level, """
            function make(x:{length:number}){return new Uint8Array(x).join()+"/"+Uint8Array.from(x).join();}
            const row={length:2,1:7};
            console.log(make({length:2}),make(row));
            const n=3;
            console.log(Uint32Array.from({length:n}).join(), new Uint8Array({length:n}).join(),
                Float64Array.from({length:2.5}).join(),new Int16Array({length:-2}).length);
            """));
        await CheckLinkedOutput(app, "0,0/0,0 0,7/0,7\n0,0,0 0,0,0 NaN,NaN 0\n");
    }

    // spec: TS-ASYNC-014(2)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task PromiseContainerAlias(int level)
    {
        var app = ImageOf(AtLevel(level, """
            const xs=[1];
            const p=Promise.resolve(xs);
            const q:Promise<readonly (number|null)[]>=p;
            const a=await q;
            xs.push(2);
            console.log((await q).at(0) ?? 0,a.length,a===xs);
            const d=Promise.resolve<Record<string,number>>({a:7});
            const e:Promise<Record<string,number|null>>=d;
            console.log((await e).a ?? 0,(await e)===(await d));
            """));
        await CheckLinkedOutput(app, "1 2 true\n7 true\n");
    }

    // spec: CMP-HIL-011(4)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task MixedBuiltinMembers(int level)
    {
        var app = ImageOf(AtLevel(level, """
            function f(x:string|{trim():string}){return x.trim();}
            function size(x:Map<string,number>|{size:number}|Set<number>){return x.size;}
            function has(x:Set<number>|{has(n:number):boolean}){return x.has(2);}
            function at(x:Uint8Array|{at(n:number):number}){return x.at(0);}
            console.log(f(' a '),f({trim(){return "o";}}),size({size:4}),size(new Map<string,number>()),size(new Set([1])));
            console.log(has(new Set([2])),has({has(n){return n===1;}}),at(new Uint8Array([5])),at({at(n){return n+6;}}));
            """));
        await CheckLinkedOutput(app, "a o 4 0 1\ntrue false 5 6\n");
    }

    // spec: CMP-HIL-019(2)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task ImportedDisposal(int level)
    {
        var parts = LibraryOf(AtLevel(level, """
            export class A { [Symbol.dispose](x?:number){console.log("dispose",x);} }
            """, true));
        var app = ImageOf(AtLevel(level, """
            import {A} from "Parts/file";
            { using a=new A(); console.log("body"); }
            """, false, parts));
        await CheckLinkedOutput(app, "body\ndispose undefined\n");
    }

    // spec: CMP-HIL-019(2)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task DisposalGetter(int level)
    {
        var app = ImageOf(AtLevel(level, """
            class R { get [Symbol.dispose](){console.log("get");return ()=>console.log("end");} }
            { using a=new R(); console.log("body"); }
            """));
        await CheckLinkedOutput(app, "get\nbody\nend\n");
    }

    // spec: TS-ASSIGN-024(42)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task WantedTSASSIGN02442(int level)
    {
        var app = ImageOf(AtLevel(level, """
            interface Events { open: string; close: number }
            class Emitter<E> {
              emit<K extends keyof E>(name: K, value: E[K]): number { return 0; }
            }
            class Recorder<E> extends Emitter<E> {
              constructor(readonly history: { [K in keyof E]: E[K][] }) { super(); }
              override emit<K extends keyof E>(name: K, value: E[K]): number {
                const seen: E[K][] = this.history[name];
                return seen.push(value);
              }
            }
            const events: Emitter<Events> = new Recorder<Events>({ open: [], close: [1] });
            console.log(events.emit("open", "a"), events.emit("close", 2));
            """));
        await CheckLinkedOutput(app, "1 2\n");
    }

    // spec: TS-ASSIGN-024(52)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task WantedTSASSIGN02452(int level)
    {
        var app = ImageOf(AtLevel(level, """
            type Listeners<E> = { [K in keyof E]: ((value: E[K]) => void)[] };
            interface Events { open: string; close: number }
            class Emitter<E> {
              constructor(protected listeners: Listeners<E>) {}
              of<K extends keyof E>(name: K): Listeners<E>[K] { return this.listeners[name]; }
            }
            class CountingEmitter<E> extends Emitter<E> {
              reads = 0;
              override of<K extends keyof E>(name: K): Listeners<E>[K] { this.reads++; return super.of(name); }
            }
            const events: Emitter<Events> = new CountingEmitter<Events>({ open: [() => {}], close: [] });
            const names: (keyof Events)[] = ["open", "close"];
            console.log(names.map((name) => `${name} ${events.of(name).length}`).join(", "));
            """));
        await CheckLinkedOutput(app, "open 1, close 0\n");
    }

    // spec: TS-ASSIGN-024(57)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task WantedTSASSIGN02457(int level)
    {
        var parts = LibraryOf(AtLevel(level, """
            export type Rules<E> = { [K in keyof E]: (value: E[K]) => boolean };
            export function check<E, K extends keyof E>(rules: Rules<E>, key: K, value: E[K]): boolean {
              const rule = rules[key];
              return rule(value);
            }
            """, true));
        var app = ImageOf(AtLevel(level, """
            import { check, type Rules } from "Parts/file";
            interface User { name: string; age: number }
            const rules: Rules<User> = { name: (v) => v.length > 0, age: (v) => v >= 18 };
            console.log(check(rules, "name", "Ann"), check(rules, "age", 12));
            """, false, parts));
        await CheckLinkedOutput(app, "true false\n");
    }

    // spec: TS-LINK-023(16)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task WantedTSLINK02316(int level)
    {
        var parts = LibraryOf(AtLevel(level, """
            export function origin(): { key: number } { return { key: 4 }; }
            """, true));
        var app = ImageOf(AtLevel(level, """
            import { origin } from "Parts/file";
            class Table<K> {
              put<V>(entry: { key: K }, value: V): string { return "base"; }
            }
            class NumberTable extends Table<number> {
              override put<V>(entry: { key: number }, value: V): string { return `number ${entry.key + 1}`; }
            }
            const table: Table<number> = new NumberTable();
            console.log(table.put(origin(), "x"));
            """, false, parts));
        await CheckLinkedOutput(app, "number 5\n");
    }

    // spec: TS-LINK-024(6)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task WantedTSLINK0246(int level)
    {
        // The unchecked index in this provider requires level 2.
        var parts = LibraryOf(AtLevel(2, """
            export function at<T extends readonly (string | number)[]>(items: T): T[number];
            export function at<T extends readonly (string | number)[]>(items: T, index: number): T[number];
            export function at<T extends readonly (string | number)[]>(items: T, index: number = 0): T[number] {
              return items[index];
            }
            """, true));
        var app = ImageOf(AtLevel(level, """
            import { at } from "Parts/file";
            const sizes: number[] = [4, 9];
            console.log(at(sizes) + 1, at(sizes, 1) + 1);
            """, false, parts));
        await CheckLinkedOutput(app, "5 10\n");
    }

    // spec: TS-CLASS-008(5)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task GetterForAbstractField(int level)
    {
        var app = ImageOf(AtLevel(level, """
            abstract class S { abstract readonly name:string; d(){return "x"+this.name;} }
            class B extends S { get name(){return "q";} }
            class C extends S { name="r"; }
            console.log(new B().d(),new C().d());
            """));
        await CheckLinkedOutput(app, "xq xr\n");
    }

    // spec: TS-ITERATION-003(26)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task OptionalAsyncIterator(int level)
    {
        var app = ImageOf(AtLevel(level, """
            interface S { [Symbol.iterator]():Iterator<number>; [Symbol.asyncIterator]?():AsyncIterator<string>; }
            class Both {
              *[Symbol.iterator](){ console.log("sync"); yield 1; }
              async *[Symbol.asyncIterator](){ console.log("async"); yield "a"; }
            }
            async function run(s:S){for await(const x of s) console.log(x);}
            await run(new Both());
            """));
        await CheckLinkedOutput(app, "async\na\n");
    }

    // spec: TS-RECORD-001(1)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task DictionaryUnionStorage(int level)
    {
        var app = ImageOf(AtLevel(level, """
            type U=Record<string,number>|Record<string,boolean>|number;
            class C{x:U=1; static y:U=1;}
            const c=new C(); c.x={w:1}; console.log(c.x.w ?? 0);
            C.y={w:true}; console.log(C.y.w ?? false);
            const row:{x:U}={x:{w:3}};console.log(JSON.stringify(row.x));
            """));
        await CheckLinkedOutput(app, "1\ntrue\n{\"w\":3}\n");
    }

    // spec: TS-ARRAY-009(4)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task NegativeFlatDepth(int level)
    {
        var app = ImageOf(AtLevel(level, """
            const d=-1;
            console.log([[1],[2]].flat(d).length,JSON.stringify([[1],[2]].flat(d)));
            """));
        await CheckLinkedOutput(app, "2 [[1],[2]]\n");
    }

    // spec: TS-CLASS-003(1)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task AccessorDataSlot(int level)
    {
        var app = ImageOf(AtLevel(level, """
            interface I { get x(): number; set x(v: number | string); }
            function set(o: I) { o.x = "7"; console.log(o.x, typeof o.x); }
            const o = {x: 1};
            set(o);
            console.log(o.x, typeof o.x);
            class Data { x = 1; }
            const d = new Data();
            set(d);
            console.log(d.x, typeof d.x);
            const v: I = {x: 1};
            v.x = "7";
            console.log(v.x, typeof v.x);
            """));
        await CheckLinkedOutput(app, "7 string\n7 string\n7 string\n7 string\n7 string\n");
    }

    // spec: TS-LINK-001(5), TS-LINK-005(10)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task ImportedErrorMembership(int level)
    {
        var parts = LibraryOf(AtLevel(level, """
            export class Fault extends Error { code = 7; constructor() { super("failed"); } }
            """, true));
        var app = ImageOf(AtLevel(level, """
            import { Fault } from "Parts/file";
            function check(value: object) { console.log("code" in value, "other" in value); }
            const e = new Fault();
            console.log("code" in e);
            check(e);
            try { throw e; } catch (err) { if (err instanceof Fault) console.log("code" in err); }
            """, false, parts));
        await CheckLinkedOutput(app, "true\ntrue false\ntrue\n");
    }

    // spec: CMP-HIL-005(2,6), INTRINSIC-013(4)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task ShadowedViewBounds(int level)
    {
        var app = AtLevel(level, """
            function f(a: Uint8Array): number {
                if (a.length > 0) {
                    { const a = new Uint8Array(0); a[0] = 1; return a.length; }
                }
                return -1;
            }
            function observe(b: Uint8Array, n: number) {
                if (0 < b.length) {
                    const b = new Uint8Array(n);
                    b[0] = 3;
                    console.log(b.at(0));
                }
            }
            console.log(f(new Uint8Array(1)));
            observe(new Uint8Array(2), 0);
            observe(new Uint8Array(2), 1);
            """);
        if (level == 4)
        {
            Assert.Null(app.Image);
            Assert.Equal(2, app.Diagnostics.Items.Count(d => d.Message.Contains("typed-array write", StringComparison.Ordinal)));
        }
        else await CheckLinkedOutput(ImageOf(app), "0\nundefined\n3\n");
    }
}
