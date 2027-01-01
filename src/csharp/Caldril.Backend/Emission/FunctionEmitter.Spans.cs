using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Bytecode;

namespace Caldril.Backend.Emission;

// Debug spans (Ir/Debug.cs; CMP-IR-014). Every instruction maps to the span of the
// innermost node that carries one and that emitted it: a node with a span opens a run, a nested
// node with its own span suspends it, and the run resumes when the nested node ends. Adjacent runs
// of one span are joined, and code no span covers (a default return, say) has none. A program
// whose nodes carry no span gets an empty table, and its string table is unchanged.
internal sealed partial class FunctionEmitter
{
    private readonly List<(int First, int End, IrSpan Span)> spanRuns = [];
    private readonly Stack<IrSpan> openSpans = new();
    private int runStart;

    private SpanScope EnterSpan(IrSpan? span)
    {
        if (span is not { } value)
            return default;
        CloseRun();
        openSpans.Push(value);
        return new SpanScope(this);
    }

    private void ExitSpan()
    {
        CloseRun();
        openSpans.Pop();
    }

    // Ends the run of the innermost open span at the next instruction.
    private void CloseRun()
    {
        var now = code.InstructionCount;
        if (openSpans.Count != 0 && now > runStart)
            spanRuns.Add((runStart, now, openSpans.Peek()));
        runStart = now;
    }

    private ImmutableArray<PcSpan> DebugSpans(AssembledBytecode assembled)
    {
        if (spanRuns.Count == 0)
            return [];
        var result = ImmutableArray.CreateBuilder<PcSpan>(spanRuns.Count);
        foreach (var (first, end, span) in spanRuns)
        {
            var startPc = Boundary(first);
            var endPc = Boundary(end);
            if (startPc == endPc)
                continue;
            var name = program.SourceNames[span.Source];
            var document = program.DeferDebugDocuments ? context.Builder.InternDebugDocument(name) : context.Builder.InternString(name);
            var source = new DebugSourceSpan(document, span.Start, span.Length);
            // spec: CMP-IR-014(2)
            if (result.Count != 0 && result[^1].End == startPc && result[^1].Source == source)
                result[^1] = result[^1] with { End = endPc };
            else
                result.Add(new PcSpan(startPc, endPc, source));
        }
        return result.ToImmutable();

        InstructionOffset Boundary(int instruction) =>
            instruction == code.InstructionCount
                ? new InstructionOffset(checked((uint)assembled.Code.Length))
                : assembled.OffsetOf(new InstructionId((uint)instruction));
    }

    private readonly struct SpanScope(FunctionEmitter? emitter) : IDisposable
    {
        public void Dispose() => emitter?.ExitSpan();
    }
}
