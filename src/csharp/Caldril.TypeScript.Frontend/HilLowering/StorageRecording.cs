using Caldril.Backend.Ir;
using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.HilLowering;

// These are typed IR slots, before the back end allocates registers.
// Keep separate passes so a discarded retry never describes the accepted IR.
internal sealed class StorageRecording(IEnumerable<Op> operations)
{
    internal sealed record Slot(string Name, string Location, int? Index, IrType Type);
    // Each lowering owns different indices into these tables. Keep its own
    // descriptors, even for a partial pass that never produced a program.
    internal sealed class Pass(HashSet<Op> selected, IReadOnlyList<IrClass> classes,
        IReadOnlyList<IrConstructedType> applications, IReadOnlyList<IrFunctionType> signatures,
        IReadOnlyList<IrShape> views)
    {
        internal IReadOnlyList<IrClass> Classes => classes;
        internal IReadOnlyList<IrConstructedType> ConstructedTypes => applications;
        internal IReadOnlyList<IrFunctionType> FunctionTypes => signatures;
        internal IReadOnlyList<IrShape> Shapes => views;
        internal bool Complete { get; set; }
        internal HashSet<string> Changes { get; } = [];
        internal HashSet<Op> Conflicts { get; } = [];
        internal void Conflict(Op? op)
        {
            if (op != null && Includes(op)) Conflicts.Add(op);
        }
        internal Dictionary<Op, List<Slot>> Values { get; } = [];
        // The typed IR of each operation, with that of its regions. The reader
        // finds the checks in it, so nothing is recorded where a check is made.
        internal Dictionary<Op, List<object>> Code { get; } = [];
        internal Dictionary<Op, HashSet<string>> Skipped { get; } = [];
        // Each function in the order it was asked for, and the operation that asked.
        internal List<(Function Function, Op? By)> Reached { get; } = [];
        internal void Emits(Op op, IrExpression? result, IEnumerable<IrStatement> statements)
        {
            if (!Code.TryGetValue(op, out var list)) Code.Add(op, list = []);
            if (result != null) list.Add(result);
            list.AddRange(statements);
        }
        internal void Skip(Op? op, string reason)
        {
            if (op == null || !Includes(op)) return;
            if (!Skipped.TryGetValue(op, out var reasons)) Skipped.Add(op, reasons = []);
            reasons.Add(reason);
        }
        internal bool Includes(Op op) => selected.Contains(op);
        internal void Add(Op op, Slot slot)
        {
            if (!Values.TryGetValue(op, out var list)) Values.Add(op, list = []);
            if (!list.Contains(slot)) list.Add(slot);
        }
    }

    private readonly HashSet<Op> selected = [.. operations];
    internal Pass? Accepted { get; private set; }
    internal List<Pass> Passes { get; } = [];
    internal Pass Begin(IReadOnlyList<IrClass> classes, IReadOnlyList<IrConstructedType> applications,
        IReadOnlyList<IrFunctionType> signatures, IReadOnlyList<IrShape> views)
    {
        var pass = new Pass(selected, classes, applications, signatures, views);
        Passes.Add(pass);
        return pass;
    }

    internal void Discard(Pass pass) => Passes.Remove(pass);

    internal void Accept(Pass pass)
    {
        pass.Complete = true;
        Accepted = pass;
    }
}

public sealed partial class ProgramLowering
{
    private StorageRecording.Pass? recording;
    private void RecordPass(StorageRecording trace) =>
        recording = trace.Begin(classes, applications, signatures, views);

    private sealed partial class FunctionLowering
    {
        private void ObserveStorage(Op op, StorageRecording.Pass pass)
        {
            if (op.Result is { } result && results.TryGetValue(result.Id, out var value))
                pass.Add(op, value is IrExpression.Local local
                    ? new(result.ToString(), "Local", local.Source.Index, value.Type)
                    : new(result.ToString(), value.GetType().Name, null, value.Type));
            if (op.Variable is { } binding) Observe(binding);
            foreach (var input in op.Uses.OfType<Operand.Named>()) Observe(input.Variable);

            void Observe(Variable variable)
            {
                if (shared.TryGetValue(variable, out var cell))
                    pass.Add(op, new(variable.Name, "Cell", cell.Index, cell.Type));
                else if (variables.TryGetValue(variable, out var local))
                    pass.Add(op, new(variable.Name, "Local", local.Index, local.Type));
                else if (owner.kept.TryGetValue(variable, out var field))
                    pass.Add(op, new(variable.Name, "Module field", field.Value, owner.fields[field.Value].Type));
                if (assigned.TryGetValue(variable, out var flag))
                    pass.Add(op, new(variable.Name, "Assigned flag", flag.Index, flag.Type));
            }
        }
    }
}
