using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend;
using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    private const string Classic = """
        /** @jsxRuntime classic */
        /** @jsx h */
        declare namespace h {
            namespace JSX {
                type Element = string;
                interface IntrinsicElements {
                    card: { id: string };
                    item: { id: number };
                    box: {};
                    empty: {};
                }
            }
        }

        """;

    private static TypeScriptCompilation Tsx(string text, int level = 4, bool rewrite = true, HilRecording? recording = null,
        bool library = false) => TypeScriptCompiler.CompileHil(new TypeScriptProject(library ? "Cards" : "App",
            [new("card.tsx", text)], library ? null : "card.tsx", [])
        {
            RuntimeLibrary = Runtime, RewriteHil = rewrite, Recording = recording,
        }, level, HilTests.Library.Value, TestContext.Current.CancellationToken);

    // spec: CMP-HIL-006(50)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesJsxCallsTheKnownFactoryOnce(int level)
    {
        const string source = Classic + """
            function mark(value: number) { console.log(value); return value; }
            function h(tag:"item", props:{id:number}, child:number):string {
                console.log("factory");
                return tag + props.id + ":" + child;
            }
            console.log(<item id={mark(1)}>{mark(2)}</item>);
            """;
        var original = Tsx(source, level, rewrite: false);
        Assert.Null(original.Image);
        Assert.Contains(original.Diagnostics.Items, d => d.Code == DiagnosticCode.InputReadFailed);
        var recording = new HilRecording();
        var image = ImageOf(Tsx(source, level, recording: recording));
        var module = recording.Program!.Modules[^1];
        Assert.Null(module.Jsx);
        var ops = module.Functions.SelectMany(f => Program.Walk(f.Body)).ToArray();
        Assert.DoesNotContain(ops, step => step.Kind == OpKind.Element);
        Assert.Single(ops, step => step.Target is Target.One { Function.Name: "h" });
        Assert.Empty(ops.SelectMany(op => Bans.Refusals(op, level)));
        await CheckLinkedOutput(image, "1\n2\nfactory\nitem1:2\n");
    }

    // spec: CMP-HIL-006(50)
    [Fact]
    public async Task HilAlternativesJsxUsesNullAndPassesEveryChild()
    {
        const string source = Classic + """
            function h(tag:string, props:null, ...inner:string[]):string {
                return tag + "(" + inner.join(",") + ")";
            }
            console.log(<empty />, <box>hello<box>inner</box>last</box>);
            """;
        await CheckLinkedOutput(ImageOf(Tsx(source)), "empty() box(hello,box(inner),last)\n");
    }

    // spec: CMP-HIL-006(50)
    [Fact]
    public async Task HilAlternativesJsxCanPassAKnownComponent()
    {
        const string source = Classic + """
            interface Props { id:string }
            function Button(p:Props):string { return "button " + p.id; }
            function h(tag:(p:Props)=>string, props:Props):string { return tag(props); }
            console.log(<Button id="ok" />);
            """;
        await CheckLinkedOutput(ImageOf(Tsx(source)), "button ok\n");
    }

    // spec: CMP-HIL-006(50)
    [Theory]
    [InlineData("function h(t:string,p:{id:number}):string{return t;} console.log(<card id='x' />);")]
    [InlineData("function h(t:string,p:{id:number}|null):string{return t;} console.log(<card id='x' />);")]
    [InlineData("function h(t:string,p:{id:string,n:number}|null):string{return t;} console.log(<card id='x' />);")]
    [InlineData("function h(t:string,p:null,c?:number):string{return t;} console.log(<box>x</box>);")]
    [InlineData("function h(t:string,p:{id:string}):string{return t;} console.log(<empty />);")]
    [InlineData("function h(t:string,p:null):number{return 2;} console.log(<empty />);")]
    [InlineData("function h(t:string,p:null,n:number):string{return t;} console.log(<empty>wrong</empty>);")]
    [InlineData("function h(t:string,p:null,n:number):string{return t;} console.log(<empty />);")]
    [InlineData("function h(t:'card',p:null):string{return t;} console.log(<empty />);")]
    [InlineData("function h(t:any,p:any):string{return 'x';} console.log(<empty />);")]
    [InlineData("function h(t:string,p:{id:string}):string{return t;} const x={id:'a'};console.log(<card {...x} />);")]
    [InlineData("function h(t:string,p:null):string{return t;} const x:any=1;console.log(<empty>{x}</empty>);")]
    public void HilAlternativesJsxRequiresTheWholeCall(string body)
    {
        var result = Tsx(Classic + body);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Message.Contains("JSX", StringComparison.Ordinal));
    }

    // spec: CMP-HIL-006(50), CMP-HIL-007(5)
    [Fact]
    public async Task HilAlternativesJsxPublishesACheckedLibrary()
    {
        const string source = Classic + """
            function h(tag:string,p:{id:string}):string {return tag+":"+p.id;}
            export function render():string {return <card id="x" />;}
            """;
        var parts = LibraryOf(Tsx(source, library: true));
        var app = ImageOf(AtLevel(4, "import {render} from 'Cards/card'; console.log(render());", false, parts));
        await CheckLinkedOutput(app, "card:x\n");
    }

    // spec: CMP-HIL-006(50)
    [Fact]
    public async Task HilAlternativesJsxCanCallAConstantFactory()
    {
        const string source = Classic + """
            const h = (tag:string,p:{id:string},v:number):string => tag+":"+p.id+":"+v;
            console.log(<card id="A">{1+2}</card>);
            """;
        await CheckLinkedOutput(ImageOf(Tsx(source)), "card:A:3\n");
    }

    // spec: CMP-HIL-006(50)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void HilAlternativesJsxRefusesAnUnknownFactoryAtEveryLevel(int level)
    {
        const string source = Classic + """
            declare function h(tag:string, attrs:null):string;
            console.log(<empty/>);
            """;
        var result = Tsx(source, level);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("JSX", StringComparison.Ordinal));
    }

    // spec: CMP-HIL-006(50)
    [Fact]
    public void HilAlternativesJsxDoesNotProvideAnAutomaticRuntime()
    {
        var result = Tsx("console.log(<card/>);");
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS2875");
    }

    // spec: CMP-HIL-006(50)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesJsxReservesAnOmittedFieldUntilTheFirstWrite(int level)
    {
        const string source = Classic + """
            function h(tag:string, p:{n?:number|string; id?:string|number}):string {
                console.log("n" in p, Object.keys(p).join(","), JSON.stringify(p));
                p.n = 4;
                return JSON.stringify(p);
            }
            console.log(<card id="z"/>);
            """;
        await CheckLinkedOutput(ImageOf(Tsx(source, level)), "false id {\"id\":\"z\"}\n{\"id\":\"z\",\"n\":4}\n");
    }

    // spec: CMP-HIL-006(50)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesJsxTheFactoryCanKeepTheActualProps(int level)
    {
        const string source = Classic + """
            interface Props { id?:string|number; on?:boolean }
            const all:Props[] = [];
            function h(t:string, p:Props):string { all.push(p); return t; }
            <card id="a"/>;
            <item id={2}/>;
            for (const a of all) a.on = true;
            console.log(JSON.stringify(all));
            """;
        await CheckLinkedOutput(ImageOf(Tsx(source, level)), "[{\"id\":\"a\",\"on\":true},{\"id\":2,\"on\":true}]\n");
    }

    // spec: CMP-HIL-006(50)
    [Fact]
    public async Task HilAlternativesJsxChecksSuppliedPropsApartFromNull()
    {
        const string source = Classic + """
            function h(t:string, p:{n?:number;id:string}|null, c?:string):string {
                if (p === null) return t + String(c);
                p.n = 4;
                return JSON.stringify(p) + String(c);
            }
            console.log(<card id="b"/>, <box/>, <card id="abc">hi</card>);
            """;
        await CheckLinkedOutput(ImageOf(Tsx(source)),
            "{\"id\":\"b\",\"n\":4}undefined boxundefined {\"id\":\"abc\",\"n\":4}hi\n");
    }

    // spec: CMP-HIL-006(48,50)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesJsxReservesEachTaggedArmsOptionalFields(int level)
    {
        const string source = Classic + """
            type Props = {id:"a"; n?:number} | {id:"b"; on?:boolean};
            const kept:Props[] = [];
            function h(t:string, p:Props | null):string {
                if (p !== null) kept.push(p);
                return t;
            }
            <card id="a"/>; <card id="b"/>; <box/>;
            for (const p of kept) {
                if (p.id === "a") p.n = 3;
                else p.on = false;
            }
            console.log(JSON.stringify(kept));
            """;
        await CheckLinkedOutput(ImageOf(Tsx(source, level)), "[{\"id\":\"a\",\"n\":3},{\"id\":\"b\",\"on\":false}]\n");
    }

    // spec: CMP-HIL-006(48,50)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void HilAlternativesJsxKeepsHiddenKeysFromSelectingAnotherArm(int level)
    {
        const string source = Classic + """
            declare namespace h { namespace JSX {
                interface IntrinsicElements { row: {id:string; n?:number|string} }
            } }
            function h(t:string, p:{id:"a"}|{id:"b";n:number}):string {
                return "n" in p ? p.id : "none";
            }
            """;
        foreach (var element in new[] { "<row id='a' n={5}/>;", "<row id='a' n='five'/>;", "<row id='b'/>;" })
        {
            var refused = Tsx(source + element, level);
            Assert.Null(refused.Image);
            Assert.Contains(refused.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
                d.Message.Contains("JSX", StringComparison.Ordinal));
        }
    }

    // spec: CMP-HIL-006(50)
    [Fact]
    public async Task HilAlternativesJsxOmitsAnAbsentChild()
    {
        const string source = Classic + """
            function h(t:string, p:null, c?:string):string { return t + String(c); }
            console.log(<box/>, <box>x</box>);
            """;
        var recording = new HilRecording();
        var image = ImageOf(Tsx(source, recording: recording));
        var calls = Program.Walk(recording.Program!.Modules[^1].Start.Body)
            .Where(o => o.Target is Target.One { Function.Name: "h" });
        Assert.Equal([2, 3], calls.Select(o => o.Parts.Count));
        await CheckLinkedOutput(image, "boxundefined boxx\n");
    }

    // spec: CMP-HIL-006(50)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void HilAlternativesJsxRequiresAnInitializedConstant(int level)
    {
        const string source = Classic + """
            try { console.log(<card id="1"/>); } catch { console.log("early"); }
            const h = (t:string, p:{id:string}):string => t + p.id;
            console.log(<card id="2"/>);
            """;
        var result = Tsx(source, level);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Message.Contains("JSX", StringComparison.Ordinal));
    }

    // spec: CMP-HIL-006(50), CMP-HIL-013(4)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesJsxChecksTheFirstValueReadByTheFactory(int level)
    {
        const string factory = Classic + """
            function h(tag:string, p:{id:string}):string { return render(tag, p); }
            function show():string { return <card id="1"/>; }
            """;
        const string init = "const render = (t:string, p:{id:string}):string => t + p.id;";
        const string call = "console.log(show());";
        var early = Tsx(factory + call + init + call, level);
        if (level == 4)
        {
            Assert.Null(early.Image);
            var refusal = Assert.Single(early.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile);
            Assert.Contains("before it is known to be initialized", refusal.Message, StringComparison.Ordinal);
            Assert.Equal(factory.Length + "console.log(".Length, refusal.Span.Start);
        }
        else
            await CheckLinkedOutput(ImageOf(early), "", expectedTrap: "FirstValue");
        await CheckLinkedOutput(ImageOf(Tsx(factory + init + call, level)), "card1\n");
    }

    // spec: CMP-HIL-006(50)
    [Fact]
    public async Task HilAlternativesJsxKeepsExtraAttributesAndTheOrderOfNewKeys()
    {
        const string source = Classic + """
            function h(t:string, p:{n?:number; on?:boolean}):string {
                p.on = true;
                p.n = 4;
                return JSON.stringify(p);
            }
            console.log(<card id="a"/>);
            """;
        await CheckLinkedOutput(ImageOf(Tsx(source)), "{\"id\":\"a\",\"on\":true,\"n\":4}\n");
    }
}
