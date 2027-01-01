using System.Collections.Immutable;
using System.Globalization;
using Caldril.Backend.Links;
using Caldril.Hil;
using Caldril.Modules;
using Caldril.Tools.CompileTool;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Runtime;
using ObjectLibrary = Caldril.TypeScript.Frontend.TypeScriptLibrary;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class RuntimeLibraryProjectTests
{
    // spec: CMP-SOURCE-005(7). A runtime build ends at HIL. A new
    // compilation reconstructs its own graph from the published bytes.
    [Fact]
    public async Task TheRuntimeLibraryPublishesCheckedHelperBodies()
    {
        var library = await Toolchain.RuntimeLibraryAsync();
        Assert.Equal(RuntimeModule.Identity, library.Name);
        Assert.Equal(2, library.Level);
        Assert.Empty(library.Header.Runtime);
        Assert.Empty(library.Header.Dependencies);
        var runtime = HilLink.Create(ObjectLibrary.Read(library.Bytes), []).Runtime!;
        Assert.Equal(LibraryFiles.Order(StringComparer.Ordinal),
            runtime.Code.Modules.Select(module => Path.GetFileName(module.File)).Order(StringComparer.Ordinal));
        Assert.NotSame(runtime.Code, HilLink.Create(library, []).Runtime!.Code);
        foreach (var (member, file, name) in Exports)
        {
            var key = (RuntimeModule.Identity + "/" + file, name);
            Assert.True(runtime.Definitions.TryGetValue(key, out var body), member);
            var function = Assert.IsType<Operand.Code>(body).Function;
            Assert.Equal(key.Item1, function.File);
            Assert.NotEmpty(function.Body);
        }
        Assert.Contains(runtime.Project.Intrinsics.Values, row => row.Id == Caldril.Rmod.IntrinsicId.ProviderCreate);
    }

    [Fact]
    public async Task TheRuntimeLibraryBuildsToTheSameBytesEachTime()
    {
        var compilation = Toolchain.CompileProject(RuntimeProject());
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
        Assert.Null(compilation.Image);
        Assert.Equal((await Toolchain.RuntimeLibraryAsync()).Bytes.ToArray(), compilation.Library!.Bytes.ToArray());
    }

    // spec: CMP-HIL-022(4). Imitating the runtime project must not grant
    // privileged declarations to an application or a replacement library.
    [Fact]
    public async Task RuntimeIdentityRequiresTheCompleteUnmodifiedSourceSet()
    {
        var project = RuntimeProject();
        var source = project.Files[0];
        var runtime = await Toolchain.RuntimeLibraryAsync();
        TypeScriptProject[] invalid =
        [
            project with { Files = project.Files.RemoveAt(0) },
            project with { Files = project.Files.SetItem(0, source with { Text = source.Text + "\nexport const extra = true;" }) },
            project with { Files = project.Files.Add(source) },
            project with { RuntimeLibrary = runtime },
            project with { References = [runtime] },
            project with { MainFile = source.Path },
        ];
        foreach (var spoof in invalid)
        {
            var refused = Toolchain.CompileProject(spoof);
            Assert.False(refused.Succeeded);
            Assert.Null(refused.Library);
            Assert.Null(refused.Image);
            Assert.Contains(refused.Diagnostics.Items, d => d.Message.Contains("reserved", StringComparison.Ordinal));
        }
        var privateFunction = await Toolchain.CompileProjectAsync("providers.ts", ("providers.ts", """
            /** @intrinsic provider_create */
            declare function create<T>(data: string[], index: number): T;
            console.log(create<number>([], 0));
            """));
        Assert.False(privateFunction.Succeeded);
    }

    [Fact]
    public async Task RuntimeRejectsCorruptObjectsAndMismatchedPins()
    {
        var runtime = await Toolchain.RuntimeLibraryAsync();
        var bytes = runtime.Bytes.ToArray();
        bytes[bytes.Length / 2] ^= 1;
        Assert.Throws<InvalidDataException>(() => ObjectLibrary.Read(bytes));
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Units", [], ("round.ts",
            "export function cents(value: number) { return Math.round(value * 100); }"));
        Assert.Equal(runtime.Digest, library.Module.Header.Runtime);
        var graph = HilLink.Create(runtime, [library.Module]);
        var wrongPin = ObjectLibrary.Read(HilObject.Write(graph, library.Module.Level, new string('0', 64)));
        Assert.Throws<InvalidDataException>(() => HilLink.Create(runtime, [wrongPin]));
        Assert.Throws<InvalidDataException>(() => HilLink.Create(library.Module, []));
    }

    [Fact]
    public async Task TheRuntimeProjectUsesItsOwnErrorClassesAndUnwrapsItsOwnBox()
    {
        const string probe = """
            class ParseFailure extends SyntaxError {}
            class Token {}
            class OutOfReach extends RangeError {
                constructor() { super("far", { cause: 7 }); }
            }
            function raise(value: unknown): void { throw value; }
            export function checkErrors(): number {
                const syntax: Error = new ParseFailure("bad input");
                const token = new Token();
                let checks = 0;
                try { raise(syntax); }
                catch (e) {
                    if (e instanceof SyntaxError && e === syntax && e instanceof Error && e.name === "SyntaxError" && e.message === "bad input") checks++;
                }
                try { raise(token); }
                catch (e) { if (e === token && e instanceof Token) checks++; }
                try { raise(new OutOfReach()); }
                catch (e) {
                    if (e instanceof RangeError && !(e instanceof SyntaxError) && e.message === "far" && e.cause === 7 && "cause" in e) checks++;
                }
                return checks;
            }
            """;
        var client = await Toolchain.CompileAsync(probe + "\nconsole.log(checkErrors());");
        Assert.True(client.Succeeded, TypeScriptProjects.Describe(client));
        Assert.Empty(client.Image!.References);
        var run = await Toolchain.RunImageAsync(client.Image);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("3\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task ACallerCatchesBothTheRuntimeThrowAndTheIntermediateProjectsThrow()
    {
        var parser = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parser", [], ("parse.ts", """
            export class BadToken extends SyntaxError {}
            export function parse(count: number): string {
                if (count === 0) throw new BadToken("empty");
                return "x".repeat(count);
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [parser], [("app.ts", """
            import { BadToken, parse } from "Parser/parse.ts";
            for (const count of [-1, 0]) {
                try { parse(count); }
                catch (e) {
                    if (e instanceof RangeError) console.log(e instanceof Error, e.message);
                    if (e instanceof SyntaxError) console.log(e instanceof Error, e instanceof BadToken, e.message);
                }
            }
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true Invalid repeat count\ntrue true empty\n", run.StandardOutput);
    }

    [Fact]
    public async Task CheckedMembersUseRuntimeErrorsAndConversionHelpers()
    {
        var compilation = await Toolchain.CompileAsync("""
            function use(s: string, n: number): void {
                s.repeat(n); s.padStart(n); s.padEnd(n); s.replace(s, s); s.replaceAll(s, s);
                String.fromCodePoint(n);
                n.toFixed(n); n.toExponential(n); n.toPrecision(n); n.toString(n);
                parseInt(s, n);
            }
            use("ab", 2);
            """);
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
        var image = compilation.Image!;
        Assert.Empty(image.References);
        Assert.IsType<ErrorCodeEntry.Definition>(Assert.Single(image.ErrorCodes));
        var used = image.Functions.Select(f => f.Identity.Name).ToHashSet(StringComparer.Ordinal);
        Assert.Subset(used, new HashSet<string>(["toFixed", "toExponential", "toPrecision", "radixText", "parseInteger"]));
        var run = await Toolchain.RunImageAsync(image);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    // spec: CMP-SOURCE-005(7), RMOD-ORIGINS-001
    [Fact]
    public async Task AProgramLowersOnlyTheRuntimeDefinitionsItReaches()
    {
        var runtime = await Toolchain.RuntimeLibraryAsync();
        var uses = await Toolchain.CompileAsync("""
            console.log(Math.round(2.5) + " " + Math.max(1, 3, 2) + " " + Number.isSafeInteger(2 ** 53) + " " + isNaN(0 / 0));
            """);
        var none = await Toolchain.CompileAsync("""
            const whole = Math.floor(2.5) + Math.sqrt(16);
            """);

        Assert.True(uses.Succeeded, string.Join(Environment.NewLine, uses.Diagnostics.Items.Select(static d => d.Message)));
        Assert.True(none.Succeeded, string.Join(Environment.NewLine, none.Diagnostics.Items.Select(static d => d.Message)));
        Assert.Empty(uses.Image!.References);
        var origin = Assert.Single(uses.Image.Origins, o => o.Identity.Value == RuntimeModule.Identity);
        Assert.Equal(Convert.FromHexString(runtime.Digest), origin.Digest.ToArray());
        Assert.Contains("math.ts", origin.Files);
        Assert.DoesNotContain("number.ts", origin.Files);
        Assert.DoesNotContain("string.ts", origin.Files);
        Assert.DoesNotContain("regex.ts", origin.Files);
        Assert.DoesNotContain("providers.ts", origin.Files);
        Assert.Contains(uses.Image.Functions, f => f.Identity.Name == "round");
        Assert.DoesNotContain(uses.Image.Functions, f => f.Identity.Name == "hypot");
        Assert.Empty(none.Image!.References);
        Assert.DoesNotContain(none.Image.Origins, o => o.Identity.Value == RuntimeModule.Identity);
        var run = await Toolchain.RunImageAsync(uses.Image);
        Assert.Equal("", run.StandardError);
        Assert.Equal("3 3 false true\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task ClassTypesAndTheErrorCodeNameTheirRuntimeProvider()
    {
        var consumer = await Toolchain.CompileAsync("try { throw new Error(); } catch {}");
        Assert.True(consumer.Succeeded, TypeScriptProjects.Describe(consumer));
        var image = consumer.Image!;
        Assert.Empty(image.References);
        var definition = Assert.IsType<ErrorCodeEntry.Definition>(Assert.Single(image.ErrorCodes));
        var error = Assert.IsType<ModuleTypeIdentity.Nominal>(definition.PayloadType!.Value.Identity);
        Assert.Equal("Error", error.Name);
        Assert.Equal(image.Identity, error.Module);
        Assert.Equal([RuntimeModule.Identity + "/errors.ts"], error.Namespace.Segments);
    }

    [Fact]
    public async Task ALibraryAndItsProgramShareTheRuntimeLibrary()
    {
        var units = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Units", [], ("round.ts", """
            export function cents(value: number): number { return Math.round(value * 100); }
            """));
        Assert.Equal((await Toolchain.RuntimeLibraryAsync()).Digest, units.Module.Header.Runtime);

        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [units], [("app.ts", """
            import { cents } from "Units/round.ts";
            console.log(cents(1.005) + " " + Math.abs(-cents(0.125)));
            """)]);

        Assert.Equal("", run.StandardError);
        Assert.Equal("100 13\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // A specifier names only the runtime library's program files (SystemModuleTests): its other
    // exports are the compiler's to call.
    // spec: CMP-SOURCE-005(7)
    [Fact]
    public async Task NoSpecifierNamesTheRestOfTheRuntimeLibrary()
    {
        var compilation = await Toolchain.CompileProjectAsync("app.ts", ("app.ts", """
            import { round } from "Caldril.TypeScript.Runtime/math.ts";
            console.log(round(2.5));
            """));

        Assert.False(compilation.Succeeded);
        var error = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal("TS2307", error.ExternalCode);
        Assert.Equal("A program imports the built-in modules 'caldril:args', 'caldril:clock', 'caldril:console', 'caldril:fs', 'caldril:utf8'. The rest of the TypeScript runtime library is the compiler's.", Assert.Single(error.Notes).Message);
    }

    // spec: CMP-SOURCE-005(7)
    [Theory]
    [InlineData("caldril:math")]
    [InlineData("caldril:http")]
    [InlineData("caldril:fs.ts")]
    [InlineData("caldril:FS")]
    [InlineData("caldril:")]
    [InlineData("caldril:./fs")]
    public async Task AnUnknownBuiltInModuleIsRefusedListingThem(string specifier)
    {
        var compilation = await Toolchain.CompileProjectAsync("app.ts", ("app.ts", $"import * as M from \"{specifier}\";\nconsole.log(typeof M);\n"));

        Assert.False(compilation.Succeeded);
        var error = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal("TS2307", error.ExternalCode);
        Assert.Equal("The built-in modules are 'caldril:args', 'caldril:clock', 'caldril:console', 'caldril:fs', 'caldril:utf8'.", Assert.Single(error.Notes).Message);
    }

    // spec: CMP-SOURCE-005(7). The library's file name still names the same module.
    [Fact]
    public async Task ABuiltInModuleAndItsFileAreOneModule()
    {
        var compilation = await Toolchain.CompileProjectAsync("app.ts", ("app.ts", """
            import { nowMs } from "caldril:clock";
            import { nowMs as again } from "Caldril.TypeScript.Runtime/clock.ts";
            import type { File } from "caldril:fs";
            import type { File as Same } from "Caldril.TypeScript.Runtime/fs.ts";
            const file: File | null = null;
            const other: Same | null = file;
            console.log(nowMs() <= again(), other === null);
            """));

        Assert.True(compilation.Succeeded, string.Join("\n", compilation.Diagnostics.Items.Select(d => d.Message)));
    }

    // spec: CMP-SOURCE-005(7). Supply the implicit reference even to programs that emit no calls to it.
    [Fact]
    public async Task AProgramThatNeedsTheRuntimeLibraryIsRefusedWithoutIt()
    {
        var refused = Toolchain.Compile("program", "Math.round(2.5);\n", runtimeLibrary: null);
        Assert.False(refused.Succeeded);
        Assert.Equal("The HIL compiler needs std/Caldril.TypeScript.Runtime.rhil. Build the runtime library with this toolchain.",
            Assert.Single(refused.Diagnostics.Items).Message);

        var runtime = await Toolchain.RuntimeLibraryAsync();
        var plain = Toolchain.Compile("program", "Math.floor(2.5);\n", runtime);
        Assert.True(plain.Succeeded);
        Assert.DoesNotContain(plain.Image!.References, static reference => reference.Identity.Value == RuntimeModule.Identity);
        var cleanup = Toolchain.Compile("cleanup", "let n = 0; try { n = 1; } finally { n = 2; }", runtime);
        Assert.True(cleanup.Succeeded, TypeScriptProjects.Describe(cleanup));
        Assert.Empty(cleanup.Image!.References);
        Assert.DoesNotContain(cleanup.Image.Imports, import => import is ModuleImport.ErrorCode);
    }

    [Fact]
    public async Task CompileToolBuildsAndLinksTheRuntimeLibrary()
    {
        using var root = TestDirectories.Create("caldril-compile-ts-runtime");
        var std = Directory.CreateDirectory(Path.Combine(root.FullName, "std")).FullName;
        var project = Directory.CreateDirectory(Path.Combine(root.FullName, "app")).FullName;
        await File.WriteAllTextAsync(Path.Combine(project, "App.rproj"), "module: App\nlanguage: typescript\nmain: app.ts\nfiles:\n  app.ts\n");
        await File.WriteAllTextAsync(Path.Combine(project, "app.ts"), "console.log(Math.round(-2.5) + \" \" + 1 / Math.min(0, -0) + \" \" + Number.isInteger(5));\n");

        var refused = new StringWriter(CultureInfo.InvariantCulture);
        Assert.NotEqual(0, await new CompileToolApplication(new StringWriter(CultureInfo.InvariantCulture), refused, root.FullName, std)
            .RunAsync(["compile", "--level", "4", Path.Combine(project, "App.rproj")]));
        Assert.Contains("Missing TypeScript runtime library", refused.ToString(), StringComparison.Ordinal);

        var error = new StringWriter(CultureInfo.InvariantCulture);
        var library = Path.Combine(AppContext.BaseDirectory, "TestData", "runtime", "Caldril.TypeScript.Runtime.rproj");
        var exit = await new CompileToolApplication(new StringWriter(CultureInfo.InvariantCulture), error, root.FullName, std)
            .RunAsync(["compile", library, "--output", Path.Combine(std, RuntimeModule.FileName)]);
        Assert.True(exit == 0, error.ToString());
        Assert.Equal((await Toolchain.RuntimeLibraryAsync()).Bytes.ToArray(), await File.ReadAllBytesAsync(Path.Combine(std, RuntimeModule.FileName)));

        exit = await new CompileToolApplication(new StringWriter(CultureInfo.InvariantCulture), error, root.FullName, std)
            .RunAsync(["compile", "--level", "4", Path.Combine(project, "App.rproj")]);
        Assert.True(exit == 0, error.ToString());
        var module = Path.Combine(project, "App.rmod");
        Assert.Empty(LinkedModule.Load(module).Image.References);
        var run = await Toolchain.RunAsync(Toolchain.LocateRunTool(), module, "--allow", "console");
        Assert.Equal("", run.StandardError);
        Assert.Equal("-2 -Infinity true\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    private static TypeScriptProject RuntimeProject()
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "TestData", "runtime");
        return new(RuntimeModule.Identity,
            [.. LibraryFiles.Select(file => new TypeScriptSourceFile(file, File.ReadAllText(Path.Combine(directory, file))))],
            null, []);
    }

    private static readonly string[] LibraryFiles = ["collections.ts", "errors.ts", "generic-functions.ts", "keyed-members.ts", "key-order.ts", "function-adapters.ts", "object-types.ts", "generators.ts", "json.ts", "bigint.ts", "regex.ts", "regexp.ts", "date.ts", "byte-views.ts", "math.ts", "number.ts", "string.ts", "timers.ts", "isolates.ts", "authority.ts", "providers.ts", "service.ts", "args.ts", "clock.ts", "console.ts", "fs.ts", "utf8.ts"];

    // The helpers written in TypeScript that the compiler calls, by their export.
    private static readonly (string Member, string File, string Name)[] Exports =
    [
        ("Math.round", "math.ts", "round"),
        ("Math.sign", "math.ts", "sign"),
        ("Math.abs", "math.ts", "abs"),
        ("Math.min", "math.ts", "min"),
        ("Math.max", "math.ts", "max"),
        ("Math.min", "math.ts", "minOf"),
        ("Math.max", "math.ts", "maxOf"),
        ("Math.hypot", "math.ts", "hypot"),
        // Number's text and the numbers a text spells.
        ("Number.toString", "number.ts", "radixText"),
        ("Number.toFixed", "number.ts", "toFixed"),
        ("Number.toExponential", "number.ts", "toExponential"),
        ("Number.toPrecision", "number.ts", "toPrecision"),
        ("parseFloat", "number.ts", "parseFloat"),
        ("Number", "number.ts", "fromString"),
        ("parseInt", "number.ts", "parseInt"),
        ("Number.isInteger", "math.ts", "isInteger"),
        ("Number.isSafeInteger", "math.ts", "isSafeInteger"),
        ("Number.isFinite", "math.ts", "isFinite"),
        ("Number.isNaN", "math.ts", "isNaN"),
        ("Object.is", "math.ts", "sameNumber"),
        // The string slice.
        ("String.length", "string.ts", "length"),
        ("String.charAt", "string.ts", "charAt"),
        ("String.at", "string.ts", "atOrAbsent"),
        ("String.codePointAt", "string.ts", "codePointAt"),
        ("String.slice", "string.ts", "slice"),
        ("String.substring", "string.ts", "substring"),
        ("String.indexOf", "string.ts", "indexOf"),
        ("String.lastIndexOf", "string.ts", "lastIndexOf"),
        ("String.includes", "string.ts", "includes"),
        ("String.startsWith", "string.ts", "startsWith"),
        ("String.endsWith", "string.ts", "endsWith"),
        ("String.pad", "string.ts", "pad"),
        ("String.fromCodePoint", "string.ts", "checkedCodePoint"),
        ("RangeError", "errors.ts", "failRange"),
        ("TypeError", "errors.ts", "failType"),
        ("setTimeout", "timers.ts", "startTimer"),
        ("clearTimeout", "timers.ts", "clearTimer"),
        ("runIsolated", "isolates.ts", "manifest"),
        ("runIsolated", "isolates.ts", "connect"),
        ("runIsolated", "isolates.ts", "answer"),
        ("runIsolated", "isolates.ts", "failed"),
        ("request", "isolates.ts", "request"),
        ("describe", "object-types.ts", "describe"),
        ("ask", "object-types.ts", "ask"),
        ("JSON.parse", "json.ts", "parseJson"),
        ("JSON.stringify", "json.ts", "stringifyJson"),
        ("JSON.stringify", "json.ts", "stringifyUnknown"),
        ("JSON.stringify", "json.ts", "stringifyNamed"),
        ("JSON.stringify", "json.ts", "indentJson"),
        ("JSON.stringify", "json.ts", "indentJsonBy"),
        ("BigInt", "bigint.ts", "parse"),
        ("BigInt", "bigint.ts", "fromNumber"),
        ("bigint.toString", "bigint.ts", "format"),
        ("bigint unary operator", "bigint.ts", "unary"),
        ("bigint binary operator", "bigint.ts", "binary"),
        ("BigInt.asIntN and BigInt.asUintN", "bigint.ts", "narrow"),
        ("String.repeat", "string.ts", "repeat"),
        ("String.trim", "string.ts", "trimSides"),
        ("String.split", "string.ts", "split"),
        ("String.replace", "string.ts", "replace"),
        ("String.replaceAll", "string.ts", "replaceCallback"),
        ("String.index", "string.ts", "indexed"),
        ("String.codePointStringAt", "string.ts", "codePointStringAt"),
    ];
}
