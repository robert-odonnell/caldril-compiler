using System.Collections.Immutable;
using Caldril.Modules;

namespace Caldril.Bytecode;

public readonly record struct TableRange(uint Start, uint Count);

public enum LocalStorageKind : byte
{
    Slot,
    MemoryRange
}

public enum ValueSlotRole : byte
{
    Ordinary,
    GenericAbi,
    Transport
}

public readonly record struct ValueSlotDescriptor(
    CompilerValueKind Kind,
    ModuleTypeReference SemanticType,
    ValueSlotRole Role)
{
    // Keep the exact semantic type in register equality (VM-VAL-002).
    // Direct enum comparisons avoid boxing in ReadyToRun code.
    public bool Equals(ValueSlotDescriptor other) =>
        Kind == other.Kind && Role == other.Role && SemanticType == other.SemanticType;

    public override int GetHashCode() => HashCode.Combine((int)Kind, SemanticType, (int)Role);
}

public readonly record struct LocalStorage(
    LocalStorageKind Kind,
    uint MemoryOffset,
    uint MemorySize,
    TableRange ReferenceOffsets);

public enum ExceptionHandlerKind : byte
{
    Catch,
    Finally
}

/// <summary>
/// Stable RMOD v6 trap-code domain shared by emitted handlers and the native VM.
/// Zero means no trap and is never a legal catch selector.
/// </summary>
public enum TrapCode : ushort
{
    None = 0,
    InvalidEntry = 1,
    FellOffEnd = 2,
    TruncatedInstruction = 3,
    InvalidOpcode = 4,
    InvalidReg = 5,
    InvalidLocal = 6,
    InvalidString = 7,
    InvalidArray = 8,
    NullDeref = 9,
    InvalidHandle = 10,
    TypeMismatch = 11,
    BadFieldIndex = 12,
    InvalidFunction = 13,
    InvalidCallArgs = 14,
    DivByZero = 15,
    BadBranch = 16,
    AssertFail = 17,
    InvalidIntrinsic = 18,
    CrossStoreRef = 19,
    IntegerOverflow = 20,
    InvalidTransfer = 21,
    InvalidCapability = 22,
    CapabilityWidening = 23,
    GrantMissing = 24,
    BudgetExhausted = 25,
    PeerTerminated = 26,
    ServiceFailed = 27,
    ServiceContractMismatch = 28,
    NativeFailed = 29,
    InvalidStore = 30,
    // A program-defined error code (VM-TRAP-014). It never
    // appears in bytecode: it names a module's code where only a catalogue
    // code fits (an exit's code, a catch's r1, the Host ABI's trap_code).
    ProgramCode = 31,
    FloatingPointEnvironment = 32,
    ProviderNotFound = 33
}

/// <summary>
/// A code operand (VM-TRAP-016(1)): THROW's immediate
/// and a catch handler's code. 1..30 name a catalogue code; 0x8000 + i names
/// entry i of the module's ERROR_CODES. Everything else is refused.
/// </summary>
public readonly record struct CodeOperand
{
    public const ushort FirstProgramCode = 0x8000;
    public const int MaximumErrorCodes = 0x8000;

    private CodeOperand(ushort value) => Value = value;

    /// <summary>The operand's wire value.</summary>
    public ushort Value { get; }

    /// <summary>A catalogue code other than None and ProgramCode.</summary>
    public static CodeOperand Catalogue(TrapCode code) =>
        IsThrowable(code)
            ? new((ushort)code)
            : throw new ArgumentOutOfRangeException(nameof(code), code, "A code operand names a catalogue code from 1 to 30.");

    /// <summary>Entry <paramref name="index"/> of the module's ERROR_CODES.</summary>
    public static CodeOperand ErrorCode(ErrorCodeIndex index) =>
        index.Value < MaximumErrorCodes
            ? new((ushort)(FirstProgramCode + index.Value))
            : throw new ArgumentOutOfRangeException(nameof(index), index.Value, "ERROR_CODES has at most 0x8000 entries.");

    /// <summary>Decodes a wire value, or null when it names nothing in a module with <paramref name="errorCodeCount"/> entries.</summary>
    public static CodeOperand? FromWire(ushort value, int errorCodeCount) =>
        value >= FirstProgramCode
            ? value - FirstProgramCode < errorCodeCount ? new(value) : null
            : IsThrowable((TrapCode)value) ? new(value) : null;

    public bool IsErrorCode => Value >= FirstProgramCode;

    /// <summary>The catalogue code, or null for an ERROR_CODES entry.</summary>
    public TrapCode? CatalogueCode => IsErrorCode ? null : (TrapCode)Value;

    public static implicit operator CodeOperand(TrapCode code) => Catalogue(code);

    // The catalogue codes a program may throw and catch.
    public static bool IsThrowable(TrapCode code) =>
        code is > TrapCode.None and <= TrapCode.InvalidStore;

    public override string ToString() => IsErrorCode ? $"error#{Value - FirstProgramCode}" : CatalogueCode!.Value.ToString();
}

public readonly record struct ExceptionHandler(
    ExceptionHandlerKind Kind,
    InstructionOffset Handler,
    CodeOperand? CatchCode);

public readonly record struct TryRegion(
    InstructionOffset Start,
    InstructionOffset End,
    TableRange Handlers);

public readonly record struct DebugSourceSpan(ModuleStringId Document, uint Start, uint Length);
public readonly record struct PcSpan(InstructionOffset Start, InstructionOffset End, DebugSourceSpan Source);

public enum IndirectCallDispatchKind : byte
{
    Virtual = 0,
    Interface = 1,

    /// <summary>
    /// A CALL_CLOSURE's site signature: the dispatch type is the function type the site calls
    /// through, the slot is 0 and the signature is that function type's
    /// (VM-LOAD-015(1)).
    /// </summary>
    Closure = 2
}

public sealed record IndirectCallEvidence(
    InstructionOffset Instruction,
    IndirectCallDispatchKind Kind,
    ModuleTypeReference DispatchType,
    uint Slot,
    FunctionSignature Signature);

public sealed record FunctionFrame(
    uint RegisterCount,
    uint LocalCount,
    uint ArgumentCount,
    uint LocalMemorySize,
    uint ReturnMemorySize,
    ImmutableArray<ValueSlotDescriptor> Registers,
    ImmutableArray<ValueSlotDescriptor> Locals,
    ImmutableArray<LocalStorage> LocalStorage,
    ImmutableArray<uint> LocalMemoryReferenceOffsets);

public sealed record FunctionBodyImage(
    FunctionFrame Frame,
    ImmutableArray<byte> Code,
    ImmutableArray<TryRegion> TryRegions,
    ImmutableArray<ExceptionHandler> Handlers,
    ImmutableArray<PcSpan> DebugSpans,
    ImmutableArray<BodyPatchSite> Patches,
    ImmutableArray<BodyRelocationSite> Relocations)
{
    public ImmutableArray<IndirectCallEvidence> IndirectCalls { get; init; } = [];
}

public sealed record CompiledFunction(
    SymbolIdentity Identity,
    FunctionSignature Signature,
    FunctionBodyImage Body);

public sealed record TemplateBody(
    SymbolIdentity Identity,
    FunctionSignature Signature,
    ImmutableArray<GenericParameterDeclaration> Parameters,
    FunctionBodyImage Body);
