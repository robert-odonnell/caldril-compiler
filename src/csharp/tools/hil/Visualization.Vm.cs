using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Caldril.Modules;

namespace Caldril.Tools.Hil;

internal static partial class Visualization
{
    // spec: VM-DIAG-001. A separate process owns the machine. A compiler
    // recording never runs user code unless --execute or --live is requested.
    internal sealed record Observation(string Tool, int Limit, string? Function, int GcEvery = 0, string? Live = null)
    {
        // spec: VM-DIAG-009(4). Live commands stay in the existing debugger.
        // The exported page remains entirely offline.
        internal int Debug(Caldril.TypeScript.Frontend.TypeScriptCompilation compilation, string root)
        {
            var dir = Directory.CreateTempSubdirectory("caldril-live-");
            try
            {
                var input = Path.Combine(dir.FullName, "program.rmod");
                var bytes = ModuleContentDigest.Serialize(compilation.Image!);
                File.WriteAllBytes(input, bytes);
                if (compilation.DebugNames is { } names)
                    File.WriteAllText(Path.ChangeExtension(input, ".rdbg"), names.Render(bytes));
                var start = new ProcessStartInfo(Path.GetFullPath(Live!))
                {
                    UseShellExecute = false,
                    ArgumentList = { input, "--source-path", root, "--allow", "console:write", "--seed", "1" },
                };
                using var child = Process.Start(start) ?? throw new InvalidDataException("Could not start caldril-debug.");
                child.WaitForExit();
                return child.ExitCode;
            }
            catch (Win32Exception ex) { throw new InvalidDataException("Cannot start caldril-debug. " + ex.Message, ex); }
            finally { dir.Delete(true); }
        }

        internal JsonElement Read(ModuleImage image)
        {
            var dir = Directory.CreateTempSubdirectory("caldril-observe-");
            try
            {
                var input = Path.Combine(dir.FullName, "program.rmod");
                var output = Path.Combine(dir.FullName, "observation.json");
                File.WriteAllBytes(input, ModuleContentDigest.Serialize(image));
                var start = new ProcessStartInfo(Path.GetFullPath(Tool))
                {
                    UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = dir.FullName,
                    ArgumentList = { input, output, Limit.ToString(CultureInfo.InvariantCulture) },
                };
                if (Function != null || GcEvery != 0) start.ArgumentList.Add(Function ?? "");
                if (GcEvery != 0) start.ArgumentList.Add(GcEvery.ToString(CultureInfo.InvariantCulture));
                using var child = Process.Start(start) ?? throw new InvalidDataException("Could not start caldril-observe.");
                if (!child.WaitForExit(90000))
                {
                    child.Kill(entireProcessTree: true);
                    child.WaitForExit();
                    throw new InvalidDataException("VM capture exceeded 90 seconds.");
                }
                if (child.ExitCode != 0 || !File.Exists(output))
                    throw new InvalidDataException($"VM recorder exited with code {child.ExitCode}.");
                if (new FileInfo(output).Length > 64 * 1024 * 1024)
                    throw new InvalidDataException("VM recording exceeds 64 MiB.");
                // A bounded string preview may end part way through a UTF-8 character.
                var result = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(output, Encoding.UTF8));
                _ = result.GetProperty("functions").GetArrayLength();
                return result;
            }
            catch (Exception e) when (e is Win32Exception or JsonException or KeyNotFoundException or InvalidOperationException)
            {
                throw new InvalidDataException("Cannot read the VM recording. " + e.Message, e);
            }
            finally { dir.Delete(true); }
        }
    }
}
