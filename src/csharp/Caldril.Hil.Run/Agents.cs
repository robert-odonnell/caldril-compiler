using System.Collections.Concurrent;
using System.Diagnostics;

namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private sealed class Mailbox
    {
        internal readonly ConcurrentQueue<(ByteBlock Block, int Id)> Messages = new();
        internal Thread Thread = null!;
    }

    // Only bytes and host messages travel between machines. A worker never calls
    // a function of the sending machine, even when it wakes an async waiter.
    private sealed class AgentGroup
    {
        internal readonly List<Mailbox> Workers = [];
        internal readonly ConcurrentQueue<string> Reports = new();
        internal readonly Dictionary<(ByteBlock, int), List<Waiter>> Waiting = [];
        internal volatile bool Closing;
        internal void Close()
        {
            Closing = true;
            lock (Waiting) Monitor.PulseAll(Waiting);
            foreach (var worker in Workers) worker.Thread.Join();
        }
    }

    private AgentGroup? group;
    private Mailbox? inbox;
    private AgentGroup Group => group ??= new();
    private static double Monotonic => Stopwatch.GetTimestamp() * (1000d / Stopwatch.Frequency);

    private void CheckTime()
    {
        Tick();
        if (clock.Elapsed.TotalSeconds >= Math.Min(60, limits.Seconds)) throw new Stop("Agent time limit");
    }

    private Obj Agents()
    {
        var api = Create();
        Fn(api, "monotonicNow", 0, (_, _) => Monotonic);
        Fn(api, "sleep", 1, (_, args) =>
        {
            double end = Monotonic + Num(Arg(args));
            while (end > Monotonic) { CheckTime(); Thread.Sleep((int)Math.Clamp(end - Monotonic, 1, 10)); }
            return U;
        });
        if (inbox is { } box)
        {
            Fn(api, "receiveBroadcast", 1, (_, args) =>
            {
                if (!Callable(Arg(args))) throw Fail("Expected callback");
                (ByteBlock Block, int Id) message;
                while (!box.Messages.TryDequeue(out message)) { CheckTime(); Thread.Sleep(1); }
                Call(args[0], U, SharedBuffer(message.Block), (double)message.Id);
                return U;
            });
            Fn(api, "report", 1, (_, args) => { Group.Reports.Enqueue(Str(Arg(args))); return U; });
            Fn(api, "leaving", 0, (_, _) => U);
            return api;
        }
        Fn(api, "getReport", 0, (_, _) => Group.Reports.TryDequeue(out var report) ? report : null);
        Fn(api, "broadcast", 2, (_, args) =>
        {
            var block = SharedBlock(Arg(args));
            int id = (int)UInt(Num(Arg(args, 1)));
            foreach (var worker in Group.Workers) worker.Messages.Enqueue((block, id));
            return U;
        });
        Fn(api, "start", 1, (_, args) =>
        {
            var text = Str(Arg(args));
            var compile = Compiler;
            var cluster = Group;
            if (cluster.Workers.Count(w => w.Thread.IsAlive) >= 4) throw new Stop("Agent limit");
            var worker = new Mailbox();
            worker.Thread = new Thread(() =>
            {
                try
                {
                    var code = compile(text, new());
                    var agent = new Machine(code, TextWriter.Null, limits, new(host?.Now, "$262", Compile: compile))
                    {
                        group = cluster, inbox = worker
                    };
                    agent.Run(null);
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    // A failed worker ends independently of the main agent.
                }
            }, 128 << 20) { IsBackground = true };
            cluster.Workers.Add(worker);
            worker.Thread.Start();
            return U;
        });
        return api;
    }
}
