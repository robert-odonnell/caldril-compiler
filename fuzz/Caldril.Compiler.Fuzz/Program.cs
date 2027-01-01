// Deterministic mutation targets adapted from the 2026-11-23 review helper.
// Each case runs in a disposable process: stack/OOM faults and hangs are findings.
using System.Diagnostics;
using System.Reflection;
using System.Text;
using Caldril.Modules;
using Caldril.TypeScript.Frontend;

var root = Path.GetFullPath(args[0]);
// spec: CMP-HIL-001(1,5). A missing toolchain is a setup error, never a refused case.
var level = args.Length > (args[1] == "case" ? 4 : 5) ? int.Parse(args[^1], System.Globalization.CultureInfo.InvariantCulture) : 4;
ArgumentOutOfRangeException.ThrowIfLessThan(level, 2);
ArgumentOutOfRangeException.ThrowIfGreaterThan(level, 4);
if (args[1] == "case")
{
    var bin = Path.GetFullPath(Path.Combine(root, "..", "..", "bin"));
    var compiler = args[2] == "source" ? new TypeScriptLevel(level, Path.Combine(bin, "typescript")) : null;
    var runtime = compiler == null ? null : TypeScriptLibrary.Load(Path.Combine(bin, "std", Caldril.TypeScript.Runtime.RuntimeModule.FileName));
    try
    {
        var bytes = File.ReadAllBytes(args[3]);
        if (args[2] == "module")
            ModuleReader.Read(bytes);
        else
        {
            var source = TypeScriptSourceFile.FromBytes("current.ts", bytes);
            compiler!.Compile(new("fuzz", [source], source.Path, []) { RuntimeLibrary = runtime }, metadataOnly: true);
        }
    }
    // Refused input: a malformed module, or a source that is not UTF-8.
    catch (Exception refused) when (refused is InvalidDataException or DecoderFallbackException) { }
    return 0;
}
var target = args[1];
var iterations = int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture);
var random = new Random(int.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture));
var output = Path.GetFullPath(args[4]);
if (target is not ("source" or "module") || iterations < 1) throw new ArgumentException("Expected source|module and a positive iteration count.");
Directory.CreateDirectory(output);
// Isolate each run's working files and keep only failures after success.
var work = Path.Combine(output, Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(work);
var tests = Path.Combine(root, "tests", "Caldril.Compiler.Tests");
var fixtures = Path.Combine(tests, "Fixtures", "Security");
var seeds = Directory.GetFiles(fixtures, target == "source" ? "*.ts" : "*.rmod").Order(StringComparer.Ordinal).Select(File.ReadAllBytes).ToList();
seeds.Add(target == "source" ? Encoding.UTF8.GetBytes("export function f(x: number): number { return x + 1; }") : File.ReadAllBytes(Path.Combine(tests, "Programs", "Std.rmod")));
for (var iteration = 0; iteration < iterations; iteration++)
{
    var data = (byte[])seeds[random.Next(seeds.Count)].Clone();
    for (var mutation = 0; mutation < 1 + random.Next(4); mutation++)
    {
        var position = random.Next(data.Length);
        data[position] = random.Next(3) switch { 0 => (byte)(data[position] ^ (1 << random.Next(8))), 1 => (byte)0xff, _ => (byte)random.Next(256) };
    }
    if (random.Next(20) == 0) data = data[..random.Next(data.Length)];
    var input = Path.Combine(work, target == "source" ? "current.ts" : "current.rmod");
    File.WriteAllBytes(input, data);
    var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
    foreach (var arg in new[] { Assembly.GetExecutingAssembly().Location, root, "case", target, input, level.ToString(System.Globalization.CultureInfo.InvariantCulture) }) start.ArgumentList.Add(arg);
    start.Environment["DOTNET_GCHeapHardLimit"] = "0x20000000";
    start.Environment["COMPlus_DbgEnableMiniDump"] = "0";
    using var child = Process.Start(start)!;
    // Drain both pipes without retaining traces or printing input contents.
    var stdout = child.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
    var stderr = child.StandardError.BaseStream.CopyToAsync(Stream.Null);
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    var timedOut = false;
    try { await child.WaitForExitAsync(timeout.Token); }
    catch (OperationCanceledException) { timedOut = true; child.Kill(entireProcessTree: true); await child.WaitForExitAsync(); }
    await Task.WhenAll(stdout, stderr);
    if (timedOut || child.ExitCode != 0)
    {
        var saved = Path.Combine(output, $"failure-{target}-{args[3]}-{iteration}" + Path.GetExtension(input));
        File.Copy(input, saved, overwrite: true);
        Console.WriteLine($"FAIL target={target} seed={args[3]} iteration={iteration} timeout={timedOut} exit={child.ExitCode}; saved {saved}");
        return 1;
    }
}
Directory.Delete(work, recursive: true);
Console.WriteLine($"PASS target={target} seed={args[3]} iterations={iterations}");
return 0;
