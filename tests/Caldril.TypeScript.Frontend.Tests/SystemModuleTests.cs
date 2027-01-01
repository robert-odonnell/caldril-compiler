using System.Diagnostics;
using System.Text;
using Caldril.Modules;
using Caldril.TypeScript.Runtime;

namespace Caldril.TypeScript.Frontend.Tests;

// The runtime library's program files (RuntimeModule.ProgramFiles): files, arguments, the clock, the
// console and UTF-8, which a program imports as "Caldril.TypeScript.Runtime/<file>" and which use no Std.
// spec: CMP-SOURCE-005(7)
public sealed class SystemModuleTests
{
    private const string Console = "import * as Console from \"caldril:console\";\n";
    private const string Files = "import * as Fs from \"caldril:fs\";\n";

    [Fact]
    public async Task TextAndBytesAreWrittenAndReadBack()
    {
        await RunsAsync(Files + """
            Fs.writeAllText("DIR/text.txt", "café\n");
            console.log(Fs.readAllText("DIR/text.txt") === "café\n", Fs.readAllBytes("DIR/text.txt").join());
            Fs.writeAllBytes("DIR/bytes.bin", new Uint8Array([0, 255, 7]).subarray(1));
            console.log(Fs.readAllBytes("DIR/bytes.bin").join());
            Fs.writeAllText("DIR/text.txt", "");
            console.log(Fs.readAllText("DIR/text.txt") === "", Fs.readAllBytes("DIR/text.txt").length);
            """, "true 99,97,102,195,169,10\n255,7\ntrue 0\n", "fs");
    }

    [Fact]
    public async Task AnOpenFileReadsWritesSeeksAndCloses()
    {
        await RunsAsync("""
            import { open, readAllText, type File } from "caldril:fs";
            import { decode, encode } from "caldril:utf8";
            function put(file: File, text: string): void {
                try { file.write(encode(text)); } finally { file.close(); }
            }
            put(open("DIR/log.txt", "write"), "one,");
            put(open("DIR/log.txt", "append"), "two");
            const file = open("DIR/log.txt", "read");
            console.log(decode(file.read(3)), file.seek(1, "current"), decode(file.read(100)), file.read(10).length);
            console.log(file.seek(-3, "end"), decode(file.read(2)), file.seek(0), decode(file.read(1)), file.path === "DIR/log.txt");
            file.close();
            file.close();
            // The next file opened gets the closed one's handle.
            const other = open("DIR/log.txt", "read");
            try { file.read(1); } catch (e) { if (e instanceof Error) console.log(e.message.replace("DIR/", "")); }
            other.close();
            console.log(readAllText("DIR/log.txt"));
            """, "one 4 two 0\n4 tw 0 o true\nReading 'log.txt' failed: the file is closed\none,two\n", "fs");
    }

    [Fact]
    public async Task AFailureThrowsAnErrorThatNamesTheOperationAndThePath()
    {
        await RunsAsync(Files + """
            function attempt(action: () => void): void {
                try { action(); console.log("no failure"); }
                catch (e) { if (e instanceof Error) console.log(e.name, typeof e.cause === "number" ? e.cause : "-", e.message.replaceAll("DIR/", "")); }
            }
            attempt(() => { Fs.readAllText("DIR/missing.txt"); });
            attempt(() => { Fs.writeAllText("DIR/none/x.txt", "x"); });
            attempt(() => { Fs.open("DIR/none/x.txt", "append"); });
            attempt(() => { Fs.readAllBytes("DIR/a\0b"); });
            Fs.writeAllBytes("DIR/bad.txt", new Uint8Array([65, 195]));
            attempt(() => { Fs.readAllText("DIR/bad.txt"); });
            const file = Fs.open("DIR/bad.txt", "read");
            attempt(() => { file.read(1.5); });
            attempt(() => { file.read(-1); });
            attempt(() => { file.seek(2147483648); });
            attempt(() => { file.seek(-1); });
            attempt(() => { file.write(new Uint8Array(1)); });
            file.close();
            """, """
            Error 1 Opening 'missing.txt' failed: the file cannot be opened
            Error 1 Opening for writing 'none/x.txt' failed: the file cannot be opened
            Error 1 Opening for appending 'none/x.txt' failed: the file cannot be opened
            Error - Opening 'a
            """ + "\0" + """
            b' failed: a path cannot contain a NUL character
            Error - Reading 'bad.txt' failed: it is not UTF-8 text, from byte 1
            RangeError - Reading 'bad.txt' failed: cannot read 1.5 bytes
            RangeError - Reading 'bad.txt' failed: cannot read -1 bytes
            RangeError - Seeking in 'bad.txt' failed: 2147483648 is not an offset
            Error 4 Seeking in 'bad.txt' failed: the host reported an input or output error
            Error 4 Writing 'bad.txt' failed: the host reported an input or output error

            """, "fs");
    }

    // The grant's rights are the host's to check: a read-only grant reads and does not write.
    [Fact]
    public async Task AReadOnlyGrantDoesNotWrite()
    {
        await RunsAsync(Files + """
            try { Fs.writeAllText("DIR/x.txt", "x"); }
            catch (e) { if (e instanceof Error) console.log(e.cause === 2, e.message.replace("DIR/", "")); }
            """, "true Opening for writing 'x.txt' failed: the program's fs grant does not allow it\n", "fs:read");
    }

    [Fact]
    public async Task ArgumentsAreReadByIndexAndAreUndefinedPastTheEnd()
    {
        await RunsAsync("""
            import * as Args from "caldril:args";
            const first: string | undefined = Args.get(1);
            console.log(Args.count(), Args.get(0) !== undefined, first ?? "none", Args.get(2) === "", Args.get(3) ?? "é?");
            console.log(Args.get(4) === undefined, Args.get(-1) === undefined, Args.get(1.5) === undefined, Args.get(NaN) === undefined);
            """, "4 true one true é\ntrue true true true\n", "args:invoke", ["--", "one", "", "é"]);
    }

    [Fact]
    public async Task TheClockGivesWholeMilliseconds()
    {
        await RunsAsync("""
            import { nowMs } from "caldril:clock";
            const start = nowMs();
            const elapsed = nowMs() - start;
            console.log(Number.isSafeInteger(start), start > 0, elapsed >= 0 && elapsed < 60000);
            """, "true true true\n", "clock:invoke");
    }

    [Fact]
    public async Task Utf8ConvertsBothWaysAndRefusesOtherBytes()
    {
        await RunsAsync("""
            import { decode, encode } from "caldril:utf8";
            const text = "aé€😀\u{10FFFF}\u{D7FF}\u{E000}";
            console.log(encode("é€").join(), decode(encode(text)) === text, encode("").length, decode(new Uint8Array(0)) === "");
            console.log(decode(new Uint8Array([120, 97, 98, 120]).subarray(1, 3)));
            const bad: number[][] = [[128], [65, 192, 128], [193, 191], [194], [194, 65], [224, 159, 128], [226, 130], [226, 130, 65],
                [237, 160, 128], [240, 143, 128, 128], [240, 159, 152], [240, 159, 152, 65], [244, 144, 128, 128], [245, 128, 128, 128], [255]];
            let refused = 0;
            for (const bytes of bad) {
                try { decode(new Uint8Array(bytes)); } catch (e) { if (e instanceof TypeError) ++refused; }
            }
            console.log(refused === bad.length);
            try { decode(new Uint8Array([65, 66, 255])); } catch (e) { if (e instanceof Error) console.log(e.message); }
            """, "195,169,226,130,172 true 0 true\nab\ntrue\nThe bytes are not UTF-8: the byte at 2 is not part of a character\n");
    }

    // Text written keeps its order with console.log's, and bytes that are not UTF-8 arrive as they are.
    [Fact]
    public async Task ConsoleOutputHasNoNewlineOfItsOwnAndKeepsItsOrder()
    {
        await RunsAsync(Console + """
            Console.write("a");
            console.log("b");
            Console.write("");
            Console.write("é\0c\nd");
            console.log("");
            Console.writeBytes(new Uint8Array(0));
            Console.writeBytes(new Uint8Array([120, 195, 169, 10, 121]).subarray(1, 4));
            """, "ab\né\0c\nd\né\n");
        var run = await RunAsync(await CompileAsync(Console + """
            Console.writeError("one\n");
            Console.writeError("two\nthree\n\n");
            console.error("four");
            for (const text of ["", "five"]) {
                try { Console.writeError(text); } catch (e) { if (e instanceof Error) console.log(e.message); }
            }
            """), [], []);
        const string Refused = "Writing to standard error failed: the text must end with a newline\n";
        Assert.Equal(("one\ntwo\nthree\n\nfour\n", Refused + Refused), (run.StandardError.Replace("\r\n", "\n"), run.StandardOutput.Replace("\r\n", "\n")));
    }

    [Fact]
    public async Task BytesThatAreNotTextAreWrittenAsTheyAre()
    {
        var image = await CompileAsync(Console + "Console.writeBytes(new Uint8Array([65, 195, 255, 240, 159, 195, 169, 128, 66, 226, 130]));\n");
        Assert.Equal("41C3FFF09FC3A98042E282", Convert.ToHexString(await RunBytesAsync(image, [])));
    }

    // Each input arrives whole before the program reads, or in the pieces given while it waits.
    [Theory]
    [InlineData("[one][][ two][é][end]", "one\n\n two\r\né")]
    [InlineData("[one][][][end]", "one\n\n\n")]
    [InlineData("[one][][three][end]", "one\n", "\n", "three\n")]
    [InlineData("[é!][x][end]", "é", "!\n", "x")]
    [InlineData("[end]", "")]
    public async Task ReadLineGivesEachLineAndUndefinedAtTheEnd(string expected, params string[] pieces)
    {
        var image = await CompileAsync(Console + """
            let text = "";
            while (true) {
                const line = Console.readLine();
                text += line === undefined ? "[end]" : `[${line}]`;
                if (line === undefined) break;
            }
            console.log(text, Console.readLine() === undefined);
            """);
        Assert.Equal(expected + " true\n", Encoding.UTF8.GetString(await RunBytesAsync(image, [.. pieces.Select(Encoding.UTF8.GetBytes)])));
    }

    [Fact]
    public async Task APromptIsWrittenBeforeItsLineIsReadAndOtherInputIsRefused()
    {
        var image = await CompileAsync(Console + """
            console.log(Console.prompt("name? ") ?? "none");
            try { Console.readLine(); } catch (e) { if (e instanceof Error) console.log(e.message); }
            console.log(Console.readLine() ?? "none", Console.prompt("more? ") ?? "none");
            """);
        var output = await RunBytesAsync(image, [[.. "Ada\nab"u8, 255, .. "\nlast\n"u8]]);
        Assert.Equal("name? Ada\nReading a line from standard input failed: it is not UTF-8 text, from byte 2\nmore? last none\n", Encoding.UTF8.GetString(output));
    }

    [Theory]
    [InlineData("fs.ts", "readAllText(\"x\")")]
    [InlineData("args.ts", "count()")]
    [InlineData("clock.ts", "nowMs()")]
    public async Task AProgramWithoutTheGrantTraps(string file, string call)
    {
        var image = await CompileAsync($"import * as M from \"Caldril.TypeScript.Runtime/{file}\";\ntry {{ M.{call}; }} catch {{ console.log(\"caught\"); }}\n");
        var run = await RunAsync(image, [], [], "GrantMissing");
        Assert.Equal("", run.StandardOutput);
    }

    // spec: CMP-SOURCE-005(7), RMOD-ORIGINS-001
    [Fact]
    public async Task AProgramIncludesTheRuntimeFilesItUses()
    {
        var image = await CompileAsync(Files + "Fs.readAllText(\"x\");\n");
        Assert.Empty(image.References);
        var runtime = Assert.Single(image.Origins, static origin => origin.Identity.Value == RuntimeModule.Identity);
        Assert.Contains("fs.ts", runtime.Files);
        var unused = await CompileAsync("import type { File } from \"caldril:fs\";\nconst none: File | null = null;\nconsole.log(none === null);\n");
        Assert.Equal("true\n", (await RunAsync(unused, [], [])).StandardOutput);
    }

    // A library's exports may use the module's types, and its importer needs no reference of its own.
    [Fact]
    public async Task ALibraryPassesAnOpenFileToItsImporter()
    {
        using var directory = TestDirectories.Create("ts-system");
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Logs", [], ("log.ts", """
            import { open, type File } from "caldril:fs";
            import { encode } from "caldril:utf8";
            export type { File } from "caldril:fs";
            export function start(path: string): File { return open(path, "write"); }
            export function line(file: File, text: string): void { file.write(encode(text + "\n")); }
            """));
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [library.Module], ("app.ts", $$"""
            import { line, start, type File } from "Logs/log.ts";
            import { readAllText } from "caldril:fs";
            const file: File = start("{{Slashes(directory.FullName)}}/log.txt");
            line(file, "one");
            line(file, "two");
            file.close();
            console.log(readAllText(file.path));
            """));
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
        Assert.Empty(compilation.Image!.References);
        var run = await RunAsync(compilation.Image, ["fs"], []);
        Assert.Equal(("", "one\ntwo\n\n"), (run.StandardError, run.StandardOutput));
    }

    [Fact]
    public void WithoutTheRuntimeLibraryTheImportIsRefused()
    {
        var compiled = Toolchain.Compile("program", Files + "Fs.readAllText(\"x\");\n", runtimeLibrary: null);
        Assert.False(compiled.Succeeded);
        Assert.Equal("The HIL compiler needs std/Caldril.TypeScript.Runtime.rhil. Build the runtime library with this toolchain.",
            Assert.Single(compiled.Diagnostics.Items).Message);
    }

    // Any file may make a service request; the grant and the contract are still the VM's to check.
    [Theory]
    [InlineData("4, 1005082872, 2, 1", true, null)]
    [InlineData("4, 1005082873, 2, 1", true, "ServiceContractMismatch")]
    [InlineData("4, 1005082872, 1000, 1", true, "ServiceContractMismatch")]
    [InlineData("4, 1005082872, 2, 1", false, "GrantMissing")]
    [InlineData("99, 1005082872, 2, 1", true, "GrantMissing")]
    public async Task AServiceRequestNamesTheGrantAndTheContract(string request, bool granted, string? trap)
    {
        var image = await CompileAsync($$"""
            /** @intrinsic service_request */
            declare function send(grant: number, contractId: number, version: number, op: number, request: Uint8Array, deadlineMs: number): number | Uint8Array;
            const response = send({{request}}, new Uint8Array(0), 0);
            console.log(typeof response === "number" ? response : response.join(), send(4, 1005082872, 2, 2, new Uint8Array(0), 0) === 1);
            """);
        var run = await RunAsync(image, granted ? ["args:invoke"] : [], [], trap);
        if (trap is null)
            Assert.Equal(("", "1,0,0,0 true\n"), (run.StandardError, run.StandardOutput));
    }

    private static string Slashes(string path) => path.Replace('\\', '/');

    // Runs the program with one grant and the console, its DIR an empty directory of its own.
    private static async Task RunsAsync(string source, string expected, string? grant = null, string[]? arguments = null)
    {
        using var directory = TestDirectories.Create("ts-system");
        var image = await CompileAsync(source.Replace("DIR/", Slashes(directory.FullName) + "/", StringComparison.Ordinal));
        var run = await RunAsync(image, grant is null ? [] : [grant], arguments ?? []);
        Assert.Equal(("", expected.Replace("\r\n", "\n")), (run.StandardError, run.StandardOutput.Replace("\r\n", "\n")));
    }

    private static async Task<ModuleImage> CompileAsync(string source)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
        return compilation.Image!;
    }

    private static async Task<ToolRun> RunAsync(ModuleImage image, string[] grants, string[] arguments, string? expectedTrap = null)
    {
        using var directory = TestDirectories.Create("ts-system-run");
        var module = Path.Combine(directory.FullName, "program.rmod");
        await File.WriteAllBytesAsync(module, ModuleContentDigest.Serialize(image));
        return await Toolchain.RunVmAsync(module,
            ["--allow", "console", .. grants.SelectMany(static grant => new[] { "--allow", grant }), .. arguments],
            ProgramCorpusTests.InstructionBudget, expectedTrap: expectedTrap);
    }

    // Runs the program with these pieces of input, one after another while it waits, and gives the
    // bytes it wrote.
    private static async Task<byte[]> RunBytesAsync(ModuleImage image, byte[][] pieces)
    {
        using var directory = TestDirectories.Create("ts-system-run");
        var module = Path.Combine(directory.FullName, "program.rmod");
        await File.WriteAllBytesAsync(module, ModuleContentDigest.Serialize(image));
        var start = new ProcessStartInfo(Toolchain.LocateRunTool())
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in (string[])[module, "--allow", "console"])
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        using var output = new MemoryStream();
        var reading = process.StandardOutput.BaseStream.CopyToAsync(output);
        var error = process.StandardError.ReadToEndAsync();
        foreach (var piece in pieces)
        {
            await process.StandardInput.BaseStream.WriteAsync(piece);
            await process.StandardInput.BaseStream.FlushAsync();
            if (pieces.Length > 1)
                await Task.Delay(200);
        }
        process.StandardInput.Close();
        Assert.True(await HangBackstop.WaitForExitAsync(process, default), "The program did not exit.");
        await reading;
        Assert.Equal((0, ""), (process.ExitCode, await error));
        return output.ToArray();
    }
}
