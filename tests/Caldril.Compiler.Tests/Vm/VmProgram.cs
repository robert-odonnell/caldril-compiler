using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Text;
using Caldril.Bytecode;
using Caldril.Compiler.Tests.Driver;
using Caldril.Rmod;

namespace Caldril.Compiler.Tests.Vm;

// The programs the tests of this directory run on the VM. Each is a module compiled from Caldril and kept under
// Programs/ with the Prelude and the Std it was compiled against, because the tests are about the VM and the
// compiler of that language is no longer in this repository. The source of each is in the test of the same
// name in robert-odonnell/caldril (tests/Caldril.Compiler.Tests).
internal static class VmProgram
{
    private static readonly string Programs = Path.Combine(AppContext.BaseDirectory, "Programs");

    // Copies a program, its debug names where they are kept, and the two libraries beside it into a
    // directory of the test's own, and returns the program's path there.
    internal static string Publish(string program, string directory)
    {
        foreach (var library in new[] { "Prelude.rmod", "Std.rmod" })
            File.Copy(Path.Combine(Programs, library), Path.Combine(directory, library), overwrite: true);
        return PublishModule(program, directory);
    }

    // One more module, or another version of one, in a directory that already has a program.
    internal static string PublishModule(string program, string directory, string? name = null)
    {
        var source = Path.Combine(Programs, program.Replace('/', Path.DirectorySeparatorChar) + ".rmod");
        var module = Path.Combine(directory, (name ?? Path.GetFileNameWithoutExtension(source)) + ".rmod");
        File.Copy(source, module, overwrite: true);
        if (Path.ChangeExtension(source, ".rdbg") is var names && File.Exists(names))
            File.Copy(names, Path.ChangeExtension(module, ".rdbg"), overwrite: true);
        return module;
    }

    internal static async Task<ToolRun> RunAsync(string program, params string[] runArguments)
    {
        using var directory = new TemporaryDirectory();
        return await RunToolAsync(LocateVmTool("caldril-run.exe"), Publish(program, directory.Path), true, runArguments);
    }

    internal static List<DecodedOpcode> Decode(ImmutableArray<byte> code)
    {
        var instructions = new List<DecodedOpcode>();
        for (var offset = 0; offset < code.Length;)
        {
            var opCode = (OpCode)code[offset];
            var descriptor = RmodV6Catalog.Describe(opCode);
            var a = ReadsFirstU16(descriptor.Layout)
                ? BinaryPrimitives.ReadUInt16LittleEndian(code.AsSpan().Slice(offset + 1))
                : (ushort)0;
            var b = ReadsSecondU16(descriptor.Layout)
                ? BinaryPrimitives.ReadUInt16LittleEndian(code.AsSpan().Slice(offset + 3))
                : (ushort)0;
            instructions.Add(new DecodedOpcode(opCode, a, b));
            offset += InstructionSize(descriptor.Layout);
        }
        return instructions;
    }

    private static bool ReadsFirstU16(OperandLayout layout) => layout is
        OperandLayout.U16 or
        OperandLayout.U16U16 or
        OperandLayout.U16U16U16 or
        OperandLayout.U16I32 or
        OperandLayout.U16U8 or
        OperandLayout.U16U32 or
        OperandLayout.U16U16U32U32 or
        OperandLayout.U16U16U32 or
        OperandLayout.U16U16U16U32 or
        OperandLayout.U16I64;

    private static bool ReadsSecondU16(OperandLayout layout) => layout is
        OperandLayout.U16U16 or
        OperandLayout.U16U16U16 or
        OperandLayout.U16U16U32U32 or
        OperandLayout.U16U16U32 or
        OperandLayout.U16U16U16U32;

    private static int InstructionSize(OperandLayout layout) => layout switch
    {
        OperandLayout.None => 1,
        OperandLayout.U16 => 3,
        OperandLayout.U16U16 => 5,
        OperandLayout.U16U16U16 => 7,
        OperandLayout.U16I32 => 7,
        OperandLayout.U16U8 => 4,
        OperandLayout.U16U32 => 7,
        OperandLayout.I32 => 5,
        OperandLayout.U16U16U32 => 9,
        OperandLayout.U16U16U32U32 => 13,
        OperandLayout.U16U16U16U32 => 11,
        OperandLayout.U16I64 => 11,
        _ => throw new InvalidOperationException($"Unknown operand layout {layout}.")
    };

    // Tests name the tools as Windows spells them; elsewhere they have no suffix.
    internal static string VmToolFileName(string fileName) =>
        OperatingSystem.IsWindows() || !fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? fileName
            : fileName[..^".exe".Length];

    internal static string LocateVmTool(string fileName)
    {
        fileName = VmToolFileName(fileName);
        if (string.Equals(fileName, VmToolFileName("caldril-run.exe"), StringComparison.OrdinalIgnoreCase) &&
            Environment.GetEnvironmentVariable("CALDRIL_RUN_PATH") is { Length: > 0 } overridePath)
        {
            var resolved = Path.GetFullPath(overridePath);
            // CMP-CONFORM-004: an explicit runtime path selects that executable.
            if (!File.Exists(resolved))
                throw new FileNotFoundException("CALDRIL_RUN_PATH does not name an executable file.", resolved);
            return resolved;
        }

        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var current = new DirectoryInfo(Path.GetFullPath(start));
            while (current is not null)
            {
                if (Directory.Exists(Path.Combine(current.FullName, "components", "caldril-compiler")) &&
                    Directory.Exists(Path.Combine(current.FullName, "spec")) &&
                    Directory.Exists(Path.Combine(current.FullName, "components", "caldril-vm")))
                {
                    if (Caldril.Tests.VmTools.Find(current.FullName, fileName) is { } found)
                        return found;
                }
                current = current.Parent;
            }
        }

        throw new FileNotFoundException(Caldril.Tests.VmTools.Missing(fileName));
    }

    internal static Task<ToolRun> RunToolAsync(
        string toolPath,
        string modulePath,
        params string[] toolArguments) => RunToolAsync(toolPath, modulePath, true, toolArguments);

    internal static Task<ToolRun> RunToolAsync(
        string toolPath, string modulePath, bool grantDefaultServices, params string[] toolArguments) =>
        RunToolAsync(toolPath, modulePath, grantDefaultServices, budgeted: true, toolArguments);

    internal static async Task<ToolRun> RunToolAsync(
        string toolPath, string modulePath, bool grantDefaultServices, bool budgeted, params string[] toolArguments)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = toolPath,
            WorkingDirectory = Path.GetDirectoryName(modulePath)!,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add(modulePath);
        const string instructionBudget = "1000000000";
        var limitInstructions = budgeted && Path.GetFileNameWithoutExtension(toolPath) == "caldril-run";
        if (limitInstructions)
        {
            // The corpus-sized limit also bounds runaway code here. Precede any explicit
            // test options and the "--" that hands the remaining arguments to the program.
            startInfo.ArgumentList.Add("--max-instructions");
            startInfo.ArgumentList.Add(instructionBudget);
        }
        // The command-line host grants nothing until --allow names a service
        // (VM-CAP-001). A test about grants passes its own; every other test
        // runs with full authority. The flags have to precede "--", which
        // hands the rest to the program.
        var grantAll = grantDefaultServices && Path.GetFileNameWithoutExtension(toolPath) is "caldril-run" or "caldril-trace" &&
            !toolArguments.Contains("--allow");
        foreach (var argument in toolArguments)
        {
            if (grantAll && argument == "--")
            {
                startInfo.ArgumentList.Add("--allow");
                startInfo.ArgumentList.Add("all");
                grantAll = false;
            }
            startInfo.ArgumentList.Add(argument);
        }
        if (grantAll)
        {
            startInfo.ArgumentList.Add("--allow");
            startInfo.ArgumentList.Add("all");
        }

        using var process = Process.Start(startInfo) ??
            throw new InvalidOperationException($"Could not start '{toolPath}'.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var timeout = HangBackstop.Start();
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // The process exited between the state check and termination request.
            }
            await process.WaitForExitAsync().ConfigureAwait(false);
            throw new Xunit.Sdk.XunitException(
                $"Tool '{Path.GetFileName(toolPath)}' did not exit within {HangBackstop.Text}." +
                $"{Environment.NewLine}stdout:{Environment.NewLine}{await output.ConfigureAwait(false)}" +
                $"{Environment.NewLine}stderr:{Environment.NewLine}{await error.ConfigureAwait(false)}");
        }
        var stderr = await error.ConfigureAwait(false);
        if (limitInstructions && process.ExitCode == 3)
        {
            // Some programs legitimately return 3 and their tests assert only the exit value.
            var exhausted = $"instruction budget {instructionBudget} exhausted at {instructionBudget}{Environment.NewLine}";
            Assert.False(stderr == exhausted || stderr.EndsWith(Environment.NewLine + exhausted, StringComparison.Ordinal), stderr);
        }
        var stdout = await output.ConfigureAwait(false);
        return new ToolRun(process.ExitCode, stdout, stderr);
    }

    internal sealed record ToolRun(int ExitCode, string StandardOutput, string StandardError);

    internal readonly record struct DecodedOpcode(OpCode OpCode, ushort A, ushort B);

    internal sealed class TemporaryDirectory : IDisposable
    {
        internal TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"caldril-compiler-e2e-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        internal string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, recursive: true);
        }
    }
}
