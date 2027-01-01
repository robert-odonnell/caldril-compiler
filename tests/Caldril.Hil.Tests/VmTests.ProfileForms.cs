using Caldril.Diagnostics;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-006(6), CMP-HIL-009, VM-CAP-002
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ProfileFormsIdentifyTheUse(int level)
    {
        foreach (var (source, advice) in new (string, string)[] {
            ("console.log(document.title);", "page service"),
            ("fetch('url');", "network service"),
            ("globalThis['fetch']('url');", "network service"),
            ("performance.now();", "timing service"),
            ("btoa('a');", "base64"),
            ("new TextEncoder();", "utf8"),
            ("structuredClone({n:3});", "copy"),
            ("'a'.localeCompare('b',undefined);", "fixed order"),
            ("const a=[1,,2];", "dense"),
            ("function copy(x:any){return {...x};}", "copy"),
            ("let n:any=1; ++n;", "Narrow"),
            ("let n:any=1; n--;", "Narrow"),
            ("let n:any=1; console.log(n*2);", "Narrow"),
            ("export function combine<S extends object,E extends object>(s:S,e:E):S&E{return {...s,...e};}", "overlapping"),
        })
        {
            var bad = AtLevel(level, source);
            Assert.Null(bad.Image);
            var issue = Assert.Single(bad.Diagnostics.Items, d => d.Severity == DiagnosticSeverity.Error);
            Assert.Equal(DiagnosticRefusal.OutOfProfile, issue.Refusal);
            Assert.Contains(advice, issue.Message, StringComparison.Ordinal);
        }
        foreach (var source in new[] { "'a'.normalize();", "new Intl.NumberFormat('en');", "new Temporal.Instant(1n);" })
        {
            var bad = AtLevel(level, source);
            Assert.Null(bad.Image);
            Assert.Contains(bad.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.NotBuiltYet &&
                d.Message.Contains("library", StringComparison.Ordinal));
        }
        ImageOf(AtLevel(level, "export {}; function fetch(){return 1;} const [,x]=[1,2];console.log(fetch(),x);"));
    }

    // spec: CMP-HIL-010, TS-LINK-007(3). A selected signature alone cannot prove a narrower result.
    [Fact]
    public void ProfileFormsRequireTheImportedRestResultProof()
    {
        var parts = LibraryOf(AtLevel(4, """
            export function echo(...xs:number[]):number;
            export function echo(...xs:string[]):string;
            export function echo(...xs:(number|string)[]):number|string { return xs.length; }
            """, true));
        var app = AtLevel(4, "import {echo} from 'Parts/file'; console.log(echo('a').length);", false, parts);
        Assert.Null(app.Image);
        Assert.Contains(app.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Message.Contains("overload", StringComparison.Ordinal));
    }

    // spec: TS-ENUM-005, CMP-HIL-013, CMP-HIL-015
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task ProfileFormsKeepModuleValues(int level)
    {
        var parts = LibraryOf(AtLevel(level, """
            let n=0;
            const child=()=>++n;
            export function f(){return child()*10+child();}
            export enum Size { Small=3, Large=4, Text="size" }
            export function sizes():typeof Size {return Size;}
            """, true));
        var app = ImageOf(AtLevel(level, """
            import {Size,sizes,f} from "Parts/file";
            console.log(f(),f(),Size===sizes(),Object.keys(Size).join());
            """, false, parts));
        await CheckLinkedOutput(app, "12 34 true 3,4,Small,Large,Text\n");
    }

    // spec: INTRINSIC-014, CMP-HIL-022. A match after a surrogate pair starts at 2.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task ProfileFormsKeepRegExpState(int level)
    {
        var parts = LibraryOf(AtLevel(level, """
            export const test=/b/;
            export function pos(){return test.lastIndex;}
            """, true));
        var app = ImageOf(AtLevel(level, """
            import {test,pos} from "Parts/file";
            test.lastIndex=1;
            const m=test.exec("😀b");
            console.log(m?.index,test.lastIndex,pos());
            """, false, parts));
        await CheckLinkedOutput(app, "2 1 1\n");
    }

    // spec: CMP-HIL-008, CMP-HIL-011. The shared keys alone do not identify the arm.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task ProfileFormsPassTheDeclaredArm(int level)
    {
        var parts = LibraryOf(AtLevel(level, """
            interface Span {readonly start:number}
            export type Token=Span & ({kind:"n",value:number}|{kind:"s",value:string});
            export function read(t:Token){return t.start+(t.kind==="n"?t.value:t.value.length)}
            """, true));
        var app = ImageOf(AtLevel(level, """
            import {read} from "Parts/file";
            console.log(read({start:3,kind:"n",value:4}),read({start:1,kind:"s",value:"ok"}));
            """, false, parts));
        await CheckLinkedOutput(app, "7 3\n");
    }

    // spec: CMP-HIL-012, TS-RECORD-004
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task ProfileFormsPublishMethodsAndCallbacks(int level)
    {
        var parts = LibraryOf(AtLevel(level, """
            interface M {next():number; cb:(n:number)=>number}
            let i=0;
            export const m:M={next(){return ++i;},cb:n=>n*2};
            """, true));
        var app = ImageOf(AtLevel(level, """
            import {m} from "Parts/file";
            console.log(m.next(),m.cb(m.next()));
            """, false, parts));
        await CheckLinkedOutput(app, "1 4\n");
    }

    // spec: TS-LINK-009. A common rest type does not turn an overload into a fixed call.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task ProfileFormsPackEachRestOnce(int level)
    {
        var parts = LibraryOf(AtLevel(level, """
            let prev:number[]|undefined;
            export function f(x:number,...xs:number[]):string;
            export function f(x:string,...xs:number[]):string;
            export function f(x:number|string,...xs:number[]):string{
                const fresh=prev!==xs;
                prev=xs;
                return String(x)+":"+xs.join()+":"+String(fresh);
            }
            """, true));
        var app = ImageOf(AtLevel(level, """
            import {f} from "Parts/file";
            let n=0;
            console.log(f(++n,++n,++n),f("a"),f("b"));
            """, false, parts));
        await CheckLinkedOutput(app, "1:2,3:true a::true b::true\n");
    }
}
