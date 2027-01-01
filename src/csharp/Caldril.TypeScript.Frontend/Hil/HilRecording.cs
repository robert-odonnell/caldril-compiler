using Caldril.Hil;
using Caldril.Shapes;
using Caldril.TypeScript.Frontend.HilLowering;
using Op = Caldril.Hil.Op;
using Operand = Caldril.Hil.Operand;

namespace Caldril.TypeScript.Frontend.Hil;

// Only the explorer opts in. Retain the actual answer, including intermediate
// tests that a more precise check (for example a read-only use) may supersede.
internal sealed class HilRecording
{
    internal sealed record Comparison(Ty Source, Ty Target, Ownership Ownership, Answer Answer);
    internal sealed record Site(Function Function, Operand Value, Place At, int Next, List<Comparison> Checks);
    internal List<(Function Function, Op Op)> Emitted { get; } = [];
    internal List<Site> Sites { get; } = [];

    // A linked project also keeps what was combined and lowered. The runtime
    // library is linked into every program and is left out of the recording.
    internal Program? Program { get; private set; }
    internal IReadOnlyList<HilUnit> Libraries { get; private set; } = [];
    internal StorageRecording? Storage { get; private set; }

    internal void Linked(Program program, HilLink link)
    {
        Program = program;
        Libraries = [.. link.Libraries.Where(unit => unit != link.Runtime)];
    }

    internal StorageRecording Lowering()
    {
        IEnumerable<Op> linked = Libraries.SelectMany(unit => unit.Code.Ops).Select(pair => pair.Op);
        return Storage = new(Emitted.Select(pair => pair.Op).Concat(linked));
    }
}
