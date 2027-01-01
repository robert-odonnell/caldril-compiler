using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.Backend.Emission;

// VM-VAL-002 and VM-VER-013/014/015 fix a slot's descriptor for the whole body.
// Only equal descriptors share storage. The collector traces a cell by
// its descriptor, so a reference is rooted wherever it moves. Addresses, type
// witnesses, tokens and capabilities keep their original cells, and so does a value where a
// call or an intrinsic reads it from its window.
internal static class RegisterAllocation
{
    internal sealed record Result(AssembledBytecode Code, ImmutableArray<ValueSlotDescriptor> Registers, int[] RetainedLocals);

    public static Result Assemble(
        BytecodeAssembler code, ImmutableArray<ValueSlotDescriptor> registers,
        ImmutableArray<ValueSlotDescriptor> locals, int arguments, bool[]? promotion,
        string functionName, IReadOnlyList<CallWindow> callWindows, List<LiteralCopy> literalCopies,
        List<ProtectedRun> protectedRuns, int argumentLoads)
    {
        var rows = new Instruction[code.InstructionCount];
        // Keep originals for PlaceVariables and for a possible retry without
        // promotion (VM-LOAD-019(5)). SeparateValues adds at most one name
        // per cell and one per explicit operand. Values named only by a window
        // remain in their original cells. Count retained locals separately.
        long bound = 2L * (registers.Length + locals.Length) + locals.Length;
        var entersFinally = false;
        for (var index = 0; index < rows.Length; index++)
        {
            var (op, operands, target) = code.ReadInstruction(index);
            bound += operands.Length;
            rows[index] = new(op, code.OperandsForAllocation(index), target);
            entersFinally |= op is OpCode.EnterFinally or OpCode.EndFinally;
        }
        if (entersFinally)
        {
            FrameLimitException.Check(functionName, registers.Length, locals.Length);
            return new(code.Assemble(), registers, Enumerable.Range(0, locals.Length).ToArray());
        }
        if (promotion is null || bound > FrameLimitException.MaximumSlots)
            for (var index = 0; index < rows.Length; index++)
                rows[index] = rows[index] with { Operands = (long[])rows[index].Operands.Clone() };
        if (protectedRuns.Count == 0)
            registers = TypeIntrinsicWindow(rows, registers);
        if (literalCopies.Count != 0)
            PlaceLiterals(rows, registers, literalCopies);
        var blocks = BuildBlocks(rows, protectedRuns);

        // A call leaves its caller's registers alone, so an ordinary value may
        // stay in, move to or leave any cell across a call.
        ImmutableArray<ValueSlotDescriptor> cells = [.. registers, .. locals];
        // A sidecar requires the slot and its stores, even when reads can
        // share a register. In either mode exclude escapes and conversions.
        var cacheable = promotion ?? locals.Select(IsMovable).ToArray();
        SelectLocals(rows, registers, locals, cacheable);
        var tracked = cells.Select((slot, index) => IsMovable(slot) &&
            (index < registers.Length || promotion?[index - registers.Length] == true)).ToArray();
        Array.Clear(tracked, registers.Length, arguments);
        // spec: VM-VER-010(6). The miss path defines this same physical
        // cell before a call can reach it through an implicit window.
        foreach (var row in rows)
            if (row.Op is OpCode.TryElem or OpCode.TryUnit)
                tracked[(int)row.Operands[0]] = false;
        for (var i = 0; i < argumentLoads; i++)
            if (promotion is not null && cacheable[(int)rows[i].Operands[1]])
                KeepArgument(rows, i, tracked, registers.Length);

        for (var i = argumentLoads; i < rows.Length; i++)
            rows[i] = PromoteLocal(rows[i], registers.Length, tracked);
        // A tracked value that is not movable is one a call reads from its window.
        var (descriptors, movable, local) = SeparateValues(rows, blocks, cells, tracked, callWindows);
        tracked = [.. tracked, .. Enumerable.Repeat(true, descriptors.Length - cells.Length)];
        ForwardValues(rows, blocks, descriptors, tracked, movable, local, registers.Length, cacheable, argumentLoads);
        PlaceArguments(rows, blocks, descriptors, local);

        // Compute liveness of the instructions we will keep. Start with no
        // demands and propagate reads backwards only when the definition is
        // needed. Revisit the decision as successor demands grow (also loops).
        // Only tracked cells are followed, so every register in these sets is one.
        var reads = new List<int>(rows.Length);
        var flow = new Flow[rows.Length];
        for (var i = 0; i < rows.Length; i++)
            flow[i] = Accesses(rows[i], tracked, reads);
        var dead = new bool[rows.Length];
        var live = new HashSet<int>();
        var handled = new HashSet<int>();   // what a handler of the block reads
        bool changed;
        do
        {
            changed = false;
            for (var index = blocks.Length - 1; index >= 0; index--)
            {
                var block = blocks[index];
                LiveAfter(block, blocks, live, handled);
                for (var i = block.End - 1; i >= block.Start; i--)
                {
                    Caldril.Core.CompilationBudget.Checkpoint();
                    var (first, end, write) = flow[i];
                    dead[i] = write >= 0 && !(handled.Contains(write) ? live.Contains(write) : live.Remove(write)) &&
                        (IsTotal(rows[i].Op) || rows[i].Op == OpCode.LoadLocal && cacheable[(int)rows[i].Operands[1]]);
                    if (!dead[i])
                        for (var read = first; read < end; read++)
                            live.Add(reads[read]);
                }
                // Demands only grow, so a set of the same size is the same set.
                if (block.LiveIn.Length == live.Count)
                    continue;
                block.LiveIn = [.. live];
                changed = true;
            }
        } while (changed);

        // The registers each may not share a cell with; null where there are none.
        var interference = new HashSet<int>?[descriptors.Length];
        var copies = new List<(int Destination, int Source)>();
        foreach (var block in blocks)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            LiveAfter(block, blocks, live, handled);
            for (var i = block.End - 1; i >= block.Start; i--)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                if (dead[i])
                    continue;
                var (first, end, write) = flow[i];
                if (write >= 0)
                {
                    live.Remove(write);
                    var copySource = rows[i].Op == OpCode.Move && end == first + 1 &&
                        descriptors[write] == descriptors[reads[first]] ? reads[first] : -1;
                    foreach (var other in live)
                        if (other != copySource)
                            Interfere(write, other);
                    if (copySource >= 0)
                        copies.Add((write, copySource));
                }
                // An error can still show a handler what the write replaces.
                if (write >= 0 && handled.Contains(write))
                    live.Add(write);
                for (var read = first; read < end; read++)
                    live.Add(reads[read]);
            }
        }
        // A read before any definition sees the frame's zero initialization.
        foreach (var left in blocks[0].LiveIn)
            foreach (var right in blocks[0].LiveIn)
                if (left < right)
                    Interfere(left, right);

        void Interfere(int left, int right)
        {
            if (left == right || descriptors[left] != descriptors[right])
                return;
            (interference[left] ??= []).Add(right);
            (interference[right] ??= []).Add(left);
        }

        var representatives = Enumerable.Range(0, descriptors.Length).ToArray();
        int Root(int register)
        {
            while (representatives[register] != register)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                representatives[register] = representatives[representatives[register]];
                register = representatives[register];
            }
            return register;
        }

        foreach (var (destination, source) in copies)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var left = Root(destination);
            var right = Root(source);
            if (left == right || interference[left]?.Contains(right) == true || !movable[left] && !movable[right])
                continue;
            if (movable[left] != movable[right] ? movable[left] : left > right)
                (left, right) = (right, left);
            if (interference[right] is { } neighbors)
                foreach (var other in neighbors)
                {
                    Caldril.Core.CompilationBudget.Checkpoint();
                    interference[other]!.Remove(right);
                    interference[other]!.Add(left);
                    (interference[left] ??= []).Add(other);
                }
            representatives[right] = left;
        }

        var mapping = Enumerable.Range(0, descriptors.Length).ToArray();
        var assigned = new bool[descriptors.Length];
        var takenBy = new int[descriptors.Length];   // the last register for which a cell was taken, plus one
        var roots = new List<int>();
        foreach (var group in mapping.Where(index => tracked[index]).GroupBy(index => descriptors[index]))
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            roots.Clear();
            foreach (var index in group)
                if (!movable[index])
                    assigned[index] = true;
                else if (Root(index) == index)
                    roots.Add(index);
            // The most constrained first, and those equally so in order.
            roots.Sort((left, right) => (interference[right]?.Count ?? 0).CompareTo(interference[left]?.Count ?? 0) is not 0 and var order ? order : left.CompareTo(right));
            foreach (var index in roots)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                if (interference[index] is { } neighbors)
                    foreach (var other in neighbors)
                        if (assigned[other])
                            takenBy[mapping[other]] = index + 1;
                foreach (var cell in group)
                    if (takenBy[cell] != index + 1)
                    {
                        mapping[index] = cell;
                        break;
                    }
                assigned[index] = true;
            }
            foreach (var index in group)
                mapping[index] = mapping[Root(index)];
        }

        var retained = Enumerable.Range(0, locals.Length).Where(local =>
            local < arguments || !tracked[registers.Length + local]).ToArray();
        var localMap = new int[locals.Length];
        for (var i = 0; i < retained.Length; i++)
            localMap[retained[i]] = i;

        var usedColors = new bool[descriptors.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            if (dead[index])
                continue;
            var row = rows[index];
            var roles = RmodV6Catalog.Describe(row.Op).Operands;
            for (var operand = 0; operand < roles.Count; operand++)
                if (row.NamesRegister(roles[operand]) ||
                    roles[operand] == OperandRole.ResultRegister && row.Operands[operand] != RmodV6Catalog.NoCallResult)
                    usedColors[mapping[(int)row.Operands[operand]]] = true;
        }
        // A call fills and pays for its whole frame (OPCODE-006(3)), so only
        // pinned cells and cells still in use remain. Both keep their order,
        // and with it the intrinsic window at r0 and the contiguous tuples.
        // Entering a handler writes r0 and r1.
        var window = Math.Max(protectedRuns.Count == 0 ? 0 : 2, rows.Max(FixedWindow));
        var physical = ImmutableArray.CreateBuilder<ValueSlotDescriptor>();
        var colorToCell = new int[descriptors.Length];
        for (var index = 0; index < descriptors.Length; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            if (!usedColors[index] && (index >= registers.Length || movable[index] ||
                    index >= window && descriptors[index].Role == ValueSlotRole.Transport))
                continue;
            colorToCell[index] = physical.Count;
            physical.Add(descriptors[index]);
        }
        if (promotion is not null && physical.Count + retained.Length > FrameLimitException.MaximumSlots)
            return Assemble(code, registers, locals, arguments, null, functionName, callWindows, literalCopies, protectedRuns, argumentLoads);
        FrameLimitException.Check(functionName, physical.Count, retained.Length);

        var edits = new BytecodeAssembler.InstructionEdit[rows.Length];   // deleted unless set
        foreach (var block in blocks)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            for (var i = block.Start; i < block.End; i++)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                if (dead[i])
                    continue;
                var row = rows[i];
                var roles = RmodV6Catalog.Describe(row.Op).Operands;
                for (var operand = 0; operand < roles.Count; operand++)
                {
                    Caldril.Core.CompilationBudget.Checkpoint();
                    var role = roles[operand];
                    var value = (int)row.Operands[operand];
                    if (role is not (OperandRole.Register or OperandRole.WindowBase or OperandRole.ResultRegister or OperandRole.Local) ||
                        role == OperandRole.ResultRegister && value == RmodV6Catalog.NoCallResult)
                        continue;
                    row.Operands[operand] = role == OperandRole.Local ? localMap[value] : colorToCell[mapping[value]];
                }
                if (!(row.Op == OpCode.Move && row.Operands[0] == row.Operands[1] ||
                    row.Op == OpCode.LoadLocal && i > block.Start &&
                    RedundantReload(rows[i - 1], row, physical, locals[retained[(int)row.Operands[1]]])))
                    edits[i] = new(row.Op, row.Operands);
            }
        }
        // Table entries are executable branches. Keep even an empty jump.
        var entries = new bool[rows.Length];
        for (var i = 0; i < rows.Length; i++)
            if (rows[i].Op == OpCode.BranchTable)
                Array.Fill(entries, true, i + 1, (int)rows[i].Operands[1] + 1);
        // A jump over nothing that is left goes too. Backwards, so that one can uncover another.
        for (var i = rows.Length - 1; i >= 0; i--)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            if (entries[i] || rows[i] is not { Op: OpCode.Branch, Target: { } target } || target <= i)
                continue;
            var next = i + 1;
            while (next < target && edits[next].Operands is null)
                next++;
            if (next == target)
                edits[i] = default;
        }
        return new(code.Assemble(edits), physical.ToImmutable(), retained);
    }

    // The cells of one call's argument tuple. The instruction names only the first.
    internal readonly record struct CallWindow(int Base, int Count);

    // A temporary's cell serves one value after another, and only the values a call reads from
    // its window must be in the window's cells. Give every other value a name of its own, so a
    // cell's use in one call does not hold the rest of the function to it. The values of a cell
    // that is live between blocks are one, which needs no analysis of the joins.
    private static (ImmutableArray<ValueSlotDescriptor> Descriptors, bool[] Movable, bool[] Local) SeparateValues(
        Instruction[] rows, Block[] blocks, ImmutableArray<ValueSlotDescriptor> cells, bool[] tracked,
        IReadOnlyList<CallWindow> callWindows)
    {
        var next = 0;
        for (var i = 0; i < rows.Length; i++)
        {
            if (rows[i].Op == OpCode.CallIntrinsic)
                rows[i] = rows[i] with { Window = new(1, (int)rows[i].Operands[1]) };
            var roles = RmodV6Catalog.Describe(rows[i].Op).Operands;
            for (var operand = 0; operand < roles.Count; operand++)
            {
                if (roles[operand] != OperandRole.WindowBase)
                    continue;
                if (next == callWindows.Count || callWindows[next].Base != rows[i].Operands[operand])
                    throw new InvalidOperationException("A window call does not read the argument tuple prepared for it.");
                // A one-argument tuple has no adjacency constraint. Treat
                // its base as an explicit read, including for liveness.
                var window = callWindows[next++];
                rows[i] = window.Count == 1
                    ? rows[i] with { SingleArgument = true }
                    : rows[i] with { Window = window };
            }
        }
        if (next != callWindows.Count)
            throw new InvalidOperationException("An argument tuple was prepared for no call.");

        var liveIn = LiveCells(rows, blocks, tracked);
        var words = tracked.Length + 63 >> 6;
        var live = new ulong[words];
        var handled = new ulong[words];
        // Per cell: the value it holds (its own number while that value crosses blocks), and
        // whether a call reads the value that crosses blocks.
        var held = new int[tracked.Length];
        var values = new List<(int Cell, bool Windowed)>();
        var windowed = new bool[tracked.Length];
        var crosses = new bool[tracked.Length];
        const int None = -1;
        // Values within a block are numbered after the cells; a window decides later which stay.
        foreach (var block in blocks)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            Array.Clear(live);
            Array.Clear(handled);
            foreach (var successor in block.Successors)
                for (var word = 0; word < words; word++)
                    live[word] |= liveIn[successor][word];
            foreach (var handler in block.Handlers)
                for (var word = 0; word < words; word++)
                    handled[word] |= liveIn[handler][word];
            Array.Fill(held, None);
            // Backwards, a value is named at its last read and its name ends at its definition.
            for (var i = block.End - 1; i >= block.Start; i--)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                var row = rows[i];
                var roles = RmodV6Catalog.Describe(row.Op).Operands;
                var first = WritesFirstRegister(row.Op) ? 1 : 0;
                for (var operand = 0; operand < roles.Count; operand++)
                {
                    if (!(first == 1 && operand == 0) &&
                        (roles[operand] != OperandRole.ResultRegister || row.Operands[operand] == RmodV6Catalog.NoCallResult))
                        continue;
                    var cell = (int)row.Operands[operand];
                    if (!tracked[cell])
                        continue;
                    var value = Value(cell);
                    row.Operands[operand] = value;
                    held[cell] = None;
                    live[cell >> 6] &= ~(1UL << cell);
                }
                if (row.Op == OpCode.CallIntrinsic && tracked[0])
                {
                    KeepInCell(0);
                    held[0] = None;
                    live[0] &= ~1UL;
                }
                for (var operand = first; operand < roles.Count; operand++)
                    if (row.NamesRegister(roles[operand]) && tracked[(int)row.Operands[operand]])
                        row.Operands[operand] = Value((int)row.Operands[operand]);
                for (var cell = row.Window.Base; cell < row.Window.Base + row.Window.Count; cell++)
                    if (tracked[cell])
                        KeepInCell(cell);
            }

            void KeepInCell(int cell)
            {
                var value = Value(cell);
                if (value < tracked.Length)
                    windowed[cell] = true;
                else
                    values[value - tracked.Length] = (cell, true);
            }

            int Value(int cell)
            {
                if (held[cell] != None)
                    return held[cell];
                if (((live[cell >> 6] | handled[cell >> 6] | liveIn[block.Index][cell >> 6]) >> cell & 1) != 0)
                {
                    crosses[cell] = true;
                    return held[cell] = cell;
                }
                values.Add((cell, false));
                return held[cell] = tracked.Length + values.Count - 1;
            }
        }

        // A window's values keep the cell's number. The value that crosses blocks keeps it too
        // when no window holds the cell.
        var names = new int[tracked.Length + values.Count];
        var descriptors = cells.ToBuilder();
        var pinned = (bool[])windowed.Clone();
        foreach (var (cell, inWindow) in values)
            pinned[cell] |= inWindow;
        for (var cell = 0; cell < tracked.Length; cell++)
            names[cell] = pinned[cell] && !windowed[cell] && crosses[cell] ? Named(cell) : cell;
        for (var value = 0; value < values.Count; value++)
            names[tracked.Length + value] = values[value].Windowed ? values[value].Cell : Named(values[value].Cell);

        int Named(int cell)
        {
            descriptors.Add(cells[cell]);
            return descriptors.Count - 1;
        }

        foreach (var row in rows)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var roles = RmodV6Catalog.Describe(row.Op).Operands;
            for (var operand = 0; operand < roles.Count; operand++)
                if (row.NamesRegister(roles[operand]) ||
                    roles[operand] == OperandRole.ResultRegister && row.Operands[operand] != RmodV6Catalog.NoCallResult)
                    row.Operands[operand] = names[(int)row.Operands[operand]];
        }
        var movable = new bool[descriptors.Count];
        for (var value = 0; value < movable.Length; value++)
            movable[value] = value >= tracked.Length || tracked[value] && !pinned[value];
        // The values that end in the block that defines them.
        var local = new bool[descriptors.Count];
        for (var value = 0; value < values.Count; value++)
            local[names[tracked.Length + value]] = !values[value].Windowed;
        return (descriptors.ToImmutable(), movable, local);
    }

    // The tracked cells each block reads before it writes them, or passes on to one that does.
    private static ulong[][] LiveCells(Instruction[] rows, Block[] blocks, bool[] tracked)
    {
        var words = tracked.Length + 63 >> 6;
        var written = new ulong[blocks.Length][];
        var liveIn = new ulong[blocks.Length][];
        foreach (var block in blocks)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var writes = written[block.Index] = new ulong[words];
            var reads = liveIn[block.Index] = new ulong[words];
            for (var i = block.Start; i < block.End; i++)
            {
                var row = rows[i];
                var roles = RmodV6Catalog.Describe(row.Op).Operands;
                var first = WritesFirstRegister(row.Op) ? 1 : 0;
                for (var operand = first; operand < roles.Count; operand++)
                    if (row.NamesRegister(roles[operand]))
                        Read((int)row.Operands[operand]);
                for (var cell = row.Window.Base; cell < row.Window.Base + row.Window.Count; cell++)
                    Read(cell);
                if ((first == 1 ? (int)row.Operands[0] : ResultRegister(row)) is { } target && tracked[target])
                    writes[target >> 6] |= 1UL << target;
            }

            void Read(int cell)
            {
                if (tracked[cell] && (writes[cell >> 6] >> cell & 1) == 0)
                    reads[cell >> 6] |= 1UL << cell;
            }
        }
        bool changed;
        do
        {
            changed = false;
            for (var index = blocks.Length - 1; index >= 0; index--)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                foreach (var successor in blocks[index].Successors)
                    for (var word = 0; word < words; word++)
                    {
                        var live = liveIn[index][word] | liveIn[successor][word] & ~written[index][word];
                        changed |= live != liveIn[index][word];
                        liveIn[index][word] = live;
                    }
                // An error can come before anything the block writes.
                foreach (var handler in blocks[index].Handlers)
                    for (var word = 0; word < words; word++)
                    {
                        var live = liveIn[index][word] | liveIn[handler][word];
                        changed |= live != liveIn[index][word];
                        liveIn[index][word] = live;
                    }
            }
        } while (changed);
        return liveIn;
    }

    // The instructions from Start up to End, and the first instruction of a handler that an
    // error raised in one of them can enter.
    internal readonly record struct ProtectedRun(int Start, int End, int Handler);

    // An intrinsic reads its arguments from r1 on and leaves its result in r0. Transport cells take a
    // value of any kind there, by a copy. A cell that holds values of one descriptor in the whole body
    // is declared as that, and is then allocated like the window of a call: a value can be made in its
    // argument cell and read from the result cell. Entering a handler writes r0 and r1, and the
    // instructions without operands for their windows are not followed, so such bodies keep theirs.
    // spec: VM-VER-009(3)
    private static ImmutableArray<ValueSlotDescriptor> TypeIntrinsicWindow(
        Instruction[] rows, ImmutableArray<ValueSlotDescriptor> registers)
    {
        var size = 0;
        while (size < registers.Length && registers[size].Role == ValueSlotRole.Transport)
            size++;
        var held = new ValueSlotDescriptor?[size];
        var mixed = new bool[size];
        foreach (var row in rows)
        {
            if (row.Op is OpCode.Call or OpCode.CallNative or OpCode.IsolateSpawn)
                return registers;
            if (row.Op == OpCode.Move)
            {
                Holds(row.Operands[0], registers[(int)row.Operands[1]]);
                Holds(row.Operands[1], registers[(int)row.Operands[0]]);
            }
        }
        foreach (var row in rows)
        {
            if (row.Op == OpCode.CallIntrinsic)
            {
                var signature = IntrinsicCatalog.RegisterSignature((IntrinsicId)row.Operands[0]);
                for (var cell = 0; cell < Math.Min(size, signature.Length); cell++)
                    mixed[cell] |= held[cell] is { } slot && !Accepts(signature[cell], slot);
            }
            else if (row.Op != OpCode.Move && WritesFirstRegister(row.Op) && row.Operands[0] < size)
                mixed[row.Operands[0]] |= (row.Op, held[row.Operands[0]]?.Kind) is not
                    ((OpCode.I32Const, CompilerValueKind.I32) or (OpCode.BoolConst, CompilerValueKind.Bool));
        }
        return [.. registers.Select((slot, cell) => cell < size && !mixed[cell] && held[cell] is { } one ? one : slot)];

        void Holds(long cell, ValueSlotDescriptor slot)
        {
            if (cell >= size)
                return;
            mixed[cell] |= (!IsMovable(slot) && slot.Kind != CompilerValueKind.TypeWitness) ||
                slot.Role != ValueSlotRole.Ordinary || held[cell] is { } other && other != slot;
            held[cell] = slot;
        }

        static bool Accepts(char kind, ValueSlotDescriptor slot) => kind switch
        {
            '-' or '*' => true,
            't' => slot.Kind == CompilerValueKind.TypeWitness,
            'i' => slot.Kind == CompilerValueKind.I32,
            'u' => slot.Kind == CompilerValueKind.U8,
            'l' => slot.Kind == CompilerValueKind.I64,
            'b' => slot.Kind == CompilerValueKind.Bool,
            'd' => slot.Kind == CompilerValueKind.F64,
            'h' => slot.Kind == CompilerValueKind.Reference,
            's' => slot is { Kind: CompilerValueKind.Reference, SemanticType: ModuleTypeReference.Closed
                { Type.Identity: ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.String } } },
            // The loader makes an array of a type parameter an object's register.
            'a' => slot is { Kind: CompilerValueKind.Reference, SemanticType: ModuleTypeReference.Closed
                { Type.Identity: ModuleTypeIdentity.Array } },
            _ => false,
        };
    }

    internal readonly record struct LiteralCopy(int Producer, int Move);

    // A literal goes straight to its place in the argument window. Nothing else reads the temporary.
    private static void PlaceLiterals(Instruction[] rows, ImmutableArray<ValueSlotDescriptor> registers,
        List<LiteralCopy> literalCopies)
    {
        foreach (var (producer, move) in literalCopies)
        {
            var literal = rows[producer];
            var copy = rows[move];
            var source = (int)copy.Operands[1];
            var target = (int)copy.Operands[0];
            if (registers[source] != registers[target] ||
                literal.Op is not (OpCode.BoolConst or OpCode.I32Const or OpCode.F64Const or OpCode.ConstTid) ||
                literal.Operands[0] != source)
                continue;
            literal.Operands[0] = target;
            // Leave a self-move for the usual cleanup, retaining both span boundaries.
            copy.Operands[1] = target;
        }
    }

    // spec: VM-VER-009(3), VM-GC-005(1). A transport argument can take
    // a constant or a local load at its original instruction. Only use a
    // block-local value with exactly one read. Windowed values are never
    // local. No other use of the destination may intervene, including an
    // implicit one in a call, suspension or handler.
    private static void PlaceArguments(Instruction[] rows, Block[] blocks,
        ImmutableArray<ValueSlotDescriptor> descriptors, bool[] local)
    {
        if (!rows.Any(row => row.Op == OpCode.Move && descriptors[(int)row.Operands[0]].Role == ValueSlotRole.Transport))
            return;
        var reads = new int[local.Length];
        foreach (var row in rows)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var roles = RmodV6Catalog.Describe(row.Op).Operands;
            for (var i = WritesFirstRegister(row.Op) ? 1 : 0; i < roles.Count; i++)
                if (row.NamesRegister(roles[i]))
                    reads[row.Operands[i]]++;
        }
        foreach (var block in blocks)
            for (var i = block.Start; i < block.End; i++)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                if (rows[i] is not { Op: OpCode.Move, Operands: [var target, var source] } ||
                    target == 0 || descriptors[(int)target].Role != ValueSlotRole.Transport || !local[source] || reads[source] != 1)
                    continue;

                // Look back only through the small run staging this call.
                for (var j = i - 1; j >= block.Start && j >= i - 16; j--)
                {
                    var producer = rows[j];
                    if (producer.Op is not (OpCode.Move or OpCode.StringConst or OpCode.LoadLocal or OpCode.BoolConst or OpCode.I32Const))
                        break;
                    var operands = producer.Operands;
                    if (operands[0] == 0 || operands[0] == target || producer.Op == OpCode.Move && operands[1] == target)
                        break;
                    if (operands[0] != source)
                        continue;
                    if (producer.Op == OpCode.Move)
                    {
                        // Take r0 directly before the next call overwrites it.
                        if (operands[1] == 0 && descriptors[0].Role == ValueSlotRole.Transport)
                            rows[i].Operands[1] = 0;
                    }
                    else
                    {
                        operands[0] = target;
                        rows[i].Operands[1] = target;
                    }
                    break;
                }
            }
    }

    private static bool RedundantReload(Instruction previous, Instruction load,
        ImmutableArray<ValueSlotDescriptor>.Builder registers, ValueSlotDescriptor local) =>
        previous.Op == OpCode.StoreLocal && previous.Operands[0] == load.Operands[1] &&
        previous.Operands[1] == load.Operands[0] &&
        registers[(int)load.Operands[0]] == local &&
        registers[(int)load.Operands[0]].Role == ValueSlotRole.Ordinary;

    private static void SelectLocals(Instruction[] rows, ImmutableArray<ValueSlotDescriptor> registers,
        ImmutableArray<ValueSlotDescriptor> locals, bool[] promotion)
    {
        foreach (var row in rows)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            switch (row.Op)
            {
                case OpCode.LoadLocal:
                    promotion[(int)row.Operands[1]] &= registers[(int)row.Operands[0]] == locals[(int)row.Operands[1]];
                    break;
                case OpCode.StoreLocal:
                    promotion[(int)row.Operands[0]] &= registers[(int)row.Operands[1]] == locals[(int)row.Operands[0]];
                    break;
            }
        }
    }

    // An argument arrives in its slot. One that the body assigns, or reads in a loop, is a variable
    // like the others, which the load at the entry fills. The rest are read from their slots
    // where they are used, and their loads at the entry have no reader.
    private static void KeepArgument(Instruction[] rows, int load, bool[] tracked, int firstLocal)
    {
        var argument = (int)rows[load].Operands[1];
        var loopStart = rows.Length;   // of the loops that end after the instruction, the first start
        for (var i = rows.Length - 1; i > load; i--)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var row = rows[i];
            if (row.Target is { } target && target <= i)
                loopStart = Math.Min(loopStart, target);
            if (row.Op == OpCode.StoreLocal && row.Operands[0] == argument ||
                row.Op == OpCode.LoadLocal && row.Operands[1] == argument && i >= loopStart)
            {
                tracked[firstLocal + argument] = true;
                rows[load].Operands[0] = firstLocal + argument;
                return;
            }
        }
    }

    private static Instruction PromoteLocal(Instruction row, int firstLocal, bool[] promoted)
    {
        if (row.Op == OpCode.LoadLocal && promoted[firstLocal + (int)row.Operands[1]])
            return new(OpCode.Move, [row.Operands[0], firstLocal + row.Operands[1]], row.Target);
        if (row.Op == OpCode.StoreLocal && promoted[firstLocal + (int)row.Operands[0]])
            return new(OpCode.Move, [firstLocal + row.Operands[0], row.Operands[1]], row.Target);
        return row;
    }

    // What the registers are known to hold, as the register that holds each thing: a variable
    // still in its slot, a constant, a field or an array's length that nothing can have changed
    // since it was read, or the value a register was copied from. The complement of a
    // register stands for a reference it was given from a register of another type.
    // spec: OPCODE-006(1)
    private static void ForwardValues(Instruction[] rows, Block[] blocks,
        ImmutableArray<ValueSlotDescriptor> descriptors, bool[] tracked, bool[] movable, bool[] local, int firstLocal,
        bool[] cacheable, int argumentLoads)
    {
        var constants = new Dictionary<(OpCode Op, long Value, ValueSlotDescriptor Slot), int>();
        var firstConstant = descriptors.Length + cacheable.Length;
        var readFrom = new List<int>();   // of each constant, the object it is a field or the length of, or -1
        var literals = new Dictionary<int, (OpCode Op, long Value)>();   // of the block being walked
        var used = new bool[descriptors.Length];
        var hasReads = false;
        // One block has no facts on entry, even if it loops back to itself.
        // The discovery walk cannot change that empty input.
        if (blocks.Length == 1)
        {
            Walk(blocks[0], [], edit: true);
            return;
        }
        var predecessors = new List<int>[blocks.Length];
        for (var index = 0; index < blocks.Length; index++)
            predecessors[index] = [];
        foreach (var block in blocks)
            foreach (var successor in block.Successors)
                predecessors[successor].Add(block.Index);

        // A thing is held where a block starts when every way into it leaves the same register
        // holding it. Each round only takes facts away, so the last one confirms what is left.
        // A load or a constant is never moved to a path that did not have it. No block leads to
        // a handler, so nothing is held where one starts.
        var entering = new Dictionary<int, int>?[blocks.Length];
        var leaving = new Dictionary<int, int>?[blocks.Length];
        var dirty = new bool[blocks.Length];
        Array.Fill(dirty, true);
        var room = MaximumFacts;
        for (var changed = true; changed && room > 0;)
        {
            changed = false;
            foreach (var block in blocks)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                // Only a new exit can change a successor's input. Keep the same visit order
                // and charge the same blocks against the limit.
                if (!dirty[block.Index])
                    continue;
                dirty[block.Index] = false;
                var held = Meet(block.Index);
                if (entering[block.Index] is { } before && before.Count == held.Count && leaving[block.Index] is not null)
                    continue;
                entering[block.Index] = new(held);
                Walk(block, held, edit: false);
                foreach (var (key, _) in held)
                    if (key < descriptors.Length && local[key < 0 ? ~key : key])
                        held.Remove(key);
                leaving[block.Index] = held;
                foreach (var successor in block.Successors)
                    dirty[successor] = true;
                room -= held.Count + 1;
                changed = true;
            }
        }
        foreach (var block in blocks)
            Walk(block, room > 0 ? entering[block.Index]! : [], edit: true);

        Dictionary<int, int> Meet(int index)
        {
            Dictionary<int, int>? held = null;
            if (index != 0)
                foreach (var predecessor in predecessors[index])
                    if (leaving[predecessor] is { } facts)
                        held = held is null ? new(facts) : Common(held, facts);
            held ??= [];
            return entering[index] is { } before ? Common(held, before) : held;
        }

        static Dictionary<int, int> Common(Dictionary<int, int> held, Dictionary<int, int> others)
        {
            foreach (var (key, source) in held)
                if (!others.TryGetValue(key, out var other) || other != source)
                    held.Remove(key);
            return held;
        }

        void Walk(Block block, Dictionary<int, int> held, bool edit)
        {
            literals.Clear();
            hasReads = false;
            foreach (var (key, source) in held)
                Note(key, source);
            for (var index = block.Start; index < block.End; index++)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                var row = rows[index];
                // A call delivers its result to a register. Nothing else it does reaches this
                // frame's cells.
                if (ResultRegister(row) is { } delivered)
                {
                    Overwrite(held, delivered);
                    literals.Remove(delivered);
                }

                var loaded = -1;
                // A load at the entry fills its variable or has no reader.
                if (row.Op == OpCode.LoadLocal && index >= argumentLoads && cacheable[(int)row.Operands[1]] && tracked[(int)row.Operands[0]])
                {
                    loaded = firstLocal + (int)row.Operands[1];
                }
                else if (row.Op is OpCode.BoolConst or OpCode.I32Const or OpCode.F64Const && tracked[(int)row.Operands[0]])
                {
                    var target = (int)row.Operands[0];
                    loaded = Constant(row.Op, row.Operands[1], target, from: -1);
                }
                else if (row.Op is OpCode.LoadField or OpCode.LoadField64 or OpCode.ArrLenF64 &&
                    tracked[(int)row.Operands[0]] && tracked[(int)row.Operands[1]])
                {
                    var from = held.GetValueOrDefault((int)row.Operands[1], (int)row.Operands[1]);
                    loaded = Constant(row.Op, (long)from << 32 | (row.Operands.Length > 2 ? row.Operands[2] : 0), (int)row.Operands[0], from);
                }
                else if (hasReads && !KeepsObjects(row.Op))
                {
                    hasReads = false;
                    foreach (var (key, _) in held)
                        if (key >= firstConstant && readFrom[key - firstConstant] >= 0)
                            held.Remove(key);
                }
                if (loaded >= 0 && held.TryGetValue(loaded, out var cached) &&
                    // A copy costs what a constant does, so take it only where it then disappears.
                    (row.Op == OpCode.LoadLocal || local[(int)row.Operands[0]] && movable[(int)row.Operands[0]]))
                {
                    var target = row.Operands[0];
                    row = new(OpCode.Move, [target, cached], row.Target);
                    if (edit)
                        rows[index] = row;
                    if (cached == target)
                        continue;
                    loaded = -1;
                }
                if (row.Op == OpCode.StoreLocal)
                    held.Remove(firstLocal + (int)row.Operands[0]);

                var writes = WritesFirstRegister(row.Op);
                if (edit)
                {
                    var roles = RmodV6Catalog.Describe(row.Op).Operands;
                    for (var operand = writes ? 1 : 0; operand < roles.Count; operand++)
                        if (row.NamesRegister(roles[operand]) && held.TryGetValue((int)row.Operands[operand], out var source))
                            row.Operands[operand] = source;
                }
                if (!writes)
                    continue;
                var destination = (int)row.Operands[0];
                if (edit)
                {
                    // spec: VM-VER-007(3). These readers take the handle under
                    // any ordinary reference type. Keep the check and its witness.
                    if ((row.Op is OpCode.TypeTest or OpCode.Cast or OpCode.CastNonNull or OpCode.IsAbsent ||
                         row.Op == OpCode.Move && descriptors[destination].Role == ValueSlotRole.Transport) &&
                        held.TryGetValue(~(int)row.Operands[1], out var narrower))
                        row.Operands[1] = narrower;
                    // spec: VM-VER-015(2). A fixed call window takes a 32-bit constant directly.
                    // A wide constant must be written to a register of its kind.
                    if (row.Op == OpCode.Move && descriptors[destination].Role == ValueSlotRole.Transport &&
                        literals.TryGetValue((int)row.Operands[1], out var literal))
                        rows[index] = row = new(literal.Op, [destination, literal.Value], row.Target);
                    if (row.Op is OpCode.BoolConst or OpCode.I32Const && tracked[destination])
                        literals[destination] = (row.Op, row.Operands[1]);
                    else
                        literals.Remove(destination);
                }
                var copied = row.Op == OpCode.Move && tracked[destination] && tracked[(int)row.Operands[1]]
                    ? held.GetValueOrDefault((int)row.Operands[1], (int)row.Operands[1]) : -1;
                if (copied == destination)
                    continue;
                Overwrite(held, destination);
                if (loaded >= 0 && (loaded < firstConstant || readFrom[loaded - firstConstant] != destination))
                    Remember(held, loaded, destination);
                if (copied >= 0 && descriptors[copied] == descriptors[destination])
                    Remember(held, destination, copied);
                else if (copied >= 0 && IsReference(descriptors[copied]) && IsReference(descriptors[destination]))
                    Remember(held, ~destination, held.GetValueOrDefault(~copied, copied));
            }
        }

        int Constant(OpCode op, long value, int target, int from)
        {
            var constant = (op, value, descriptors[target]);
            if (!constants.TryGetValue(constant, out var known))
            {
                constants.Add(constant, known = firstConstant + constants.Count);
                readFrom.Add(from);
            }
            return known;
        }

        void Remember(Dictionary<int, int> held, int key, int source)
        {
            held[key] = source;
            Note(key, source);
        }

        // A fresh register usually has no dependents. A stale bit only costs a scan.
        void Note(int key, int source)
        {
            used[source] = true;
            if (key >= firstConstant && readFrom[key - firstConstant] is var from && from >= 0)
            {
                used[from] = true;
                hasReads = true;
            }
        }

        void Overwrite(Dictionary<int, int> held, int register)
        {
            if (held.Count == 0)
                return;
            held.Remove(register);
            held.Remove(~register);
            if (!used[register])
                return;
            used[register] = false;
            foreach (var (key, source) in held)
                if (source == register || key >= firstConstant && readFrom[key - firstConstant] == register)
                    held.Remove(key);
        }
    }

    // Past this many facts a function's blocks are forwarded one by one, which bounds the work.
    private const int MaximumFacts = 1 << 20;

    internal static bool IsMovable(ValueSlotDescriptor slot) =>
        slot.Role != ValueSlotRole.Transport && slot.Kind is CompilerValueKind.I32 or CompilerValueKind.I64 or
            CompilerValueKind.F64 or CompilerValueKind.U8 or CompilerValueKind.Bool or
            CompilerValueKind.Reference or CompilerValueKind.Handle;

    // How many cells from r0 on an instruction uses without naming them: its result and its arguments.
    // What was moved into the arguments of a call keeps those.
    private static int FixedWindow(Instruction row) => row.Op switch
    {
        OpCode.CallIntrinsic => 1 + (int)row.Operands[1],
        OpCode.IsolateSpawn => 4,
        OpCode.Call or OpCode.CallNative => 1,
        _ => 0,
    };

    private static bool IsReference(ValueSlotDescriptor slot) =>
        slot is { Role: ValueSlotRole.Ordinary, Kind: CompilerValueKind.Reference or CompilerValueKind.Handle };

    private static int? ResultRegister(Instruction row)
    {
        if (row.Op == OpCode.CallIntrinsic)
            return 0;
        var roles = RmodV6Catalog.Describe(row.Op).Operands;
        for (var operand = 0; operand < roles.Count; operand++)
            if (roles[operand] == OperandRole.ResultRegister && row.Operands[operand] != RmodV6Catalog.NoCallResult)
                return (int)row.Operands[operand];
        return null;
    }

    // spec: CMP-IR-018(2), VM-EXEC-019(1). Integer arithmetic wraps, and binary64 arithmetic
    // and comparisons give a value for every operand, so one whose result nobody reads can go.
    // Integer division and remainder, checked conversions and calls can trap or have effects.
    private static bool IsTotal(OpCode op) => op is
        OpCode.Move or OpCode.BoolConst or OpCode.I32Const or OpCode.F64Const or
        OpCode.BoolNot or OpCode.BoolAnd or OpCode.BoolOr or
        OpCode.I32Add or OpCode.I32Test or OpCode.I32And or OpCode.I32Or or OpCode.I32Xor or
        OpCode.I32ShiftLeft or OpCode.I32ShiftRight or OpCode.I32ShiftRightUnsigned or OpCode.U8Wrap or
        OpCode.F64Add or OpCode.F64Subtract or OpCode.F64Multiply or OpCode.F64Divide or OpCode.F64Remainder or OpCode.F64Negate or
        OpCode.F64Equal or OpCode.F64NotEqual or OpCode.F64LessThan or OpCode.F64LessThanOrEqual or
        OpCode.F64GreaterThan or OpCode.F64GreaterThanOrEqual or
        OpCode.I32ToF64 or OpCode.U32ToF64 or OpCode.F64ToI32Wrap;

    // Instructions that change no object or array and run no other code.
    private static bool KeepsObjects(OpCode op) => IsTotal(op) || op is
        OpCode.StringConst or OpCode.ConstTid or OpCode.LoadLocal or OpCode.StoreLocal or OpCode.NewObject or
        OpCode.LoadField or OpCode.LoadField64 or OpCode.LoadFieldWide or OpCode.ArrLenF64 or OpCode.ArrGetI32 or OpCode.ArrGetF64 or
        OpCode.I32Equal or OpCode.I32NotEqual or OpCode.I32LessThan or OpCode.StringEqual or OpCode.F64ToI32 or
        OpCode.TypeTest or OpCode.IsAbsent or OpCode.ArrayView or OpCode.Cast or OpCode.CastNonNull or
        OpCode.Branch or OpCode.BranchTrue or OpCode.BranchFalse;

    private readonly record struct Instruction(OpCode Op, long[] Operands, int? Target)
    {
        public CallWindow Window { get; init; }
        public bool SingleArgument { get; init; }

        public bool NamesRegister(OperandRole role) =>
            role == OperandRole.Register || SingleArgument && role == OperandRole.WindowBase;
    }

    private static bool WritesFirstRegister(OpCode op) =>
        RmodV6Catalog.Describe(op).Operands is [OperandRole.Register, ..] &&
        op is not (OpCode.SetOrAppend or OpCode.Guard or OpCode.BranchTable or
            OpCode.ArrSetI32 or OpCode.ArrSetF64 or OpCode.BranchTrue or OpCode.BranchFalse or OpCode.Return or
            OpCode.TaskStart or OpCode.TaskView or OpCode.Await or OpCode.FiberReact or OpCode.FiberPending or
            OpCode.FiberFulfill or OpCode.FiberReject or OpCode.StoreField or OpCode.StoreField64 or OpCode.StoreFieldWide);

    // The registers an instruction reads, as a range of one list for the body, and the one it writes or -1.
    private readonly record struct Flow(int FirstRead, int EndOfReads, int Write);

    private static Flow Accesses(Instruction row, bool[] tracked, List<int> reads)
    {
        var roles = RmodV6Catalog.Describe(row.Op).Operands;
        var writes = WritesFirstRegister(row.Op);
        var write = writes ? (int)row.Operands[0] : ResultRegister(row) ?? -1;
        var start = reads.Count;
        for (var operand = writes ? 1 : 0; operand < roles.Count; operand++)
            if (row.NamesRegister(roles[operand]) && tracked[(int)row.Operands[operand]])
                reads.Add((int)row.Operands[operand]);
        for (var cell = row.Window.Base; cell < row.Window.Base + row.Window.Count; cell++)
            if (tracked[cell])
                reads.Add(cell);
        return new(start, reads.Count, write >= 0 && tracked[write] ? write : -1);
    }

    // The registers keep what they hold when a handler of their frame is entered.
    private sealed record Block(int Index, int Start, int End, int[] Successors, int[] Handlers)
    {
        public int[] LiveIn { get; set; } = [];
    }

    private static void LiveAfter(Block block, Block[] blocks, HashSet<int> live, HashSet<int> handled)
    {
        live.Clear();
        handled.Clear();
        foreach (var successor in block.Successors)
            foreach (var register in blocks[successor].LiveIn)
                live.Add(register);
        foreach (var handler in block.Handlers)
            foreach (var register in blocks[handler].LiveIn)
            {
                live.Add(register);
                handled.Add(register);
            }
    }

    private static bool Terminates(OpCode op) =>
        op is OpCode.Return or OpCode.Throw or OpCode.RethrowHandler;

    private static Block[] BuildBlocks(Instruction[] rows, List<ProtectedRun> protectedRuns)
    {
        var starts = new bool[rows.Length + 1];
        starts[0] = true;
        for (var i = 0; i < rows.Length; i++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            if (rows[i].Target is { } target)
                starts[target] = true;
            if (rows[i].Target is not null || rows[i].Op == OpCode.BranchTable || Terminates(rows[i].Op))
                starts[i + 1] = true;
        }
        foreach (var run in protectedRuns)
            starts[run.Start] = starts[run.End] = starts[run.Handler] = true;
        var indexes = new int[rows.Length];   // the block that starts at an instruction
        var count = 0;
        for (var i = 0; i < rows.Length; i++)
            if (starts[i])
                indexes[i] = count++;
        var blocks = new Block[count];
        for (var (index, start) = (0, 0); index < count; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var end = start + 1;
            while (end < rows.Length && !starts[end])
                end++;
            var last = rows[end - 1];
            // A rethrow names the handler that caught the error. It does not go there.
            var branch = last.Op != OpCode.RethrowHandler && last.Target is { } target && target < rows.Length ? indexes[target] : -1;
            var next = index + 1 < count && last.Op != OpCode.Branch && !Terminates(last.Op) ? index + 1 : -1;
            int[] successors = last.Op == OpCode.BranchTable
                ? Enumerable.Range(index + 1, (int)last.Operands[1] + 1).ToArray()
                : branch < 0 ? next < 0 ? [] : [next] : next < 0 ? [branch] : [branch, next];
            blocks[index] = new(index, start, end, successors, HandlersAt(start));
            start = end;
        }
        return blocks;

        int[] HandlersAt(int start)
        {
            List<int>? handlers = null;
            foreach (var run in protectedRuns)
                if (run.Start <= start && start < run.End && handlers?.Contains(indexes[run.Handler]) != true)
                    (handlers ??= []).Add(indexes[run.Handler]);
            return handlers?.ToArray() ?? [];
        }
    }
}
