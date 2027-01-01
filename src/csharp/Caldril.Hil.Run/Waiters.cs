namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    // The key is the byte address, even when another agent uses a different view.
    private sealed class Waiter(double deadline)
    {
        internal readonly double Deadline = deadline;
        internal string? Result;
    }

    private readonly List<((ByteBlock, int) Key, Waiter Request, Promise Reply)> pendingWaits = [];

    private object WaitOrNotify(BufferView view, int offset, string op, object?[] args)
    {
        var key = (view.Block, view.Start + offset);
        var lists = Group.Waiting;
        if (op == "notify")
        {
            var n = Arg(args, 2) == U ? double.PositiveInfinity : Math.Truncate(Num(args[2]));
            lock (lists)
            {
                if (!lists.TryGetValue(key, out var queue)) return 0d;
                double notified = 0;
                while (notified < n && queue.Count > 0)
                {
                    var next = queue[0];
                    queue.RemoveAt(0);
                    if (next.Deadline <= Monotonic) next.Result = "timed-out";
                    else { next.Result = "ok"; notified++; }
                }
                if (queue.Count == 0) lists.Remove(key);
                Monitor.PulseAll(lists);
                return notified;
            }
        }

        var expected = Bits(view.Kind, Arg(args, 2));
        double timeout = Num(Arg(args, 3));
        timeout = double.IsNaN(timeout) ? double.PositiveInfinity : Math.Max(0, timeout);
        bool async = op == "waitAsync";
        if (!async && host?.CanBlock == false) throw Fail("Agent cannot block");
        object Result(object value)
        {
            if (!async) return value;
            var pair = Create();
            Data(pair, "async", value is Obj, A.Ordinary);
            Data(pair, "value", value, A.Ordinary);
            return pair;
        }
        lock (lists)
        {
            var current = ReadBytes(view, offset, view.Kind, view.Width, true);
            if (Bits(view.Kind, current) != expected) return Result("not-equal");
            if (timeout == 0) return Result("timed-out");
            var waiter = new Waiter(Monotonic + timeout);
            if (!lists.TryGetValue(key, out var queue)) lists[key] = queue = [];
            queue.Add(waiter);
            if (async)
            {
                var promise = Pending();
                pendingWaits.Add((key, waiter, promise));
                return Result(promise.Object);
            }
            try
            {
                while (waiter.Result == null && waiter.Deadline > Monotonic)
                {
                    CheckTime();
                    Monitor.Wait(lists, (int)Math.Clamp(waiter.Deadline - Monotonic, 1, 10));
                }
                return waiter.Result ?? "timed-out";
            }
            finally { queue.Remove(waiter); }
        }
    }

    // Resolve promises only on the agent that made them. An unbounded async
    // wait on its own does not keep a finished program alive.
    private bool FinishWaits(bool idle = true)
    {
        if (pendingWaits.Count == 0) return false;
        var lists = Group.Waiting;
        lock (lists)
        {
            bool finished = false;
            for (int i = 0; i < pendingWaits.Count;)
            {
                var (key, request, reply) = pendingWaits[i];
                if (request.Result == null && request.Deadline > Monotonic) { i++; continue; }
                if (lists.TryGetValue(key, out var queue)) queue.Remove(request);
                pendingWaits.RemoveAt(i);
                Settle(reply, request.Result ?? "timed-out", false);
                finished = true;
            }
            if (finished || !idle) return finished;
            if (pendingWaits.All(w => double.IsInfinity(w.Request.Deadline)) &&
                inbox == null && !Group.Workers.Any(w => w.Thread.IsAlive)) return false;
            CheckTime();
            Monitor.Wait(lists, 2);
            return true;
        }
    }
}
