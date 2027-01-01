using Caldril.TypeScript.Frontend;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Frontend.HilLowering;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: TS-CLASS-015(2)
    [Fact]
    public void OnlyUnobservableParameterStoresCanDropFieldFlags()
    {
        const string source = """
            class Pair { constructor(public a: number, public b: number) {} }
            class Early {
                first = this.read();
                constructor(public value: number) {}
                read() { return this.value; }
            }
            console.log(new Pair(1, 2).a, new Early(3).first);
            """;
        var program = HilCompiler.Compile("main.ts", [new("main.ts", source)], HilTests.Library.Value);
        var library = TypeScriptLibrary.Load(Path.Combine(Root, "bin", "std", RuntimeName));
        var (typed, reasons) = ProgramLowering.Lower(program, "main.ts", library);
        Assert.Empty(reasons);
        var pair = Assert.Single(typed!.Classes, c => c.Name == "Pair");
        Assert.Equal(2, pair.Fields.Length);
        Assert.All(pair.Fields, f => Assert.Null(f.AssignedFlag));
        var early = Assert.Single(typed.Classes, c => c.Name == "Early");
        Assert.NotNull(Assert.Single(early.Fields, f => f.Name == "value").AssignedFlag);
    }
}
