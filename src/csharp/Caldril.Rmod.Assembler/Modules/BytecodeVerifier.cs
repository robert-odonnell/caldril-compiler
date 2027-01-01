using System.Buffers.Binary;
using System.Collections.Frozen;
using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Rmod;

namespace Caldril.Modules;

internal static partial class BytecodeVerifier
{
    private readonly record struct DecodedInstruction(
        uint Offset,
        uint NextOffset,
        OpCode OpCode,
        ImmutableArray<long> Operands);

    /// <summary>The instructions of a body by the offset of their first byte.</summary>
    private readonly struct InstructionIndex
    {
        private readonly ImmutableArray<DecodedInstruction> instructions;
        private readonly int[] ordinals;   // for each byte of code, one more than the ordinal of the instruction there, or 0

        internal InstructionIndex(ImmutableArray<DecodedInstruction> instructions, int codeLength)
        {
            this.instructions = instructions;
            ordinals = new int[codeLength];
            for (var index = 0; index < instructions.Length; index++)
                ordinals[instructions[index].Offset] = index + 1;
        }

        internal bool Contains(uint offset) => offset < (uint)ordinals.Length && ordinals[offset] != 0;

        internal bool TryGetValue(uint offset, out DecodedInstruction instruction)
        {
            if (!Contains(offset))
            {
                instruction = default;
                return false;
            }
            instruction = instructions[ordinals[offset] - 1];
            return true;
        }
    }

    /// <summary>One operand's required register kind, with the phrase naming it in diagnostics.</summary>
    private readonly record struct OperandKindRule(
        int Operand,
        CompilerValueKind Kind,
        string Context,
        bool AcceptsByte = false);

    /// <summary>
    /// The per-opcode operand register-kind contract. Holding it as data rather than as a switch
    /// arm per opcode puts the whole contract in one readable place, so a missing or mistyped
    /// operand rule is visible by inspection against the RMOD opcode table. Opcodes that need
    /// more than a kind comparison keep their bespoke check in <see cref="VerifyRegisterKinds"/>.
    /// </summary>
    private static readonly FrozenDictionary<OpCode, ImmutableArray<OperandKindRule>> RequiredOperandKinds =
        new Dictionary<OpCode, ImmutableArray<OperandKindRule>>
        {
            [OpCode.ConstTid] = [new(0, CompilerValueKind.TypeWitness, "type-id constant destination")],
            [OpCode.Providers] = [new(0, CompilerValueKind.Reference, "providers destination")],
            [OpCode.FiberPending] = [new(1, CompilerValueKind.Capability, "settlement capability")],
            [OpCode.FiberForwardFault] = [new(0, CompilerValueKind.Bool, "forward result"), new(2, CompilerValueKind.Capability, "settlement capability")],
            [OpCode.FiberClaim] = [new(0, CompilerValueKind.Bool, "claim result"), new(2, CompilerValueKind.Capability, "settlement capability")],
            [OpCode.FiberFulfill] = [new(1, CompilerValueKind.Capability, "settlement capability")],
            [OpCode.FiberReject] = [new(1, CompilerValueKind.Capability, "settlement capability")],
            [OpCode.FiberReact] = [
                new(2, CompilerValueKind.Handle, "reaction closure")],
            [OpCode.ProviderCreate] = [
                new(0, CompilerValueKind.Reference, "provider_create destination"),
                new(1, CompilerValueKind.Reference, "provider_create collection"),
                new(2, CompilerValueKind.I32, "provider_create index")],
            [OpCode.MakeInterface] =
            [
                new(0, CompilerValueKind.Reference, "interface destination"),
                new(1, CompilerValueKind.Reference, "interface source object"),
                new(2, CompilerValueKind.TypeWitness, "interface exact type"),
            ],
            [OpCode.U8Wrap] = [new(0, CompilerValueKind.U8, "u8-wrap destination")],
            [OpCode.F64ToI32Wrap] = UnaryKinds(CompilerValueKind.I32, CompilerValueKind.F64),
            [OpCode.I32ShiftRightUnsigned] = BinaryKinds(CompilerValueKind.I32, CompilerValueKind.I32),
            [OpCode.U32ToF64] = UnaryKinds(CompilerValueKind.F64, CompilerValueKind.I32),
            [OpCode.F64Add] = [new(0, CompilerValueKind.F64, "f64 operand 0"), new(1, CompilerValueKind.F64, "f64 operand 1"), new(2, CompilerValueKind.F64, "f64 operand 2")],
            [OpCode.F64Subtract] = [new(0, CompilerValueKind.F64, "f64 operand 0"), new(1, CompilerValueKind.F64, "f64 operand 1"), new(2, CompilerValueKind.F64, "f64 operand 2")],
            [OpCode.F64Multiply] = [new(0, CompilerValueKind.F64, "f64 operand 0"), new(1, CompilerValueKind.F64, "f64 operand 1"), new(2, CompilerValueKind.F64, "f64 operand 2")],
            [OpCode.F64Divide] = [new(0, CompilerValueKind.F64, "f64 operand 0"), new(1, CompilerValueKind.F64, "f64 operand 1"), new(2, CompilerValueKind.F64, "f64 operand 2")],
            [OpCode.F64Remainder] = [new(0, CompilerValueKind.F64, "f64 operand 0"), new(1, CompilerValueKind.F64, "f64 operand 1"), new(2, CompilerValueKind.F64, "f64 operand 2")],
            [OpCode.F64Const] = [new(0, CompilerValueKind.F64, "f64 constant destination")],
            [OpCode.F64Negate] = [new(0, CompilerValueKind.F64, "f64 operand 0"), new(1, CompilerValueKind.F64, "f64 operand 1")],
            [OpCode.F64Equal] = [new(0, CompilerValueKind.Bool, "f64 operand 0"), new(1, CompilerValueKind.F64, "f64 operand 1"), new(2, CompilerValueKind.F64, "f64 operand 2")],
            [OpCode.F64NotEqual] = [new(0, CompilerValueKind.Bool, "f64 operand 0"), new(1, CompilerValueKind.F64, "f64 operand 1"), new(2, CompilerValueKind.F64, "f64 operand 2")],
            [OpCode.F64LessThan] = [new(0, CompilerValueKind.Bool, "f64 operand 0"), new(1, CompilerValueKind.F64, "f64 operand 1"), new(2, CompilerValueKind.F64, "f64 operand 2")],
            [OpCode.F64LessThanOrEqual] = [new(0, CompilerValueKind.Bool, "f64 operand 0"), new(1, CompilerValueKind.F64, "f64 operand 1"), new(2, CompilerValueKind.F64, "f64 operand 2")],
            [OpCode.F64GreaterThan] = [new(0, CompilerValueKind.Bool, "f64 operand 0"), new(1, CompilerValueKind.F64, "f64 operand 1"), new(2, CompilerValueKind.F64, "f64 operand 2")],
            [OpCode.F64GreaterThanOrEqual] = [new(0, CompilerValueKind.Bool, "f64 operand 0"), new(1, CompilerValueKind.F64, "f64 operand 1"), new(2, CompilerValueKind.F64, "f64 operand 2")],
            [OpCode.I64ToF64] = [new(0, CompilerValueKind.F64, "I64ToF64 operand 0"), new(1, CompilerValueKind.I64, "I64ToF64 operand 1")],
            [OpCode.I32ToF64] = [new(0, CompilerValueKind.F64, "I32ToF64 operand 0")],
            [OpCode.F64ToI32] = [new(0, CompilerValueKind.I32, "F64ToI32 operand 0"), new(1, CompilerValueKind.F64, "F64ToI32 operand 1")],
        }.ToFrozenDictionary();

    private static ImmutableArray<OperandKindRule> UnaryKinds(CompilerValueKind destination, CompilerValueKind source) =>
        [new(0, destination, "destination"), new(1, source, "operand", source == CompilerValueKind.I32)];

    private static ImmutableArray<OperandKindRule> BinaryKinds(CompilerValueKind destination, CompilerValueKind source) =>
        [new(0, destination, "destination"), new(1, source, "left operand", source == CompilerValueKind.I32),
         new(2, source, "right operand", source == CompilerValueKind.I32)];

    /// <summary>
    /// How many leading operands each opcode takes as plain value registers, which therefore may
    /// not be a type-witness or token. It is a count rather than "all operands" because the
    /// trailing operand of a const or branch is an immediate or a branch target, not a register.
    /// </summary>
    private static readonly FrozenDictionary<OpCode, int> ValueRegisterOperands =
        new Dictionary<OpCode, int>
        {
            [OpCode.I32Const] = 1,
            [OpCode.BoolConst] = 1,
            [OpCode.BranchTrue] = 1,
            [OpCode.BranchFalse] = 1,
            [OpCode.BoolNot] = 2,
            [OpCode.I32Add] = 3,
            [OpCode.I32And] = 3,
            [OpCode.I32Or] = 3,
            [OpCode.I32Xor] = 3,
            [OpCode.I32ShiftLeft] = 3,
            [OpCode.I32ShiftRight] = 3,
            [OpCode.StringEqual] = 3,
            [OpCode.I32LessThan] = 3,
            [OpCode.BoolAnd] = 3,
            [OpCode.BoolOr] = 3,
            [OpCode.U8Wrap] = 2,
            [OpCode.I32ToF64] = 2,
        }.ToFrozenDictionary();

    internal static void Verify(
        ModuleImage image,
        int functionIndex,
        CompiledFunction function,
        ImmutableArray<string>.Builder errors)
    {
        Verify(
            image,
            function,
            $"Function {functionIndex} ('{function.Identity.Name}')",
            errors);
    }

    internal static void Verify(
        ModuleImage image,
        int templateIndex,
        TemplateBody template,
        ImmutableArray<string>.Builder errors)
    {
        Verify(
            image,
            new CompiledFunction(template.Identity, template.Signature, template.Body),
            $"Template {templateIndex} ('{template.Identity.Name}')",
            errors);
    }

    private static void Verify(
        ModuleImage image,
        CompiledFunction function,
        string prefix,
        ImmutableArray<string>.Builder errors)
    {
        var body = function.Body;
        var frame = body.Frame;

        VerifyFrame(frame, prefix, errors);

        if (body.Code.IsDefaultOrEmpty)
        {
            errors.Add($"{prefix} has no bytecode.");
            return;
        }

        if (!TryDecode(body.Code.AsSpan(), out var instructions, out var decodeError))
        {
            errors.Add($"{prefix} {decodeError}");
            return;
        }

        var instructionOffsets = new InstructionIndex(instructions, body.Code.Length);

        if (!MissEdgesValid(body, instructions, instructionOffsets))
            errors.Add($"{prefix} unproven register after an optional read miss.");
        VerifyExceptionMetadata(body, instructionOffsets, image.ErrorCodes.Length, prefix, errors);
        VerifyDebugSpans(image, body, instructionOffsets, prefix, errors);
        VerifyIndirectCallEvidence(image, function, instructions, prefix, errors);
        var callTemplateInstructions = VerifyCallTemplatePatches(
            image,
            function,
            instructionOffsets,
            prefix,
            errors);
        var importedTokenInstructions = VerifyTokenRelocations(image, body, instructions, prefix, errors);
        var constTidPatches = VerifyConstTidPatches(
            function,
            instructionOffsets,
            prefix,
            errors);
        foreach (var instruction in instructions)
        {
            if (RmodV6Catalog.HasImmediateTypeOperand(instruction.OpCode))
                VerifyImmediateTypeOperand(image, function, instruction, constTidPatches, prefix, errors);
            if (instruction.OpCode == OpCode.NewObject)
                VerifyNewObject(image, function, instruction, constTidPatches, prefix, errors);
            if (instruction.OpCode is OpCode.Guard or OpCode.BranchTable or OpCode.TryUnit or OpCode.UnitCode or
                OpCode.TryElem or OpCode.ElemAt or OpCode.SetOrAppend or OpCode.I32Test &&
                CheckedAccess(image, function, instruction, instructionOffsets) is { } issue)
                errors.Add(At(prefix, instruction, issue));
            if (instruction.OpCode == OpCode.IsAbsent)
                VerifyAbsentTest(image, function, instruction, prefix, errors);
            VerifyInstruction(
                image,
                function,
                instruction,
                instructionOffsets,
                callTemplateInstructions,
                importedTokenInstructions,
                prefix,
                errors);
        }
    }

    // spec: RMOD-SECTIONS-011(1), RMOD-SECTIONS-011(2), VM-VER-021(1)
    private static HashSet<uint> VerifyTokenRelocations(ModuleImage image, FunctionBodyImage body,
        ImmutableArray<DecodedInstruction> instructions, string prefix, ImmutableArray<string>.Builder errors)
    {
        var valid = new HashSet<uint>();
        if (body.Relocations.IsDefaultOrEmpty || !body.Relocations.Any(static relocation => relocation is BodyRelocationSite.TokenIndex))
            return valid;
        var sites = instructions.Where(static instruction => instruction.OpCode is OpCode.Providers)
            .ToDictionary(static instruction => instruction.Offset);
        var imports = image.Imports.OfType<ModuleImport.Token>().ToLookup(import => import.TargetIdentity);
        foreach (var token in body.Relocations.OfType<BodyRelocationSite.TokenIndex>())
        {
            var pc = token.Destination.Instruction.Value;
            if (token.Destination.OperandOrdinal != RmodV6Catalog.ProviderTokenOperand.OperandOrdinal ||
                !sites.TryGetValue(pc, out var instruction) || instruction.Operands[token.Destination.OperandOrdinal] != 0 ||
                !imports.Contains(token.Token) || !valid.Add(pc))
            {
                errors.Add($"{prefix} token relocation at pc={pc} requires a unique token index placeholder and a matching token import.");
                continue;
            }
            if (imports[token.Token].Any(import => import.Kind != TokenKind.Provision))
                errors.Add(At(prefix, instruction, "PROVIDERS requires a provision token"));
        }
        return valid;
    }

    private static void VerifyIndirectCallEvidence(
        ModuleImage image,
        CompiledFunction function,
        ImmutableArray<DecodedInstruction> instructions,
        string prefix,
        ImmutableArray<string>.Builder errors)
    {
        var body = function.Body;
        if (body.IndirectCalls.IsDefault)
        {
            errors.Add($"{prefix} indirect-call evidence table is uninitialized.");
            return;
        }

        var indirectInstructions = instructions
            .Where(static instruction => instruction.OpCode is
                OpCode.CallVirtualWindow or OpCode.CallInterfaceWindow)
            .ToDictionary(static instruction => instruction.Offset);
        // spec: VM-LOAD-015(1) — every closure call names its site signature
        // (mandatory, the owner's item 64 of note 14).
        var closureCalls = instructions
            .Where(static instruction => instruction.OpCode is OpCode.CallClosureWindow or OpCode.CallAdapted)
            .ToDictionary(static instruction => instruction.Offset);
        var evidenceByPc = new Dictionary<uint, IndirectCallEvidence>(body.IndirectCalls.Length);
        for (var index = 0; index < body.IndirectCalls.Length; index++)
        {
            var evidence = body.IndirectCalls[index];
            var context = $"{prefix} indirect-call evidence {index}";
            if (evidence is null)
            {
                errors.Add($"{context} is missing.");
                continue;
            }

            var pc = evidence.Instruction.Value;
            if (!evidenceByPc.TryAdd(pc, evidence))
            {
                errors.Add($"{context} duplicates evidence for pc=0x{pc:x4}.");
                continue;
            }
            if (closureCalls.TryGetValue(pc, out var closureCall))
            {
                VerifyIndirectWindow(image, function, evidence, closureCall, prefix, errors);
                VerifyClosureCallEvidence(evidence, closureCall, context, errors);   // BytecodeVerifier.ClosureSites.cs
                continue;
            }
            if (!indirectInstructions.TryGetValue(pc, out var instruction))
            {
                errors.Add($"{context} does not identify an indirect call instruction.");
                continue;
            }
            VerifyIndirectWindow(image, function, evidence, instruction, prefix, errors);
            if (!Enum.IsDefined(evidence.Kind))
            {
                errors.Add($"{context} has an unknown dispatch kind.");
            }
            else
            {
                var expected = instruction.OpCode == OpCode.CallVirtualWindow
                    ? IndirectCallDispatchKind.Virtual
                    : IndirectCallDispatchKind.Interface;
                if (evidence.Kind != expected)
                {
                    errors.Add(
                        $"{context} dispatch kind {evidence.Kind} does not match " +
                        $"{instruction.OpCode}.");
                }
            }
            if (instruction.Operands[3] < 0 ||
                evidence.Slot != checked((uint)instruction.Operands[3]))
            {
                errors.Add(
                    $"{context} slot {evidence.Slot} does not match encoded slot " +
                    $"{instruction.Operands[3]}.");
            }
        }

        foreach (var instruction in indirectInstructions.Values)
        {
            if (!evidenceByPc.ContainsKey(instruction.Offset))
            {
                errors.Add(At(
                    prefix,
                    instruction,
                    "indirect call has no matching evidence record"));
            }
        }
        foreach (var instruction in closureCalls.Values)
        {
            if (!evidenceByPc.ContainsKey(instruction.Offset))
            {
                errors.Add(At(
                    prefix,
                    instruction,
                    "closure call has no Closure evidence naming its site signature"));
            }
        }
    }

    private static void VerifyFrame(
        FunctionFrame frame,
        string prefix,
        ImmutableArray<string>.Builder errors)
    {
        if (frame.RegisterCount > ushort.MaxValue)
            errors.Add($"{prefix} register count {frame.RegisterCount} exceeds the RMOD u16 field.");
        if (frame.LocalCount > ushort.MaxValue)
            errors.Add($"{prefix} local count {frame.LocalCount} exceeds the RMOD u16 field.");
        if (frame.ArgumentCount > ushort.MaxValue)
            errors.Add($"{prefix} argument count {frame.ArgumentCount} exceeds the RMOD u16 field.");
        if (frame.ArgumentCount > frame.LocalCount)
            errors.Add($"{prefix} has {frame.ArgumentCount} arguments but only {frame.LocalCount} locals.");

        VerifyOptionalTableLength(
            frame.Registers,
            frame.RegisterCount,
            "register descriptor",
            prefix,
            errors);
        VerifyOptionalTableLength(
            frame.Locals,
            frame.LocalCount,
            "local descriptor",
            prefix,
            errors);
        VerifyOptionalTableLength(
            frame.LocalStorage,
            frame.LocalCount,
            "local storage",
            prefix,
            errors);

        if (frame.LocalMemoryReferenceOffsets.IsDefault)
        {
            errors.Add($"{prefix} local memory reference-offset table is uninitialized.");
            return;
        }

        if (frame.LocalStorage.IsDefault)
        {
            errors.Add($"{prefix} local storage table is uninitialized.");
            return;
        }

        // spec: OPCODE-003(1). The loader refuses the same frames (module_image.h, usesFrameMemory).
        if (frame.LocalMemorySize != 0 || frame.ReturnMemorySize != 0 || !frame.LocalMemoryReferenceOffsets.IsEmpty ||
            frame.LocalStorage.Any(static storage => storage.Kind != LocalStorageKind.Slot) ||
            HasAddress(frame.Registers) || HasAddress(frame.Locals))
            errors.Add($"{prefix} has a struct or an address in its frame, which modules no longer use: build the module again with a current compiler.");
    }

    private static bool HasAddress(ImmutableArray<ValueSlotDescriptor> slots) =>
        !slots.IsDefault && slots.Any(static slot => slot.Kind == CompilerValueKind.Address);

    private static void VerifyOptionalTableLength<T>(
        ImmutableArray<T> table,
        uint expected,
        string tableName,
        string prefix,
        ImmutableArray<string>.Builder errors)
    {
        if (table.IsDefault)
        {
            errors.Add($"{prefix} {tableName} table is uninitialized.");
            return;
        }

        if (!table.IsEmpty && (uint)table.Length != expected)
            errors.Add($"{prefix} {tableName} table has {table.Length} entries; expected {expected}.");
    }

    private static void VerifyExceptionMetadata(
        FunctionBodyImage body,
        InstructionIndex instructionOffsets,
        int errorCodeCount,
        string prefix,
        ImmutableArray<string>.Builder errors)
    {
        if (body.TryRegions.IsDefault || body.Handlers.IsDefault)
        {
            errors.Add($"{prefix} exception metadata is uninitialized.");
            return;
        }

        var catchHandlerOffsets = new HashSet<uint>();
        for (var i = 0; i < body.Handlers.Length; i++)
        {
            var handler = body.Handlers[i];
            if (!Enum.IsDefined(handler.Kind))
                errors.Add($"{prefix} handler {i} has an unknown kind.");
            if (!instructionOffsets.Contains(handler.Handler.Value))
                errors.Add($"{prefix} handler {i} does not start on an instruction boundary.");
            if (handler.Kind == ExceptionHandlerKind.Catch && handler.CatchCode is null)
            {
                errors.Add($"{prefix} catch handler {i} has no catch code.");
            }
            // spec: VM-TRAP-016(1) — a catalogue code or an existing ERROR_CODES
            // entry.
            if (handler.CatchCode is { } code && CodeOperand.FromWire(code.Value, errorCodeCount) is null)
            {
                errors.Add($"{prefix} catch handler {i} names code operand {code.Value}, which names no error code.");
            }
            if (handler.Kind == ExceptionHandlerKind.Catch &&
                !catchHandlerOffsets.Add(handler.Handler.Value))
            {
                errors.Add(
                    $"{prefix} catch handler PC {handler.Handler.Value} is used more than once.");
            }
            if (handler.Kind == ExceptionHandlerKind.Finally && handler.CatchCode is not null)
                errors.Add($"{prefix} finally handler {i} has a catch code.");
        }

        var codeLength = (uint)body.Code.Length;
        for (var i = 0; i < body.TryRegions.Length; i++)
        {
            var region = body.TryRegions[i];
            // VM-VER-003(2): regions cover whole instructions, up to the end of the body.
            if (!instructionOffsets.Contains(region.Start.Value))
                errors.Add($"{prefix} try region {i} does not start on an instruction boundary.");
            if (region.End.Value != codeLength && !instructionOffsets.Contains(region.End.Value))
                errors.Add($"{prefix} try region {i} does not end on an instruction boundary.");
            if (region.Start.Value >= region.End.Value || region.End.Value > codeLength)
                errors.Add($"{prefix} try region {i} has an invalid code range.");
            if (region.Handlers.Start > ushort.MaxValue || region.Handlers.Count > ushort.MaxValue)
                errors.Add($"{prefix} try region {i} handler range exceeds an RMOD u16 field.");
            if (!TryAdd(region.Handlers.Start, region.Handlers.Count, out var handlerEnd) ||
                handlerEnd > (uint)body.Handlers.Length)
            {
                errors.Add($"{prefix} try region {i} has an out-of-range handler slice.");
            }
        }
    }

    private static void VerifyDebugSpans(
        ModuleImage image,
        FunctionBodyImage body,
        InstructionIndex instructionOffsets,
        string prefix,
        ImmutableArray<string>.Builder errors)
    {
        if (body.DebugSpans.IsDefault)
        {
            errors.Add($"{prefix} debug-span table is uninitialized.");
            return;
        }

        var codeLength = (uint)body.Code.Length;
        for (var i = 0; i < body.DebugSpans.Length; i++)
        {
            var span = body.DebugSpans[i];
            if (!instructionOffsets.Contains(span.Start.Value))
                errors.Add($"{prefix} debug span {i} does not start on an instruction boundary.");
            if (span.End.Value != codeLength && !instructionOffsets.Contains(span.End.Value))
                errors.Add($"{prefix} debug span {i} does not end on an instruction boundary.");
            if (span.Start.Value >= span.End.Value || span.End.Value > codeLength)
                errors.Add($"{prefix} debug span {i} has an invalid code range.");
            if (!span.Source.Document.IsValid || span.Source.Document.Value > image.Strings.Length)
                errors.Add($"{prefix} debug span {i} has an invalid document string ID.");
            if (!TryAdd(span.Source.Start, span.Source.Length, out _))
                errors.Add($"{prefix} debug span {i} source range overflows u32.");
        }
    }

    private static void VerifyInstruction(
        ModuleImage image,
        CompiledFunction function,
        DecodedInstruction instruction,
        InstructionIndex instructionOffsets,
        HashSet<uint> callTemplateInstructions,
        HashSet<uint> importedTokenInstructions,
        string prefix,
        ImmutableArray<string>.Builder errors)
    {
        var frame = function.Body.Frame;
        var descriptor = RmodV6Catalog.Describe(instruction.OpCode);
        for (var operandIndex = 0; operandIndex < descriptor.Operands.Count; operandIndex++)
        {
            var value = instruction.Operands[operandIndex];
            var role = descriptor.Operands[operandIndex];
            switch (role)
            {
                case OperandRole.Register when (ulong)value >= frame.RegisterCount:
                    errors.Add(At(prefix, instruction, $"register r{value} is out of range"));
                    break;
                case OperandRole.Local when (ulong)value >= frame.LocalCount:
                    errors.Add(At(prefix, instruction, $"local l{value} is out of range"));
                    break;
                case OperandRole.Function when
                    (ulong)value >= (uint)image.Functions.Length &&
                    !callTemplateInstructions.Contains(instruction.Offset):
                    errors.Add(At(prefix, instruction, $"function index {value} is out of range"));
                    break;
                case OperandRole.Import when (ulong)value >= (uint)image.Imports.Length:
                    errors.Add(At(prefix, instruction, $"import index {value} is out of range"));
                    break;
                case OperandRole.TokenIndex when (ulong)value >= (uint)image.Tokens.Length &&
                    !importedTokenInstructions.Contains(instruction.Offset):
                    errors.Add(At(prefix, instruction, $"token index {value} is out of range"));
                    break;
                case OperandRole.TokenIndex when
                    !importedTokenInstructions.Contains(instruction.Offset) &&
                    image.Tokens.Values[(int)value]?.Kind != TokenKind.Provision:
                    errors.Add(At(prefix, instruction, "PROVIDERS requires a provision token"));
                    break;
            }
        }

        switch (instruction.OpCode)
        {
            // spec: VM-VER-017(6). The linked contract fixes the role of an imported base.
            case OpCode.TaskStart when !TaskBase(image, frame, instruction.Operands[0]) ||
                !HasReactionWorker(frame, instruction.Operands[1]):
            case OpCode.TaskView when instruction.Operands[0] == instruction.Operands[1] ||
                !TaskBase(image, frame, instruction.Operands[0]) || !TaskBase(image, frame, instruction.Operands[1]):
            case OpCode.TaskId when !HasOrdinaryBuiltIn(frame, instruction.Operands[0], ModuleBuiltInType.Int32) ||
                !TaskBase(image, frame, instruction.Operands[1]):
            case OpCode.Await when instruction.Operands[1] > 1 || !TaskBase(image, frame, instruction.Operands[0]):
                errors.Add(At(prefix, instruction, "invalid task operand or await mode"));
                break;
            // VM-VER-015(10), VM-FIBER-006(4): a transport slot cannot stand in for a settlement capability.
            case OpCode.FiberForwardFault or OpCode.FiberPending or OpCode.FiberClaim or OpCode.FiberFulfill or OpCode.FiberReject:
                // VM-VER-015(11): reject unknown modes and unresolved code operands.
                if (instruction.OpCode == OpCode.FiberForwardFault &&
                    (instruction.Operands[3] > 0x1ffff || CodeOperand.FromWire((ushort)(instruction.Operands[3] & 0xffff), image.ErrorCodes.Length) is null))
                    errors.Add(At(prefix, instruction, "invalid FIBER_FORWARD_FAULT mode or error code"));
                var claim = instruction.OpCode is OpCode.FiberClaim or OpCode.FiberForwardFault;
                var cap = instruction.Operands[claim ? 2 : 1];
                if ((!NumericTicket(frame, instruction.Operands[claim ? 1 : 0]) &&
                     !TaskBase(image, frame, instruction.Operands[claim ? 1 : 0])) ||
                    !HasOrdinaryBuiltIn(frame, cap, ModuleBuiltInType.Settlement) || frame.Registers[(int)cap] is not
                        { Role: ValueSlotRole.Ordinary, Kind: CompilerValueKind.Capability,
                          SemanticType: ModuleTypeReference.Closed { Type.Nullability: ModuleNullability.NonNullable } } ||
                    claim && !HasOrdinaryBuiltIn(frame, instruction.Operands[0], ModuleBuiltInType.Boolean))
                    errors.Add(At(prefix, instruction, "invalid deferred task operands"));
                break;
            case OpCode.FiberReact when
                !(NumericTicket(frame, instruction.Operands[0]) &&
                  NumericTicket(frame, instruction.Operands[1]) ||
                  TaskBase(image, frame, instruction.Operands[0]) && TaskBase(image, frame, instruction.Operands[1]) &&
                  instruction.Operands[0] != instruction.Operands[1]) ||
                !HasReactionWorker(frame, instruction.Operands[2]):
                errors.Add(At(prefix, instruction, "FIBER_REACT requires two fiber ids or two tasks and a () => void worker"));
                break;
            // spec: VM-VER-021(2)
            case OpCode.Providers when !HasProviderArray(frame, instruction.Operands[0]):
                errors.Add(At(prefix, instruction, "providers requires an ordinary string array destination"));
                break;
            case OpCode.ProviderCreate when !HasProviderArray(frame, instruction.Operands[1]) ||
                !HasOrdinaryBuiltIn(frame, instruction.Operands[0], ModuleBuiltInType.Object) ||
                !HasOrdinaryBuiltIn(frame, instruction.Operands[2], ModuleBuiltInType.Int32):
                errors.Add(At(prefix, instruction, "provider_create requires an ordinary object, string array and integer"));
                break;
            case OpCode.BoolConst when instruction.Operands[1] is not 0 and not 1:
                errors.Add(At(prefix, instruction, "boolean constant must be encoded as 0 or 1"));
                break;
            case OpCode.CastNonNull when (ulong)instruction.Operands[3] >= (uint)image.Strings.Length:
                errors.Add(At(prefix, instruction, $"string index {instruction.Operands[3]} is out of range"));
                break;
            case OpCode.StringConst when (ulong)instruction.Operands[1] >= (uint)image.Strings.Length:
                errors.Add(At(prefix, instruction, $"string index {instruction.Operands[1]} is out of range"));
                break;
            case OpCode.Call:
                VerifyDirectCall(image, function, instruction, prefix, errors);
                VerifyNotModuleInitializerCall(image, instruction, prefix, errors); // BytecodeVerifier.ModuleInit.cs
                break;
            case OpCode.CallWindow:
                VerifyNotModuleInitializerCall(image, instruction, prefix, errors);
                break;
            case OpCode.CallIntrinsic:
                VerifyIntrinsicCall(image, function, instruction, prefix, errors);
                VerifyModuleStateIntrinsic(image, instruction, prefix, errors); // BytecodeVerifier.ModuleInit.cs
                break;
            case OpCode.CallNative:
                if ((ulong)instruction.Operands[0] >= (uint)image.Imports.Length ||
                    image.Imports[checked((int)instruction.Operands[0])] is not ModuleImport.Native native)
                {
                    errors.Add(At(prefix, instruction, "CALL_NATIVE does not name a native import"));
                }
                else if (instruction.Operands[1] != native.Arity)
                {
                    errors.Add(At(prefix, instruction, "CALL_NATIVE argument count does not match its native"));
                }
                else if (function.Body.Frame.RegisterCount <= instruction.Operands[1])
                {
                    errors.Add(At(prefix, instruction, "CALL_NATIVE arguments exceed the register frame"));
                }
                break;
            case OpCode.IsolateSpawn when function.Body.Frame.RegisterCount < 4:
                errors.Add(At(prefix, instruction, "isolate spawn requires r0 through r3"));
                break;
            // spec: VM-VER-009(2)
            case OpCode.IsolateSpawn:
                for (var register = 0; register < 4; register++)
                {
                    if (RegisterKind(function, register) is { } spawnKind && spawnKind != CompilerValueKind.Handle)
                        errors.Add(At(prefix, instruction, $"isolate spawn r{register} must have Handle storage, not {spawnKind}"));
                }
                break;
            case OpCode.RethrowHandler:
                VerifyRethrowHandler(function, instruction, prefix, errors);
                break;
            // spec: VM-TRAP-016(1) — THROW names a catalogue code 1..30 or an
            // ERROR_CODES entry (item 3).
            case OpCode.Throw when CodeOperand.FromWire(
                (ushort)instruction.Operands[0], image.ErrorCodes.Length) is null:
                errors.Add(At(prefix, instruction, $"THROW operand {instruction.Operands[0]} names no error code"));
                break;
        }

        // An interface call's flags 0 is a boxed receiver and 1 a raw one, whose
        // interface is its Interface evidence's dispatch type (// VM-VER-008(3)); bits 1 to 15 are reserved.
        // A virtual call's flags 1 is a virtual generic call, which a VirtualTemplate patch names
        // (VM-GEN-011).
        if (instruction.OpCode == OpCode.CallVirtualWindow && instruction.Operands[2] is not (0 or 1))
        {
            errors.Add(At(prefix, instruction, "flags must be 0 or 1"));
        }
        else if (instruction.OpCode == OpCode.CallVirtualWindow && instruction.Operands[2] == 1 &&
                 (function.Body.Patches.IsDefault || !function.Body.Patches.Any(patch =>
                     patch is BodyPatchSite.VirtualTemplate virtualTemplate && virtualTemplate.Instruction.Value == instruction.Offset)))
        {
            errors.Add(At(prefix, instruction, "a generic virtual call has no VirtualTemplate patch"));
        }
        else if (instruction.OpCode == OpCode.CallInterfaceWindow && instruction.Operands[2] is not (0 or 1))
        {
            errors.Add(At(prefix, instruction, "flags must be 0 or 1"));
        }

        VerifyNativeRegisterTypeRestrictions(function, instruction, prefix, errors);
        VerifyMoveTypes(image, function, instruction, prefix, errors);
        VerifyProducerKinds(function, instruction, prefix, errors);   // BytecodeVerifier.TypeFlow.cs
        VerifyProducerTypes(image, function, instruction, prefix, errors);

        for (var operandIndex = 0; operandIndex < descriptor.Operands.Count; operandIndex++)
        {
            if (descriptor.Operands[operandIndex] != OperandRole.BranchDisplacement)
                continue;

            var target = (long)instruction.NextOffset + instruction.Operands[operandIndex];
            if (target < 0 || target >= function.Body.Code.Length)
                errors.Add(At(prefix, instruction, $"branch target {target} is out of range"));
            else if (!instructionOffsets.Contains((uint)target))
                errors.Add(At(prefix, instruction, $"branch target {target} is not an instruction boundary"));
        }
    }

    private static void VerifyRethrowHandler(
        CompiledFunction function,
        DecodedInstruction instruction,
        string prefix,
        ImmutableArray<string>.Builder errors)
    {
        var target = (long)instruction.NextOffset + instruction.Operands[0];
        if (target < 0 || target >= function.Body.Code.Length)
            return;
        if (!function.Body.Handlers.Any(handler =>
                handler.Kind == ExceptionHandlerKind.Catch &&
                handler.Handler.Value == (uint)target))
        {
            errors.Add(At(
                prefix,
                instruction,
                $"rethrow target {target} is not a catch handler"));
        }
    }

    private static HashSet<uint> VerifyCallTemplatePatches(
        ModuleImage image,
        CompiledFunction function,
        InstructionIndex instructionOffsets,
        string prefix,
        ImmutableArray<string>.Builder errors)
    {
        var result = new HashSet<uint>();
        if (function.Body.Patches.IsDefault)
        {
            errors.Add($"{prefix} patch table is uninitialized.");
            return result;
        }

        for (var index = 0; index < function.Body.Patches.Length; index++)
        {
            if (function.Body.Patches[index] is BodyPatchSite.VirtualTemplate virtualTemplate)
            {
                var virtualContext = $"{prefix} virtual-template patch {index}";
                if (!virtualTemplate.Request.IsValid || virtualTemplate.Request.Value > image.Instantiations.Count)
                    errors.Add($"{virtualContext} request {virtualTemplate.Request.Value} is out of range.");
                if (!instructionOffsets.TryGetValue(virtualTemplate.Instruction.Value, out var call) ||
                    call.OpCode != OpCode.CallVirtualWindow || call.Operands[2] != 1)
                {
                    errors.Add($"{virtualContext} does not target a virtual call with flags 1.");
                }
                else if (!result.Add(call.Offset))
                {
                    errors.Add($"{virtualContext} duplicates an earlier patch.");
                }
                continue;
            }
            if (function.Body.Patches[index] is not BodyPatchSite.CallTemplate patch)
                continue;

            var context = $"{prefix} call-template patch {index}";
            if (!patch.Request.IsValid || patch.Request.Value > image.Instantiations.Count)
                errors.Add($"{context} request {patch.Request.Value} is out of range.");
            if (!instructionOffsets.TryGetValue(patch.Instruction.Value, out var instruction))
            {
                errors.Add($"{context} does not target an instruction boundary.");
                continue;
            }
            if (instruction.OpCode != RmodV6Catalog.CallTemplateTargetOperand.OpCode)
            {
                errors.Add($"{context} does not target a Call instruction.");
                continue;
            }

            var operand = RmodV6Catalog.CallTemplateTargetOperand.OperandOrdinal;
            if (operand >= instruction.Operands.Length ||
                instruction.Operands[operand] != ushort.MaxValue)
            {
                errors.Add($"{context} does not target the unresolved-call operand.");
                continue;
            }
            if (!result.Add(instruction.Offset))
                errors.Add($"{context} duplicates an earlier call-template patch.");
        }
        return result;
    }

    private static Dictionary<uint, BodyPatchSite.ConstTid> VerifyConstTidPatches(
        CompiledFunction function,
        InstructionIndex instructionOffsets,
        string prefix,
        ImmutableArray<string>.Builder errors)
    {
        if (function.Body.Patches.IsDefault)
            return [];
        var result = new Dictionary<uint, BodyPatchSite.ConstTid>(function.Body.Patches.Length);

        for (var index = 0; index < function.Body.Patches.Length; index++)
        {
            if (function.Body.Patches[index] is not BodyPatchSite.ConstTid patch)
                continue;
            var context = $"{prefix} ConstTid patch {index}";
            var offset = patch.Destination.Instruction.Value;
            if (!instructionOffsets.TryGetValue(offset, out var instruction))
            {
                errors.Add($"{context} does not target an instruction boundary.");
                continue;
            }
            var exact = RmodV6Catalog.NeedsExactTypePatch(instruction.OpCode);
            if (instruction.OpCode != OpCode.ConstTid && !exact)
            {
                errors.Add($"{context} does not target a ConstTid instruction.");
                continue;
            }
            var ordinal = RmodV6Catalog.TypeOperandOrdinal(instruction.OpCode);
            if (patch.Destination.OperandOrdinal != ordinal)
            {
                errors.Add($"{context} does not target the ConstTid type operand.");
                continue;
            }
            if (exact && (patch.Purpose != RuntimeTypeIdPurpose.ExactType ||
                instruction.Operands[ordinal] != uint.MaxValue))
            {
                errors.Add($"{context} requires an exact-type patch on the unresolved type operand.");
                continue;
            }
            if (!Enum.IsDefined(patch.Purpose))
            {
                errors.Add($"{context} has an invalid runtime type ID purpose.");
                continue;
            }
            if (patch.Type is null)
            {
                errors.Add($"{context} has no type reference.");
                continue;
            }
            if (!result.TryAdd(offset, patch))
                errors.Add($"{context} duplicates an earlier ConstTid patch.");
        }
        return result;
    }

    private static void VerifyImmediateTypeOperand(
        ModuleImage image, CompiledFunction function, DecodedInstruction instruction,
        Dictionary<uint, BodyPatchSite.ConstTid> patches, string prefix, ImmutableArray<string>.Builder errors)
    {
        if (!patches.TryGetValue(instruction.Offset, out var patch))
        {
            errors.Add(At(prefix, instruction, "requires an exact-type patch"));
            return;
        }
        if (!IsTypedReference(image, function, instruction.Operands[1]))
            errors.Add(At(prefix, instruction, "requires a typed reference source"));
        if (!TryGetRegister(function, instruction.Operands[0], out var result))
            return;
        if (instruction.OpCode == OpCode.TypeTest)
        {
            if (!IsOrdinaryBoolean(result))
                errors.Add(At(prefix, instruction, "requires a boolean destination"));
            return;
        }
        // spec: VM-VER-014(10)
        if (instruction.OpCode == OpCode.ArrayView && result.Role != ValueSlotRole.GenericAbi &&
            patch.Type is not (ModuleTypeReference.Array or ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Array }))
            errors.Add(At(prefix, instruction, "array view requires an array target"));
        if (!CastResultFits(image, result, patch.Type))
            errors.Add(At(prefix, instruction, $"cast destination {Describe(result)} disagrees with exact target {DescribeType(patch.Type)}"));
    }

    // spec: VM-VER-007(3), VM-VER-015(4)
    private static void VerifyNewObject(
        ModuleImage image, CompiledFunction function, DecodedInstruction instruction,
        Dictionary<uint, BodyPatchSite.ConstTid> patches, string prefix, ImmutableArray<string>.Builder errors)
    {
        ExpectObjectRegister(function, instruction, 0, prefix, errors);
        if (!patches.TryGetValue(instruction.Offset, out var patch))
            errors.Add(At(prefix, instruction, "requires an exact-type patch"));
        else if (TryGetRegister(function, instruction.Operands[0], out var result) && !CastResultFits(image, result, patch.Type))
            errors.Add(At(prefix, instruction, $"new object of {DescribeType(patch.Type)} cannot be written into {Describe(result)}"));
    }

    // spec: VM-VER-007(5)
    private static void VerifyAbsentTest(
        ModuleImage image, CompiledFunction function, DecodedInstruction instruction,
        string prefix, ImmutableArray<string>.Builder errors)
    {
        if (!IsTypedReference(image, function, instruction.Operands[1]))
            errors.Add(At(prefix, instruction, "requires a typed reference source"));
        if (TryGetRegister(function, instruction.Operands[0], out var result) && !IsOrdinaryBoolean(result))
            errors.Add(At(prefix, instruction, "requires a boolean destination"));
    }

    private static bool IsTypedReference(ModuleImage image, CompiledFunction function, long register) =>
        TryGetRegister(function, register, out var source) &&
        source.Role != ValueSlotRole.Transport && IsReferenceKind(source.Kind) &&
        Representation(image, source) != MoveRepresentation.Scalar &&
        !(source.Role == ValueSlotRole.Ordinary && source.SemanticType is ModuleTypeReference.Closed { Type: var type } &&
          CellRepresentation(image, type) == MoveRepresentation.Scalar);

    private static bool IsOrdinaryBoolean(ValueSlotDescriptor slot) =>
        slot is { Role: ValueSlotRole.Ordinary, Kind: CompilerValueKind.Bool,
            SemanticType: ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Boolean } } };

    private static bool NumericTicket(FunctionFrame frame, long register) =>
        HasOrdinaryBuiltIn(frame, register, ModuleBuiltInType.Int32) &&
        frame.Registers[(int)register].Kind == CompilerValueKind.I32;

    private static bool TaskBase(ModuleImage image, FunctionFrame frame, long register) =>
        (ulong)register < (uint)frame.Registers.Length &&
        frame.Registers[(int)register] is
            { Kind: CompilerValueKind.Reference, Role: ValueSlotRole.Ordinary,
              SemanticType: ModuleTypeReference.Closed { Type.Nullability: ModuleNullability.NonNullable,
                  Type.Identity: ModuleTypeIdentity.Nominal { GenericArity: 0 } type } } &&
        (type.Module != image.Identity || !image.Contract.Types.IsDefault && image.Contract.Types.Any(
            exported => exported is { IntrinsicRole: ExportedIntrinsicTypeRole.Task } && exported.Type == type));

    private static bool HasReactionWorker(FunctionFrame frame, long register) =>
        (ulong)register < (uint)frame.Registers.Length && frame.Registers[(int)register] is
        {
            Role: ValueSlotRole.Ordinary,
            SemanticType: ModuleTypeReference.Closed
            {
                Type.Nullability: ModuleNullability.NonNullable,
                Type.Identity: ModuleTypeIdentity.Function
                {
                    Parameters.Length: 0,
                    ReturnType.Identity: ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Void }
                }
            }
        };

    private static bool HasProviderArray(FunctionFrame frame, long register)
    {
        if ((ulong)register >= (uint)frame.Registers.Length ||
            frame.Registers[(int)register] is not { Role: ValueSlotRole.Ordinary } slot)
            return false;
        return slot.SemanticType is
            ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Array
                { Element.Identity: ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.String } } } or
            ModuleTypeReference.Array { Element: ModuleTypeReference.Closed
                { Type.Identity: ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.String } } };
    }

    private static bool HasOrdinaryBuiltIn(FunctionFrame frame, long register, ModuleBuiltInType kind) =>
        (ulong)register < (uint)frame.Registers.Length &&
        frame.Registers[(int)register] is
            { Role: ValueSlotRole.Ordinary, SemanticType: ModuleTypeReference.Closed
                { Type.Identity: ModuleTypeIdentity.BuiltIn builtIn } } && builtIn.Kind == kind;

    private static bool CastResultFits(ModuleImage image, ValueSlotDescriptor result, ModuleTypeReference target)
    {
        if (result.Role == ValueSlotRole.Transport || HasOwnRule(result.Kind))
            return false;
        if (target is not ModuleTypeReference.Closed closed || result.SemanticType is not ModuleTypeReference.Closed destination)
        {
            // The identity of a reference recipe includes its components' nullability.
            // Its own nullability describes the slot and is absent from the runtime type id.
            var storageType = (result.SemanticType, target) switch
            {
                (ModuleTypeReference.Array value, ModuleTypeReference.Array expected) =>
                    value with { Nullability = expected.Nullability },
                (ModuleTypeReference.Function value, ModuleTypeReference.Function expected) =>
                    value with { Nullability = expected.Nullability },
                (ModuleTypeReference.Constructed value, ModuleTypeReference.Constructed expected) =>
                    value with { Nullability = expected.Nullability },
                _ => result.SemanticType,
            };
            return IsReferenceKind(result.Kind) && ModuleVerifier.TypeReferencesEqual(storageType, target, 0);
        }
        if (closed.Type.Identity is ModuleTypeIdentity.Shape)
            return result is { Kind: CompilerValueKind.Reference, Role: ValueSlotRole.Ordinary } &&
                destination.Type.Identity is ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Object };
        if (!ModuleTypeIdentityComparer.Instance.Equals(closed.Type.Identity, destination.Type.Identity) ||
            IsVoid(target) || closed.Type.Identity is ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.RuntimeTypeId })
            return false;

        // A scalar cast returns the unboxed payload. Structs keep their aggregate box.
        var scalar = ScalarKindOf(closed.Type.Identity);
        if (scalar.HasValue && closed.Type.Nullability == ModuleNullability.Nullable)
            return result.Role == ValueSlotRole.GenericAbi && destination.Type.Nullability == ModuleNullability.Nullable;
        if (LocalLayoutKind(image, closed.Type.Identity) == ModuleLayoutKind.Enum)
            scalar = CompilerValueKind.I32;
        if (scalar.HasValue)
            return result.Role == ValueSlotRole.GenericAbi
                ? Representation(image, result) == MoveRepresentation.Scalar : result.Kind == scalar.Value;
        // A foreign nominal enum's representation is decided after its provider is linked.
        return IsReferenceKind(result.Kind) || result.Kind == CompilerValueKind.I32 &&
            closed.Type.Identity is ModuleTypeIdentity.Nominal && LocalLayoutKind(image, closed.Type.Identity) is null;
    }

    private static void VerifyNativeRegisterTypeRestrictions(
        CompiledFunction function,
        DecodedInstruction instruction,
        string prefix,
        ImmutableArray<string>.Builder errors)
    {
        if (RequiredOperandKinds.TryGetValue(instruction.OpCode, out var required))
        {
            foreach (var rule in required)
            {
                if (rule.AcceptsByte && RegisterKind(function, instruction.Operands[rule.Operand]) == CompilerValueKind.U8)
                    continue;
                ExpectRegisterKind(
                    function, instruction, rule.Operand, rule.Kind, rule.Context, prefix, errors);
            }
        }

        if (ValueRegisterOperands.TryGetValue(instruction.OpCode, out var valueOperands))
        {
            for (var operand = 0; operand < valueOperands; operand++)
                RejectWitnessOrCapability(function, instruction, operand, prefix, errors);
        }

        switch (instruction.OpCode)
        {
            case OpCode.LoadLocal:
                VerifyCapabilityAgreement(
                    instruction,
                    RegisterSlot(function, instruction.Operands[0]),
                    LocalSlot(function, instruction.Operands[1]),
                    "LD_LOCAL",
                    prefix,
                    errors);
                break;

            case OpCode.StoreLocal:
                VerifyCapabilityAgreement(
                    instruction,
                    LocalSlot(function, instruction.Operands[0]),
                    RegisterSlot(function, instruction.Operands[1]),
                    "ST_LOCAL",
                    prefix,
                    errors);
                break;

            case OpCode.Move:
                VerifyCapabilityAgreement(
                    instruction,
                    RegisterSlot(function, instruction.Operands[0]),
                    RegisterSlot(function, instruction.Operands[1]),
                    "MOV",
                    prefix,
                    errors);
                break;

            case OpCode.I32Const:
            case OpCode.BoolConst:
                RejectRegisterKind(
                    function,
                    instruction,
                    0,
                    CompilerValueKind.Capability,
                    prefix,
                    errors);
                break;

            case OpCode.I32Equal:
            case OpCode.I32NotEqual:
                VerifyEqualityRegisterKinds(function, instruction, prefix, errors);
                break;

            // spec: VM-VER-007(1) — a string or an array is a reference but no object to wrap.
            case OpCode.MakeInterface:
                for (var operand = 0; operand < 2; operand++)
                {
                    if (RegisterSlot(function, instruction.Operands[operand])?.SemanticType is ModuleTypeReference.Closed
                        {
                            Type.Identity: ModuleTypeIdentity.Array or ModuleTypeIdentity.StringChoice or
                                ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.String }
                        })
                    {
                        errors.Add(At(prefix, instruction,
                            $"make-interface {(operand == 0 ? "destination" : "source")} r{instruction.Operands[operand]} must be an object"));
                    }
                }
                break;
        }
    }

    private static void VerifyCapabilityAgreement(
        DecodedInstruction instruction,
        ValueSlotDescriptor? destination,
        ValueSlotDescriptor? source,
        string context,
        string prefix,
        ImmutableArray<string>.Builder errors)
    {
        if (destination is null || source is null ||
            destination.Value.Kind == source.Value.Kind ||
            destination.Value.Role == ValueSlotRole.Transport ||
            source.Value.Role == ValueSlotRole.Transport)
        {
            return;
        }

        // spec: VM-VER-011(2)
        // A capability may only flow into a capability slot or a generic ABI slot; an integer
        // slot never becomes one, so authority cannot be minted by reinterpreting bits.
        if ((destination.Value.Kind == CompilerValueKind.Capability &&
             source.Value.Role != ValueSlotRole.GenericAbi) ||
            (source.Value.Kind == CompilerValueKind.Capability &&
             destination.Value.Role != ValueSlotRole.GenericAbi))
        {
            errors.Add(At(
                prefix,
                instruction,
                $"{context} cannot move a capability through mismatched storage " +
                $"({source.Value.Kind} to {destination.Value.Kind})"));
        }
    }

    private static void VerifyEqualityRegisterKinds(
        CompiledFunction function,
        DecodedInstruction instruction,
        string prefix,
        ImmutableArray<string>.Builder errors)
    {
        RejectRegisterKind(
            function,
            instruction,
            0,
            CompilerValueKind.TypeWitness,
            prefix,
            errors);
        // spec: VM-VER-011(1)
        RejectRegisterKind(function, instruction, 0, CompilerValueKind.Capability, prefix, errors);
        var left = RegisterKind(function, instruction.Operands[1]);
        var right = RegisterKind(function, instruction.Operands[2]);
        if (left is CompilerValueKind.Capability || right is CompilerValueKind.Capability)
            errors.Add(At(prefix, instruction, "capability operands have no integer equality"));
        if ((left is CompilerValueKind.TypeWitness) !=
            (right is CompilerValueKind.TypeWitness))
        {
            errors.Add(At(
                prefix,
                instruction,
                "equality type-witness operands must have matching kinds"));
        }
    }

    private static void RejectWitnessOrCapability(
        CompiledFunction function,
        DecodedInstruction instruction,
        int operandIndex,
        string prefix,
        ImmutableArray<string>.Builder errors)
    {
        RejectRegisterKind(
            function,
            instruction,
            operandIndex,
            CompilerValueKind.TypeWitness,
            prefix,
            errors);
        RejectRegisterKind(
            function,
            instruction,
            operandIndex,
            CompilerValueKind.Capability,
            prefix,
            errors);
    }

    private static void RejectRegisterKind(
        CompiledFunction function,
        DecodedInstruction instruction,
        int operandIndex,
        CompilerValueKind rejected,
        string prefix,
        ImmutableArray<string>.Builder errors)
    {
        var register = instruction.Operands[operandIndex];
        if (RegisterKind(function, register) == rejected)
        {
            errors.Add(At(
                prefix,
                instruction,
                $"{instruction.OpCode} does not accept {rejected} register r{register}"));
        }
    }

    private static void ExpectRegisterKind(
        CompiledFunction function,
        DecodedInstruction instruction,
        int operandIndex,
        CompilerValueKind expected,
        string context,
        string prefix,
        ImmutableArray<string>.Builder errors)
    {
        var register = instruction.Operands[operandIndex];
        var actual = RegisterKind(function, register);
        if (actual is not null && actual != expected)
        {
            errors.Add(At(
                prefix,
                instruction,
                $"{context} r{register} must have {expected} storage, not {actual}"));
        }
    }

    private static void ExpectObjectRegister(
        CompiledFunction function,
        DecodedInstruction instruction,
        int operandIndex,
        string prefix,
        ImmutableArray<string>.Builder errors)
    {
        var register = instruction.Operands[operandIndex];
        if (!TryGetRegister(function, register, out var slot))
            return;

        var hasObjectStorage = slot.Kind == CompilerValueKind.Reference ||
            slot is
            {
                Kind: CompilerValueKind.Handle,
                Role: ValueSlotRole.GenericAbi
            };
        var hasObjectSemanticType = slot.SemanticType switch
        {
            ModuleTypeReference.Closed { Type.Identity: var identity } =>
                identity is ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Object } or
                    ModuleTypeIdentity.Nominal or ModuleTypeIdentity.Constructed or ModuleTypeIdentity.Tuple,
            ModuleTypeReference.Constructed
            {
                Definition: ModuleTypeIdentity.Nominal
            } => true,
            _ => false
        };
        var isObject = hasObjectStorage && hasObjectSemanticType;
        if (!isObject)
            errors.Add(At(prefix, instruction, $"new-object destination r{register} must be an object register"));
    }

    private static CompilerValueKind? RegisterKind(CompiledFunction function, long register) =>
        TryGetRegister(function, register, out var slot) ? slot.Kind : null;

    private static ValueSlotDescriptor? RegisterSlot(
        CompiledFunction function,
        long register) =>
        TryGetRegister(function, register, out var slot) ? slot : null;

    private static ValueSlotDescriptor? LocalSlot(CompiledFunction function, long local)
    {
        var locals = function.Body.Frame.Locals;
        return locals.IsDefaultOrEmpty || local < 0 || (ulong)local >= (uint)locals.Length
            ? null
            : locals[(int)local];
    }

    private static bool TryGetRegister(
        CompiledFunction function,
        long register,
        out ValueSlotDescriptor slot)
    {
        var registers = function.Body.Frame.Registers;
        if (registers.IsDefaultOrEmpty || register < 0 || (ulong)register >= (uint)registers.Length)
        {
            slot = default;
            return false;
        }

        slot = registers[(int)register];
        return true;
    }

    private static void VerifyDirectCall(
        ModuleImage image,
        CompiledFunction caller,
        DecodedInstruction instruction,
        string prefix,
        ImmutableArray<string>.Builder errors)
    {
        var target = instruction.Operands[0];
        if ((ulong)target >= (uint)image.Functions.Length)
            return;

        var callee = image.Functions[(int)target];
        if (callee.Body.Frame.ArgumentCount > callee.Body.Frame.LocalCount)
            errors.Add(At(prefix, instruction, $"callee {target} has more arguments than locals"));
        if (caller.Body.Frame.RegisterCount <= callee.Body.Frame.ArgumentCount)
        {
            errors.Add(At(
                prefix,
                instruction,
                $"call to function {target} requires r0 plus {callee.Body.Frame.ArgumentCount} argument registers"));
        }
    }

    private static void VerifyIntrinsicCall(
        ModuleImage image,
        CompiledFunction function,
        DecodedInstruction instruction,
        string prefix,
        ImmutableArray<string>.Builder errors)
    {
        var idValue = instruction.Operands[0];
        var argumentCount = instruction.Operands[1];
        if (idValue <= 0 || idValue > ushort.MaxValue ||
            !IntrinsicCatalog.TryGet((IntrinsicId)idValue, out var abi))
        {
            errors.Add(At(prefix, instruction, $"intrinsic ID {idValue} is invalid"));
            return;
        }

        if (argumentCount != abi.RuntimeArity)
        {
            errors.Add(At(
                prefix,
                instruction,
                $"intrinsic {abi.Id} expects {abi.RuntimeArity} arguments, not {argumentCount}"));
        }

        // A retired identity stays reserved and is refused, as the VM's
        // verifier refuses it (INTRINSIC-005; caldril-contracts/intrinsics.json).
        if (IntrinsicCatalog.IsRetired((int)idValue))
            errors.Add(At(prefix, instruction, $"intrinsic {abi.Id} ({idValue}) is retired; recompile the module"));

        if (abi.Id == IntrinsicId.IsolateSpawnGranted)
        {
            errors.Add(At(
                prefix,
                instruction,
                "isolate_spawn_granted must be lowered to the ISOLATE_SPAWN opcode"));
        }

        // An intrinsic that is an instruction: the name is the IR's, and the VM has no handler for a call of it.
        var ownOpcode = abi.Id switch
        {
            IntrinsicId.ProviderCreate => "provider_create must be lowered to the PROVIDER_CREATE opcode",
            IntrinsicId.Cast => "cast must be lowered to the CAST opcode",
            IntrinsicId.TypeTest => "type_test must be lowered to the TYPE_TEST opcode",
            IntrinsicId.F64Remainder => "f64_remainder must be lowered to the F64_REM opcode",
            _ => null,
        };
        if (ownOpcode is not null)
            errors.Add(At(prefix, instruction, ownOpcode));

        if ((ulong)argumentCount >= function.Body.Frame.RegisterCount)
            errors.Add(At(prefix, instruction, "intrinsic call does not have r0 plus its argument registers"));

        // VM-VER-009(3): a Transport register is a staging cell, whose value the intrinsic checks when it runs.
        var signature = IntrinsicCatalog.RegisterSignature(abi.Id);
        for (var register = 0; register < signature.Length; register++)
        {
            CompilerValueKind? expected = signature[register] switch
            {
                'o' or 'a' or 's' or 'h' => CompilerValueKind.Reference,
                'c' => CompilerValueKind.Capability,
                't' => CompilerValueKind.TypeWitness,
                'i' => CompilerValueKind.I32,
                'u' => CompilerValueKind.U8,
                'l' => CompilerValueKind.I64,
                'b' => CompilerValueKind.Bool,
                'f' => CompilerValueKind.F32,
                'd' => CompilerValueKind.F64,
                _ => null,
            };
            if (expected is { } kind &&
                (!TryGetRegister(function, register, out var operand) || !FitsWindow(operand, kind)))
                errors.Add(At(prefix, instruction, $"intrinsic {abi.Id} expects a {kind} register r{register}"));
        }

        static bool FitsWindow(ValueSlotDescriptor slot, CompilerValueKind kind) =>
            slot.Role == ValueSlotRole.Transport ||
            slot.Role == ValueSlotRole.Ordinary &&
            (slot.Kind == kind || kind == CompilerValueKind.Reference && slot.Kind == CompilerValueKind.Handle);
    }

    private static string At(string prefix, DecodedInstruction instruction, string message) =>
        $"{prefix} {message} at pc=0x{instruction.Offset:x4}.";

    // The offsets of the interface calls on a raw receiver (flags 1); none when the code does not decode.
    internal static HashSet<uint> RawReceiverCalls(ImmutableArray<byte> code) =>
        code.IsDefaultOrEmpty || !TryDecode(code.AsSpan(), out var instructions, out _) ? [] :
        [.. instructions.Where(static instruction => instruction.OpCode == OpCode.CallInterfaceWindow && instruction.Operands[2] == 1)
            .Select(static instruction => instruction.Offset)];

    internal static ImmutableArray<InstructionOffset> InstructionStarts(ImmutableArray<byte> code) =>
        TryDecode(code.AsSpan(), out var instructions, out var error)
            ? [.. instructions.Select(static i => new InstructionOffset(i.Offset))]
            : throw new InvalidDataException(error);

    private static bool TryDecode(
        ReadOnlySpan<byte> code,
        out ImmutableArray<DecodedInstruction> instructions,
        out string error)
    {
        // Count the instructions first, as far as they decode, so that the array has its size.
        var count = 0;
        for (var at = 0; at < code.Length; count++)
        {
            if (!RmodV6Catalog.TryDescribe((OpCode)code[at], out var known))
                break;
            at += 1 + OperandWidth(known.Layout);
        }
        var builder = ImmutableArray.CreateBuilder<DecodedInstruction>(count);
        var pc = 0;
        while (pc < code.Length)
        {
            var offset = pc;
            var rawOpCode = code[pc++];
            var opCode = (OpCode)rawOpCode;
            if (!RmodV6Catalog.TryDescribe(opCode, out var descriptor))
            {
                instructions = [];
                error = $"contains invalid opcode {rawOpCode} at pc=0x{offset:x4}.";
                return false;
            }

            if (!TryReadOperands(code, ref pc, descriptor.Layout, descriptor.Operands.Contains(OperandRole.BranchDisplacement), out var operands))
            {
                instructions = [];
                error = $"contains a truncated {opCode} instruction at pc=0x{offset:x4}.";
                return false;
            }

            builder.Add(new DecodedInstruction((uint)offset, (uint)pc, opCode, operands));
        }

        instructions = builder.MoveToImmutable();
        error = string.Empty;
        return true;
    }

    private static int OperandWidth(OperandLayout layout) => layout switch
    {
        OperandLayout.None => 0,
        OperandLayout.U16 => 2,
        OperandLayout.U16U16 => 4,
        OperandLayout.U16U16U16 => 6,
        OperandLayout.U16I32 => 6,
        OperandLayout.U16U8 => 3,
        OperandLayout.U16U32 => 6,
        OperandLayout.I32 => 4,
        OperandLayout.U16U16U32 => 8,
        OperandLayout.U16U16U32U32 => 12,
        OperandLayout.U16U16U16U32 => 10,
        OperandLayout.U16I64 => 10,
        _ => throw new InvalidOperationException("Unknown RMOD operand layout.")
    };

    private static bool TryReadOperands(
        ReadOnlySpan<byte> code,
        ref int pc,
        OperandLayout layout, bool branch,
        out ImmutableArray<long> operands)
    {
        var width = OperandWidth(layout);

        if (code.Length - pc < width)
        {
            operands = [];
            return false;
        }

        var remaining = code[pc..];
        operands = layout switch
        {
            OperandLayout.None => [],
            OperandLayout.U16 => [ReadU16(remaining, 0)],
            OperandLayout.U16U16 => [ReadU16(remaining, 0), ReadU16(remaining, 2)],
            OperandLayout.U16U16U16 => [ReadU16(remaining, 0), ReadU16(remaining, 2), ReadU16(remaining, 4)],
            OperandLayout.U16I32 => [ReadU16(remaining, 0), ReadI32(remaining, 2)],
            OperandLayout.U16U8 => [ReadU16(remaining, 0), remaining[2]],
            OperandLayout.U16U32 => [ReadU16(remaining, 0), ReadU32(remaining, 2)],
            OperandLayout.I32 => [ReadI32(remaining, 0)],
            OperandLayout.U16U16U32 => [ReadU16(remaining, 0), ReadU16(remaining, 2), ReadU32(remaining, 4)],
            OperandLayout.U16U16U32U32 => [ReadU16(remaining, 0), ReadU16(remaining, 2), ReadU32(remaining, 4), ReadU32(remaining, 8)],
            OperandLayout.U16U16U16U32 =>
            [
                ReadU16(remaining, 0),
                ReadU16(remaining, 2),
                ReadU16(remaining, 4),
                branch ? ReadI32(remaining, 6) : ReadU32(remaining, 6)
            ],
            OperandLayout.U16I64 =>
            [
                ReadU16(remaining, 0),
                BinaryPrimitives.ReadInt64LittleEndian(remaining[2..])
            ],
            _ => throw new InvalidOperationException("Unknown RMOD operand layout.")
        };
        pc += width;
        return true;
    }

    private static ushort ReadU16(ReadOnlySpan<byte> bytes, int offset) =>
        BinaryPrimitives.ReadUInt16LittleEndian(bytes[offset..]);

    private static uint ReadU32(ReadOnlySpan<byte> bytes, int offset) =>
        BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]);

    private static int ReadI32(ReadOnlySpan<byte> bytes, int offset) =>
        BinaryPrimitives.ReadInt32LittleEndian(bytes[offset..]);

    private static bool TryAdd(uint left, uint right, out uint sum)
    {
        sum = left + right;
        return sum >= left;
    }
}
