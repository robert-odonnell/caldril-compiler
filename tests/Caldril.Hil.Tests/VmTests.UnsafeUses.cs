namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-006(12), CMP-HIL-006(13), CMP-HIL-006(14), CMP-HIL-006(15)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task WritesKeepTheirOriginalTypes(int level)
    {
        OutOfProfile(level, "type T=[string,...number[]]; function f(t:T){const u=t;u.push(...['x'])}", "rest element");
        OutOfProfile(level, "function grow(t:[number,...number[]]){t.push(2)} const a:[number]=[1];grow(a)", "original type");
        OutOfProfile(level, "const a=[];a.push(1);const b=true?a:[2];a.push('x');console.log(b.length)", "explicit array type");
        OutOfProfile(level, "function f(x:{n:0|1},key:'n'){--x[key]}", "allowed literal");
        OutOfProfile(level, "class A{x=1} class B{x=2} function f(n:number,a:A){} const t:[number,B]=[3,new B()]; f(...t)", "common interface");
        OutOfProfile(level, "class A{x=1} class B{x=2} const f:()=>A=()=>new B()", "destination");
        OutOfProfile(level, "const x:{readonly n:number}={n:1}; (x.n as unknown)=2", "writable copy");
        OutOfProfile(level, "globalThis.setTimeout((n:number)=>console.log(n),0,...['wrong'])", "callback");
        OutOfProfile(level, "const a={'<>x':1};", "reserved");
        OutOfProfile(level, "function f<T extends [string,...number[]]>(t:T){t.push('bad')}f(['ok']);", "rest element");
        OutOfProfile(level, "function write(x:{a:0|1,b:0|1},k:'a'|'b'){x[k]++}", "allowed literal");
        var app = ImageOf(AtLevel(level, """
            function append(t:[string,...number[]]) { t.push(2); return t.length; }
            function size(t:readonly [number,...number[]]) { return t.length; }
            const fixed:[number]=[1];
            console.log(append(['one']),size(fixed));
            const a=[]; a.push(3);
            const copy=[...a]; a.push('x');
            console.log(copy.join(),a.join());
            function update(x:{n:number},k:'n') { return ++x[k]; }
            class Base { x=4; } class Derived extends Base {}
            function read(...xs:Base[]) { return xs.length; }
            const make:()=>Base=()=>new Derived();
            console.log(update({n:1},'n'),read(...[new Derived()]),make().x);
            const point:{readonly x:number}={x:1};
            const changed={x:point.x+1};
            const label={'<x>':3};
            console.log(point.x,changed.x,label['<x>']);
            """));
        await CheckLinkedOutput(app, "2 1\n3 3,x\n2 1 4\n1 2 3\n");
    }

    // spec: CMP-HIL-005(3), CMP-HIL-005(8)
    [Theory]
    [InlineData("function f(n:bigint){return n as 1n} console.log(f(2n))", "expected a value of type 1n")]
    [InlineData("function f(a:boolean|undefined,b:0|1):1{if(a??(b!==1))return 1;return b}console.log(f(false,0))", "Unchanged for 1")]
    [InlineData("const o:{x:1|2}={x:1}; function m(){o.x=2} function f():1{if(o.x!==1)return 1;m();const {x}=o;return x}console.log(f())", "Unchanged for 1")]
    [InlineData("const a:[1|2]=[1];function m(){a[0]=2}function f():1{if(a[0]!==1)return 1;m();const [x]=a;return x}console.log(f())", "Unchanged for 1")]
    [InlineData("const o:{x:1|2}={x:1};function m(){o.x=2}function f():1{if(o.x!==1)return 1;m();let z:1;({x:z}=o);return z}console.log(f())", "Unchanged for 1")]
    [InlineData("const o:{x:1|2}={x:1};function m(){o.x=2}function f():1{if(o.x!==1)return 1;m();const {x=1}=o;return x}console.log(f())", "Unchanged for 1")]
    [InlineData("function f(a:boolean|undefined,b:0|1):1{if(a??(b!==1))return 1;const x=b;b=1;return x}console.log(f(false,0))", "Unchanged for 1")]
    public async Task LiteralTestsRunWhereNeeded(string source, string reason) =>
        await CheckLinkedOutput(ImageOf(AtLevel(3, source)), "", expectedTrap: reason);

    // spec: CMP-HIL-005(3)
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task PrintingASnapshotDoesNotNeedTheLiteral(int level)
    {
        var app = ImageOf(AtLevel(level, """
            function print(a:boolean|undefined,b:0|1){if(a??(b!==1))return;const copy=b;console.log(copy)}
            const o:{x:1|2}={x:1};
            function change(){o.x=2}
            function show(){if(o.x!==1)return;change();const {x}=o;console.log(x)}
            print(false,0);show();
            """));
        await CheckLinkedOutput(app, "0\n2\n");
    }

    // spec: CMP-HIL-005(3), OPCODE-010(2)
    [Fact]
    public async Task PublishedLiteralGuardRunsBeforeReturning()
    {
        var parts = LibraryOf(AtLevel(3, "export function read(n:number):1{return n as 1;}", true));
        var client = ImageOf(AtLevel(3, "import {read} from 'Parts/file'; console.log(read(1)); console.log(read(2));", false, parts));
        await CheckLinkedOutput(client, "1\n", expectedTrap: "expected a value of type 1");
    }
}
