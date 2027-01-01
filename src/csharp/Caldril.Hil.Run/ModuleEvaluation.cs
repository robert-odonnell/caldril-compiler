namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    // A cycle has one result for importers outside it. Inside, each module
    // waits for its own earlier asynchronous dependencies.
    private sealed class Evaluation(Module module, int index)
    {
        internal Module Module => module;
        internal int Index { get; } = index;
        internal int Ancestor = index, Pending, Order;
        internal Evaluation? Root;
        internal Completion? Result;
        internal readonly List<Evaluation> Parents = [];
        internal readonly List<TaskCompletionSource<Completion>> Waiting = [];
    }

    private Dictionary<string, Evaluation> evaluations => realm.Evaluations;
    private int evaluationOrder;

    private Task<Completion> LoadModule(string file)
    {
        if (!evaluations.TryGetValue(file, out var entry))
        {
            if (Refused(file, []) is { } fault)
                return Task.FromResult(Failure(new(Error("SyntaxError", fault.Message), fault.At)));
            Stack<Evaluation> stack = [];
            try { entry = VisitModule(file, stack); }
            catch (Thrown error)
            {
                var failed = Failure(error);
                foreach (var item in stack)
                {
                    item.Root = item;
                    item.Result = failed;
                }
                return Task.FromResult(failed);
            }
        }
        var root = entry.Root ?? entry;
        if (root.Result is { } result) return Task.FromResult(result);
        // One continuation per task keeps the observers on the interpreter thread.
        TaskCompletionSource<Completion> waiting = new();
        root.Waiting.Add(waiting);
        return waiting.Task;
    }

    private Evaluation VisitModule(string file, Stack<Evaluation> stack)
    {
        if (evaluations.TryGetValue(file, out var known)) return known;
        if (!files.TryGetValue(file, out var module)) throw new Stop("Not run: missing module " + file);
        Enter();
        loading.Add(file);
        try
        {
            var entry = evaluations[file] = new(module, evaluations.Count);
            stack.Push(entry);
            if (module.IsScript) Link(module);
            foreach (var dependency in Dependencies(module))
            {
                var other = VisitModule(dependency, stack);
                if (other.Root == null) entry.Ancestor = Math.Min(entry.Ancestor, other.Ancestor);
                else other = other.Root;
                if (other.Result is { } end) end.Unwrap();
                else if (other.Order != 0)
                {
                    entry.Pending++;
                    other.Parents.Add(entry);
                }
            }
            if (entry.Pending == 0 && StartModule(entry) is { } result)
            {
                result.Unwrap();
                entry.Result = result;
            }
            else entry.Order = ++evaluationOrder;
            if (entry.Index == entry.Ancestor)
            {
                Evaluation member;
                do
                {
                    member = stack.Pop();
                    member.Root = entry;
                } while (member != entry);
            }
            return entry;
        }
        finally { depth--; loading.Remove(file); }
    }

    private Completion? StartModule(Evaluation entry)
    {
        var task = ExecuteModule(entry.Module);
        if (task.IsCompleted && !entry.Module.Start.IsAsync) return task.GetAwaiter().GetResult();
        Watch(Finish());
        return null;

        async Task Finish()
        {
            var result = await task;
            jobs.Enqueue(Job(() => FinishModule(entry, result)));
        }
    }

    private void FinishModule(Evaluation entry, Completion result)
    {
        PriorityQueue<Evaluation, int> ready = new();
        void SetResult(Evaluation module, Completion end)
        {
            module.Result = end;
            foreach (var parent in module.Parents)
                if (end.Throws || --parent.Pending == 0) ready.Enqueue(parent, parent.Order);
            foreach (var waiting in module.Waiting) waiting.SetResult(end);
            module.Waiting.Clear();
        }
        if (entry.Result != null) return;
        SetResult(entry, result);
        while (ready.TryDequeue(out var next, out _))
        {
            if (next.Result != null) continue;
            if (result.Throws) SetResult(next, result);
            else if (StartModule(next) is { } end)
            {
                if (end.Throws) FinishModule(next, end);
                else SetResult(next, end);
            }
        }
    }
}
