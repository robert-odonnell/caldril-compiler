namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class StringConversionRegressionTests
{
    [Fact]
    public async Task UserStringFunctionsKeepTheirMeaning()
    {
        var run = await Toolchain.CompileProjectAndRunAsync("app.ts", [("app.ts", """
            export {};
            function String(value: number): string { return 'local'; }
            function main(): number { return String(1.25) === 'local' ? 0 : 1; }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }
}
