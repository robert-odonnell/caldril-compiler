using Caldril.Compiler.Driver;
using Caldril.Modules;
using Caldril.Tools.CompileTool;

namespace Caldril.Compiler.Tests.Driver;

// Product generators are neither discovered nor selectable (CMP-DRIVER-006).
public sealed class GenericPublicationTests
{
    // spec: CMP-DRIVER-006(1)
    [Fact]
    public async Task CompileToolAcceptsNoProductSelection()
    {
        using var directory = new Vm.VmProgram.TemporaryDirectory();
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "main.ts"), "export function main(): number { return 0; }");
        var output = Path.Combine(directory.Path, "main.rmod");

        async Task<(int Exit, string Error)> Run(params string[] arguments)
        {
            using var stdout = new StringWriter();
            using var stderr = new StringWriter();
            var exit = await CompileToolApplication.CreateDefault(stdout, stderr, directory.Path).RunAsync(arguments);
            return (exit, stderr.ToString());
        }

        // Product selection is not an option, and there are no compiler extensions to select.
        foreach (var option in new[] { "--generator", "--part", "--extension", "--emit-extension-source" })
            Assert.Equal((int)CompileToolExitCode.UsageError, (await Run("compile", "--level", "4", "main.ts", option, "part.ts")).Exit);

        var plain = await Run("compile", "--level", "4", "main.ts", "--output", output);
        Assert.True(plain.Exit == (int)CompileToolExitCode.Success, plain.Error);
    }
}
