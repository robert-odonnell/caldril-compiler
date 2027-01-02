using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    private const string ClassicRecords = """
        /** @jsxRuntime classic */
        /** @jsx h */
        interface VNode { tag:string; label:string; n?:number }
        declare namespace h {
            namespace JSX {
                type Element = VNode;
                interface IntrinsicElements { card: {id?:string}; box: {} }
            }
        }

        """;

    // spec: CMP-HIL-006(50)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesJsxKeepsTheFactoryResult(int level)
    {
        const string source = ClassicRecords + """
            const held:VNode={tag:"original", label:"unchanged"};
            function h(t:string,p:null):VNode { return held; }
            const a=<box/>;
            const b=<box/>;
            b.n = 3;
            console.log(a===b, a.n, held.n);
            """;
        Assert.Null(Tsx(source, level, rewrite: false).Image);
        var recording = new HilRecording();
        var image = ImageOf(Tsx(source, level, recording: recording));
        var module = recording.Program!.Modules[^1];
        Assert.Null(module.Jsx);
        Assert.DoesNotContain(Program.Walk(module.Start.Body), op => op.Kind == OpKind.Element);
        await CheckLinkedOutput(image, "true 3 3\n");
    }

    // spec: CMP-HIL-006(50)
    [Fact]
    public async Task HilAlternativesJsxPassesARecordAsAnOptionalChild()
    {
        const string source = ClassicRecords + """
            function h(tag:string,p:{id?:string}|null,child?:VNode):VNode {
                if (child) { child.n=4; return child; }
                return {tag, label:p?.id ?? ""};
            }
            const node=<box><card id="child"/></box>;
            console.log(node.tag, node.label, node.n);
            """;
        await CheckLinkedOutput(ImageOf(Tsx(source)), "card child 4\n");
    }

    // spec: CMP-HIL-006(50)
    [Fact]
    public async Task HilAlternativesJsxChecksEachChildOfAMixedList()
    {
        const string source = ClassicRecords + """
            function h(tag:string,p:null,...parts:(string|VNode)[]):VNode {
                let s="";
                for (const x of parts) s+=typeof x==="string" ? x : x.tag;
                return {tag,label:s};
            }
            const r=<box>X<box/>Y<box/></box>;
            console.log(r.label);
            """;
        await CheckLinkedOutput(ImageOf(Tsx(source)), "XboxYbox\n");
    }

    // spec: CMP-HIL-006(50)
    [Fact]
    public async Task HilAlternativesJsxAComponentCanReturnTheDeclaredRecord()
    {
        const string source = ClassicRecords + """
            function Card(p:{id:string}):VNode { return {tag:"card",label:p.id}; }
            function h(t:(p:{id:string})=>VNode,p:{id:string}):VNode { return t(p); }
            const node=<Card id="x"/>;
            node.n=2;
            console.log(node.label,node.n);
            """;
        await CheckLinkedOutput(ImageOf(Tsx(source)), "x 2\n");
    }

    // spec: CMP-HIL-006(50)
    [Theory]
    [InlineData("function h(t:string,p:null):{tag:number}{return {tag:5};} console.log((<box/>).tag);")]
    [InlineData("function h(t:string,p:null):{tag:string}{return {tag:t};} console.log((<box/>).label);")]
    [InlineData("function h(t:string,p:null):{tag:string;label:string}{return {tag:t,label:t};} const x=<box/>;x.n=5;")]
    [InlineData("function h(t:string,p:null):{tag:string;label:string;n?:string}{return {tag:t,label:t};} const x=<box/>;x.n=5;")]
    [InlineData("function h(t:string,p:null,c?:{tag:string|number}):VNode{if(c)c.tag=4;return {tag:t,label:t};} <box><box/></box>;")]
    [InlineData("function h(t:string,p:null,c?:{tag:string;extra?:string}):VNode{if(c)c.extra='x';return {tag:t,label:t};} <box><box/></box>;")]
    public void HilAlternativesJsxRefusesAnIncompatibleResultOrChild(string text)
    {
        var result = Tsx(ClassicRecords + text);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Message.Contains("JSX", StringComparison.Ordinal));
    }

    // spec: CMP-HIL-006(50)
    [Theory]
    [InlineData("const x:Loose=<box/>;x.tag=4;")]
    [InlineData("function write(x:Loose){x.tag=6;}write(<box/>);")]
    [InlineData("function render():Loose{return <box/>;}render().tag=4;")]
    [InlineData("const xs:Loose[]=[<box/>]; for(const x of xs)x.tag=4;")]
    [InlineData("const x:{v:Loose}={v:<box/>}; x.v.tag=4;")]
    [InlineData("const x:{tag:string;extra?:string}=<box/>;x.extra='a';")]
    public void HilAlternativesJsxKeepsTheViewCheckAtTheDestination(string body)
    {
        const string prefix = ClassicRecords + """
            interface Loose {tag:number|string;label:string;n?:number}
            const held:VNode={tag:"x",label:"hi"};
            function h(tag:string,p:null):VNode { return held; }

            """;
        var result = Tsx(prefix + body + "console.log(held.tag.length);");
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile);
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.Message.Contains("JSX", StringComparison.Ordinal));
    }

    // spec: CMP-HIL-006(50), CMP-HIL-007(5)
    [Fact]
    public async Task HilAlternativesJsxPublishesARecordResult()
    {
        const string source = ClassicRecords + """
            function h(tag:string,p:{id:string}):VNode { return {tag,label:p.id}; }
            export function render():VNode { return <card id="hi"/>; }
            """;
        var parts = LibraryOf(Tsx(source, library: true));
        var app = ImageOf(AtLevel(4,
            "import {render} from 'Cards/card'; const node=render();node.n=7;console.log(node.tag,node.label,node.n);",
            false, parts));
        await CheckLinkedOutput(app, "card hi 7\n");
    }

    // spec: CMP-HIL-006(50)
    [Fact]
    public async Task HilAlternativesJsxKeepsAChildThroughPrivateAliases()
    {
        const string source = ClassicRecords + """
            function h(t:string,p:null,c?:VNode):VNode {
                if (c) { c.n=8; return c; }
                return {tag:t,label:"z"};
            }
            const x=<box/>;
            const y=x;
            const z=<box>{y}</box>;
            console.log(z===x, x.n);
            """;
        await CheckLinkedOutput(ImageOf(Tsx(source)), "true 8\n");
    }

    private const string NoElementDeclaration = """
        /** @jsxRuntime classic */
        /** @jsx h */
        interface VNode { tag:string; label:string; n?:number }
        declare namespace h {
            namespace JSX {
                interface IntrinsicElements { card: {id?:string}; box: {} }
            }
        }
        function h(tag:string,p:{id?:string}|null):VNode { return {tag,label:p?.id ?? ""}; }

        """;

    // spec: CMP-HIL-006(50)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesJsxUsesTheFactoryForAnOpenResult(int level)
    {
        const string source = NoElementDeclaration + """
            function render():VNode { return <card id="far"/>; }
            const a:VNode=<box/>;
            a.n=5;
            const b=<card id="hi"/>;
            const c=b;
            console.log(a.n, b.tag, c.label, c.n, b===c,render().label);
            """;
        await CheckLinkedOutput(ImageOf(Tsx(source, level)), "5 card hi undefined true far\n");
    }

    // spec: CMP-HIL-006(50)
    [Theory]
    [InlineData("const x=<box/>; console.log(x.other);")]
    [InlineData("const x=<box/>; x.tag=3; console.log(x.tag);")]
    [InlineData("const x=<box/>; const n:number=x.tag; console.log(n);")]
    [InlineData("function f():{tag:string;extra?:number}{return <box/>;} const x=f();x.extra=4;")]
    [InlineData("function f():{tag:string|number;label:string}{return <box/>;} f().tag=4;")]
    [InlineData("const x:{tag:string|number;label:string}=<box/>;x.tag=4;")]
    public void HilAlternativesJsxAnOpenResultCannotGrantAView(string body)
    {
        var result = Tsx(NoElementDeclaration + body);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile);
    }

    private const string OpenTags = """
        /** @jsxRuntime classic */
        /** @jsx h */
        declare namespace h {
            namespace JSX { interface IntrinsicElements { box: {} } }
        }

        """;

    // spec: CMP-HIL-006(50)
    [Theory]
    [InlineData("function h(t:string,p:null):string{return t;}console.log(<box><box/></box>);")]
    [InlineData("function h(t:string,p:null,...c:string[]):string{return t+c.join('');} const x=<box><box><box/></box></box>;console.log(x.toUpperCase());")]
    [InlineData("interface V {tag:string} function h(t:string,p:null,...c:V[]):V{return {tag:t};} const x=<box><box><box/></box></box>;console.log(x.other);")]
    public void HilAlternativesJsxKeepsTheOriginalChildrenOfARefusedParent(string text)
    {
        var result = Tsx(OpenTags + text);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Message.Contains("JSX", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.Code == DiagnosticCode.InternalCompilerError);
    }

    // spec: CMP-HIL-006(50)
    [Fact]
    public async Task HilAlternativesJsxAnOpenChildCanSupplyTheDeclaredRecord()
    {
        const string source = OpenTags + """
            interface V { tag:string; n?:number }
            function h(t:string,p:null,c?:V):V {
                if (c) { c.n=7; return c; }
                return {tag:t};
            }
            console.log((<box><box/></box>).n);
            """;
        await CheckLinkedOutput(ImageOf(Tsx(source)), "7\n");
    }

    private const string JsxTree = """
        /** @jsxRuntime classic */
        /** @jsx h */
        interface Props { id?:string; n?:number }
        interface VNode { tag:string; props:Props|null; children:(string|VNode)[] }
        declare namespace h {
            namespace JSX {
                type Element=VNode;
                interface IntrinsicElements { card:Props; box:{} }
            }
        }

        """;

    // spec: CMP-HIL-006(50)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesJsxSharesThePropsAndChildrenOfARecursiveNode(int level)
    {
        const string source = JsxTree + """
            const kept:Props[]=[];
            function h(tag:string,props:Props|null,...children:(string|VNode)[]):VNode {
                if (props) kept.push(props);
                return {tag,props,children};
            }
            const a=<card id="a"/>;
            const root=<box>{a}text<card id="b"/></box>;
            for (const p of kept) p.n=4;
            console.log(a.props?.n);
            for (const c of root.children) {
                if (typeof c==="string") console.log(c);
                else console.log(c.tag, c.props?.id, c.props?.n, c===a);
            }
            """;
        await CheckLinkedOutput(ImageOf(Tsx(source, level)), "4\ncard a 4 true\ntext\ncard b 4 false\n");
    }

    // spec: CMP-HIL-006(50)
    [Theory]
    [InlineData("interface Other {props:{id?:string|number}|null} const o:Other=<box/>; if(o.props)o.props.id=4;")]
    [InlineData("interface Other {props:{id?:string;other?:string}|null} const o:Other=<box/>; if(o.props)o.props.other='x';")]
    [InlineData("interface Other {children:(string|number|VNode)[]} const o:Other=<box/>;o.children.push(4);")]
    public void HilAlternativesJsxRetainsTheNestedWriteChecks(string use)
    {
        const string factory = JsxTree + """
            const held:VNode={tag:"q",props:{id:"q"},children:[]};
            function h(t:string,p:null):VNode{return held;}

            """;
        var result = Tsx(factory + use + "console.log(JSON.stringify(held));");
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile);
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.Message.Contains("JSX", StringComparison.Ordinal));
    }

    // spec: CMP-HIL-006(50)
    [Fact]
    public async Task HilAlternativesJsxPrintsTheRecordLikeADirectCall()
    {
        const string source = ClassicRecords + """
            function h(tag:string,p:{id:string}):VNode { return {tag,label:p.id}; }
            console.log(<card id="z"/>);
            console.log(h("card",{id:"z"}));
            """;
        const string line = "{ tag: \"card\", label: \"z\" }\n";
        await CheckLinkedOutput(ImageOf(Tsx(source)), line + line);
    }
}
