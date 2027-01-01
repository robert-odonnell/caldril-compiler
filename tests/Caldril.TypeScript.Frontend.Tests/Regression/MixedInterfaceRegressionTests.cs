namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class MixedInterfaceRegressionTests
{
    [Fact]
    public async Task OrdinaryInterfaceDispatchesReadonlyPropertyAndMethodWithoutHooks()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Named { readonly name: string; build(): number; }
            class First implements Named {
              readonly name: string = "first";
              build(): number { return 11; }
            }
            class Second implements Named {
              readonly name: string = "second";
              build(): number { return 22; }
            }
            function read(item: Named): string { return item.name; }
            function build(item: Named): number { return item.build(); }
            function main(): number {
              const first: Named = new First();
              const second: Named = new Second();
              if (read(first) !== "first" || read(second) !== "second") return 1;
              if (build(first) !== 11 || build(second) !== 22) return 2;
              if (first.name !== "first" || second.name !== "second") return 3;
              return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Empty(run.StandardOutput);
    }
}
