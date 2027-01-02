using Caldril.Diagnostics;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-001(1). Level 4 enables the four TypeScript flow checks.
    [Theory]
    [InlineData("function f(){return 1; console.log(0)}", "TS7027", "function f(){console.log(0); return 1}")]
    [InlineData("unused: for (;;) { break; }", "TS7028", "outer: for (;;) { break outer; }")]
    [InlineData("switch(1+1){case 1:console.log(1);case 2:break}", "TS7029", "switch(1+1){case 1:case 2:break}")]
    [InlineData("function f(n:number){if(n>1)return 1}", "TS7030", "function f(n:number){if(n>1)return 1; return 0}")]
    public void RefusalsFlow(string source, string code, string accepted)
    {
        var result = AtLevel(4, source);
        Assert.Null(result.Image);
        Assert.Equal(code, Assert.Single(result.Diagnostics.Items).ExternalCode);
        ImageOf(AtLevel(4, accepted));
        ImageOf(AtLevel(2, source));
        ImageOf(AtLevel(3, source));
    }

    private static void OutOfProfile(int level, string source, string advice)
    {
        var result = AtLevel(level, source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Message.Contains(advice, StringComparison.Ordinal));
    }

    // spec: CMP-HIL-006(11). Only source declarations can add unsupplied members here.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void RefusalsAugmentations(int level)
    {
        OutOfProfile(level, "export {}; declare global {interface Map<K,V>{extra:V}}", "Export the type");
        OutOfProfile(level, "export {}; declare module './file' {interface A {added:string}} export interface A {n:number}", "Define and export");
        OutOfProfile(level, "class A {} interface A {missing:number}", "Implement the member");
        OutOfProfile(level, "interface Extra {value:string} interface A extends Extra {} class A {}", "Implement the member");
        OutOfProfile(level, "class A {} interface A {():number}", "Implement the member");
        OutOfProfile(level, "class A {} interface A {[key:string]:number}", "Implement the member");
        OutOfProfile(level, "interface Host {read():number} export declare const IO:Host;", "no implementation");
        ImageOf(AtLevel(level, "/** @library sample */ export declare const IO:{read():number};"));
        ImageOf(AtLevel(level, "interface I {n:number} interface I {m:string} class A {n=1} interface A {n:number}"));
        ImageOf(AtLevel(level, "class Base {n=1} class A extends Base {} interface A {n:number}"));
        ImageOf(AtLevel(level, "export {}; declare module './file' {}"));
    }

    // constructor-result
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void RefusalsConstructor(int level)
    {
        OutOfProfile(level, "class A {n=1; constructor(o?:A){if(o!==undefined)return o;}}", "factory method");
        ImageOf(AtLevel(level, "class A {constructor(b:boolean){if(b)return; return (this);}}"));
        ImageOf(AtLevel(level, "class A {constructor(){const f=()=>{return {n:1}}; console.log(f().n)}}"));
    }

    // case-clause-declaration
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void RefusalsSwitch(int level)
    {
        foreach (var clauses in new[] {
            "case 0:const x=3;return x; case 1:const f=()=>x;return f()??8; default:return 0;",
            "case 0:let x=3;break; default:x=5;break;",
            "case 0:const {x}={x:3};break; default:const f=()=>({x});break;"
        })
            OutOfProfile(level, "function g(k:number){switch(k){" + clauses + "}}", "before the switch");
        ImageOf(AtLevel(level, """
            function g(k:number){switch(k){
              case 0:let x=1;const f=()=>++x;return f();
              case 1:{const x=2;return x;}
              default:return {x:3}.x;
            }}
            """));
    }

    // spec: CMP-HIL-006(11)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void RefusalsSuper(int level)
    {
        const string start = "class A {constructor(readonly v:number){} m(){return 4}} class B extends A {constructor(){";
        OutOfProfile(level, start + "super((()=>this.m())());}}", "Move the call");
        OutOfProfile(level, start + "super((()=>super.m())());}}", "Move the call");
        OutOfProfile(level, start + "const read=()=>this.m(); super(read());}}", "Move the call");
        OutOfProfile(level, start + "const read:()=>number=()=>this.m(); super(read());}}", "Move the call");
        OutOfProfile(level, start + "super(((n=this.m())=>n)());}}", "Move the call");
        ImageOf(AtLevel(level, start + "super(((n=this.m())=>n)(2));}}"));
        ImageOf(AtLevel(level, start + "super((()=>4)()); console.log(this.m())}}"));
        ImageOf(AtLevel(level, """
            class A {constructor(readonly later:()=>number){} m(){return 4}}
            class B extends A {constructor(){super(()=>this.m()+super.m())}}
            console.log(new B().later());
            """));
    }

    // computed-key-before-initialization
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void RefusalsComputedKey(int level)
    {
        OutOfProfile(level, "class C{[later](){}} const later='x';", "above the class");
        OutOfProfile(level, "class C{static [(later)](){}} const later='x';", "above the class");
        ImageOf(AtLevel(level, "const key='x'; class C{[key](){return later}} const later=1; console.log(new C().x());"));
        ImageOf(AtLevel(level, "interface I {[key]:number} const key='x';"));
        ImageOf(AtLevel(level, "abstract class B {abstract [key]():void;} class C {declare [key]:number;} const key='x';"));
    }

    // spec: CMP-HIL-013(4,8)
    [Theory]
    [InlineData("42")]
    [InlineData("'ready'")]
    [InlineData("true")]
    public async Task RefusalsStartupVarReadCannotUseTheDefaultOfItsStorage(string initial)
    {
        var source = "function get(){return x;} console.log(get()); var x=" + initial + ";";
        foreach (var result in new[] { AtLevel(2, source), Rewritten(2, source) })
            await CheckLinkedOutput(ImageOf(result), "", expectedTrap: "'x' is read before it is assigned");
    }

    // spec: CMP-HIL-013(4,8)
    [Fact]
    public async Task RefusalsStartupVarReadCanGetUndefinedAndThenAValue()
    {
        const string source = """
            function get(){return x;}
            console.log(get(), typeof get(), get() === undefined);
            var x:string|undefined = 'ready';
            console.log(get());
            """;
        foreach (var result in new[] { AtLevel(2, source), Rewritten(2, source) })
            await CheckLinkedOutput(ImageOf(result), "undefined undefined true\nready\n");
    }

    private static void StartupRefusal(string source)
    {
        var result = Rewritten(4, source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Message.Contains("before it is known to be initialized", StringComparison.Ordinal));
    }

    // spec: CMP-HIL-013(4), CMP-HIL-026(2)
    [Theory]
    [InlineData("", "")]
    [InlineData("\uFEFF", "/* café 🌍 */ ")]
    public void RefusalsStartupCallsLocateTheEarlyCall(string bom, string trivia)
    {
        string source = "function read(): number { return " + trivia + "saved; }\nconst before = read(); const saved = 42;";
        var file = Caldril.TypeScript.Frontend.TypeScriptSourceFile.FromBytes("main.ts", System.Text.Encoding.UTF8.GetBytes(bom + source));
        var result = Project(new("App", [file], "main.ts", []) { RewriteHil = true });
        Assert.Null(result.Image);
        var issue = Assert.Single(result.Diagnostics.Items);
        Assert.Contains("before it is known to be initialized", issue.Message, StringComparison.Ordinal);
        Assert.Equal(source.LastIndexOf("read()", StringComparison.Ordinal), issue.Span.Start);
        Assert.Equal("read()".Length, issue.Span.Length);
    }

    // spec: CMP-HIL-013(4)
    [Theory]
    [InlineData("function get(){return x;}")]
    [InlineData("const get=()=>x;")]
    [InlineData("const read=()=>x; const get=read;")]
    [InlineData("function read(){return x;} function get(){return read();}")]
    [InlineData("class C{read(){return x;}} const c=new C(); function get(){return c.read();}")]
    public async Task RefusalsStartupCallsCheckForwardBindings(string definitions)
    {
        const string init = "const x='ready';";
        const string call = "console.log(get());";
        string early = definitions + "try{" + call + "}catch{}" + init + call;
        await CheckLinkedOutput(ImageOf(AtLevel(4, early)), "", expectedTrap: "FirstValue");
        StartupRefusal(early);
        await CheckLinkedOutput(ImageOf(Rewritten(4, definitions + init + call)), "ready\n");
    }

    // spec: CMP-HIL-013(4)
    [Fact]
    public async Task RefusalsStartupCallsCanDeferAReadUntilIteration()
    {
        const string source = "function* values(){yield x;} const it=values(); const x='ready'; for(const s of it) console.log(s);";
        await CheckLinkedOutput(ImageOf(Rewritten(4, source)), "ready\n");
    }

    // spec: CMP-HIL-013(4)
    [Theory]
    [InlineData("for(const s of it) console.log(s);")]
    [InlineData("console.log(it.next().value);")]
    [InlineData("const [first]=it; console.log(first);")]
    [InlineData("console.log([...it].join(','));")]
    [InlineData("console.log(Array.from(it).join(','));")]
    [InlineData("function print(...a:string[]){console.log(a.join(','));} print(...it);")]
    [InlineData("function show(){for(const s of it) console.log(s);} show();")]
    [InlineData("function* more(){yield* it;} for(const s of more()) console.log(s);")]
    public async Task RefusalsStartupCallsCheckGeneratorsWhenConsumed(string consume)
    {
        const string create = "function* values(){yield x;} const firstName=values(); const it=firstName;";
        const string init = "const x='ready';";
        StartupRefusal(create + consume + init);
        await CheckLinkedOutput(ImageOf(Rewritten(4, create + init + consume)), "ready\n");
    }

    // spec: CMP-HIL-013(4)
    [Fact]
    public async Task RefusalsStartupCallsCanCloseAnUnstartedGenerator()
    {
        const string source = "function* values(){yield x;} const it=values(); it.return(); const x='ready'; console.log(x);";
        await CheckLinkedOutput(ImageOf(Rewritten(4, source)), "ready\n");
    }

    // spec: CMP-HIL-013(4)
    [Theory]
    [InlineData("function get(y=x){return y;}", "console.log(get('ok'));")]
    [InlineData("function* get(y=x){yield y;}", "for(const s of get('ok')) console.log(s);")]
    public async Task RefusalsStartupCallsCheckOnlyDefaultsThatCanRun(string definition, string safe)
    {
        const string init = "const x='ready';";
        await CheckLinkedOutput(ImageOf(Rewritten(4, definition + safe + init)), "ok\n");
        foreach (var missing in new[] { "get();", "get(undefined);" })
            StartupRefusal(definition + safe + missing + init);
    }

    // spec: CMP-HIL-013(4)
    [Fact]
    public async Task RefusalsStartupCallsCheckTheClassEvenWithoutAConstructor()
    {
        const string make = "function make(){return new C();}";
        const string init = "class C{}";
        const string call = "console.log(typeof make());";
        StartupRefusal(make + call + init);
        await CheckLinkedOutput(ImageOf(Rewritten(4, make + init + call)), "object\n");
    }

    // spec: CMP-HIL-013(4)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task RefusalsNamespaceReadChecksInitialization(int level)
    {
        const string import = "import * as self from './file.ts'; ";
        foreach (var read in new[] { "self.x", "self['x']" })
        {
            var early = import + $"export const early={read}; export const x=1; console.log(early);";
            if (level == 4)
                OutOfProfile(level, early, "before it is known to be initialized");
            else
                await CheckLinkedOutput(ImageOf(AtLevel(level, early)), "", expectedTrap: "FirstValue");
        }
        var late = ImageOf(AtLevel(level, import + "export let x=1; x++; console.log(self.x);"));
        await CheckLinkedOutput(late, "2\n");
    }

    // spec: CMP-HIL-015(2)
    [Theory]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    public async Task UnnamedErrorMembership(int level, bool published)
    {
        var parts = LibraryOf(AtLevel(level, (published ? "export " : "") + """
            class Fault extends Error { code = 7; constructor(){super("failed");} }
            export function make():unknown {return new Fault();}
            """, true));
        var onlyFactory = ImageOf(AtLevel(level, """
            import {make} from "Parts/file";
            const value=make();
            if (typeof value==="object" && value!==null) console.log("code" in value);
            """, false, parts));
        await CheckLinkedOutput(onlyFactory, "true\n");
        var app = ImageOf(AtLevel(level, """
            import {make} from "Parts/file";
            const value=make();
            if (typeof value==="object" && value!==null) console.log("code" in value, "other" in value);
            if (value instanceof Error) console.log(value.message);
            """, false, parts));
        await CheckLinkedOutput(app, "true false\nfailed\n");
    }
}
