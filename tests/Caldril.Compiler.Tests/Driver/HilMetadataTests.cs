using System.Globalization;
using System.Text.Json;
using Caldril.Tools.CompileTool;

namespace Caldril.Compiler.Tests.Driver;

public sealed class HilMetadataTests
{
    // spec: CMP-HIL-001(6), CMP-HIL-007(1,2), CMP-TOKEN-004(2), TS-NATIVE-018(3)
    [Theory]
    [InlineData("""
        export interface Part { size: number; }
        export const Parts: Provision<Part> = Symbol("parts");
        export class Plate implements Part { size: number = 4; }
        provide(Parts, Plate);
        """, "Plate", null)]
    [InlineData("""
        /** @library sample */
        export interface Reader { read(...by: number[]): number; }
        export function total(r: Reader): number { return r.read(2, 3); }
        """, "total", null)]
    [InlineData("// @ts-ignore\nexport const amount: number = 'wrong';", "amount", "TS2322")]
    public async Task InspectionUsesTheCheckedLayout(string source, string name, string? diagnostic)
    {
        using var dir = new Vm.VmProgram.TemporaryDirectory();
        await File.WriteAllTextAsync(Path.Combine(dir.Path, "part.rproj"), "module: Parts\nlanguage: typescript\nfiles:\n  part.ts\n");
        await File.WriteAllTextAsync(Path.Combine(dir.Path, "part.ts"), source);
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var app = CompileToolApplication.CreateDefault(output, error, dir.Path);
        string[] args = ["compile", "part.rproj", "--level", "4"];
        var expected = (int)(diagnostic == null ? CompileToolExitCode.Success : CompileToolExitCode.CompilationFailed);
        Assert.True(await app.RunAsync([.. args, "--metadata"]) == expected, error.ToString());
        Assert.Empty(Directory.GetFiles(dir.Path, "*.rhil"));
        using var json = JsonDocument.Parse(output.ToString());
        var part = Assert.Single(json.RootElement.EnumerateArray());
        Assert.Contains(part.GetProperty("exports").EnumerateArray(), item => item.GetProperty("export").GetString() == name);
        if (diagnostic == null) Assert.Empty(part.GetProperty("diagnostics").EnumerateArray());
        else Assert.Equal(diagnostic, Assert.Single(part.GetProperty("diagnostics").EnumerateArray()).GetProperty("externalCode").GetString());
        var messages = error.ToString();
        if (diagnostic != null) Assert.Contains(diagnostic, messages, StringComparison.Ordinal);
        error.GetStringBuilder().Clear();
        Assert.True(await app.RunAsync(args) == expected, error.ToString());
        Assert.Equal(messages, error.ToString());
        Assert.Equal(diagnostic == null, File.Exists(Path.Combine(dir.Path, "part.rhil")));
    }

    // spec: CMP-HIL-001(1,2,6), CMP-HIL-007(1), CMP-HIL-023(5)
    [Theory]
    [InlineData("function mark(...args: unknown[]) {} @mark class C {}", "not in Caldril")]
    [InlineData("interface Part { size: number; } const Parts: Provision<Part> = Symbol('parts'); provide(Parts, Plate);", "implements Part")]
    [InlineData("const n: number = 'wrong'; var other = 1;", "TS2322")]
    public async Task InspectionKeepsProjectDiagnosticsAndSources(string body, string diagnostic)
    {
        using var dir = new Vm.VmProgram.TemporaryDirectory();
        await File.WriteAllTextAsync(Path.Combine(dir.Path, "parts.rproj"), "module: Parts\nlanguage: typescript\nfiles:\n  index.ts\n  part.ts\n");
        var index = Path.Combine(dir.Path, "index.ts");
        var part = Path.Combine(dir.Path, "part.ts");
        await File.WriteAllTextAsync(index, "export { Plate as default } from './part.ts';");
        await File.WriteAllTextAsync(part, "export class Plate { size: number = 4; } " + body);
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var app = CompileToolApplication.CreateDefault(output, error, dir.Path);
        string[] args = ["compile", "parts.rproj", "--level", "4", "--diagnostics-out", "diag.json"];
        var path = Path.Combine(dir.Path, "diag.json");
        Assert.Equal((int)CompileToolExitCode.CompilationFailed, await app.RunAsync(args));
        var expected = await File.ReadAllTextAsync(path);
        Assert.Contains(diagnostic, expected, StringComparison.Ordinal);
        Assert.Equal((int)CompileToolExitCode.CompilationFailed, await app.RunAsync([.. args, "--metadata"]));
        Assert.Equal(expected, await File.ReadAllTextAsync(path));
        Assert.Empty(Directory.GetFiles(dir.Path, "*.rmod"));
        using var json = JsonDocument.Parse(output.ToString());
        var rows = json.RootElement.EnumerateArray().ToArray();
        Assert.Equal(2, rows.Length);
        var source = Assert.Single(rows, row => row.GetProperty("path").GetString() == part);
        var entry = Assert.Single(rows, row => row.GetProperty("path").GetString() == index);
        Assert.Equal(expected, source.GetProperty("diagnostics").GetRawText());
        Assert.Equal(expected, entry.GetProperty("diagnostics").GetRawText());
        Assert.Contains(part, entry.GetProperty("closure").EnumerateArray().Select(path => path.GetString()));
        Assert.Equal("part.ts.Plate", entry.GetProperty("defaultName").GetString());
        Assert.Contains(source.GetProperty("classes").EnumerateArray(), item => item.GetProperty("identity").GetString() == "part.ts.Plate");
    }

    // spec: CMP-HIL-001(6)
    // The check ends at the reference, before any file has been read.
    [Fact]
    public async Task InspectionKeepsImportsWhenAReferenceCannotBeRead()
    {
        using var dir = new Vm.VmProgram.TemporaryDirectory();
        string At(string name) => Path.Combine(dir.Path, name);
        await File.WriteAllTextAsync(At("parts.rproj"), "module: Parts\nlanguage: typescript\nfiles:\n  base.ts\n  colours.ts\n  names.ts\n  other.ts\nreferences:\n  broken.rhil\n");
        await File.WriteAllTextAsync(At("broken.rhil"), "not a library");
        await File.WriteAllTextAsync(At("base.ts"), "import { red } from './colours.ts'; export const base: string = red;");
        await File.WriteAllTextAsync(At("colours.ts"), "export { red } from './names.ts';");
        await File.WriteAllTextAsync(At("names.ts"), "export const red: string = 'red';");
        await File.WriteAllTextAsync(At("other.ts"), "export const other: number = 1;");
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var app = CompileToolApplication.CreateDefault(output, error, dir.Path);
        Assert.Equal((int)CompileToolExitCode.CompilationFailed, await app.RunAsync(["compile", "parts.rproj", "--level", "4", "--metadata"]));
        Assert.Contains("broken.rhil", error.ToString(), StringComparison.Ordinal);
        using var json = JsonDocument.Parse(output.ToString());
        var closures = json.RootElement.EnumerateArray().ToDictionary(row => row.GetProperty("path").GetString()!,
            row => row.GetProperty("closure").EnumerateArray().Select(path => path.GetString()!).ToArray());
        Assert.Equal([At("base.ts"), At("colours.ts"), At("names.ts")], closures[At("base.ts")]);
        Assert.Equal([At("other.ts")], closures[At("other.ts")]);
    }

    // spec: CMP-HIL-001(6), CMP-SOURCE-009(4)
    [Theory]
    [InlineData("2", "var n = 1;", null)]
    [InlineData("3", "var n = 1;", "not in Caldril")]
    [InlineData("4", "const n: number = 'wrong';", "TS2322")]
    public async Task InspectWithoutEmitting(string level, string body, string? diagnostic)
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(dir.FullName, "main.ts");
            var dependency = Path.Combine(dir.FullName, "value.ts");
            await File.WriteAllTextAsync(dependency, "export class Item {}");
            await File.WriteAllTextAsync(file, "export { Item as default } from './value.ts'; " + body);
            using var output = new StringWriter(CultureInfo.InvariantCulture);
            using var error = new StringWriter(CultureInfo.InvariantCulture);
            var app = CompileToolApplication.CreateDefault(output, error, dir.FullName);
            var result = await app.RunAsync(["compile", "main.ts", "--level", level, "--metadata"]);
            Assert.Equal((int)(diagnostic == null ? CompileToolExitCode.Success : CompileToolExitCode.CompilationFailed), result);
            Assert.Empty(dir.GetFiles("*.rmod"));
            using var json = JsonDocument.Parse(output.ToString());
            var rows = json.RootElement.EnumerateArray().ToArray();
            Assert.Equal(2, rows.Length);
            var main = Assert.Single(rows, row => row.GetProperty("path").GetString() == file);
            if (diagnostic != null)
            {
                Assert.Contains(diagnostic, error.ToString(), StringComparison.Ordinal);
                Assert.NotEmpty(main.GetProperty("diagnostics").EnumerateArray());
            }
            else
            {
                Assert.Empty(main.GetProperty("diagnostics").EnumerateArray());
                Assert.True(main.GetProperty("defaultExport").GetBoolean());
                Assert.Contains(dependency, main.GetProperty("closure").EnumerateArray().Select(path => path.GetString()));
            }
        }
        finally { dir.Delete(recursive: true); }
    }
}
