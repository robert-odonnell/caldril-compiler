using System.Runtime.CompilerServices;

namespace Caldril.Core;

// CMP-DRIVER-008(4): parsing through serialization is synchronous and runs on the calling
// thread. Its allocation counter excludes all other concurrent compilations and hosts.
// CMP-DRIVER-008(3): the budget counts the bytes allocated in total, not the live heap. That
// bounds the work as well as the memory, gives the same answer for the same input, and is
// the compilation's own: the live heap is the whole process's, and moves with collections.
internal sealed class CompilationBudget : IDisposable
{
    [ThreadStatic]
    private static CompilationBudget? current;

    private readonly CompilationBudget? previous = current;
    private readonly long start = GC.GetAllocatedBytesForCurrentThread();
    private readonly long maximum;
    private readonly CancellationToken token;

    internal CompilationBudget(long maximum, CancellationToken token)
    {
        this.maximum = maximum;
        this.token = token;
        current = this;
    }

    public void Dispose() => current = previous;

    internal static bool IsActive => current is not null;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Checkpoint() => current?.Check();

    private void Check()
    {
        token.ThrowIfCancellationRequested();
        if (GC.GetAllocatedBytesForCurrentThread() - start > maximum)
            throw new CompilationAllocationLimitException($"Compilation exceeds the allocation budget of {maximum} bytes, counted as the total it allocated.");
    }

    internal static bool IsAbort(Exception error)
    {
        for (Exception? cause = error; cause is not null; cause = cause.InnerException)
            if (cause is OperationCanceledException or CompilationAllocationLimitException)
                return true;
        return false;
    }
}

internal sealed class CompilationAllocationLimitException(string message) : Exception(message);
