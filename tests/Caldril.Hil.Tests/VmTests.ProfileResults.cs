namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-006(16). Reserve the field without making it present.
    [Theory]
    [InlineData("const labels:Label[]=['a'].map(name=>({name}));")]
    [InlineData("const make:()=>Label=()=>({name:'a'}); const labels=[make()];")]
    [InlineData("const make=()=>({name:'a'}); const label:Label=make(); const labels=[label];")]
    [InlineData("const make=async()=>({name:'a'}); const p:Promise<Label>=make(); const labels=[await p];")]
    [InlineData("const p:Promise<Label>=Promise.resolve('a').then(name=>({name})); const labels=[await p];")]
    [InlineData("const p:Promise<Label>=Promise.resolve({name:'a'}); const labels=[await p];")]
    [InlineData("async function make():Promise<Label>{return {name:'a'}} const labels=[await make()];")]
    [InlineData("const make:()=>Promise<Label>=async()=>({name:'a'}); const labels=[await make()];")]
    public async Task ProfileResultsOptional(string source)
    {
        const string type = "interface Label { name:string; note?:string } ";
        foreach (var level in new[] { 2, 3, 4 })
        {
            var image = ImageOf(AtLevel(level, type + source + """
                labels.forEach(label=>{console.log('note' in label); label.note='n'});
                labels.forEach(label=>console.log(label.name,label.note));
                """));
            await CheckLinkedOutput(image, "false\na n\n");
        }
    }

    // spec: CMP-HIL-006(12). A promise of a pre-existing object still shares it.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ProfileResultsAliases(int level)
    {
        const string start = "interface Label{name:string;note?:string} const x={name:'a'};const p:Promise<Label>=";
        OutOfProfile(level, start + "Promise.resolve(x);(await p).note='x';", "original type");
        OutOfProfile(level, start + "Promise.resolve(1).then(()=>x);(await p).note='x';", "original type");
    }

    // spec: CMP-HIL-006(14)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ProfileResultsClasses(int level)
    {
        const string classes = "class A{x=1} class B{x=2} class D extends A{} ";
        OutOfProfile(level, classes + "const k:()=>Promise<A>=async()=>new B(); await k()", "Construct an instance");
        OutOfProfile(level, classes + "function f(a:A=new B()){return a}", "Construct an instance");
        ImageOf(AtLevel(level, classes + "const k:()=>Promise<A>=async()=>new D(); function f(a:A=new A()){return a} f(await k())"));
        ImageOf(AtLevel(level, classes + "const k:()=>Promise<{x:number}>=async()=>new B();"));
    }

    // spec: CMP-HIL-006(14)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ProfileResultsFilter(int level)
    {
        const string list = "const xs:unknown[]=[1];";
        foreach (var use in new[] { "xs.filter((x):x is {a:number}=>true)",
            "function isN(x:unknown):x is number{return true} xs.filter(isN)" })
        {
            if (level == 4) OutOfProfile(level, list + use, "Test the element");
            else ImageOf(AtLevel(level, list + use));
        }
        ImageOf(AtLevel(level, list + "const no=false;xs.filter((x):x is number=>no)"));
        ImageOf(AtLevel(level, "function isN(x:unknown):x is number{return true} [1,2].filter(isN)"));
        ImageOf(AtLevel(level, list + "xs.filter((x):x is number=>typeof x==='number');xs.filter(()=>true)"));
        ImageOf(AtLevel(level, "class K{a=1} const isK=(x:unknown):x is {a:number}=>x instanceof K; function f(xs?:unknown[]){return xs?.filter(isK)}"));
        ImageOf(AtLevel(level, "function f(xs:({kind:'a'}|{kind:'b'})[]){return xs.filter((x):x is {kind:'a'}=>x.kind==='a')}"));
    }

    // spec: CMP-HIL-006(14)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ProfileResultsText(int level)
    {
        const string method = "class A{toString(n:number){return 'a'+n}} ";
        OutOfProfile(level, method + "[new A()].join()", "Call toString");
        OutOfProfile(level, method + "String(new A())", "Call toString");
        OutOfProfile(level, "function f(b:boolean){return String(b?new Map<string,number>():'s')}", "Format the entries");
        ImageOf(AtLevel(level, method + "[new A().toString(1)].join()"));
        ImageOf(AtLevel(level, "class A{toString(){return 'a'}} [new A()].join();String(new Map<string,number>().size)"));
        ImageOf(AtLevel(level, "function f(String:(x:Map<string,number>)=>string){return String(new Map<string,number>())}"));
    }

    // spec: CMP-HIL-006(14)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ProfileResultsSkipped(int level)
    {
        const string head = "function f(a:boolean|undefined){let y:number;";
        const string condition = "if(a??((y=5),false))return 0;";
        foreach (var use in new[] { condition + "return y}", "if(a??((y=1),false)){y=2}else{return y}return y}" })
        {
            if (level == 4) OutOfProfile(level, head + use, "before the condition");
            else ImageOf(AtLevel(level, head + use));
        }
        ImageOf(AtLevel(level, head + condition + "y=4;return y}"));
        ImageOf(AtLevel(level, head + "if(a&&((y=5),true))return y;return 0}"));
        ImageOf(AtLevel(level, "function f(a:string[]|undefined){let y:number;if(a??((y=5),undefined))return 0;return y}"));
    }

    // spec: CMP-HIL-006(14)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ProfileResultsInstance(int level)
    {
        OutOfProfile(level, "function f():void{} const x:object={}; x instanceof f", "Test against a class");
        ImageOf(AtLevel(level, "class A{} const C=A; const x:object={}; x instanceof C; x instanceof Error"));
    }

    // spec: CMP-HIL-006(14)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ProfileResultsSpread(int level)
    {
        OutOfProfile(level, "const y=()=>1;const r:{b:number}={b:1,...y}", "Copy its known properties");
        OutOfProfile(level, "const y=()=>1;function f(b:boolean){return {b,...(b?y:{})}}", "Copy its known properties");
        ImageOf(AtLevel(level, "const x={f:()=>1};const r={b:1,...x}; console.log(r.f())"));
    }

    // spec: CMP-HIL-006(15)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ProfileResultsNamedWrites(int level)
    {
        const string dict = "function f(d:{[k:string]:number;size:1},k:string){";
        OutOfProfile(level, dict + "d[k]=7}", "known writable key");
        OutOfProfile(level, "function f(d:{[k:string]:number;readonly a:number},k:string){d[k]=1}", "known writable key");
        const string both = "type T={readonly a:number}&{a:number};function f(x:T){";
        OutOfProfile(level, both + "x.a=2}", "writable copy");
        OutOfProfile(level, both + "x['a']=2}", "writable copy");
        OutOfProfile(level, "type U={readonly kind:'x'}|{readonly kind:'y'};function f(t:U&{kind:'x'}){t.kind='x'}", "writable copy");
        ImageOf(AtLevel(level, dict + "d[k]=1;d['other']=7;return d.size}"));
        ImageOf(AtLevel(level, "function f(x:{readonly [k:string]:number;a:number}){x.a=2;return x.a}"));
        ImageOf(AtLevel(level, both + "const copy={a:x.a};copy.a=1}"));
        ImageOf(AtLevel(level, "function f(d:{[k:string]:number;size:number},k:string){d[k]=7}"));
    }

    // spec: CMP-HIL-006(14)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ProfileResultsAdoption(int level)
    {
        const string later = "class Later{then(f:()=>void){f()}} ";
        foreach (var method in new[] { "all", "allSettled", "any", "race" })
            OutOfProfile(level, later + $"await Promise.{method}([Promise.resolve(1),new Later()])", "Implement PromiseLike");
        OutOfProfile(level, "await Promise.resolve({then(){}})", "Implement PromiseLike");
        ImageOf(AtLevel(level, "await Promise.all([Promise.resolve(1),2]);await Promise.resolve({then:1})"));
        ImageOf(AtLevel(level, "function f(x:PromiseLike<number>){return Promise.resolve(x)}"));
        ImageOf(AtLevel(level, later + "function f(){return Promise.reject(new Later())}"));
    }

    // spec: CMP-HIL-006(15)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ProfileResultsSteps(int level)
    {
        const string generator = "function* g():Generator<number,void,unknown>{yield 1} ";
        OutOfProfile(level, generator + "const r=g().next();r.done=true", "Copy done and value");
        OutOfProfile(level, generator + "const r=g().next();const a=r;a['value']=2", "Copy done and value");
        ImageOf(AtLevel(level, generator + "const r=g().next();const copy={done:r.done,value:r.value};copy.done=true"));
        ImageOf(AtLevel(level, "class C{next(){return {done:false,value:1}}} const r=new C().next();r.value=2"));
    }

    // spec: CMP-HIL-006(14)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ProfileResultsJoin(int level)
    {
        OutOfProfile(level, "function f(xs:Function[]){return xs.join()}", "explicit strings");
        OutOfProfile(level, "[()=>1].join()", "explicit strings");
        const string join = "const f=(xs:unknown[])=>xs.join();";
        OutOfProfile(level, join + "f([()=>1])", "explicit strings");
        OutOfProfile(level, "const xs:unknown[]=[()=>1]; xs.join()", "explicit strings");
        ImageOf(AtLevel(level, "function f(xs:unknown[]){if(xs.every(x=>typeof x==='string'))return xs.join();return ''} f([()=>1])"));
        ImageOf(AtLevel(level, join + "f([1,'two']);[()=>1].map(f=>String(f())).join()"));
        ImageOf(AtLevel(level, "const f=(xs:unknown[])=>xs.length; f([()=>1])"));
    }

    // spec: CMP-HIL-006(14)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ProfileResultsDelegation(int level)
    {
        const string cursor = """
            const inner=Promise.resolve(1);
            class Cursor { async next():Promise<IteratorResult<Promise<number>,undefined>>{return {done:false,value:inner}} }
            class Source { [Symbol.asyncIterator]():Cursor{return new Cursor()} }
            async function* all():AsyncGenerator<number,void,unknown>{yield* new Source()}
            """;
        OutOfProfile(level, cursor, "Await the value");
        ImageOf(AtLevel(level, cursor.Replace("Promise<number>,", "number,", StringComparison.Ordinal)
            .Replace("value:inner", "value:await inner", StringComparison.Ordinal)));
        ImageOf(AtLevel(level, "async function* all(){yield* [Promise.resolve(1)]}"));
    }

    // spec: CMP-HIL-006(15)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ProfileResultsDeclarations(int level)
    {
        const string classes = "class A{static #x=1;static m(){return this.#x}} class B extends A{} ";
        OutOfProfile(level, classes + "B.m()", "declaring class");
        ImageOf(AtLevel(level, classes + "A.m()"));
        ImageOf(AtLevel(level, "class A{static #x=1;static m(){return A.#x}} class B extends A{} B.m()"));
        OutOfProfile(level, "function f(){} namespace f{export const length=2}", "different export name");
        ImageOf(AtLevel(level, "function f(){} namespace f{export const size=2} namespace N{export const length=2}"));
        OutOfProfile(level, "try{}catch(e:unknown=1){console.log(e)}", "inside the catch block");
        ImageOf(AtLevel(level, "try{}catch(e:unknown){console.log(e??1)}"));
    }
}
