using Caldril.Core;
using Caldril.Hil;
using Caldril.TypeScript.Runtime;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilLink
{
    internal HashSet<Function> VerifiedFunctions { get; } = [];

    // A decoded, checked runtime belongs to the immutable library snapshot.
    // All per-program tables, capture choices and lowered code stay local.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TypeScriptLibrary, HilLink> runtimes = new();

    private static HilLink RuntimeLink(TypeScriptLibrary runtime)
    {
        var link = new HilLink();
        Load(link, runtime, "");
        var unit = link.Runtime!;
        foreach (var binding in unit.Definitions.Values.OfType<Operand.Named>())
            binding.Variable.IsCaptured = true;
        return link;
    }

    // spec: CMP-SOURCE-005(1,5,6,7). Resolve the complete set first. A
    // dependency's object table must exist before decoding a reference to it.
    internal static HilLink Create(TypeScriptLibrary runtime, IEnumerable<TypeScriptLibrary> references, string? client = null)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        if (runtime.Name != RuntimeModule.Identity || runtime.Header.Runtime.Length != 0 ||
            runtime.Header.Dependencies.Count != 0)
            throw new InvalidDataException($"Expected the self-contained toolchain library '{RuntimeModule.Identity}'.");
        var objects = new Dictionary<string, TypeScriptLibrary>(StringComparer.Ordinal);
        foreach (var reference in references)
        {
            ArgumentNullException.ThrowIfNull(reference);
            if (reference.Name == RuntimeModule.Identity || reference.Name == client)
                throw new InvalidDataException($"Duplicate or reserved module identity '{reference.Name}'.");
            if (!objects.TryAdd(reference.Name, reference) && objects[reference.Name].Digest != reference.Digest)
                throw new InvalidDataException($"Two different libraries have the identity '{reference.Name}'. Rebuild the libraries.");
        }
        var link = new HilLink();
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        // spec: CMP-SOURCE-005(6). The project being compiled is the
        // root of this traversal even though it has no object file yet.
        if (client != null) visiting.Add(client);
        CompilationBudget.Checkpoint();
        var verified = runtimes.GetValue(runtime, RuntimeLink);
        link.Libraries.Add(verified.Runtime!);
        link.Pins.Add(runtime.Name, runtime.Digest);
        link.Rows.Add(runtime.Name, verified.Rows[runtime.Name]);
        foreach (var (row, slot) in verified.Foreign) link.Foreign.Add(row, slot);
        link.VerifiedFunctions.UnionWith(verified.VerifiedFunctions);
        foreach (var library in objects.Values.OrderBy(item => item.Name, StringComparer.Ordinal)) Visit(library);
        return link;

        void Visit(TypeScriptLibrary library)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (link.Pins.ContainsKey(library.Name)) return;
            visiting.Add(library.Name);
            foreach (var (name, digest) in library.Header.Dependencies)
            {
                if (visiting.Contains(name))
                    throw new InvalidDataException($"Cyclic HIL dependency on '{name}' through '{library.Name}'.");
                if (!objects.TryGetValue(name, out var dependency))
                    throw new InvalidDataException($"Missing reference '{name}' required by '{library.Name}'.");
                if (dependency.Digest != digest)
                    throw new InvalidDataException($"Conflicting HIL dependency '{name}'. Rebuild '{library.Name}'.");
                Visit(dependency);
            }
            Load(link, library, runtime.Digest);
            visiting.Remove(library.Name);
        }
    }

    private static void Load(HilLink link, TypeScriptLibrary library, string pin)
    {
        CompilationBudget.Checkpoint();
        try
        {
            HilObject.Load(link, library.Header, pin);
        }
        catch (Exception error) when (error is not OutOfMemoryException && !CompilationBudget.IsAbort(error))
        {
            throw new InvalidDataException($"Cannot link '{library.Name}'. Rebuild the library. {error.Message}", error);
        }
    }
}
