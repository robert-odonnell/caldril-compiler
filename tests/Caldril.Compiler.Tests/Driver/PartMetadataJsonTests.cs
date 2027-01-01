using System.Globalization;
using System.Text.Json;
using Caldril.Tools.CompileTool;

namespace Caldril.Compiler.Tests.Driver;

// caldril-compile's parts metadata (`compile --metadata`), as JSON: a diagnostic's external code is an
// `externalCode` member, omitted when there is none.
public sealed class PartMetadataJsonTests
{
    // A diagnostic with an external code adds the member; its message carries no prefix. The
    // text rendering puts the code before the message.
    [Fact]
    public async Task AnExternalCodeAddsItsMember()
    {
        using var directory = new Vm.VmProgram.TemporaryDirectory();
        var path = Path.Combine(directory.Path, "a.ts");
        await File.WriteAllTextAsync(path, "const s: string = 5;\nvar old = 1;\n");
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var app = CompileToolApplication.CreateDefault(output, error, directory.Path);

        var exitCode = await app.RunAsync(["compile", "a.ts", "--metadata"]);

        Assert.Equal((int)CompileToolExitCode.CompilationFailed, exitCode);
        using var metadata = JsonDocument.Parse(output.ToString());
        Assert.Equal(
            "[{\"severity\":\"error\",\"code\":\"RILL0400\",\"message\":\"Type \\u0027number\\u0027 is not assignable to type \\u0027string\\u0027.\"," +
            "\"path\":\"a.ts\",\"start\":6,\"length\":1,\"externalCode\":\"TS2322\",\"line\":1,\"column\":7}]",
            metadata.RootElement[0].GetProperty("diagnostics").GetRawText().Replace(JsonEncodedText.Encode(path).ToString(), "a.ts", StringComparison.Ordinal));
        var text = error.ToString().Replace(path, "a.ts", StringComparison.Ordinal);
        Assert.StartsWith("error RILL0400 [a.ts@6+1]: TS2322: Type 'number' is not assignable to type 'string'." + Environment.NewLine, text, StringComparison.Ordinal);
    }
}
