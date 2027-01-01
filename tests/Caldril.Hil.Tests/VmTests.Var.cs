namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-006(17). The ban sees a var wherever it can be written.
    [Theory]
    [InlineData("var a=1;")]
    [InlineData("for(var i=0;i<1;i++){}")]
    [InlineData("for(var x of [1])console.log(x);")]
    [InlineData("for(var {a} of [{a:1}])console.log(a);")]
    [InlineData("async function* g(){yield 1} for await(var x of g())console.log(x);")]
    [InlineData("var {a}={a:1};console.log(a);")]
    [InlineData("var [b]=[2];console.log(b);")]
    public void VarIsRefusedInEveryPosition(string source)
    {
        OutOfProfile(3, source, "Use let or const");
        OutOfProfile(4, source, "Use let or const");
        ImageOf(AtLevel(2, source));
        var constant = source.Replace(source.Contains("i++", StringComparison.Ordinal) ? "var i" : "var ",
            source.Contains("i++", StringComparison.Ordinal) ? "let i" : "const ", StringComparison.Ordinal);
        ImageOf(AtLevel(3, constant));
    }

    // spec: CMP-HIL-013(8). A var belongs to the function: every closure sees the last turn's value.
    [Theory]
    [InlineData("for(let i=0;i<3;i++){var x=i;fs.push(()=>x)}", "2,2,2\n")]
    [InlineData("for(var x of [1,2,3])fs.push(()=>x);", "3,3,3\n")]
    [InlineData("function f(){for(var {a} of [{a:1},{a:2}])fs.push(()=>a)} f();", "2,2\n")]
    [InlineData("for(const x of [1,2,3])fs.push(()=>x);", "1,2,3\n")]
    public async Task ACapturedVarIsSharedByTheTurnsOfALoop(string source, string expected) =>
        await CheckLinkedOutput(ImageOf(AtLevel(2,
            "const fs:(()=>number)[]=[];" + source + "console.log(fs.map(f=>f()).join());")), expected);
}
