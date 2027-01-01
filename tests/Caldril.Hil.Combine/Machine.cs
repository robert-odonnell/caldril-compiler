using System.Text;
using Caldril.Hosting;
using Caldril.Hosting.Services;

namespace Caldril.Hil.Combine;

internal sealed class Machine : IConsoleService
{
    private readonly StringBuilder output = new();

    // spec: CMP-HIL-028(5)
    internal Observation Run(byte[] image, bool smallHeap)
    {
        using var machine = RillMachine.Create();
        if (smallHeap) machine.SetBudget(RillBudget.Default with { MaxHeapBytes = 262144 });
        machine.LoadModule(image);
        machine.SelectEntry();
        var console = new ConsoleServiceDispatcher(this);
        machine.RegisterService(console);
        machine.GrantRoot(console);
        machine.SeedRandom(1);
        var exit = machine.Run(new RillRunLimits { Deadline = TimeSpan.FromSeconds(2) });
        if (exit.Status == RillExitStatus.Returned) return new("returned", "", output.ToString());
        // Keep guards with the same trap code distinct during reduction.
        var reason = exit.Message;
        var location = reason.IndexOf(": ", StringComparison.Ordinal);
        if (location >= 0 && reason.AsSpan(0, location).Contains(".ts:", StringComparison.Ordinal))
            reason = reason[(location + 2)..];
        return new("trap", exit.TrapName + " " + reason, output + exit.Message);
    }

    public ValueTask WriteAsync(string text, CancellationToken cancellationToken)
    {
        output.Append(text);
        return ValueTask.CompletedTask;
    }

    public ValueTask WriteLineAsync(string text, CancellationToken cancellationToken)
    {
        output.AppendLine(text);
        return ValueTask.CompletedTask;
    }

    public ValueTask WriteErrorLineAsync(string text, CancellationToken cancellationToken) => WriteLineAsync(text, cancellationToken);
    public ValueTask WriteByteAsync(int value, CancellationToken cancellationToken) => throw new NotSupportedException();
    public ValueTask<string> ReadLineAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    public ValueTask<int> CanReadAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    public ValueTask<int> TryReadCharAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
}
