namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class WholeJsonTests
{
    // Count containers, validate even a superseded value,
    // and retain the first position and last value of duplicate names.
    [Fact]
    public async Task DepthAndDuplicateKeys()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const full = "[".repeat(128) + "0" + "]".repeat(128);
            console.log(JSON.stringify(JSON.parse(full)) === full);
            try { JSON.parse("[" + full + "]"); } catch (e) { console.log(e instanceof RangeError); }
            try { JSON.parse('{"x":[,],"x":1}'); } catch (e) { console.log(e instanceof SyntaxError); }
            console.log(JSON.stringify(JSON.parse('{"x":1,"2":3,"x":4}')));
            console.log(JSON.stringify(JSON.parse('{"x":1,"y":3,"x":4}')));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true\ntrue\ntrue\n{\"2\":3,\"x\":4}\n{\"x\":4,\"y\":3}\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // A failed direct walk must never call a conversion.
    [Fact]
    public async Task NestedConversionRunsOnceWithNameListAndIndentation()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class Inner {
                private secret = 3;
                toJSON(): number { console.log("called"); return this.secret; }
            }
            const held: unknown = { a: 2, b: new Inner(), c: 7 };
            console.log(JSON.stringify(held, ["b", "a", "b"], 2));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("called\n{\n  \"b\": 3,\n  \"a\": 2\n}\n", run.StandardOutput.Replace("\r\n", "\n"));
    }
}
