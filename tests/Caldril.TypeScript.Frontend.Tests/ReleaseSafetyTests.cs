using Caldril.Bytecode;
using Caldril.Rmod;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ReleaseSafetyTests
{
    [Theory]
    [InlineData("9007199254740993 9007199254740994 9007199254740995 9007199254740996")]
    [InlineData("0x20000000000001 0x20000000000002 0x20000000000003 0x20000000000004")]
    [InlineData("0o400000000000000001 0o400000000000000002 0o400000000000000003 0o400000000000000004")]
    [InlineData("0b100000000000000000000000000000000000000000000000000001 0b100000000000000000000000000000000000000000000000000010 0b100000000000000000000000000000000000000000000000000011 0b100000000000000000000000000000000000000000000000000100")]
    public async Task NumericLiteralsRoundToBinary64InEveryRadix(string inputs)
    {
        var numbers = inputs.Split(' ');
        var run = await Toolchain.CompileAndRunAsync($"enum E {{ X = {numbers[2]} }} const n: {numbers[2]} = {numbers[2]}; console.log({string.Join(",", numbers)}, E.X, n);");
        Assert.Equal((0, "9007199254740992 9007199254740994 9007199254740996 9007199254740996 9007199254740996 9007199254740996\n"),
            (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("class C{static m():1{return 2;}}console.log(C.m());", "TS2322")]
    [InlineData("class C{get x():1{return 2;}}console.log(new C().x);", "TS2322")]
    [InlineData("const r:IteratorResult<number,number>={value:2,done:true};const s:1=r.value;function one(x:1){console.log(x);}one(s);", "TS2322")]
    [InlineData("const r:IteratorResult<number,number>={value:1,done:true};const s:string=r.value;console.log(s);", "TS2322")]
    [InlineData("const a:1e21=2e21;", "TS2322")]
    [InlineData("export default function a(){} export default function b(){}", "TS2323")]
    [InlineData("class C{set x(n){console.log(n)}}", "TS7006")]
    [InlineData("interface F<T extends number>{x:T} type S=F<string>;", "TS2344")]
    [InlineData("class C{set x(n:number){const v:1=n;}}", "TS2322")]
    [InlineData("class C{static x:1=2;}", "TS2322")]
    [InlineData("class C{static {const x:1=2;}}", "TS2322")]
    [InlineData("class C{static m<T extends number>(x:T){} } C.m<string>('x');", "TS2344")]
    public async Task RefuseBeforeEmission(string source, string code)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == code);
        if (code == "TS2323")
            Assert.Equal(["TS2323", "TS2393", "TS2323", "TS2393"], result.Diagnostics.Items.Select(d => d.ExternalCode));
        else
            Assert.All(result.Diagnostics.Items.Where(d => d.IsError).GroupBy(d => d.Span), site => Assert.Single(site));
    }

    [Theory]
    [InlineData("class C{static m(flag:boolean):1{if(flag)return 1;}}")]
    [InlineData("class C{get x():1{if(this.flag)return 1;}flag=false;}")]
    public async Task MissingMemberReturn(string source)
    {
        var result = await Toolchain.CompileAsync(source);
        var diagnostic = Assert.Single(result.Diagnostics.Items, d => d.IsError);
        Assert.Contains("lacks ending return", diagnostic.Message);
    }

    [Theory]
    [InlineData("export class C { static m():1{return 2;} }", "import {C} from './lib.ts';console.log(C.m());")]
    [InlineData("export type R=IteratorResult<number,number>;", "import type {R} from './lib.ts';const i:R={value:2,done:true};const j:1=i.value;console.log(j);")]
    public async Task CheckImports(string library, string source)
    {
        var result = await Toolchain.CompileProjectAsync("main.ts", ("main.ts", source), ("lib.ts", library));
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS2322");
    }

    [Theory]
    [InlineData("this.v")]
    [InlineData("this.m()")]
    [InlineData("(() => this.v)()")]
    [InlineData("(() => this.m())()")]
    public async Task BaseClassFieldsAreInitializedBeforeParameterDefaults(string use)
    {
        var source = $"class C{{v:4=4;m():4{{return this.v;}}constructor(x:4={use}){{console.log(x);}}}}new C();new C(4);";
        var defaults = await Toolchain.CompileAndRunAsync(source);
        Assert.Equal((0, "4\n4\n"), (defaults.ExitCode, defaults.StandardOutput));
        var ready = await Toolchain.CompileAndRunAsync(
            $"class C{{v:4=4;m():4{{return this.v;}}constructor(){{console.log({use});}}}}new C();");
        Assert.Equal("4", ready.StandardOutput.Trim());
    }

    [Theory]
    [InlineData("super.m()", "TS17011")]
    [InlineData("super.x", "TS17011")]
    [InlineData("(() => super.m())()", null)]
    [InlineData("(() => super.x)()", null)]
    [InlineData("this.m()", "TS17009")]
    [InlineData("(() => this.m())()", null)]
    public async Task EarlySuperArgument(string use, string? code)
    {
        const string prefix = "class A{get x():4{return 4;}constructor(v:4){}m():4{return this.x;}}class B extends A{constructor(){";
        var result = await Toolchain.CompileAsync(prefix + $"super({use});}}}}new B();");
        var error = Assert.Single(result.Diagnostics.Items, d => d.IsError);
        Assert.Equal(code, error.ExternalCode);
        if (code is null)
        {
            string name = use.Contains("super", StringComparison.Ordinal) ? "super" : "this";
            Assert.Equal($"Using '{name}' while evaluating an argument of super(...) is not in Caldril at level 4. Move the call after super(...) or pass a function to call later.", error.Message);
        }
        else
            Assert.Contains("super", error.Message);
        var ready = await Toolchain.CompileAndRunAsync(prefix + $"super(4);console.log({use});}}}}new B();");
        Assert.Equal("4", ready.StandardOutput.Trim());
    }

    [Fact]
    public async Task EarlyInitializerRead()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value,
            "class C{first=this.m();v:4=4;m():4{return this.v;}}console.log(new C().first);", expectedTrap: "NullDeref");
        Assert.StartsWith("trap NullDeref: main.ts:1:43: FirstValue of v", run.StandardError);
    }

    [Fact]
    public async Task EarlyFieldReadAcrossProjects()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Base", [],
            ("base.ts", "export class A{x:number=4;constructor(v:number){}m():number{return this.x;}}"));
        var early = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [library.Module], [("app.ts", """
            import { A } from "Base/base.ts";
            class B extends A { constructor(){super(super.m());} }
            new B();
            """)]);
        Assert.Equal("TS17011", Assert.Single(early.Diagnostics.Items, d => d.IsError).ExternalCode);
        var ready = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { A } from "Base/base.ts";
            class B extends A { constructor(){super(4);console.log(super.m());} }
            new B();
            """)]);
        Assert.Equal("4", ready.StandardOutput.Trim());
    }

    // directly, with a narrowing assertion as a positive control.
    [Theory]
    [InlineData("enum E{A,B,C} function read(e:E):E{return e;}", false)]
    [InlineData("type D='n'|'e'|'w'; function read(d:D):D{return d;}", false)]
    [InlineData("function read(n:1|2|3):1|2|3{return n;}", false)]
    [InlineData("function read(n:1|2):number{if(n===1)return n+n;return n;}", false)]
    [InlineData("function read(n:number):number{if(n===1)return n+n;return 0;}", false)]
    [InlineData("function read(n:1|'a'):number{if(typeof n==='number')return n;return 0;}", false)]
    [InlineData("function read(x:{v:1|2}):number{if(x.v===1)return x.v+x.v;return 0;}", false)]
    [InlineData("function read(x:{k:'a',v:1}|{k:'b',v:2}):number{if(x.k==='a')return x.v;return 0;}", false)]
    [InlineData("function read(x:{v:1}|{w:2}):number{if('v' in x)return x.v;return 0;}", false)]
    [InlineData("function read(x:(1|2)[]):1|2{return x[0];}", false)]
    [InlineData("function get():1|2{return 1;}function read():1|2{return get();}", false)]
    [InlineData("function read(n:1):1|2{return n as 1|2;}", false)]
    [InlineData("function read(n:number):1{return n as 1;}", true)]
    // spec: CMP-HIL-005(3), OPCODE-010(2). A literal check is a GUARD whose reason
    // is the claim or the test, or a raised trap. A guard on the representation is not one.
    public async Task LiteralCheckInstructions(string source, bool guarded)
    {
        // Library mode retains the exported body even when this file has no callers.
        var result = await TypeScriptProjects.LinkHostAsync(TestLevel.Level3, "Probe",
            [new("lib.ts", source.Replace("function read(", "export function read(", StringComparison.Ordinal))]);
        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics.Items.Select(d => d.Message)));
        var read = Assert.Single(result.Image!.Functions, f => f.Identity.Name == "read");
        Assert.Equal(guarded, Instructions.Of(read.Body.Code).Any(i =>
            i.OpCode == OpCode.Guard && Reason(i.Operands[1]) is var reason &&
                (reason.Contains("expected a value of type", StringComparison.Ordinal) || reason.Contains("Unchanged for", StringComparison.Ordinal)) ||
            i.OpCode == OpCode.CallIntrinsic && i.Operands[0] == (long)IntrinsicId.TrapRaise));

        string Reason(long site) => result.Image.Strings.Values[(int)result.Image.Sites[(int)site].Reason];
    }

    [Theory]
    [InlineData("let n=0;function f():number{n++;return 2;}function one(x:1){console.log(x,n);}one(f() as 1);")]
    [InlineData("function f(x:1|2){switch(x){case 1:return \"a\";case 2:return \"b\";}}function g(n:number){return f(n as 1|2);}console.log(g(3));")]
    [InlineData("function isOne(x:number):x is 1{return true;}function f(x:number){if(isOne(x)){const y:1=x;console.log(y);}}f(2);")]
    [InlineData("function check(x:number):asserts x is 1{}function f(x:number){check(x);const y:1=x;console.log(y);}f(2);")]
    [InlineData("function f(x:number):1;function f(x:string):2;function f(x:number|string):1|2{return 2;}function one(x:1){console.log(x);}one(f(1));")]
    [InlineData("function f(x:number|string){const y=x as 1|\"a\";console.log(y);}f(2);")]
    [InlineData("function f(n:string){console.log(n as \"a\")}f(\"b\")")]
    [InlineData("function f(n:boolean){console.log(n as true)}f(false)")]
    [InlineData("enum E{A=1,B=2}function f(n:number){console.log(n as E)}f(3)")]
    [InlineData("function f(n:bigint){console.log(n as 1n);}f(2n);")]
    [InlineData("function f(x:number|string|boolean){const y=x as 1|\"a\";console.log(y);}f(true);")]
    [InlineData("function f(n:bigint){console.log(n as -1n|9007199254740993n)}f(9007199254740992n)")]
    public async Task FalseNarrowing(string source)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, expectedTrap: "TypeMismatch");
        Assert.Empty(run.StandardOutput);
    }

    [Theory]
    [InlineData("let n=0;function f():number{n++;return 1;}function one(x:1){console.log(x,n);}one(f() as 1);", "1 1")]
    [InlineData("function f(x:1|2){switch(x){case 1:return \"a\";case 2:return \"b\";}}function g(n:number){return f(n as 1|2);}console.log(g(2));", "b")]
    [InlineData("function isOne(x:number):x is 1{return x===1;}function f(x:number){if(isOne(x)){const y:1=x;console.log(y);}}f(2);f(1);", "1")]
    [InlineData("function check(x:number):asserts x is 1{}function f(x:number){check(x);const y:1=x;console.log(y);}f(1);", "1")]
    [InlineData("function f(x:number):1;function f(x:string):2;function f(x:number|string):1|2{return 1;}function one(x:1){console.log(x);}one(f(1));", "1")]
    [InlineData("class A{x:4=4;constructor(v:4){console.log(v);}m():4{return this.x;}}class B extends A{constructor(){super(4);console.log(super.m());}}new B();", "4\n4")]
    [InlineData("class C{get x():1{return 1;}}console.log(new C().x);", "1")]
    [InlineData("type M=number & {readonly __brand:\"m\"};const x=3 as M;console.log(x);", "3")]
    [InlineData("function f(x:number|string){const y=x as 1|\"a\";console.log(y);}f(1);f(\"a\");", "1\na")]
    [InlineData("enum E{X=1e21} const a:1e21=1E+21; console.log(E.X,a,1E-3);", "1e+21 1e+21 0.001")]
    [InlineData("class C{constructor(public x:number, public y:number=x){}}console.log(new C(7).y);", "7")]
    [InlineData("function f<T extends \"a\"|\"b\">(k:T){switch(k){case \"a\":return 1;default:return 2;}}console.log(f(\"a\"),f(\"b\"));", "1 2")]
    [InlineData("const r:IteratorResult<number,1>={value:1,done:true};const s:1=r.value;console.log(s);", "1")]
    [InlineData("class C{static m():1{return 1;}}console.log(C.m());", "1")]
    [InlineData("class C{get x():number{return 0;}set x(n:number){console.log(n);}}const c=new C();c.x=3;", "3")]
    [InlineData("function f(n:bigint){console.log(n as 1n);}f(1n);", "1n")]
    [InlineData("function f(n:bigint){console.log(n as -1n|9007199254740993n)}f(-1n);f(9007199254740993n)", "-1n\n9007199254740993n")]
    public async Task ValidValues(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal(expected, run.StandardOutput.Replace("\r\n", "\n").Trim());
    }

    private const string Stale = "Relying on a previous type check across a possible change";
    private const string Untagged = "Asserting an object type without a distinguishing tag";

    // spec: CMP-HIL-006(1)
    [Theory]
    [InlineData("function f(){let x:1|2=1;function g(){x=2;}g();const a:1=x;console.log(a);}f();", Stale)]
    [InlineData("type R={v:1|2};const x:R={v:1};const y=x;if(x.v===1){y.v=2;const z:1=x.v;console.log(z);}", Stale)]
    [InlineData("function f(x:{k:string}){const v=x as {k:\"a\"};console.log(v.k);}f({k:\"b\"});", Untagged)]
    [InlineData("function f(){let x:1|2=1;function g(){x=1;}g();const a:1=x;console.log(a);}f();", Stale)]
    [InlineData("type R={v:1|2};const x:R={v:1};const y=x;if(x.v===1){y.v=1;const z:1=x.v;console.log(z);}", Stale)]
    [InlineData("function f(x:{k:string}){const v=x as {k:\"a\"};console.log(v.k);}f({k:\"a\"});", Untagged)]
    [InlineData("class C{done=false;step(){this.done=true;}run(){this.done=false;while(!this.done)this.step();}}new C().run();console.log(1);", Stale)]
    public async Task AnUncheckableNarrowingIsRefusedEvenWhenTheValueWouldFit(string source, string form)
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, source);
        Assert.Null(result.Image);
        Assert.StartsWith($"{form} is not in Caldril at level 2.", Assert.Single(result.Diagnostics.Items).Message);
    }

    // spec: CMP-HIL-005(3), OPCODE-010(2)
    [Fact]
    public async Task LiteralReturnHasAnEmittedGuard()
    {
        var result = await TypeScriptProjects.LinkHostAsync(TestLevel.Level3, "Checked",
            [new("lib.ts", "export function read(n:number):1{return n as 1;}")]);
        var read = Assert.Single(result.Image!.Functions, f => f.Identity.Name == "read");
        Assert.Contains(Instructions.Of(read.Body.Code), i => i.OpCode == OpCode.Guard);
    }
}
