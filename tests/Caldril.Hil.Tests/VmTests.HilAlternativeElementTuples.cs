using Caldril.Diagnostics;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-006(50), TS-FUNCTION-012(26)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesJsxChecksTuplePositionsAtEveryLevel(int level)
    {
        const string factory = Classic + """
            type Children = [word:string, n:number];
            function h(tag:string,p:null,...c:Children):string { return c[0].toUpperCase()+c[1]; }

            """;
        var good = Tsx(factory + "console.log(<box>a{5}</box>);", level);
        await CheckLinkedOutput(ImageOf(good), "A5\n");
        var reversed = Tsx(factory + "console.log(<box>{5}a</box>);", level);
        Assert.Null(reversed.Image);
        Assert.Contains(reversed.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Message.Contains("JSX", StringComparison.Ordinal));
        var missing = Tsx(factory + "console.log(<box/>);", level);
        Assert.Null(missing.Image);
        Assert.Contains(missing.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Message.Contains("JSX", StringComparison.Ordinal));
    }

    // spec: CMP-HIL-006(50), TS-FUNCTION-012(26)
    [Theory]
    [InlineData("[string,number?]", "x", "x")]
    [InlineData("[string,number?]", "x{5}", "x,5")]
    [InlineData("[string?,number?]", "", "")]
    [InlineData("[string,...number[]]", "x{2}{3}", "x,2,3")]
    [InlineData("[...number[],string]", "{2}{3}x", "2,3,x")]
    [InlineData("[string,...number[],boolean]", "x{true}", "x,true")]
    [InlineData("[string,...number[],boolean]", "x{2}{false}", "x,2,false")]
    [InlineData("['a','b']", "{'a'}{'b'}", "a,b")]
    public async Task HilAlternativesJsxKeepsOptionalAndRepeatedChildren(string tuple, string children, string expected)
    {
        var text = Classic + "function h(t:string,p:null,...kids:" + tuple + "):string{return kids.join(',');}" +
            "console.log(<box>" + children + "</box>);";
        await CheckLinkedOutput(ImageOf(Tsx(text)), expected + "\n");
    }

    // spec: CMP-HIL-006(50), TS-FUNCTION-012(26)
    [Theory]
    [InlineData("[string]", "")]
    [InlineData("[string]", "a{'b'}")]
    [InlineData("[string,number]", "a")]
    [InlineData("[string,number?]", "{6}")]
    [InlineData("[string,number?]", "a{'b'}")]
    [InlineData("[string,number?]", "a{1}{2}")]
    [InlineData("[string,...number[]]", "")]
    [InlineData("[string,...number[]]", "{1}{2}")]
    [InlineData("[string,...number[]]", "x{1}z")]
    [InlineData("[...number[],string]", "x{1}")]
    [InlineData("[string,...number[],boolean]", "x{3}")]
    [InlineData("[string,...number[],boolean]", "{true}")]
    [InlineData("['a','b']", "{'b'}{'a'}")]
    public void HilAlternativesJsxRejectsTheWrongTuplePositionOrLength(string tuple, string children)
    {
        var text = Classic + "function h(t:string,p:null,...kids:" + tuple + "):string{return kids.join(',');}" +
            "console.log(<box>" + children + "</box>);";
        var result = Tsx(text);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Message.Contains("JSX", StringComparison.Ordinal));
    }

    // spec: CMP-HIL-006(50), TS-FUNCTION-012(26)
    [Fact]
    public async Task HilAlternativesJsxStartsTheTupleAfterFixedChildren()
    {
        const string prefix = Classic + """
            function h(t:string,p:null,b:boolean,...kids:[string,number]):string{return String(b)+kids.join(',');}

            """;
        await CheckLinkedOutput(ImageOf(Tsx(prefix + "console.log(<box>{false}a{2}</box>);")), "falsea,2\n");
        Assert.Null(Tsx(prefix + "console.log(<box>{false}{2}a</box>);").Image);
    }

    // spec: CMP-HIL-006(50), TS-FUNCTION-012(26)
    [Fact]
    public async Task HilAlternativesJsxATupleCanRequireAnElementInOnePosition()
    {
        const string prefix = ClassicRecords + """
            function h(t:string,p:null,...c:[string,VNode?]):VNode {
                return {tag:t,label:c[0]+(c[1]?.label??"")};
            }

            """;
        await CheckLinkedOutput(ImageOf(Tsx(prefix + "console.log((<box>x<box>y</box></box>).label);")), "xy\n");
        Assert.Null(Tsx(prefix + "console.log((<box><box>y</box>x</box>).label);").Image);
    }

    // spec: CMP-HIL-006(50)
    [Theory]
    [InlineData("[string] | [string,string]", "")]
    [InlineData("[string] & string[]", "")]
    [InlineData("string[] & [string]", "")]
    [InlineData("[string,...number[]] & Array<string|number>", "{5}")]
    [InlineData("Array<string|number> & [string,number]", "{5}x")]
    public void HilAlternativesJsxRequiresEvidenceOfAnOrdinaryRestArray(string tuple, string children)
    {
        var text = Classic + "type Children=" + tuple + ";" +
            "function h(t:string,p:null,...kids:Children):string{return kids[0].toUpperCase();}" +
            "console.log(<box>" + children + "</box>);";
        var result = Tsx(text);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Message.Contains("JSX", StringComparison.Ordinal));
    }
}
