using System.Globalization;
using System.Text.Json;
using Caldril.Tools.CompileTool;

namespace Caldril.Compiler.Tests.Driver;

public sealed class HilDriverTests
{
    // spec: CMP-HIL-001(1)
    [Fact]
    public async Task CompileHelpNamesTheDefaultAndTheLevelOption()
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        var app = CompileToolApplication.CreateDefault(output, TextWriter.Null, AppContext.BaseDirectory);
        Assert.Equal(0, await app.RunAsync(["help", "compile"]));
        var help = output.ToString();
        Assert.Contains("--level 2|3|4", help, StringComparison.Ordinal);
        Assert.Contains("--rewrite-hil", help, StringComparison.Ordinal);
        Assert.Contains("(default 4)", help, StringComparison.Ordinal);
        Assert.DoesNotContain("--legacy", help, StringComparison.Ordinal);
    }

    // spec: CMP-HIL-001(8)
    [Fact]
    public void RewriteHilIsAnOptInCompileOption()
    {
        static CompileToolCommandLineResult Parse(params string[] args) =>
            CompileToolCommandLine.Parse(args, AppContext.BaseDirectory);
        Assert.True(Parse("compile", "main.ts").Command is CompileCommand { RewriteHil: false });
        Assert.True(Parse("main.ts", "--rewrite-hil").Command is CompileCommand { RewriteHil: true });
        Assert.True(Parse("main.tsx", "--rewrite-hil").Command is CompileCommand { RewriteHil: true });
        Assert.True(Parse("compile", "main.tsx", "--rewrite-hil").Command is CompileCommand { RewriteHil: true });
        Assert.False(Parse("compile", "main.tsx").Succeeded);
        Assert.False(Parse("compile", "main.jsx", "--rewrite-hil").Succeeded);
        Assert.False(Parse("compile", "main.ts", "--rewrite-hil", "--rewrite-hil").Succeeded);
        Assert.False(Parse("fix", "main.ts", "--rewrite-hil").Succeeded);
        Assert.False(Parse("link", "--host", "Lib", "-r", "Lib.rhil", "-o", "app.rmod", "--rewrite-hil").Succeeded);
    }

    // spec: CMP-HIL-001(8), CMP-HIL-006(21)
    [Theory]
    [InlineData("2", "console.log('abcd'.substr(1, 2));")]
    [InlineData("3", "var n = 1; n++; console.log(n);")]
    [InlineData("4", "function store(a: Uint8Array, i: number) { a[i] = 7; } store(new Uint8Array(1), 1);")]
    public async Task RewriteHilPublishesWithoutEditingTheSource(string level, string source)
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(dir.FullName, "main.ts");
            await File.WriteAllTextAsync(path, source);
            using var error = new StringWriter(CultureInfo.InvariantCulture);
            var app = CompileToolApplication.CreateDefault(TextWriter.Null, error, dir.FullName);
            string[] args = ["compile", "main.ts", "--level", level, "--rewrite-hil"];
            Assert.True(await app.RunAsync([.. args, "--metadata"]) == 0, error.ToString());
            var output = Path.Combine(dir.FullName, "main.rmod");
            Assert.False(File.Exists(output));
            Assert.True(await app.RunAsync(args) == 0, error.ToString());
            Assert.True(File.Exists(output));
            Assert.Equal(source, await File.ReadAllTextAsync(path));
        }
        finally { dir.Delete(recursive: true); }
    }

    // spec: CMP-HIL-001(8), CMP-HIL-006(50)
    [Fact]
    public async Task RewriteHilChecksTsxProjectsAndSingleFiles()
    {
        using var dir = new Vm.VmProgram.TemporaryDirectory();
        const string source = """
            /** @jsxRuntime classic */
            /** @jsx h */
            declare namespace h {namespace JSX {type Element=string; interface IntrinsicElements {card:{id:string}}}}
            function h(tag:string,p:{id:string}) {return tag + p.id;}
            console.log(<card id="7" />);
            """;
        await File.WriteAllTextAsync(Path.Combine(dir.Path, "card.tsx"), source);
        await File.WriteAllTextAsync(Path.Combine(dir.Path, "app.rproj"),
            "module: App\nlanguage: typescript\nmain: card.tsx\nfiles:\n  card.tsx\n");
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var app = CompileToolApplication.CreateDefault(TextWriter.Null, error, dir.Path);
        Assert.NotEqual(0, await app.RunAsync(["compile", "app.rproj"]));
        Assert.False(File.Exists(Path.Combine(dir.Path, "app.rmod")));
        Assert.True(await app.RunAsync(["compile", "app.rproj", "--metadata", "--rewrite-hil"]) == 0, error.ToString());
        Assert.False(File.Exists(Path.Combine(dir.Path, "app.rmod")));
        Assert.True(await app.RunAsync(["app.rproj", "--rewrite-hil"]) == 0, error.ToString());
        Assert.True(File.Exists(Path.Combine(dir.Path, "app.rmod")));
        Assert.True(await app.RunAsync(["card.tsx", "--rewrite-hil"]) == 0, error.ToString());
        Assert.True(File.Exists(Path.Combine(dir.Path, "card.rmod")));
        Assert.Equal(source, await File.ReadAllTextAsync(Path.Combine(dir.Path, "card.tsx")));
    }

    // spec: CMP-HIL-001(1)
    [Fact]
    public void ExactlyOneRoute()
    {
        static CompileToolCommandLineResult Parse(params string[] options) =>
            CompileToolCommandLine.Parse(["compile", "main.ts", .. options], AppContext.BaseDirectory);
        Assert.True(Parse().Command is CompileCommand { Level: null });
        Assert.False(Parse("--legacy").Succeeded);
        foreach (var level in new[] { "2", "3", "4" }) Assert.True(Parse("--level", level).Succeeded);
        Assert.False(Parse("--level", "1").Succeeded);
        Assert.False(Parse("--level", "5").Succeeded);
        Assert.False(Parse("--level").Succeeded);
        Assert.False(Parse("--legacy", "--legacy").Succeeded);
        Assert.False(Parse("--legacy", "--level", "2").Succeeded);
        Assert.False(Parse("--level", "2", "--level", "3").Succeeded);
        Assert.False(Parse("--level", "4", "--legacy").Succeeded);
    }

    // spec: CMP-HIL-001(1-3)
    [Theory]
    [InlineData("const x: number = 'x'; console.log('a'.substr(0));", "2", "TS2322")]
    [InlineData("const text: string = document.createElement('audio').duration;", "2", "TS2322")]
    [InlineData("console.log('a'.substr(0));", "2", "slice")]
    [InlineData("console.log('a'.trimLeft());", "2", "trimStart")]
    [InlineData("console.log(Atomics.load(new Int32Array(1), 0));", "2", "ArrayBuffer")]
    [InlineData("try {} catch (e) { var e; }", "2", "distinct local")]
    [InlineData("if (true) function f() {}", "2", "block")]
    [InlineData("function mark(...args: unknown[]) {} @mark class C {}", "2", "table for registration")]
    [InlineData("var x = 1; console.log(x);", "3", "let or const")]
    [InlineData("function f(x?: string) { return x!; }", "4", "null and undefined")]
    [InlineData("function f(items: number[]) { const [first] = items; return first; }", "4", "[first = 0]")]
    [InlineData("function f(prices: Record<string, number>) { const { price } = prices; return price; }", "4", "{ price = 0 }")]
    [InlineData("let n = 2; function view() { return new Uint8Array(--n); } if (view().length > 0) view()[0] = 1;", "4", "view length")]
    [InlineData("const view = new Uint8Array(4096); view[4096] = 1;", "4", "view length")]
    [InlineData("function store(a: Uint8Array | Int16Array, i: number) { a[i] = 0; }", "4", "view length")]
    public async Task RefusalStopsPublication(string source, string level, string advice)
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(dir.FullName, "main.ts"), source);
            using var error = new StringWriter(CultureInfo.InvariantCulture);
            var app = CompileToolApplication.CreateDefault(TextWriter.Null, error, dir.FullName);
            var code = await app.RunAsync(["compile", "main.ts", "--level", level, "-o", "out.rmod"]);
            Assert.Equal((int)CompileToolExitCode.CompilationFailed, code);
            Assert.Contains(advice, error.ToString(), StringComparison.Ordinal);
            Assert.Equal(advice != "TS2322", error.ToString().Contains("not in Caldril", StringComparison.Ordinal));
            Assert.False(File.Exists(Path.Combine(dir.FullName, "out.rmod")));
        }
        finally { dir.Delete(recursive: true); }
    }

    // spec: CMP-HIL-001(1-3). Earlier source offsets win even when
    // an initializer or a function body is built after the main code.
    [Theory]
    [InlineData("const x: number = 'a';\nconst y: boolean = 1;\nvar other = 0;", "TS2322", "not in Caldril")]
    [InlineData("function inner() { var x = 1; }\nvar other = 0;", "let or const", "TS2322")]
    public async Task ReportsBothDeclarationsInSourceOrder(string source, string expected, string excluded)
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(dir.FullName, "main.ts"), source);
            using var error = new StringWriter(CultureInfo.InvariantCulture);
            var app = CompileToolApplication.CreateDefault(TextWriter.Null, error, dir.FullName);
            Assert.Equal((int)CompileToolExitCode.CompilationFailed,
                await app.RunAsync(["compile", "main.ts", "--level", "4", "-o", "out.rmod"]));
            var lines = error.ToString().Split('\n').Where(line => line.Contains(expected, StringComparison.Ordinal)).ToArray();
            Assert.Equal(2, lines.Length);
            var first = source.IndexOf("x:", StringComparison.Ordinal);
            var second = source.IndexOf("y:", StringComparison.Ordinal);
            if (first == -1)
            {
                first = source.IndexOf("x =", StringComparison.Ordinal);
                second = source.IndexOf("other", StringComparison.Ordinal);
            }
            Assert.Contains($"main.ts@{first}+", lines[0], StringComparison.Ordinal);
            Assert.Contains($"main.ts@{second}+", lines[1], StringComparison.Ordinal);
            Assert.DoesNotContain(excluded, error.ToString(), StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(dir.FullName, "out.rmod")));
        }
        finally { dir.Delete(recursive: true); }
    }

    // spec: CMP-HIL-001(1-3). An unsupported implementation is
    // diagnosed at the expression where the program needs it.
    [Fact]
    public async Task ImplementationRefusalPointsAtDynamicImport()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            const string source = "function load(path: string) { return import(path); }\nvoid load('a');";
            await File.WriteAllTextAsync(Path.Combine(dir.FullName, "main.ts"), source);
            using var error = new StringWriter(CultureInfo.InvariantCulture);
            var app = CompileToolApplication.CreateDefault(TextWriter.Null, error, dir.FullName);
            Assert.Equal((int)CompileToolExitCode.CompilationFailed,
                await app.RunAsync(["compile", "main.ts", "--level", "3", "-o", "out.rmod"]));
            var at = source.IndexOf("import(", StringComparison.Ordinal);
            Assert.Contains($"main.ts@{at}+12", error.ToString(), StringComparison.Ordinal);
            Assert.Contains("static import", error.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain("not in Caldril", error.ToString(), StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(dir.FullName, "out.rmod")));
        }
        finally { dir.Delete(recursive: true); }
    }

    // spec: CMP-TOKEN-004(2). An exported token and a provider can
    // share a file. Both must reach the same module contract.
    [Fact]
    public async Task ProviderCanShareAModuleWithItsToken()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(dir.FullName, "service.rproj"),
                "module: Service\nlanguage: typescript\nfiles:\n  service.ts\n");
            await File.WriteAllTextAsync(Path.Combine(dir.FullName, "service.ts"), """
                export interface Gauge { read(): number; }
                export const Measure: Provision<Gauge> = Symbol("measure");
                export class Clock implements Gauge { read(): number { return 3; } }
                provide(Measure, Clock);
                """);
            using var error = new StringWriter(CultureInfo.InvariantCulture);
            var app = CompileToolApplication.CreateDefault(TextWriter.Null, error, dir.FullName);
            var code = await app.RunAsync(["compile", "service.rproj", "--level", "2", "-o", "out.rhil"]);
            Assert.True(code == (int)CompileToolExitCode.Success, error.ToString());
            Assert.True(File.Exists(Path.Combine(dir.FullName, "out.rhil")));
        }
        finally { dir.Delete(recursive: true); }
    }

    // spec: CMP-TOKEN-004(2). Matching method signatures do not
    // substitute for declaring the service in an implements clause.
    [Fact]
    public async Task RegistrationRequiresTheNamedInterface()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(dir.FullName, "service.rproj"),
                "module: Service\nlanguage: typescript\nfiles:\n  service.ts\n");
            await File.WriteAllTextAsync(Path.Combine(dir.FullName, "service.ts"), """
                export interface Gauge { read(): number; }
                export const Measure: Provision<Gauge> = Symbol("measure");
                export class Clock { read(): number { return 3; } }
                provide(Measure, Clock);
                """);
            using var error = new StringWriter(CultureInfo.InvariantCulture);
            var app = CompileToolApplication.CreateDefault(TextWriter.Null, error, dir.FullName);
            Assert.Equal((int)CompileToolExitCode.CompilationFailed,
                await app.RunAsync(["compile", "service.rproj", "--level", "2", "-o", "out.rhil"]));
            Assert.Contains("implements Gauge", error.ToString(), StringComparison.Ordinal);
            Assert.Contains("service.ts@", error.ToString(), StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(dir.FullName, "out.rhil")));
        }
        finally { dir.Delete(recursive: true); }
    }

    // spec: CMP-HIL-001(2), CMP-HIL-007(4). The driver publishes errors before touching the output.
    [Theory]
    [InlineData("2", false, 2)]
    [InlineData("3", true, 2)]
    [InlineData("4", true, 1)]
    public async Task MissingLibraryBodiesStopPublication(string level, bool debug, int limit)
    {
        using var dir = new Vm.VmProgram.TemporaryDirectory();
        await File.WriteAllTextAsync(Path.Combine(dir.Path, "lib.rproj"), "module: Parts\nlanguage: typescript\nfiles:\n  lib.ts\n");
        const string source = """
            export class Bytes extends Uint8Array { first() { return this.length; } }
            export class Words extends Uint16Array { first() { return this.length; } }
            """;
        await File.WriteAllTextAsync(Path.Combine(dir.Path, "lib.ts"), source);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var app = CompileToolApplication.CreateDefault(TextWriter.Null, error, dir.Path);
        var path = Path.Combine(dir.Path, "out.rhil");
        if (debug) await File.WriteAllTextAsync(path, "existing library");
        string[] args = ["compile", "lib.rproj", "--level", level, "-o", "out.rhil",
            "--diagnostics-out", "errors.json", "--error-limit", limit.ToString(CultureInfo.InvariantCulture)];
        Assert.Equal(1, await app.RunAsync(debug ? [.. args, "--debug"] : args));
        if (debug) Assert.Equal("existing library", await File.ReadAllTextAsync(path));
        else Assert.False(File.Exists(path));
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(dir.Path, "errors.json")));
        var rows = json.RootElement.EnumerateArray().ToArray();
        Assert.Equal(2, rows.Length);
        if (limit == 1) Assert.Equal("RILL0900", rows[1].GetProperty("code").GetString());
        var console = error.ToString();
        var previous = -1;
        foreach (var row in rows.Take(limit))
        {
            Assert.Equal("not-built-yet", row.GetProperty("refusal").GetString());
            Assert.Equal("error", row.GetProperty("severity").GetString());
            var at = row.GetProperty("start").GetInt32();
            Assert.True(at > previous);
            previous = at;
            Assert.Contains($"lib.ts@{at}+", console, StringComparison.Ordinal);
            Assert.Contains(row.GetProperty("message").GetString()!, console, StringComparison.Ordinal);
        }
        Assert.DoesNotContain("fallback", console, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("draft", console, StringComparison.OrdinalIgnoreCase);
    }

    // spec: CMP-HIL-007(4). An executable that links a generic base stops at its own missing form.
    [Theory]
    [InlineData("", "2")]
    [InlineData("--debug", "2")]
    [InlineData("--metadata", "2")]
    [InlineData("", "4")]
    [InlineData("--debug", "4")]
    [InlineData("--metadata", "4")]
    public async Task ACheckAndACompileReportAFormThatIsNotBuilt(string option, string libraryLevel)
    {
        using var dir = new Vm.VmProgram.TemporaryDirectory();
        await File.WriteAllTextAsync(Path.Combine(dir.Path, "part.rproj"), "module: Part\nlanguage: typescript\nfiles:\n  part.ts\n");
        await File.WriteAllTextAsync(Path.Combine(dir.Path, "part.ts"),
            "export class Box<T> { constructor(readonly value: T) {} } export class Bigger<T> extends Box<T> {}");
        await File.WriteAllTextAsync(Path.Combine(dir.Path, "app.rproj"),
            "module: App\nlanguage: typescript\nmain: app.ts\nfiles:\n  app.ts\nreferences:\n  Part.rhil\n");
        const string source = "import {Bigger} from 'Part/part'; class NumberBox extends Bigger<number> {} " +
            "class Bytes extends Uint8Array {} console.log(new NumberBox(1).value, new Bytes(1).length);";
        await File.WriteAllTextAsync(Path.Combine(dir.Path, "app.ts"), source);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var app = CompileToolApplication.CreateDefault(TextWriter.Null, error, dir.Path);
        Assert.True(await app.RunAsync(["compile", "part.rproj", "--level", libraryLevel, "-o", "Part.rhil"]) == 0, error.ToString());
        File.Delete(Path.Combine(dir.Path, "part.ts"));
        File.Delete(Path.Combine(dir.Path, "part.rproj"));
        string[] args = ["compile", "app.rproj", "--level", "2", "--diagnostics-out", "errors.json"];
        var result = await app.RunAsync(option.Length == 0 ? args : [.. args, option]);
        Assert.False(File.Exists(Path.Combine(dir.Path, "app.rmod")));
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(dir.Path, "errors.json")));
        Assert.Equal(1, result);
        var row = Assert.Single(json.RootElement.EnumerateArray());
        Assert.Equal("not-built-yet", row.GetProperty("refusal").GetString());
        Assert.Contains($"app.ts@{source.IndexOf("Uint8Array", StringComparison.Ordinal)}+", error.ToString(), StringComparison.Ordinal);
        Assert.Contains("Uint8Array", row.GetProperty("message").GetString(), StringComparison.Ordinal);
    }
}
