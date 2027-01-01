using System.Globalization;
using Caldril.Backend.Links;
using Caldril.Tools.CompileTool;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class CompileToolLibraryTests
{
    private const string Library = "module: Lib\nfiles:\n  lib.ts\n";
    private const string Client = "module: App\nmain: app.ts\nfiles:\n  app.ts\nreferences:\n  Lib.rhil\n";

    private static async Task<CompileToolApplication> SetupAsync(string directory, TextWriter error)
    {
        var std = Directory.CreateDirectory(Path.Combine(directory, "std")).FullName;
        await Toolchain.CopyRuntimeLibraryAsync(std);
        await File.WriteAllTextAsync(Path.Combine(directory, "Lib.rproj"), Library);
        await File.WriteAllTextAsync(Path.Combine(directory, "lib.ts"), "export function value(): number { return 7; }");
        await File.WriteAllTextAsync(Path.Combine(directory, "App.rproj"), Client);
        await File.WriteAllTextAsync(Path.Combine(directory, "app.ts"), "import {value} from 'Lib/lib'; console.log(value());");
        return new(TextWriter.Null, error, directory, std);
    }

    // spec: CMP-SOURCE-005(6). Legacy paths are resolved to their object
    // even if a stale image with the same basename is still present.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AClientNeedsOnlyTheLibraryObject(bool legacy)
    {
        using var root = TestDirectories.Create("caldril-compile-objects");
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var driver = await SetupAsync(root.FullName, error);
        string FileOf(string name) => Path.Combine(root.FullName, name);
        Assert.True(await driver.RunAsync(["compile", "Lib.rproj"]) == 0, error.ToString());
        var library = global::Caldril.TypeScript.Frontend.TypeScriptLibrary.Load(FileOf("Lib.rhil"));
        Assert.False(File.Exists(FileOf("Lib.rmod")));
        File.Delete(FileOf("Lib.rproj"));
        File.Delete(FileOf("lib.ts"));
        if (legacy)
        {
            await File.WriteAllTextAsync(FileOf("App.rproj"), Client.Replace("Lib.rhil", "Lib.rmod", StringComparison.Ordinal));
            await File.WriteAllTextAsync(FileOf("Lib.rmod"), "obsolete module");
        }
        Assert.True(await driver.RunAsync(["compile", "App.rproj"]) == 0, error.ToString());
        var image = LinkedModule.Load(FileOf("App.rmod")).Image;
        Assert.Empty(image.References);
        var origin = Assert.Single(image.Origins, item => item.Identity.Value == "Lib");
        Assert.Equal(library.Digest, Convert.ToHexString(origin.Digest.ToArray()));
        File.Delete(FileOf("Lib.rhil"));
        Assert.Equal("7\n", (await Toolchain.RunImageAsync(image)).StandardOutput.ReplaceLineEndings("\n"));
        if (legacy)
        {
            Assert.NotEqual(0, await driver.RunAsync(["compile", "App.rproj"]));
            Assert.Contains("Lib.rhil", error.ToString(), StringComparison.Ordinal);
        }
    }

    // spec: CMP-SOURCE-005(5). A direct reference must agree with the
    // exact library against which an intermediate object was compiled.
    [Fact]
    public async Task AStaleDependencyFailsBeforeLinking()
    {
        using var root = TestDirectories.Create("caldril-compile-stale");
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var driver = await SetupAsync(root.FullName, error);
        string FileOf(string name) => Path.Combine(root.FullName, name);
        Assert.True(await driver.RunAsync(["compile", "Lib.rproj"]) == 0, error.ToString());
        await File.WriteAllTextAsync(FileOf("Middle.rproj"), "module: Middle\nfiles:\n  mid.ts\nreferences:\n  Lib.rhil\n");
        await File.WriteAllTextAsync(FileOf("mid.ts"), "import {value} from 'Lib/lib'; export function read() { return value(); }");
        Assert.True(await driver.RunAsync(["compile", "Middle.rproj"]) == 0, error.ToString());
        await File.WriteAllTextAsync(FileOf("lib.ts"), "export function value(): number { return 9; }");
        Assert.True(await driver.RunAsync(["compile", "Lib.rproj"]) == 0, error.ToString());
        await File.WriteAllTextAsync(FileOf("app.ts"), "import {read} from 'Middle/mid'; console.log(read());");
        await File.AppendAllTextAsync(FileOf("App.rproj"), "  Middle.rhil\n");
        Assert.NotEqual(0, await driver.RunAsync(["compile", "App.rproj"]));
        Assert.Contains("Lib", error.ToString(), StringComparison.Ordinal);
        Assert.Contains("rebuild", error.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(FileOf("App.rmod")));
    }

    [Theory]
    [InlineData("separate")]
    [InlineData("sometimes")]
    public async Task AManifestCannotSelectAnotherCompilationRoute(string choice)
    {
        using var root = TestDirectories.Create("caldril-compile-modules");
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var driver = await SetupAsync(root.FullName, error);
        await File.AppendAllTextAsync(Path.Combine(root.FullName, "Lib.rproj"), $"modules: {choice}\n");
        Assert.NotEqual(0, await driver.RunAsync(["compile", "Lib.rproj"]));
        Assert.Contains("Unknown project key", error.ToString(), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(root.FullName, "Lib.rhil")));
    }

    // spec: TS-FUNCTION-006(14). The implementation and both
    // promises have identical string storage.
    [Theory]
    [InlineData("pick")]
    [InlineData("alias")]
    public async Task ChecksFulfilmentOfAnImportedOverload(string call)
    {
        using var root = TestDirectories.Create("caldril-compile-promises");
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var driver = await SetupAsync(root.FullName, error);
        await File.WriteAllTextAsync(Path.Combine(root.FullName, "lib.ts"), """
            export function pick(a: string): Promise<"x">;
            export function pick(a: number): Promise<"y">;
            export async function pick(a: string | number): Promise<string> {
                await Promise.resolve(1);
                return "z";
            }
            """);
        await File.WriteAllTextAsync(Path.Combine(root.FullName, "app.ts"), $$"""
            import {pick} from "Lib/lib";
            const alias: (n: number) => Promise<"y"> = pick;
            const pending = {{call}}(1);
            console.log(await pending);
            """);
        foreach (var name in new[] { "Lib.rproj", "App.rproj" })
            Assert.True(await driver.RunAsync(["compile", name, "--level", "3"]) == 0, error.ToString());
        var run = await Toolchain.RunImageAsync(LinkedModule.Load(Path.Combine(root.FullName, "App.rmod")).Image,
            expectedTrap: "TypeMismatch");
        Assert.Contains("not of type '\"y\"'", run.StandardError, StringComparison.Ordinal);
    }

    // spec: CMP-DRIVER-008, CMP-SOURCE-005. A failed rebuild must
    // preserve the last successful object.
    [Fact]
    public async Task PublicationRetiresOldImagesAndProtectsTheLastSuccessfulObject()
    {
        using var root = TestDirectories.Create("caldril-compile-hil-only");
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var driver = await SetupAsync(root.FullName, error);
        string FileOf(string name) => Path.Combine(root.FullName, name);
        Assert.True(await driver.RunAsync(["compile", "Lib.rproj", "--debug"]) == 0, error.ToString());
        Assert.True(File.Exists(FileOf("Lib.rhil")));
        Assert.False(File.Exists(FileOf("Lib.rdbg")));
        await File.WriteAllTextAsync(FileOf("Lib.rmod"), "old executable");
        await File.WriteAllTextAsync(FileOf("Lib.rdbg"), "old names");
        const string source = """
            export class Seq<T> implements Iterable<T> {
                constructor(private readonly src: Iterable<T>) {}
                *[Symbol.iterator](): Iterator<T> { yield* this.src; }
                map<U>(f: (x: T) => U): Seq<U> { return new Seq([...this.src].map(f)); }
            }
            """;
        await File.WriteAllTextAsync(FileOf("lib.ts"), source);
        Assert.True(await driver.RunAsync(["compile", "Lib.rproj"]) == 0, error.ToString());
        Assert.False(File.Exists(FileOf("Lib.rmod")));
        Assert.False(File.Exists(FileOf("Lib.rdbg")));
        var published = await File.ReadAllBytesAsync(FileOf("Lib.rhil"));
        await File.WriteAllTextAsync(FileOf("app.ts"),
            """import {Seq} from "Lib/lib"; console.log([...new Seq([1]).map(x => x + 1)].join());""");
        Assert.True(await driver.RunAsync(["compile", "App.rproj"]) == 0, error.ToString());
        var run = await Toolchain.RunImageAsync(LinkedModule.Load(FileOf("App.rmod")).Image);
        Assert.Equal("2\n", run.StandardOutput);
        foreach (var bad in new[] { "export const n: number = 'x';", "export function read(x: number | undefined): number {return x!;}", "export function broken(" })
        {
            await File.WriteAllTextAsync(FileOf("lib.ts"), source + "\n" + bad);
            Assert.NotEqual(0, await driver.RunAsync(["compile", "Lib.rproj"]));
            Assert.Equal(published, await File.ReadAllBytesAsync(FileOf("Lib.rhil")));
            Assert.False(File.Exists(FileOf("Lib.rmod")));
        }
    }
}
