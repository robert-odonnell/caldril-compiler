using System.Globalization;
using Caldril.Modules;
using Caldril.Tools.CompileTool;
using Caldril.TypeScript.Frontend;
using Caldril.TypeScript.Runtime;

namespace Caldril.Compiler.Tests.Driver;

public sealed class RuntimeBootstrapTests
{
    // spec: CMP-HIL-002(2,3). The shipped sources must supply every runtime definition.
    [Fact]
    public async Task BuildsWithoutAnInstalledRuntime()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            const string prefix = "Caldril.TypeScript.Runtime.Library.";
            var assembly = typeof(TypeScriptCompiler).Assembly;
            var resources = assembly.GetManifestResourceNames().Where(n => n.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
            Assert.NotEmpty(resources);
            foreach (var resource in resources)
            {
                using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
                await File.WriteAllTextAsync(Path.Combine(dir.FullName, resource[prefix.Length..]), await reader.ReadToEndAsync());
            }
            await File.WriteAllLinesAsync(Path.Combine(dir.FullName, "runtime.rproj"),
                ["module: Caldril.TypeScript.Runtime", "language: typescript", "files:", .. resources.Select(n => "  " + n[prefix.Length..])]);
            using var error = new StringWriter(CultureInfo.InvariantCulture);
            var app = new CompileToolApplication(TextWriter.Null, error, dir.FullName, dir.FullName);
            var code = await app.RunAsync(["compile", "runtime.rproj", "-o", RuntimeModule.FileName]);
            Assert.True(code == 0, error.ToString());
            var library = TypeScriptLibrary.Load(Path.Combine(dir.FullName, RuntimeModule.FileName));
            Assert.Equal(RuntimeModule.Identity, library.Name);
            Assert.Equal(2, library.Level);
            Assert.Equal(resources.Length, library.Declarations.Length);
            Assert.False(File.Exists(Path.Combine(dir.FullName, "Caldril.TypeScript.Runtime.rmod")));
            await File.WriteAllTextAsync(Path.Combine(dir.FullName, "app.ts"), """
                const values = new Map<string, number>();
                const keys = new Set<string>();
                values.set("x", 1);
                keys.add("x");
                if (keys.size !== values.size) throw new Error("missing");
                console.log(values.get("x"));
                """);
            Assert.True(await app.RunAsync(["compile", "app.ts"]) == 0, error.ToString());
            var image = ModuleReader.Read(await File.ReadAllBytesAsync(Path.Combine(dir.FullName, "app.rmod")));
            Assert.Empty(image.References);
            Assert.Empty(image.Imports);
            Assert.Empty(image.DependencyDigests);
            // spec: CMP-HIL-015(1). Checked dictionaries and declared
            // optional fields do not require open property dispatch.
            Assert.DoesNotContain(image.Functions, f => f.Identity.Name is "<>propertyRead" or "<>propertyHas");
            Assert.IsType<ErrorCodeEntry.Definition>(Assert.Single(image.ErrorCodes));
            Assert.Contains(image.Origins, origin => origin.Identity.Value == library.Name &&
                origin.Files.Contains("collections.ts") && origin.Files.Contains("errors.ts"));
            await File.AppendAllTextAsync(Path.Combine(dir.FullName, "collections.ts"), "\n// changed");
            Assert.Equal((int)CompileToolExitCode.CompilationFailed,
                await app.RunAsync(["compile", "runtime.rproj", "-o", "changed.rhil"]));
            Assert.False(File.Exists(Path.Combine(dir.FullName, "changed.rhil")));
        }
        finally { dir.Delete(recursive: true); }
    }
}
