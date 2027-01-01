namespace Caldril.TypeScript.Frontend.Tests.Profiling;

// An array declared by `[]` alone holds everything the
// program stores in it. TypeScript reads it as an array of what is stored so far: what such a
// read takes is tested, and the array itself is not held as both.
public sealed class HeldArrayUseTests
{
    private const string Mixed = "const a = []; a.push(2); a.push(3); ";

    [Theory]
    [InlineData("const n: number = a[0]; a.push('x'); console.log(n, a.join());", "2 2,3,x")]
    [InlineData("for (const n of a) console.log(n + 1); a.push('x');", "3\n4")]
    [InlineData("console.log(a.map(n => n + 1).join(), a.filter(n => n > 2).length, a.find(n => n > 2)); a.push('x');", "3,4 1 3")]
    [InlineData("console.log(a.reduce((s, n) => s + n), a.reduce((s, n) => s + n, 1)); a.push('x');", "5 6")]
    [InlineData("a.sort((p, q) => q - p); a[0]++; a[1] += 5; a.push('x'); console.log(a.join());", "4,7,x")]
    [InlineData("const s = a.slice(1); s.push(9); const t = [...a, 8]; const u = a.concat([7]); a.push('x'); console.log(s.join(), t.join(), u.join());", "3,9 2,3,8 2,3,7")]
    [InlineData("const s: (number | null)[] = a.filter(n => n > 2); s.push(null); a.push('x'); console.log(s.length);", "2")]
    [InlineData("const gone = a.splice(0, 1); gone.push(1); a.push('x'); console.log(gone.join(), a.join());", "2,1 3,x")]
    [InlineData("const [n] = a; const m = Math.max(...a); a.push('x'); console.log(n, m);", "2 3")]
    [InlineData("function count(xs:number[]){const ys=xs;return ys.length} const n=count(a); a.push('x'); console.log(n);", "2")]
    [InlineData("function size(xs:readonly number[]){return xs.length} const n=size(a); a.push('x'); console.log(n);", "2")]
    [InlineData("let n=0; a.forEach((_,i,all)=>{n+=all.length}); a.push('x'); console.log(n);", "4")]
    public async Task WhatAReadTakesHasTypeScriptsType(string use, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Mixed + use);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }

    // spec: CMP-HIL-006(13). TypeScript does not see the write in the function, so the read is refused.
    [Theory]
    [InlineData("const n: number = a[0]; console.log(n);")]
    [InlineData("const s = [...a]; console.log(s.join());")]
    [InlineData("console.log(a.map(n => n + 1).join());")]
    [InlineData("console.log(a.join());")]
    public async Task AReadThatLeavesOutWhatAFunctionStoresIsRefused(string read)
    {
        await RefusesSharing("const f = () => { a[0] = 'bad'; }; f(); " + read);
    }

    [Theory]
    [InlineData("let b: number[] = []; function g(x: number[]): void { b = x; x.push(1); } g(a); a.push('x'); console.log(b[3] + 1);")]
    [InlineData("function g<T>(x: T): T { return x; } const b = g(a); a.push('x'); console.log(b[2] + 1);")]
    [InlineData("const m = new Map<string, number[]>(); m.set('k', a); a.push('x'); console.log(m.get('k')![2] + 1);")]
    [InlineData("const box = { list: a }; a.push('x'); console.log(box.list[2] + 1);")]
    [InlineData("let b: number[] = []; b = a; a.push('x'); console.log(b[2] + 1);")]
    [InlineData("const b = 1 > 0 ? a : [3]; a.push('x'); console.log(b[2] + 1);")]
    [InlineData("const b = a.sort((x, y) => x - y); a.push('x'); console.log(b[2] + 1);")]
    [InlineData("let b: number[] = []; a.forEach((n, i, all) => { b = all; }); a.push('x'); console.log(b[2] + 1);")]
    [InlineData("function pass<T>(x:T){return x;} const alias = pass; const b=alias(a); a.push('x'); console.log(b.join());")]
    public async Task TheArrayItselfIsNotHeldAsBoth(string use) => await RefusesSharing(use);

    [Fact]
    public async Task EachBranchThatIsTheArrayIsRefused() =>
        await RefusesSharing("const b = 1 > 0 ? a : a; a.push('x'); console.log(b[2] + 1);");

    private static async Task RefusesSharing(string use)
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, Mixed + use);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Message ==
            "Sharing the evolving array 'a' across incompatible element types is not in Caldril at level 2. Give the variable an explicit array type that includes every element.");
    }

    [Fact]
    public async Task AnExplicitUnionAllowsBothWrites()
    {
        var run = await Toolchain.RunLevel4Async(
            "const a: (number | string)[] = []; a.push(2); a.push(3); const b: (number | string)[] = a; b.push('t'); a.push('x'); console.log(a.join());");
        Assert.Equal((0, "2,3,t,x\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("function g(x: number[]): void { x.push(1); } g(a); console.log(a.length);", "3")]
    [InlineData("const m = new Map<string, number[]>(); m.set('k', a); console.log(m.get('k') === a);", "true")]
    public async Task AnArrayOfOneTypeGoesAnywhere(string use, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Mixed + use);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }
}
