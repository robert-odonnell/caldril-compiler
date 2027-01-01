namespace Caldril.Tests;

// The VM's tools that the tests run (CMP-CONFORM-004(1)): the Release build, because the Debug build's
// assertions belong to the VM's own tests and make a program several times slower. A Release build that lacks a tool
// or is older than the Debug one is not used: the Debug one runs instead and the run says so, so that a VM change
// built only in Debug is never tested against an older VM.
internal static class VmTools
{
    private const string BuildCommand = "rl run vm.build -- --config release --tools";

    internal static readonly string[] Names = OperatingSystem.IsWindows()
        ? ["caldril-run.exe", "caldril-trace.exe", "caldril-debug.exe", "caldril-disassemble.exe", "caldril_host.dll", "rill_host_conformance.exe", "rill_package_native_probe.exe"]
        : ["caldril-run", "caldril-trace", "caldril-debug", "caldril-disassemble", "libcaldril_host.so", "rill_host_conformance", "rill_package_native_probe"];

    // The directory of the tools below a caldril-system root, and what to tell someone who gets the slow ones.
    internal static (string Directory, string? Notice) Choose(string root)
    {
        var build = Path.Combine(root, "components", "caldril-vm", "out", "build", OperatingSystem.IsWindows() ? "windows-msvc" : "linux-gcc");
        var (release, debug) = (Path.Combine(build, "Release"), Path.Combine(build, "Debug"));
        static DateTime Newest(string directory) => Names.Select(name => new FileInfo(Path.Combine(directory, name)))
            .Where(static file => file.Exists).Select(static file => file.LastWriteTimeUtc).DefaultIfEmpty(DateTime.MinValue).Max();
        if (!File.Exists(Path.Combine(debug, Names[0])))
            return (release, null);
        if (!Names.All(name => File.Exists(Path.Combine(release, name))))
            return (debug, $"The VM's tools have no complete Release build: these tests run on the slow Debug VM. Build it with: {BuildCommand}");
        return Newest(release) >= Newest(debug) ? (release, null)
            : (debug, $"The VM's Release tools are older than the Debug ones: these tests run on the slow Debug VM. Build them with: {BuildCommand}");
    }

    // The tool below a caldril-system root, or null when it was not built.
    internal static string? Find(string root, string name) =>
        Path.Combine(Choose(root).Directory, name) is var path && File.Exists(path) ? path : null;

    internal static string Missing(string name) => $"The VM tool '{name}' was not found. Build it with: {BuildCommand}";
}
