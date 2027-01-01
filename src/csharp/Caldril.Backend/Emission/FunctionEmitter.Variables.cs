using System.Collections;
using System.Collections.Immutable;
using Caldril.Backend.Debug;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Rmod;

namespace Caldril.Backend.Emission;

// spec: CMP-IR-015(3)
// Where each variable the frontend states holds a value (Ir/Debug.cs), as ranges of the emitted code.
// An instruction is in a variable's range when, before it runs, every path from the start has stored
// the variable, and the instruction's source is where the name means that variable. Only a
// compilation that publishes names asks, so no other one's code depends on this.
internal sealed partial class FunctionEmitter
{
    // The stores into a capture cell, and the new, empty cells, by the instruction that makes them.
    private readonly List<(int Instruction, int Local, bool Holds)> cellStores = [];

    internal ImmutableArray<IrLocalDebugName> Variables { get; private set; } = [];

    // Called when a statement's code has been emitted; its store is the last instruction.
    private void NoteCellStore(IrStatement statement)
    {
        if (!preserveDebugLocals || function.Variables.IsDefaultOrEmpty || code.InstructionCount == 0)
            return;
        if (statement is IrStatement.Assign assign)
            cellStores.Add((code.InstructionCount - 1, assign.Target.Index,
                assign.Value is not (IrExpression.New { Arguments.IsEmpty: true } or IrExpression.NewGeneric { Arguments.IsEmpty: true })));
        else if (statement is IrStatement.SetField { Field: 0, Target: IrExpression.Local cell })
            cellStores.Add((code.InstructionCount - 1, cell.Source.Index, true));
    }

    private void PlaceVariables(AssembledBytecode assembled, ImmutableArray<TryRegion> regions, ImmutableArray<ExceptionHandler> handlers)
    {
        var variables = function.Variables;
        if (!preserveDebugLocals || variables.IsDefaultOrEmpty)
            return;
        var count = code.InstructionCount;
        var pcs = new uint[count + 1];
        for (var index = 0; index < count; index++)
            pcs[index] = assembled.OffsetOf(new InstructionId((uint)index)).Value;
        pcs[count] = (uint)assembled.Code.Length;

        var held = HeldBefore(variables, pcs, regions, handlers);
        var sources = Sources(count);
        var ranges = variables.Select(static _ => new List<IrCodeRange>()).ToArray();
        var named = variables.Select((variable, index) => (variable.Name, index)).GroupBy(static entry => entry.Name, static entry => entry.index)
            .Select(static group => group.ToArray()).ToArray();
        for (var index = 0; index < count; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            if (pcs[index] == pcs[index + 1])
                continue;   // removed: the next instruction has its place
            foreach (var group in named)
                if (Denoted(group, held[index], sources[index]) is { } variable)
                {
                    var list = ranges[variable];
                    if (list.Count != 0 && list[^1].End == pcs[index])
                        list[^1] = list[^1] with { End = pcs[index + 1] };
                    else
                        list.Add(new(pcs[index], pcs[index + 1]));
                }
        }
        Variables = [.. variables.Select((variable, index) => new IrLocalDebugName((uint)variable.Local, variable.Name, variable.Kind)
            { Type = variable.Type, Fields = variable.Fields, Ranges = [.. ranges[index]] }).Where(static variable => !variable.Ranges.IsEmpty)];

        // The variable a name means here, if it holds a value: the innermost scope decides, whether or
        // not its variable holds one yet. A parameter copied to a cell has two in one scope, the later
        // of them once the copy is made.
        int? Denoted(int[] group, BitArray holds, IrSpan? source)
        {
            int? result = null;
            IrSpan? scope = null;
            var any = false;
            foreach (var index in group)
            {
                var own = variables[index].Scope;
                if (own is { } range && (source is not { } at || at.Source != range.Source || at.Start < range.Start || at.Start >= range.Start + range.Length))
                    continue;
                var inner = any && own is { } mine && (scope is not { } other || mine.Length < other.Length);
                if (any && !inner && own != scope)
                    continue;
                if (inner)
                    result = null;
                (any, scope) = (true, own);
                // spec: CMP-IR-015(3). Choose the scope even when the new
                // binding has no value yet. The outer value stays hidden.
                if (holds[index] && (variables[index].Declaration is not { } declaration ||
                    source is { } place && place.Source == declaration.Source &&
                    place.Start >= declaration.Start + declaration.Length))
                    result = index;
            }
            return result;
        }
    }

    // The source of each instruction: an instruction without one belongs to the one before it.
    private IrSpan?[] Sources(int count)
    {
        var sources = new IrSpan?[count];
        foreach (var (first, end, span) in spanRuns)
            for (var index = first; index < end; index++)
                sources[index] = span;
        for (var index = 1; index < count; index++)
            sources[index] ??= sources[index - 1];
        return sources;
    }

    // For each instruction, the variables every path to it has stored.
    private BitArray[] HeldBefore(ImmutableArray<IrVariable> variables, uint[] pcs,
        ImmutableArray<TryRegion> regions, ImmutableArray<ExceptionHandler> handlers)
    {
        var count = pcs.Length - 1;
        var changes = new Dictionary<int, List<(int Variable, bool Holds)>>();
        void Change(int instruction, int variable, bool holds)
        {
            if (!changes.TryGetValue(instruction, out var list))
                changes.Add(instruction, list = []);
            list.Add((variable, holds));
        }
        var slots = variables.Select((variable, index) => (variable, index)).Where(static entry => !entry.variable.IsHeldOnEntry)
            .ToLookup(static entry => (entry.variable.Local, entry.variable.Fields.IsEmpty), static entry => entry.index);
        for (var index = 0; index < count; index++)
        {
            var (op, operands, _) = code.ReadInstruction(index);
            var slot = op == OpCode.StoreLocal ? (int)operands.Span[0] : -1;
            foreach (var variable in slots[(slot, true)])
                Change(index, variable, true);
        }
        foreach (var (instruction, local, holds) in cellStores)
            foreach (var variable in slots[(local, false)])
                Change(instruction, variable, holds);

        var starts = new Dictionary<uint, int>();
        for (var index = 0; index < count; index++)
            starts.TryAdd(pcs[index], index);
        var covering = regions.Select(region => (region.Start, region.End,
            Handlers: Enumerable.Range((int)region.Handlers.Start, (int)region.Handlers.Count)
                .Select(handler => starts[handlers[handler].Handler.Value]).ToArray())).ToArray();

        var before = new BitArray?[count];
        var pending = new Stack<int>();
        void Flow(int target, BitArray state)
        {
            if (target >= count)
                return;
            if (before[target] is not { } known)
                before[target] = new(state);
            else
            {
                var met = new BitArray(known).And(state);
                if (!new BitArray(met).Xor(known).HasAnySet())
                    return;
                before[target] = met;
            }
            pending.Push(target);
        }
        if (count != 0)
            Flow(0, new([.. variables.Select(static variable => variable.IsHeldOnEntry)]));
        while (pending.TryPop(out var index))
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var state = before[index]!;
            foreach (var (start, end, targets) in covering)
                if (start.Value <= pcs[index] && pcs[index] < end.Value)
                    foreach (var target in targets)
                        Flow(target, state);
            if (changes.TryGetValue(index, out var made))
            {
                state = new(state);
                foreach (var (variable, holds) in made)
                    state[variable] = holds;
            }
            var (op, operands, branch) = code.ReadInstruction(index);
            // spec: OPCODE-010(6), CMP-IR-015(3). Each table entry and the
            // default can be the first instruction after a suspension.
            if (op == OpCode.BranchTable)
            {
                var entries = (int)operands.Span[1];
                for (var entry = 0; entry <= entries; entry++)
                    Flow(index + 1 + entry, state);
                continue;
            }
            if (branch is { } taken)
                Flow(taken, state);
            if (op is not (OpCode.Branch or OpCode.Return or OpCode.Throw or OpCode.RethrowHandler or OpCode.EndFinally))
                Flow(index + 1, state);
        }
        var none = new BitArray(variables.Length);
        return [.. before.Select(state => state ?? none)];   // nothing holds a value in code nothing reaches
    }
}
