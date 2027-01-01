using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;
using Caldril.Tools.CompileTool;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class SourceLocationTests
{
    // spec: CMP-IR-014(2)
    [Fact]
    public async Task UnhandledThrowMapsToItsSourceLine()
    {
        const string path = "src/direct.ts";
        const string source = """
            // A UTF-8 prefix with é and 🍂
            throw new Error("échec");
            """;
        var compilation = Toolchain.CompileAtLevel(Toolchain.Level4.Value, new("program", [new(path, source)], path, [])
            { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() });
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
        var run = await Toolchain.RunImageAsync(compilation.Image!);
        Assert.Equal(1, run.ExitCode);
        Assert.Contains("trap Caldril.TypeScript.Runtime.Error: échec", run.StandardError, StringComparison.Ordinal);
        var image = ModuleReader.Read(ModuleContentDigest.Serialize(compilation.Image!));
        var main = Assert.Single(image.Functions, f => f.Identity.Name == "<>start");
        AssertLocation(image, main.Body, TrapPc(run, main.Identity.Name), path, source, 2, "throw new Error(\"échec\");");
    }

    // spec: CMP-IR-014(2), CMP-SOURCE-002(3)
    [Fact]
    public async Task Utf8BomCountsInStoredByteOffsets()
    {
        const string path = "src/bom.ts";
        const string source = "// A UTF-8 prefix with é and 🍂\r\n" +
            "function identity(value: number): number { return value; }\r\n" +
            "identity(7);\r\n";
        using var root = TestDirectories.Create("debug-bom");
        Directory.CreateDirectory(Path.Combine(root.FullName, "src"));
        await File.WriteAllTextAsync(Path.Combine(root.FullName, path), source, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        await File.WriteAllTextAsync(Path.Combine(root.FullName, "Probe.rproj"), $"module: Probe\nmain: {path}\nfiles:\n  {path}\n");
        using var errors = new StringWriter(CultureInfo.InvariantCulture);
        var exit = await new CompileToolApplication(TextWriter.Null, errors, root.FullName, Path.GetDirectoryName((await Toolchain.RuntimeLibraryBuild.Value).Path)!)
            .RunAsync(["compile", "Probe.rproj", "--level", "4"]);
        Assert.True(exit == 0, errors.ToString());
        var image = ModuleReader.Read(await File.ReadAllBytesAsync(Path.Combine(root.FullName, "Probe.rmod")));
        var body = Assert.Single(image.Functions, f => f.Identity.Name == "identity").Body;
        var ret = Assert.Single(Instructions.Of(body.Code), instr => instr.OpCode == OpCode.Return);
        AssertLocation(image, body, ret.Offset, path, "\uFEFF" + source, 2, "return value;");
    }

    // Profile section 2: source files must use well-formed UTF-8.
    [Theory]
    [InlineData("UTF-16 LE", false)]
    [InlineData("UTF-16 BE", false)]
    [InlineData("UTF-32 LE", false)]
    [InlineData("UTF-32 BE", false)]
    [InlineData("malformed UTF-8", false)]
    [InlineData("malformed UTF-8", true)]
    public async Task InvalidSourceEncodingProducesAnInputDiagnostic(string format, bool manifest)
    {
        using var root = TestDirectories.Create("invalid-source-encoding");
        const string source = "// é 🍂\r\nfunction identity(value: number): number { return value; }\r\n";
        var encoding = format switch
        {
            "UTF-16 LE" => Encoding.Unicode,
            "UTF-16 BE" => Encoding.BigEndianUnicode,
            "UTF-32 LE" => Encoding.UTF32,
            "UTF-32 BE" => new UTF32Encoding(bigEndian: true, byteOrderMark: true),
            _ => Encoding.UTF8,
        };
        byte[] bytes = format == "malformed UTF-8"
            ? [.. encoding.GetPreamble(), 0x2F, 0x2F, 0x80, .. encoding.GetBytes(source)]
            : [.. encoding.GetPreamble(), .. encoding.GetBytes(source)];
        await File.WriteAllBytesAsync(Path.Combine(root.FullName, "Entry.ts"), bytes);
        if (manifest)
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "Probe.rproj"), "module: Probe\nmain: Entry.ts\nfiles:\n  Entry.ts\n");

        using var errors = new StringWriter(CultureInfo.InvariantCulture);
        var exit = await CompileToolApplication.CreateDefault(TextWriter.Null, errors, root.FullName)
            .RunAsync(["compile", "--level", "4", manifest ? "Probe.rproj" : "Entry.ts", "-o", "Probe.rmod"]);
        Assert.Equal(1, exit);
        Assert.Contains("error RILL0111", errors.ToString(), StringComparison.Ordinal);
        Assert.Contains("Entry.ts@0+0", errors.ToString(), StringComparison.Ordinal);
        Assert.Contains("TypeScript source must be well-formed UTF-8", errors.ToString(), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(root.FullName, "Probe.rmod")));
    }

    // spec: CMP-IR-014(2)
    [Fact]
    public async Task AsyncTrapAndResumptionMapToTheWorkerSource()
    {
        const string path = "tasks/read.ts";
        const string source = """
            // A UTF-8 prefix with é and 🍂
            async function index(): Promise<number> { return 9; }
            export async function read(values: number[]): Promise<number> {
                const i = await index();
                return values
                    [i];
            }
            """;
        const string main = """
            import { read } from "./tasks/read.ts";
            await read([7]);
            """;
        var compilation = Toolchain.CompileAtLevel(Toolchain.Level3.Value,
            new("program", [new("main.ts", main), new(path, source)], "main.ts", []) { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() });
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
        var run = await Toolchain.RunImageAsync(compilation.Image!);
        Assert.Equal(1, run.ExitCode);
        var image = ModuleReader.Read(ModuleContentDigest.Serialize(compilation.Image!));
        var body = Assert.Single(image.Functions, f => Regex.IsMatch(f.Identity.Name, @"^read~[0-9]+<>body[0-9]+$"));
        AssertLocation(image, body.Body, TrapPc(run, body.Identity.Name), path, source, 5, """
            values
                    [i]
            """);
        var instructions = Instructions.Of(body.Body.Code);
        var join = Assert.Single(instructions, i => i.OpCode == OpCode.Await && i.Operands[1] == 1);
        var resumed = instructions[instructions.IndexOf(join) + 1];
        Assert.Equal(OpCode.LoadField, resumed.OpCode);
        foreach (var pc in new[] { join.Offset, resumed.Offset })
            AssertLocation(image, body.Body, pc, path, source, 4, "await index()");

        var worker = Assert.Single(image.Functions, f => Regex.IsMatch(f.Identity.Name, @"^read~[0-9]+<>worker[0-9]+$"));
        Assert.Equal(path, image.Strings[worker.Body.DebugSpans[0].Source.Document]);
    }

    // spec: CMP-IR-014(2)
    [Fact]
    public async Task HoistedNarrowingKeepsStatementAndTemporaryLocations()
    {
        const string path = "src/narrow.ts";
        const string source = """
            class Link { constructor(public value: number, public weight: number, public next: Link | null) {} }
            function total(head: Link | null): number {
                let sum = 0;
                let node = head;
                while (node !== null) {
                    sum += node.value;
                    sum += node.weight * 10;
                    node = node.next;
                }
                return sum;
            }
            console.log(total(new Link(1, 2, null)));
            """;
        var result = Toolchain.CompileAtLevel(Toolchain.Level4.Value, new("program", [new(path, source)], path, [])
            { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() });
        Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
        var image = result.Image!;
        var body = Assert.Single(image.Functions, f => f.Identity.Name == "total").Body;
        var code = Instructions.Of(body.Code);
        var loopStart = source.IndexOf("while", StringComparison.Ordinal);
        var loopEnd = source.IndexOf('}', loopStart) + 1;
        // The entry can branch on either the condition or its inverse.
        At(code.First(i => i.OpCode is OpCode.BranchFalse or OpCode.BranchTrue), 5, source[loopStart..loopEnd]);
        var additions = code.Where(i => i.OpCode == OpCode.F64Add).ToArray();
        Assert.Equal(2, additions.Length);
        At(additions[0], 6, "sum += node.value");
        At(additions[1], 7, "sum += node.weight * 10");
        At(Assert.Single(code, i => i.OpCode == OpCode.Return), 10, "return sum;");

        // The field presence check can precede the payload load. Both belong to the access.
        var secondRead = (uint)source.IndexOf("node.weight * 10", StringComparison.Ordinal);
        var read = Assert.Single(body.DebugSpans, span => span.Source.Start == secondRead && span.Source.Length == "node.weight".Length);
        Assert.Single(code, i => i.Offset >= read.Start.Value && i.Offset < read.End.Value && i.OpCode == OpCode.LoadField64);

        void At(Instruction instruction, int line, string operation) =>
            AssertLocation(image, body, instruction.Offset, path, source, line, operation);
    }

    // spec: CMP-IR-014(2)
    [Fact]
    public async Task DebugDocumentsAndRangesLeaveTheReleaseBytesIntact()
    {
        const string source = """
            function label(value: number): string {
                return value > 0 ? "before" : "after";
            }
            console.log(label(3));
            """;
        var runtime = await Toolchain.RuntimeLibraryAsync();
        byte[] Compile(string path, string text)
        {
            var result = Toolchain.CompileAtLevel(Toolchain.Level4.Value,
                new("release-probe", [new(path, text)], path, []) { RuntimeLibrary = runtime });
            Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
            return ModuleContentDigest.Serialize(result.Image!);
        }
        var first = Compile("first.ts", source);
        var second = Compile("second.ts", "// 🍂\n" + source);
        Assert.False(first.AsSpan().SequenceEqual(second));
        var shifted = Compile("first.ts", "// 🍂\n" + source);
        Assert.False(first.AsSpan().SequenceEqual(shifted));
        Assert.Equal(WithoutDebug(first, "first.ts"), WithoutDebug(shifted, "first.ts"));
        Assert.Equal(WithoutDebug(first, "first.ts"), WithoutDebug(second, "second.ts"));
    }

    private static byte[] WithoutDebug(byte[] bytes, string path)
    {
        var image = ModuleReader.Read(bytes);
        // spec: CMP-IR-014(2). Keep every string index stable, including strings after the document.
        Assert.Contains(image.Functions.SelectMany(f => f.Body.DebugSpans), span => image.Strings[span.Source.Document] == path);
        var strings = new ModuleBuilder(image.Identity);
        foreach (var value in image.Strings.Values)
            strings.InternString(value == path ? "<source>" : value);
        return ModuleContentDigest.Serialize(image with
        {
            Strings = strings.Build().Strings,
            Functions = [.. image.Functions.Select(f => f with
            {
                Identity = WithoutDocument(f.Identity),
                Body = f.Body with { DebugSpans = [] },
            })],
        });

        // spec: TS-LINK-001(5). HIL also records the source path in each file's function namespace.
        SymbolIdentity WithoutDocument(SymbolIdentity identity) =>
            identity.Owner is SymbolOwnerIdentity.Namespace { Path.Segments: [var file] } owner && file == path
                ? identity with { Owner = owner with { Path = new ModuleNamespace(["<source>"]) } }
                : identity;
    }

    internal static uint TrapPc(ToolRun run, string function)
    {
        var match = Regex.Match(run.StandardError, $@"(?m)^  at {Regex.Escape(function)} pc=0x([0-9A-Fa-f]+) ");
        Assert.True(match.Success, run.StandardError);
        return uint.Parse(match.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    }

    internal static void AssertLocation(ModuleImage image, FunctionBodyImage body, uint pc, string path, string text, int line, string operation)
    {
        var span = Assert.Single(body.DebugSpans, s => s.Start.Value <= pc && pc < s.End.Value).Source;
        Assert.Equal(path, image.Strings[span.Document]);
        var source = Encoding.UTF8.GetBytes(text);
        Assert.Equal(line, 1 + source.Take((int)span.Start).Count(c => c == (byte)'\n'));
        Assert.Equal(operation, Encoding.UTF8.GetString(source, (int)span.Start, (int)span.Length));
    }
}
