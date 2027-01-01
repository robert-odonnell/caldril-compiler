using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace Caldril.Embedding;

// The layout and values are shared with caldril_compiler.h.
internal enum Status { Ok, Invalid, Refused, Limit, Internal, Cancelled, Timeout, Busy }

[StructLayout(LayoutKind.Sequential)]
internal struct CompileOptions
{
    internal uint Size;
    internal int Level;
    internal int Script;
    internal uint TimeoutMilliseconds;
    internal long MaxAllocatedBytes;
    internal nint Cancellation;
}

internal static unsafe class Exports
{
    private static readonly UTF8Encoding Utf8 = new(false, true);

    // Back-pressure applies to all callers of this compiler image, including native
    // clients. Do not accumulate an unbounded set of pinned inputs waiting to compile.
    private static readonly SemaphoreSlim Capacity = new(16, 16);
    private static readonly SemaphoreSlim Compilers = new(2, 2);

    [UnmanagedCallersOnly(EntryPoint = "caldril_compiler_abi", CallConvs = [typeof(CallConvCdecl)])]
    internal static uint Abi() => 0x0001_0000;

    [UnmanagedCallersOnly(EntryPoint = "caldril_compiler_warm", CallConvs = [typeof(CallConvCdecl)])]
    internal static Status Warm()
    {
        try { Compiler.Initialize(); return Status.Ok; }
        catch (Exception) { return Status.Internal; }
    }

    [UnmanagedCallersOnly(EntryPoint = "caldril_cancel_create", CallConvs = [typeof(CallConvCdecl)])]
    internal static nint Create()
    {
        try { return GCHandle.ToIntPtr(GCHandle.Alloc(new CancellationTokenSource())); }
        catch (Exception) { return 0; }
    }

    private static CancellationTokenSource Source(nint handle) =>
        (CancellationTokenSource)GCHandle.FromIntPtr(handle).Target!;

    [UnmanagedCallersOnly(EntryPoint = "caldril_cancel_requested", CallConvs = [typeof(CallConvCdecl)])]
    internal static int Requested(nint handle)
    {
        try { return handle != 0 && Source(handle).IsCancellationRequested ? 1 : 0; }
        catch (Exception) { return 1; }
    }

    [UnmanagedCallersOnly(EntryPoint = "caldril_cancel_request", CallConvs = [typeof(CallConvCdecl)])]
    internal static Status Cancel(nint handle)
    {
        if (handle == 0)
            return Status.Invalid;
        try { Source(handle).Cancel(); return Status.Ok; }
        catch (Exception) { return Status.Internal; }
    }

    [UnmanagedCallersOnly(EntryPoint = "caldril_cancel_free", CallConvs = [typeof(CallConvCdecl)])]
    internal static void Destroy(nint handle)
    {
        if (handle == 0)
            return;
        try
        {
            var reference = GCHandle.FromIntPtr(handle);
            Source(handle).Dispose();
            reference.Free();
        }
        catch (Exception) { /* No exception can cross this boundary. */ }
    }

    // Each admitted request establishes its deadline before waiting for a compiler.
    // A cancelled call never publishes a partially compiled image.
    [UnmanagedCallersOnly(EntryPoint = "caldril_compile_utf8", CallConvs = [typeof(CallConvCdecl)])]
    internal static Status Compile(byte* source, nuint length, byte* bindings, nuint bindingsLength,
        CompileOptions* options, byte** output, nuint* count)
    {
        if (output == null || count == null)
            return Status.Invalid;
        *output = null;
        *count = 0;
        if (source == null || length == 0 || (bindingsLength != 0 && bindings == null) ||
            options == null || options->Size < sizeof(CompileOptions) || options->Level is < 2 or > 4 ||
            options->Script is < 0 or > 1 || options->TimeoutMilliseconds is 0 or > int.MaxValue ||
            options->MaxAllocatedBytes <= 0)
            return Status.Invalid;
        if (length > Compiler.MaxSourceBytes || bindingsLength > Compiler.MaxBindingsBytes)
            return Status.Limit;
        try
        {
            if (!Capacity.Wait(0))
                return Status.Busy;
            try { return Build(source, length, bindings, bindingsLength, *options, output, count); }
            finally { Capacity.Release(); }
        }
        catch (DecoderFallbackException) { return Status.Invalid; }
        catch (Exception) { return Status.Internal; }
    }

    private static Status Build(byte* source, nuint length, byte* bindings, nuint bindingsLength,
        CompileOptions options, byte** output, nuint* count)
    {
        var cancel = options.Cancellation == 0 ? default : Source(options.Cancellation).Token;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter((int)options.TimeoutMilliseconds);
        try
        {
            Compilers.Wait(timeout.Token);
            try
            {
                var (status, bytes) = Compiler.Compile(Utf8.GetString(new ReadOnlySpan<byte>(source, (int)length)),
                    Utf8.GetString(new ReadOnlySpan<byte>(bindings, (int)bindingsLength)), options.Level,
                    options.Script != 0, options.MaxAllocatedBytes, timeout.Token);
                timeout.Token.ThrowIfCancellationRequested();
                var copy = (byte*)NativeMemory.Alloc((nuint)bytes.Length);
                bytes.Span.CopyTo(new Span<byte>(copy, bytes.Length));
                *output = copy;
                *count = (nuint)bytes.Length;
                return status;
            }
            finally { Compilers.Release(); }
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            return cancel.IsCancellationRequested ? Status.Cancelled : Status.Timeout;
        }
    }

    [UnmanagedCallersOnly(EntryPoint = "caldril_compiler_free", CallConvs = [typeof(CallConvCdecl)])]
    internal static void Release(void* pointer) => NativeMemory.Free(pointer);
}
