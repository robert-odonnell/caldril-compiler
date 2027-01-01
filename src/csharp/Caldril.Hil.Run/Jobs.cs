namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private readonly Queue<Action> jobs = [];
    private readonly PriorityQueue<Action, (double Time, long Order)> timers = new();
    private readonly HashSet<double> activeTimers = [];
    private double now;
    private long order;

    // spec: CMP-HIL-027(3)
    private void Drain()
    {
        while (true)
        {
            Tick();
            if (pendingWaits.Count > 0) FinishWaits(false);
            if (jobs.TryDequeue(out var job)) job();
            else if (FinishTurn()) continue;
            else if (timers.TryDequeue(out var timer, out var due))
            {
                now = due.Time;
                timer();
            }
            else if (!FinishWaits()) return;
        }
    }

    private void Jobs()
    {
        Fn(global, "queueMicrotask", 1, (_, a) =>
        {
            if (!Callable(Arg(a))) throw Fail("Expected a callback");
            jobs.Enqueue(() => Call(a[0], U));
            return U;
        });
        foreach (string name in new[] { "Timeout", "Interval" })
        {
            Fn(global, "set" + name, 1, (_, a) =>
            {
                if (!Callable(Arg(a))) throw Fail("Expected a callback");
                // spec: TS-TIMER-001(9), TS-TIMER-001(11). Reject before
                // allocating a handle. An absent delay means zero.
                var delay = Arg(a, 1) == U ? 0 : Num(a[1]);
                if (double.IsNaN(delay)) throw Fail("A timer's delay is NaN.", "RangeError");
                if (delay >= 2147483648) throw Fail("A timer's delay is at most 2147483647 milliseconds.", "RangeError");
                // Time goes on by one at least, so that an interval of 0 does not keep all others from their turn.
                delay = delay >= 1 ? Math.Truncate(delay) : 1;
                double id = ++order;
                activeTimers.Add(id);
                void Schedule() => timers.Enqueue(() =>
                {
                    if (!activeTimers.Contains(id)) return;
                    Call(a[0], global, [.. a.Skip(2)]);
                    if (name == "Interval" && activeTimers.Contains(id)) Schedule();
                    else activeTimers.Remove(id);
                }, (now + delay, ++order));
                Schedule();
                return id;
            });
            Fn(global, "clear" + name, 1, (_, a) => { activeTimers.Remove(Num(Arg(a))); return U; });
        }
    }
}
