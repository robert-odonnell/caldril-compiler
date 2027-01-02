using Caldril.Backend.Links;
using Caldril.Modules;
using Caldril.TypeScript.Frontend;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    private static TypeScriptLibrary Runtime => TypeScriptLibrary.Load(Path.Combine(Root, "bin", "std", RuntimeName));

    private static TypeScriptLibrary LibraryOf(TypeScriptCompilation result)
    {
        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics.Items.Select(error => error.Message)));
        Assert.Null(result.Image);
        Assert.NotNull(result.Library);
        return TypeScriptLibrary.Read(result.Library.Bytes);
    }

    private static LinkedModule ImageOf(TypeScriptCompilation result)
    {
        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics.Items.Select(error => error.Message)));
        Assert.NotNull(result.Image);
        Assert.Empty(result.Image.References);
        return LinkedModule.Read(ModuleContentDigest.Serialize(result.Image));
    }

    private static TypeScriptCompilation Project(TypeScriptProject project) =>
        TypeScriptCompiler.CompileHil(project with { RuntimeLibrary = project.RuntimeLibrary ?? Runtime }, 4, HilTests.Library.Value, TestContext.Current.CancellationToken);

    // spec: CMP-HIL-007(2), TS-INIT-006(4), CMP-SOURCE-005(7)
    [Theory]
    [InlineData("import { nowMs } from 'caldril:clock'; console.log(nowMs());")]
    [InlineData("import { writeAllText } from 'caldril:fs'; writeAllText('output.txt', 'hello');")]
    public void ImplicitRuntimeImportProducesAStandaloneImage(string source)
    {
        var app = Project(new("App", [new("app.ts", source)], "app.ts", []));
        _ = ImageOf(app);
    }

    // spec: TS-LINK-001(5), TS-FUNCTION-009(13)
    [Fact]
    public async Task ImportedConversionsKeepTheEmptyCall()
    {
        var parts = LibraryOf(Project(new("Parts", [
            new("number.ts", """
                export function choose(b: boolean): () => number { return b ? Number : () => 4; }
                """)], null, [])));
        var app = ImageOf(Project(new("App", [
            new("app.ts", """
                import { choose } from "Parts/number";
                const first = choose(true);
                const second = choose(false);
                console.log(first(), second(), first === choose(true));
                """)], "app.ts", [parts])));
        await CheckLinkedOutput(app, "0 4 true\n");
    }

    // spec: VM-LOAD-012(1)
    [Fact]
    public async Task UsesTheLibraryDeclarationAndPinsItsBytes()
    {
        var parts = LibraryOf(TypeScriptCompiler.CompileProject(new TypeScriptProject("Parts",
            [new("math.ts", "export const base: number = 2; export function twice(n: number): number { return n * base; }")], null, [])
            { RuntimeLibrary = Runtime }));
        var app = ImageOf(Project(new("App", [
            new("part.ts", "import { twice as f, base } from 'Parts/math'; export function run() { return f(base); }"),
            new("main.ts", "import { run } from './part.js'; console.log(run());")], "main.ts", [parts]) { RuntimeLibrary = Runtime }));
        await CheckLinkedOutput(app, "4\n");
        Assert.Empty(app.Image.References);
        Assert.Equal(Runtime.Digest, parts.Header.Runtime);
        var bad = Project(new("App", [new("app.ts", "import { twice } from 'Parts/math'; twice('bad');")], "app.ts", [parts]) { RuntimeLibrary = Runtime });
        Assert.Null(bad.Image);
        Assert.Contains(bad.Diagnostics.Items, error => error.ExternalCode == "TS2345");
    }

    // spec: VM-LOAD-012(1), TS-MODULE-014(10)
    [Fact]
    public async Task PublishedBindingsStayLiveBetweenCalls()
    {
        var parts = LibraryOf(Project(new("Parts", [
            new("count.ts", "export let value: number = 2; export function advance(by: number): void { value += by; }"),
            new("index.ts", "export { value, advance } from './count';")], null, [])));
        TypeScriptProject app = new("App", [
            new("app.ts", "import { value, advance } from 'Parts/index'; console.log(value); advance(3); console.log(value);")],
            "app.ts", [parts]) { RuntimeLibrary = Runtime };
        var client = app with { References = [parts], RuntimeLibrary = Runtime };
        await CheckLinkedOutput(ImageOf(TypeScriptCompiler.CompileProject(client)), "2\n5\n");
        await CheckLinkedOutput(ImageOf(Project(client)), "2\n5\n");
    }

    // spec: INTRINSIC-STRING-021, INTRINSIC-STRING-022
    [Fact]
    public async Task LinkedLibraryAndClientCountUnits()
    {
        var parts = LibraryOf(Project(new("Parts", [
            new("text.ts", """
                export const size: number = "😀".length;
                export function count(s: string): number { return s.length; }
                export function position(s: string): number { return s.indexOf("a"); }
                """)], null, [])));
        var app = ImageOf(Project(new("App", [new("app.ts", """
            import { size, count, position } from "Parts/text";
            console.log(size, count("😀"), "😀".length, position("😀a"));
            """)], "app.ts", [parts])));
        await CheckLinkedOutput(app, "2 2 2 2\n");
    }

    // spec: TS-LINK-007(3)
    [Fact]
    public async Task PrimitiveExportLeavesTheClientFreeToUseByteViews()
    {
        var parts = LibraryOf(Project(new("Parts", [
            new("size.ts", "export const length: number = 2;")], null, [])));
        var app = ImageOf(Project(new("App", [new("app.ts", """
            import { length } from "Parts/size";
            const bytes = new Uint8Array([7, 8, 9]);
            const view = new Uint8Array(bytes.buffer, 1, length);
            console.log(JSON.stringify(view));
            """)], "app.ts", [parts])));
        await CheckLinkedOutput(app, "{\"0\":8,\"1\":9}\n");
    }

    private static async Task CheckLinkedOutput(LinkedModule compiled, string? expected,
        string? expectedTrap = null, bool spawn = false, bool clock = false)
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            Assert.Empty(compiled.Image.References);
            var file = Path.Combine(dir.FullName, "App.rmod");
            File.WriteAllBytes(file, ModuleContentDigest.Serialize(compiled.Image));
            var runTool = Caldril.Tests.VmTools.Find(Root, Caldril.Tests.VmTools.Names[0]);
            Assert.NotNull(runTool);
            using var run = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(runTool,
                [file, "--allow", "console", .. spawn ? (string[])["--allow", "spawn"] : [],
                    .. clock ? (string[])["--allow", "clock:invoke"] : []])
                { RedirectStandardOutput = true, RedirectStandardError = true })!;
            var errors = run.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            var output = await run.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            await run.WaitForExitAsync(TestContext.Current.CancellationToken);
            if (expectedTrap != null)
            {
                Assert.NotEqual(0, run.ExitCode);
                Assert.Contains(expectedTrap, await errors, StringComparison.Ordinal);
                Assert.Equal(expected, output.ReplaceLineEndings("\n"));
                return;
            }
            if (expected == null)
            {
                // Both writers must request the actual native symbols.
                // The stock host has no registration for the sample library.
                var refusal = await errors;
                Assert.NotEqual(0, run.ExitCode);
                Assert.Contains("sample View.title", refusal, StringComparison.Ordinal);
                Assert.Contains("sample Reader.read", refusal, StringComparison.Ordinal);
                foreach (var name in new[] { "size", "keys", "has", "get" })
                    Assert.Contains("sample Counts." + name, refusal, StringComparison.Ordinal);
                Assert.Equal("", output);
                return;
            }
            Assert.Equal("", await errors);
            Assert.Equal(0, run.ExitCode);
            Assert.Equal(expected, output.ReplaceLineEndings("\n"));
        }
        finally { dir.Delete(recursive: true); }
    }

    // spec: VM-LOAD-012(1)
    [Fact]
    public void RejectsAStaleTransitiveReference()
    {
        static TypeScriptLibrary Part(int value) => LibraryOf(Project(new("Parts", [
            new("count.ts", $"export const value: number = {value};")], null, [])));
        var counter = LibraryOf(Project(new("Counter", [
            new("read.ts", "import { value } from 'Parts/count'; export function read(): number { return value; }")],
            null, [Part(1)])));
        var result = Project(new("App", [
            new("app.ts", "import { read } from 'Counter/read'; console.log(read());")], "app.ts", [counter, Part(2)]));
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, error => error.Message.Contains("HIL dependency 'Parts'", StringComparison.Ordinal));
    }

    // spec: VM-NATIVE-001(1)
    [Fact]
    public void AReferencedHostMethodKeepsItsLibraryVersionAndGrants()
    {
        var library = LibraryOf(TypeScriptCompiler.CompileProject(new TypeScriptProject("Host", [
            new("log.ts", """
                /** @library example.log
                 * @version 3
                 * @grants print
                 * @namespace Test */
                export declare const Log: { line(message: string): void; };
                """)], null, []) { RuntimeLibrary = Runtime }));
        var app = ImageOf(Project(new("App", [
            new("main.ts", "import { Log as output } from 'Host/log'; output.line('ok');")], "main.ts", [library]) { RuntimeLibrary = Runtime }));
        var call = Assert.Single(app.Image.Imports.OfType<ModuleImport.Native>());
        Assert.Equal("example.log", call.Library);
        Assert.Equal(3u, call.Version);
        Assert.Equal("print", Assert.Single(call.Rights));
        Assert.Equal("Log.line", call.Symbol);
        Assert.True(call.IsStatic);
        Assert.Equal(1, call.Arity);
    }

    // spec: INTRINSIC-004(3)
    [Fact]
    public void RejectsWrongServiceSignature()
    {
        var bad = Project(new("App", [new("main.ts", """
            /** @intrinsic service_request */
            declare function send(value: number): number;
            send(1);
            """)], "main.ts", []));
        Assert.Null(bad.Image);
        Assert.Contains(bad.Diagnostics.Items, error => error.Message.Contains("signature", StringComparison.Ordinal));
    }

    // spec: CMP-HIL-026(1), CMP-HIL-026(2), RMOD-SECTIONS-012(2)
    [Theory]
    [InlineData("", "")]
    [InlineData("\uFEFF", "/* café 🌍 */ ")]
    public void OrdinaryHilLocatesTheReadWithoutPublishingVariables(string bom, string trivia)
    {
        var source = $$"""
            // read before initialization
            function read(): number { return {{trivia}}saved; }
            const before = read();
            const saved = 42;
            export {};
            """;
        var bytes = System.Text.Encoding.UTF8.GetBytes(bom + source);
        var file = TypeScriptSourceFile.FromBytes("main.ts", bytes);
        var built = Project(new("App", [file], "main.ts", []));
        var image = ImageOf(built).Image;
        Assert.Null(built.DebugNames);
        var read = Assert.Single(image.Functions, fn => fn.Identity.Name == "read");
        var start = bytes.AsSpan().IndexOf("saved"u8);
        Assert.Contains(read.Body.DebugSpans, span => span.Source.Start == start && span.Source.Length == 5 &&
            image.Strings[span.Source.Document] == "main.ts");
        var site = Assert.Single(image.Sites);
        Assert.False(site.Unpositioned);
        Assert.Equal("main.ts", image.Strings.Values[(int)site.File]);
        Assert.Equal((2u, 34u + (uint)trivia.Length), (site.Line, site.Column));
        Assert.Empty(Assert.Single(image.Functions, fn => fn.Identity.Name == "main").Body.DebugSpans);
    }

    // spec: CMP-HIL-026(2), CMP-HIL-018(4)
    [Fact]
    public void OrdinaryHilRetainsGeneratorReturnsAcrossFinally()
    {
        const string source = """
            function* series() {
                try { yield 1; return 2; }
                finally { console.log("closed"); }
            }
            for (const n of series()) console.log(n);
            export {};
            """;
        var image = ImageOf(Project(new("App", [new("main.ts", source)], "main.ts", []))).Image;
        var resume = Assert.Single(image.Functions, fn => fn.Identity.Name.StartsWith("series/next", StringComparison.Ordinal));
        foreach (var text in new[] { "yield 1", "return 2", "console.log" })
            Assert.Contains(resume.Body.DebugSpans, span => span.Source.Start == source.IndexOf(text, StringComparison.Ordinal));
    }

    // spec: CMP-HIL-026(2), CMP-HIL-024(2)
    [Fact]
    public void OrdinaryHilLocatesTheImportThatRunsALibraryInitializer()
    {
        const string library = """
            export function read(): number { return saved; }
            const before = read();
            const saved = 42;
            """;
        const string client = "import { read } from 'Lib/lib.ts'; read();";
        var lib = LibraryOf(Project(new("Lib", [new("lib.ts", library)], null, [])));
        var app = ImageOf(Project(new("App", [new("main.ts", client)], "main.ts", [lib])));
        var read = Assert.Single(app.Image.Functions, fn => fn.Identity.Name == "read");
        Assert.Contains(read.Body.DebugSpans, span => span.Source.Start == library.IndexOf("saved", StringComparison.Ordinal));
        var driver = Assert.Single(app.Image.Functions, fn => fn.Identity.Name == "main");
        Assert.Contains(driver.Body.DebugSpans, span => span.Source.Start == client.IndexOf("'Lib", StringComparison.Ordinal) &&
            app.Image.Strings[span.Source.Document] == "main.ts");
    }

    // spec: CMP-HIL-026(2), CMP-IR-014(2)
    [Fact]
    public void OrdinaryHilLocatesAThrowInAResumedAsyncMethod()
    {
        const string source = """
            class Job {
                async run(): Promise<void> {
                    await Promise.resolve(1);
                    throw new Error("after");
                }
            }
            await new Job().run();
            export {};
            """;
        var image = ImageOf(Project(new("App", [new("main.ts", source)], "main.ts", []))).Image;
        var method = Assert.Single(image.Functions, fn => fn.Identity.Name.StartsWith("Job.run<>body", StringComparison.Ordinal));
        foreach (var text in new[] { "await", "throw" })
            Assert.Contains(method.Body.DebugSpans, span => span.Source.Start == source.IndexOf(text, StringComparison.Ordinal));
    }

    // spec: CMP-HIL-026(2), CMP-IR-014(1)
    [Fact]
    public void OrdinaryHilLocatesLibraryBodiesAndTheirCallersAtEveryLevel()
    {
        const string library = "export function fail(): void { throw new Error('bad'); }";
        const string client = "import { fail } from 'Lib/lib.ts'; fail();";
        foreach (var level in new[] { 2, 3, 4 })
        {
            TypeScriptCompilation Build(TypeScriptProject project) => TypeScriptCompiler.CompileHil(
                project with { RuntimeLibrary = Runtime }, level, HilTests.Library.Value, TestContext.Current.CancellationToken);
            var lib = LibraryOf(Build(new("Lib", [new("lib.ts", library)], null, [])));
            var app = ImageOf(Build(new("App", [new("app.ts", client)], "app.ts", [lib])));
            var fail = Assert.Single(app.Image.Functions, fn => fn.Identity.Name == "fail");
            Assert.Contains(fail.Body.DebugSpans, span => span.Source.Start == library.IndexOf("throw", StringComparison.Ordinal) &&
                app.Image.Strings[span.Source.Document] == "Lib/lib.ts");
            Assert.Contains(app.Image.Functions.SelectMany(fn => fn.Body.DebugSpans),
                span => span.Source.Start == client.IndexOf("fail()", StringComparison.Ordinal) &&
                    app.Image.Strings[span.Source.Document] == "app.ts");
            Assert.Empty(app.Image.References);
        }
    }

    // spec: CMP-DRIVER-005(6), CMP-DRIVER-005(11), CMP-IR-014(1)
    [Fact]
    // spec: CMP-HIL-001(7)
    public void DebugNamesAndUtf8PlacesComeFromSource()
    {
        const string source = """
            // café
            let count = 7;
            function show(by: number) {
                const total = count + by;
                console.log(total);
            }
            show(2);
            """;
        var built = Project(new TypeScriptProject("App", [new("main.ts", source)], "main.ts", []) { Debug = true });
        var image = ImageOf(built).Image;
        var debug = built.DebugNames!;
        var show = Assert.Single(debug.Functions, fn => fn.Name == "main.ts.show");
        Assert.Equal("show", show.Source.Name);
        Assert.Contains(show.Locals, local => local.Name == "by");
        Assert.Contains(show.Locals, local => local.Name == "total");
        Assert.Contains(debug.Files, file => file.Variables.Variables.Any(variable => variable.Name == "count"));
        var start = System.Text.Encoding.UTF8.GetByteCount(source.AsSpan(0, source.IndexOf("console.log", StringComparison.Ordinal)));
        Assert.Contains(image.Functions[(int)show.FunctionIndex].Body.DebugSpans, span =>
            span.Source.Start == start && image.Strings[span.Source.Document] == "main.ts");
    }

    // spec: CMP-DRIVER-005(12)
    [Fact]
    public void GeneratorCarriesItsLocalsAcrossYield()
    {
        const string source = """
            function* series(start: number) {
                let n = start + 1;
                yield n;
                n += 4;
                yield n;
            }
            for (const x of series(2)) console.log(x);
            """;
        var built = Project(new TypeScriptProject("App", [new("main.ts", source)], "main.ts", []) { Debug = true });
        var image = ImageOf(built).Image;
        var resume = Assert.Single(built.DebugNames!.Functions,
            fn => fn.Source.Name == "series" && fn.Locals.Any(local => local.Name == "n"));
        Assert.Contains(resume.Locals, local => local.Name == "start");
        var spans = image.Functions[(int)resume.FunctionIndex].Body.DebugSpans;
        Assert.Contains(spans, s => s.Source.Start == source.IndexOf("yield", StringComparison.Ordinal));
        Assert.Contains(spans, s => s.Source.Start == source.LastIndexOf("yield", StringComparison.Ordinal));
        var local = Assert.Single(resume.Locals, item => item.Name == "n");
        var declaration = spans.First(s => s.Source.Start == source.IndexOf("n =", StringComparison.Ordinal)).Start.Value;
        var next = spans.First(s => s.Source.Start == source.LastIndexOf("yield", StringComparison.Ordinal)).Start.Value;
        Assert.DoesNotContain(local.Ranges, r => r.Start <= declaration && declaration < r.End);
        Assert.Contains(local.Ranges, r => r.Start <= next && next < r.End);
    }

    // spec: CMP-DRIVER-005(12)
    [Fact]
    public void MethodDebugNamesIncludeTheReceiver()
    {
        const string source = """
            class Count {
                constructor(public count: number) {}
                inc(step: number) { this.count += step; }
            }
            new Count(2).inc(3);
            """;
        var built = Project(new TypeScriptProject("App", [new("main.ts", source)], "main.ts", []) { Debug = true });
        var method = Assert.Single(built.DebugNames!.Functions, fn => fn.Source.Name == "inc");
        Assert.Single(method.Locals, local => local.Name == "this");
        Assert.Single(method.Locals, local => local.Name == "step");
    }

    // spec: VM-NATIVE-001(1), VM-LOAD-012(1)
    [Fact]
    public void NativeResultIsATypeOfTheLinkedModule()
    {
        var api = LibraryOf(Project(new("Api", [new("api.ts", """
            /** @library sample.host */
            export interface Result { readonly text: string; }
            /** @library sample.host */
            export declare const Host: { open(): Result; };
            """)], null, [])));
        var rule = LibraryOf(Project(new("Rule", [new("rule.ts", """
            import { Host, Result } from "Api/api";
            export function run(): Result { return Host.open(); }
            """)], null, [api])));
        var app = ImageOf(Project(new("App", [new("main.ts", "import { run } from 'Rule/rule'; run();")], "main.ts", [api, rule])));
        var open = Assert.Single(app.Image.Imports.OfType<ModuleImport.Native>());
        Assert.Equal("Host.open", open.Symbol);
        var declared = Assert.IsType<ModuleTypeReference.Closed>(open.ExpectedSignature.ReturnType);
        var handle = Assert.IsType<ModuleTypeIdentity.Nominal>(declared.Type.Identity);
        Assert.Equal("App", handle.Module.Value);
        Assert.Equal("Result", handle.Name);
    }

    // spec: CMP-SOURCE-005(7)
    [Fact]
    public void RuntimeBuildCannotLinkItself()
    {
        var project = new TypeScriptProject("Caldril.TypeScript.Runtime", [new("console.ts", "export const value = 1;")], null, []);
        foreach (var result in new[] { TypeScriptCompiler.CompileProject(project), Project(project) })
        {
            Assert.Null(result.Library);
            Assert.Null(result.Image);
            Assert.Contains(result.Diagnostics.Items, error => error.Message.Contains("reserved", StringComparison.Ordinal));
        }
    }

    // spec: VM-NATIVE-001(1), CMP-NATIVE-003(1)
    [Fact]
    public void NativeMembersKeepTheirReceiverAndCrossingTypes()
    {
        var lib = LibraryOf(Project(new("Tools", [new("lib.ts", """
            /** @library store */
            export interface Item { title: string; read(by: number): number; }
            /** @library store */
            export declare const Item: { make(): Item; prices(): number[]; };
            """)], null, [])));
        var app = ImageOf(Project(new("App", [new("main.ts", """
            import { Item } from "Tools/lib";
            const item = Item.make();
            item.title = "A";
            console.log(item.title, item.read(3), Item.prices().length);
            """)], "main.ts", [lib])));
        var methods = app.Image.Imports.OfType<ModuleImport.Native>().ToArray();
        Assert.Contains(methods, m => m.Symbol == "Item.read" && !m.IsStatic && m.Arity == 2);
        Assert.Contains(methods, m => m.Symbol == "Item.title" && !m.IsStatic && m.Arity == 1);
        Assert.Contains(methods, m => m.Symbol == "Item.set:title" && !m.IsStatic && m.Arity == 2);
        Assert.Contains(methods, m => m.Symbol == "Item.prices" && m.IsStatic && m.Arity == 0);
    }

    // spec: VM-NATIVE-001(1), TS-NATIVE-018(3)
    [Fact]
    public void InheritedRestCallNamesTheDeclaringInterface()
    {
        var lib = LibraryOf(Project(new("Tools", [new("lib.ts", """
            /** @library sample */
            export interface Reader { read(...by: number[]): number; }
            /** @library sample */
            export interface View extends Reader { readonly title: string; }
            """)], null, [])));
        var app = ImageOf(Project(new("App", [new("main.ts", """
            import type { View } from "Tools/lib";
            export function use(v: View) { return v.read(2, 3); }
            """)], "main.ts", [lib])));
        var method = Assert.Single(app.Image.Imports.OfType<ModuleImport.Native>());
        Assert.Equal("Reader.read", method.Symbol);
        Assert.False(method.IsStatic);
    }
}
