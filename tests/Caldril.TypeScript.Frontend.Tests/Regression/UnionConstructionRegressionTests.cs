namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class UnionConstructionRegressionTests
{
    [Fact]
    public async Task TaggedObjectsCanBePassedAsUnionMembers()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type Shape = { kind: "x"; x: number } | { kind: "y"; y: number };
            function read(s: Shape): number { return s.kind === "x" ? s.x : s.y; }
            console.log(read({kind:"x",x:2}), read({kind:"y",y:3}));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("2 3", run.StandardOutput.TrimEnd());
    }

    [Fact]
    public async Task ALiteralThatFitsNoAlternativeIsRejected()
    {
        var result = await Toolchain.CompileAsync("""
            type Shape = { x: number } | { y: number }; const s: Shape = { z: 2 };
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains('z', StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task StringLiteralAlternativesFormOneChoiceBesideRecords()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type Value = "left" | "right" | { x: number }; function read(v: Value): string { return typeof v === "string" ? v : String(v.x); }
            console.log(read("left")); console.log(read({x:3}));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("left\n3", run.StandardOutput.TrimEnd());
    }
}
