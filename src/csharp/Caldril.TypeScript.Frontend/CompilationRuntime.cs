using System.Runtime.CompilerServices;
using Caldril.Core;
using ClrRuntimeHelpers = System.Runtime.CompilerServices.RuntimeHelpers;

namespace Caldril.TypeScript.Frontend;

// The frontend probes its stack at recursive and per-node entry points. Probe the
// compilation budget at the same points, including speculation and type relations.
internal static class CompilationRuntime
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void EnsureSufficientExecutionStack()
    {
        CompilationBudget.Checkpoint();
        ClrRuntimeHelpers.EnsureSufficientExecutionStack();
    }

    internal static bool TryEnsureSufficientExecutionStack()
    {
        CompilationBudget.Checkpoint();
        return ClrRuntimeHelpers.TryEnsureSufficientExecutionStack();
    }
}
