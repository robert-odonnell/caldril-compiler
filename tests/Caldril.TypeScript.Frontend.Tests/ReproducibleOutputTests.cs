using System.Globalization;
using System.Security.Cryptography;
using Caldril.Modules;
using Caldril.Tools.CompileTool;
using ObjectLibrary = Caldril.TypeScript.Frontend.TypeScriptLibrary;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ReproducibleOutputTests
{
    // spec: CMP-EMIT-013(1), CMP-EMIT-013(2)
    [Fact]
    public async Task RelocatedToolchainsAndProjectsProduceIdenticalModules()
    {
        using var first = TestDirectories.Create("checkout-a");
        using var second = TestDirectories.Create("checkout-with-a-longer-name");
        await BuildAsync(first.FullName, CultureInfo.InvariantCulture);
        await BuildAsync(second.FullName, CultureInfo.GetCultureInfo("fa-IR"));

        foreach (var file in new[] { "std/Caldril.TypeScript.Runtime.rhil", "TS.rmod" })
        {
            var a = await File.ReadAllBytesAsync(Path.Combine(first.FullName, file));
            var b = await File.ReadAllBytesAsync(Path.Combine(second.FullName, file));
            Assert.Equal(Convert.ToHexString(SHA256.HashData(a)), Convert.ToHexString(SHA256.HashData(b)));
        }

        // The VM needs only the finished program.
        var run = await Toolchain.RunAsync(Toolchain.LocateRunTool(), Path.Combine(first.FullName, "TS.rmod"),
            "--allow", "console");
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("3\n", run.StandardOutput);
    }

    private static async Task BuildAsync(string root, CultureInfo culture)
    {
        CultureInfo.CurrentCulture = culture;
        var data = Path.Combine(AppContext.BaseDirectory, "TestData");
        Directory.CreateDirectory(Path.Combine(root, "std"));
        var runtime = Directory.CreateDirectory(Path.Combine(root, "runtime")).FullName;
        foreach (var path in Directory.GetFiles(Path.Combine(data, "runtime")))
            File.Copy(path, Path.Combine(runtime, Path.GetFileName(path)));

        var src = Directory.CreateDirectory(Path.Combine(root, "project", "src")).FullName;
        await File.WriteAllTextAsync(Path.Combine(src, "main.ts"), """
            interface Values { contents(): number[]; }
            class Three implements Values { contents(): number[] { return [Math.round(2.7)]; } }
            function first(v: Values): number {
                const value = v.contents().at(0);
                if (value === undefined) throw new Error("missing first value");
                return value;
            }
            console.log(first(new Three()));
            """);
        await File.WriteAllTextAsync(Path.Combine(root, "project", "TS.rproj"),
            "module: TS\nlanguage: typescript\nmain: src/main.ts\nfiles:\n  src/main.ts\n");

        async Task Compile(params string[] args)
        {
            using var errors = new StringWriter(CultureInfo.InvariantCulture);
            var exit = await new CompileToolApplication(TextWriter.Null, errors, root, Path.Combine(root, "std")).RunAsync(["compile", .. args]);
            Assert.True(exit == 0, errors.ToString());
        }

        await Compile("runtime/Caldril.TypeScript.Runtime.rproj", "-o", "std/Caldril.TypeScript.Runtime.rhil");
        await Compile("project/TS.rproj", "--level", "4", "-o", "TS.rmod");
    }

    // spec: CMP-EMIT-013(2)
    [Fact]
    public async Task StandaloneTypeScriptBytesAreIndependentOfCheckoutAndInvocationDirectory()
    {
        using var root = TestDirectories.Create("single-ts-repro");
        var std = Path.Combine(root.FullName, "std");
        await Toolchain.CopyRuntimeLibraryAsync(std);
        var first = Directory.CreateDirectory(Path.Combine(root.FullName, "checkout-a", "src")).FullName;
        var second = Directory.CreateDirectory(Path.Combine(root.FullName, "longer-checkout-b", "src")).FullName;
        const string source = "function value(): number { return 7; } value();";
        await File.WriteAllTextAsync(Path.Combine(first, "direct.ts"), source);
        await File.WriteAllTextAsync(Path.Combine(second, "direct.ts"), source);

        async Task<byte[]> Compile(string cwd, string input, string target)
        {
            using var errors = new StringWriter(CultureInfo.InvariantCulture);
            var output = Path.Combine(target, "Same.rmod");
            var exit = await new CompileToolApplication(TextWriter.Null, errors, cwd, std).RunAsync(
                ["compile", input, "--level", "4", "-o", output]);
            Assert.True(exit == 0, errors.ToString());
            return await File.ReadAllBytesAsync(output);
        }

        var left = await Compile(root.FullName, "checkout-a/src/direct.ts", first);
        var right = await Compile(second, "direct.ts", second);
        Assert.Equal(left, right);
        Assert.Contains("direct.ts", ModuleReader.Read(left).Strings.Values);
    }

    // spec: CMP-EMIT-013(2)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SingleTypeScriptTrapNamesTheInputEvenWithARenamedOutput(bool absolute)
    {
        using var root = TestDirectories.Create("single-ts");
        var std = Directory.CreateDirectory(Path.Combine(root.FullName, "std")).FullName;
        await Toolchain.CopyRuntimeLibraryAsync(std);

        var src = Directory.CreateDirectory(Path.Combine(root.FullName, "src")).FullName;
        var path = Path.Combine(src, "file.ts");
        await File.WriteAllTextAsync(path, "const f = (): number => x;\nconsole.log(f());\nlet x = 1;");
        var output = Path.Combine(root.FullName, "renamed.rmod");
        using var errors = new StringWriter(CultureInfo.InvariantCulture);
        var exit = await new CompileToolApplication(TextWriter.Null, errors, root.FullName, std).RunAsync(
            ["compile", absolute ? path : "src/file.ts", "--lang", "typescript", "-o", output]);
        Assert.True(exit == 0, errors.ToString());
        var run = await Toolchain.RunVmAsync(output,
            ["--allow", "console"], ProgramCorpusTests.InstructionBudget, expectedTrap: "NullDeref");
        Assert.StartsWith("trap NullDeref: file.ts:1:25: 'x' is read before its declaration has run", run.StandardError, StringComparison.Ordinal);
    }

    // spec: CMP-EMIT-013(1)
    [Fact]
    public async Task PublishedSpreadKeysExcludePrivateIdentifiers()
    {
        static async Task<byte[]> Compile()
        {
            var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "Items", null, [], [("items.ts", """
                export class Base { id = 1; }
                export class Item extends Base {
                    #source = 2;
                    private hidden = 3;
                    protected shared = 4;
                    extra = 5;
                    read(): number { return this.#source + this.hidden + this.shared; }
                }
                export function item(): Base { return new Item(); }
                """)]);
            Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
            return compilation.Library!.Bytes.ToArray();
        }

        var first = await Compile();
        Assert.Equal(first, await Compile());
        var client = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [ObjectLibrary.Read(first)],
            ("app.ts", "import {item} from 'Items/items'; console.log(Object.keys({...item()}).join());"));
        Assert.True(client.Succeeded, TypeScriptProjects.Describe(client));
        var run = await Toolchain.RunImageAsync(client.Image!);
        Assert.Equal("id,hidden,shared,extra\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // spec: CMP-EMIT-013(1), CMP-DRIVER-008(5)
    // One process compiles B, then A, then B again. B's unique symbol, its symbol-keyed
    // members, the executable generated from them and the
    // published declarations that name them must not depend on A.
    [Fact]
    public async Task SymbolKeyedModulesAreIndependentOfEarlierCompilations()
    {
        (string, string)[] b = [("keys.ts", """
            export const key: unique symbol = Symbol("key");
            export const read = Symbol("read");
            export interface Entry { [key]: number; value: number }
            export class Counter { [key] = 10; [read](): number { return this[key] + 1; } }
            export function entry(): Entry { return { [key]: 6, value: 2 }; }
            export function counter(): Counter { return new Counter(); }
            """)];
        async Task<byte[]> Compile(string name, params (string Path, string Text)[] files)
        {
            var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, name, null, [], files);
            Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
            return compilation.Library!.Bytes.ToArray();
        }

        static async Task<ModuleImage> Link(byte[] library)
        {
            var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [ObjectLibrary.Read(library)],
                ("app.ts", "import {key, read, entry, counter} from 'Keys/keys'; console.log(entry()[key], counter()[read]());"));
            Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
            return compilation.Image!;
        }

        var first = await Compile("Keys", b);
        var before = await Link(first);
        await Compile("Other", ("other.ts", """
            export const tag: unique symbol = Symbol("tag");
            const local = Symbol("local");
            export interface Tagged { [tag]: string }
            export class Box { [local] = 1; [tag] = "box"; }
            export function tagged(): Tagged { return { [tag]: "t" }; }
            """));
        var second = await Compile("Keys", b);
        Assert.Equal(first, second);
        Assert.Contains(ObjectLibrary.Read(second).Declarations, scope => scope.Text.Contains("[key]", StringComparison.Ordinal));
        var after = await Link(second);
        Assert.Equal(ModuleContentDigest.Serialize(before), ModuleContentDigest.Serialize(after));
        var run = await Toolchain.RunImageAsync(after);
        Assert.Equal("6 11\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }
}
