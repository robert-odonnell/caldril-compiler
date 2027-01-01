using System.Globalization;
using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.Hil.Run.Tests;

public sealed partial class Programs
{
    // spec: TS-TEXT-009(2), TS-TEXT-009(5)
    [Fact]
    public void SeededRealms()
    {
        const string source = """
            const draw = Math.random;
            console.log(draw(), host.createRealm().global.Math.random());
            console.log(host.createRealm().global.Math.random(), Math.random());
            """;
        var program = HilCompiler.Compile("random", [new("random.js", source)], Library.Value);
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        var result = Runner.Run(program, output, host: new(BindingsGlobal: "host") { Seed = 1 });
        Assert.Null(result.Error);
        Assert.Equal("0.7029218331588505 0.0878645436097566\n0.8911822336464305 0.5204366199388569\n",
            output.ToString().ReplaceLineEndings("\n"));
    }
}
