using System.Collections.Concurrent;

namespace Caldril.Rmod.FragmentTests;

// Loads many small modules in the VM, a process each and several at once.
internal static class VmRefusals
{
    // Adds to `wrong` each module that the VM refused when it should load, or did not refuse.
    internal static async Task CheckAsync(IReadOnlyCollection<(string Name, byte[] Module, bool Loads)> modules, ConcurrentBag<string> wrong)
    {
        var directory = Directory.CreateTempSubdirectory("caldril-refusals-").FullName;
        try
        {
            await Parallel.ForEachAsync(modules.Index(), async (item, cancellation) =>
            {
                var (index, (name, module, loads)) = item;
                var path = Path.Combine(directory, $"{index}.rmod");
                await File.WriteAllBytesAsync(path, module, cancellation);
                var run = await VmRunner.RunAsync(path, cancellationToken: cancellation);
                if (run.Outcome != (loads ? VmRunOutcome.Success : VmRunOutcome.Error))
                    wrong.Add($"{name}: the VM {(loads ? "does not run" : "accepts")} it: {run.Outcome} {run.StandardError.Trim()}");
            });
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
