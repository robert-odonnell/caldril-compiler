using System.Globalization;
using Caldril.Tools.CompileTool;

namespace Caldril.TypeScript.Frontend.Tests;

// `caldril-compile compile <x>.rproj`:
// the manifest's files, compiled into one module beside the manifest, which the native VM runs.
public sealed class CompileToolProjectTests
{
    // spec: CMP-SOURCE-003(1), CMP-SOURCE-004(1)
    [Theory]
    [InlineData("")]
    [InlineData("language: typescript")]
    public async Task CompileToolCompilesATypeScriptProjectThatTheVmRuns(string language)
    {
        using var root = TestDirectories.Create("caldril-compile-ts-project");
        var std = Directory.CreateDirectory(Path.Combine(root.FullName, "std")).FullName;
        await Toolchain.CopyRuntimeLibraryAsync(std);
        var project = Directory.CreateDirectory(Path.Combine(root.FullName, "shapes")).FullName;
        Directory.CreateDirectory(Path.Combine(project, "geometry"));
        await File.WriteAllTextAsync(Path.Combine(project, "Shapes.rproj"), $"""
            module: Shapes
            {language}
            main: app.ts
            files:
              app.ts
              geometry/circle.ts
              log.ts
            """);
        await File.WriteAllTextAsync(Path.Combine(project, "app.ts"), "import { area, Circle } from \"./geometry/circle.ts\";\nimport { say } from \"./log.ts\";\nsay(\"area \" + area(new Circle(2)));\nsay(\"again\");\n");
        await File.WriteAllTextAsync(Path.Combine(project, "geometry", "circle.ts"), "export class Circle { r: number; constructor(r: number) { this.r = r; } }\nexport function area(c: Circle): number { return c.r * c.r * 3; }\n");
        await File.WriteAllTextAsync(Path.Combine(project, "log.ts"), "let lines = 0;\nexport function say(text: string): void { lines++; console.log(lines + \": \" + text); }\n");

        var output = new StringWriter(CultureInfo.InvariantCulture);
        var error = new StringWriter(CultureInfo.InvariantCulture);
        var exit = await new CompileToolApplication(output, error, root.FullName, std).RunAsync(["compile", "--level", "4", Path.Combine(project, "Shapes.rproj")]);
        Assert.True(exit == 0, error.ToString());
        var module = Path.Combine(project, "Shapes.rmod");
        var run = await Toolchain.RunAsync(Toolchain.LocateRunTool(), module, "--allow", "console");
        Assert.Equal("", run.StandardError);
        Assert.Equal("1: area 12\n2: again\n", run.StandardOutput);
    }

    // A diagnostic names the file it is in.
    [Fact]
    public async Task CompileToolReportsAProjectsDiagnosticsInTheirFiles()
    {
        using var root = TestDirectories.Create("caldril-compile-ts-project");
        var std = Directory.CreateDirectory(Path.Combine(root.FullName, "std")).FullName;
        await Toolchain.CopyRuntimeLibraryAsync(std);
        await File.WriteAllTextAsync(Path.Combine(root.FullName, "App.rproj"), "module: App\nlanguage: typescript\nmain: app.ts\nfiles:\n  app.ts\n  lib.ts\n");
        await File.WriteAllTextAsync(Path.Combine(root.FullName, "app.ts"), "import { f } from \"./missing\";\nconsole.log(f());\n");
        await File.WriteAllTextAsync(Path.Combine(root.FullName, "lib.ts"), "export function f(): number { return 1; }\n");
        var output = new StringWriter(CultureInfo.InvariantCulture);
        var error = new StringWriter(CultureInfo.InvariantCulture);
        var exit = await new CompileToolApplication(output, error, root.FullName, std).RunAsync(["compile", "--level", "4", Path.Combine(root.FullName, "App.rproj")]);
        Assert.NotEqual(0, exit);
        Assert.Contains($"[{Path.Combine(root.FullName, "app.ts")}@18+11]: TS2307: Cannot find module './missing'", error.ToString(), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(root.FullName, "App.rmod")));
    }

    // The linked program runs the imported initializer before the entry.
    // spec: CMP-SOURCE-005(6)
    [Fact]
    public async Task CompileToolLinksTheTypeScriptLibrariesAProjectReferences()
    {
        using var root = TestDirectories.Create("caldril-compile-ts-library");
        var std = Directory.CreateDirectory(Path.Combine(root.FullName, "std")).FullName;
        await Toolchain.CopyRuntimeLibraryAsync(std);
        var units = Directory.CreateDirectory(Path.Combine(root.FullName, "units")).FullName;
        await File.WriteAllTextAsync(Path.Combine(units, "Units.rproj"), "module: Units\nlanguage: typescript\nfiles:\n  length.ts\n");
        await File.WriteAllTextAsync(Path.Combine(units, "length.ts"),
            "export let made = 0;\nexport function metres(n: number): string { made++; return n + \" m\"; }\nconsole.log(\"units\");\n");
        var app = Directory.CreateDirectory(Path.Combine(root.FullName, "app")).FullName;
        await File.WriteAllTextAsync(Path.Combine(app, "App.rproj"), "module: App\nlanguage: typescript\nmain: app.ts\nfiles:\n  app.ts\nreferences:\n  ../units/Units.rhil\n");
        await File.WriteAllTextAsync(Path.Combine(app, "app.ts"),
            "import { metres, made } from \"Units/length.ts\";\nconsole.log(metres(2) + \" \" + metres(3) + \" \" + made);\n");
        var error = new StringWriter(CultureInfo.InvariantCulture);
        foreach (var manifest in new[] { Path.Combine(units, "Units.rproj"), Path.Combine(app, "App.rproj") })
        {
            var exit = await new CompileToolApplication(new StringWriter(CultureInfo.InvariantCulture), error, root.FullName, std).RunAsync(["compile", "--level", "4", manifest]);
            Assert.True(exit == 0, error.ToString());
        }
        Assert.True(File.Exists(Path.Combine(units, "Units.rhil")));
        Assert.False(File.Exists(Path.Combine(units, "Units.rmod")));
        var run = await Toolchain.RunAsync(Toolchain.LocateRunTool(), Path.Combine(app, "App.rmod"), "--allow", "console");
        Assert.Equal("", run.StandardError);
        Assert.Equal("units\n2 m 3 m 2\n", run.StandardOutput);
    }

    // A manifest that references a module written in Caldril is refused.
    // spec: CMP-SOURCE-005(5)
    [Fact]
    public async Task CompileToolRefusesAModuleWrittenInRill()
    {
        using var root = TestDirectories.Create("caldril-compile-ts-caldril");
        var std = Directory.CreateDirectory(Path.Combine(root.FullName, "std")).FullName;
        await Toolchain.CopyRuntimeLibraryAsync(std);
        File.Copy(CaldrilPrograms.PathOf("Std"), Path.Combine(std, "Std.rmod"));
        var manifest = Path.Combine(root.FullName, "App.rproj");
        await File.WriteAllTextAsync(Path.Combine(root.FullName, "app.ts"), "import { Math as StdMath } from \"Std/Std\";\nconsole.log(StdMath.sqrt(9));\n");

        Assert.Contains("Missing HIL object", await RefusedAsync("references:\n  std/Std.rmod\n"), StringComparison.Ordinal);
        File.Copy(CaldrilPrograms.PathOf("Std"), Path.Combine(std, "Std.rhil"));
        Assert.Contains("Invalid HIL object", await RefusedAsync("references:\n  std/Std.rhil\n"), StringComparison.Ordinal);
        Assert.Contains("Cannot find module 'Std/Std'", await RefusedAsync(""), StringComparison.Ordinal);

        async Task<string> RefusedAsync(string references)
        {
            await File.WriteAllTextAsync(manifest, "module: App\nlanguage: typescript\nmain: app.ts\nfiles:\n  app.ts\n" + references);
            var error = new StringWriter(CultureInfo.InvariantCulture);
            var exit = await new CompileToolApplication(TextWriter.Null, error, root.FullName, std).RunAsync(["compile", "--level", "4", manifest]);
            Assert.NotEqual(0, exit);
            Assert.False(File.Exists(Path.Combine(root.FullName, "App.rmod")));
            return error.ToString();
        }
    }
}
