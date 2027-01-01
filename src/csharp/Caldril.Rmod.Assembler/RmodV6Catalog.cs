using Caldril.Bytecode;

namespace Caldril.Rmod;

public static class RmodV6Catalog
{
    public const uint Magic = 0x444F4D52;
    public const ushort Version = 10;
    public const ushort NoCallResult = ushort.MaxValue;
    public const ushort LittleEndianFlag = 0x0001;
    public const ushort StructuredFormatFlag = 0x0002;
    public const ushort RequiredFlags = LittleEndianFlag | StructuredFormatFlag;
    public const ushort KnownFlags = RequiredFlags;

    // The two absent references, the same in every reference type (VM-VAL-003(1)): the only
    // constants I32_CONST may write into a reference register, and what IS_ABSENT answers true for.
    public const int UndefinedHandle = 0;
    public const int NullHandle = 4;

    public static bool IsAbsentHandle(long value) => value is UndefinedHandle or NullHandle;

    // A test or cast of a reference against the type in its own operand.
    public static bool HasImmediateTypeOperand(OpCode opCode) =>
        opCode is OpCode.TypeTest or OpCode.ArrayView or OpCode.Cast or OpCode.CastNonNull;

    // An instruction whose type operand must be patched to an exact type.
    public static bool NeedsExactTypePatch(OpCode opCode) =>
        opCode == OpCode.NewObject || HasImmediateTypeOperand(opCode);

    public static byte TypeOperandOrdinal(OpCode opCode) =>
        HasImmediateTypeOperand(opCode) ? (byte)2 : ConstTidTypeOperand.OperandOrdinal;

    public static PatchableOperand ConstTidTypeOperand { get; } =
        new(OpCode.ConstTid, 1, OperandRole.TypeId);

    public static PatchableOperand I32ConstValueOperand { get; } =
        new(OpCode.I32Const, 1, OperandRole.SignedImmediate32);

    public static PatchableOperand CallTemplateTargetOperand { get; } =
        new(OpCode.Call, 0, OperandRole.Function);

    public static PatchableOperand ProviderTokenOperand { get; } =
        new(OpCode.Providers, 1, OperandRole.TokenIndex);

    // One descriptor for each opcode: emission and verification ask for one at every instruction.
    private static readonly OpCodeDescriptor?[] Descriptors = DescribeAll();

    public static OpCodeDescriptor Describe(OpCode opCode) =>
        (uint)opCode < (uint)Descriptors.Length && Descriptors[(int)opCode] is { } descriptor ? descriptor : throw new ArgumentOutOfRangeException(nameof(opCode));

    // False for a byte that is not an opcode.
    public static bool TryDescribe(OpCode opCode, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out OpCodeDescriptor? descriptor)
    {
        descriptor = (uint)opCode < (uint)Descriptors.Length ? Descriptors[(int)opCode] : null;
        return descriptor is not null;
    }

    private static OpCodeDescriptor?[] DescribeAll()
    {
        var descriptors = new OpCodeDescriptor?[byte.MaxValue + 1];
        foreach (var opCode in Enum.GetValues<OpCode>())
            descriptors[(int)opCode] = Make(opCode);
        return descriptors;
    }

    private static OpCodeDescriptor Make(OpCode opCode) => opCode switch
    {
        OpCode.I32Const => D(opCode, "I32_CONST", OperandLayout.U16I32, OperandRole.Register, OperandRole.SignedImmediate32),
        OpCode.BoolConst => D(opCode, "BOOL_CONST", OperandLayout.U16U8, OperandRole.Register, OperandRole.UnsignedImmediate8),
        OpCode.StringConst => D(opCode, "STRING_CONST", OperandLayout.U16U32, OperandRole.Register, OperandRole.UnsignedImmediate32),
        OpCode.LoadLocal => D(opCode, "LD_LOCAL", OperandLayout.U16U16, OperandRole.Register, OperandRole.Local),
        OpCode.StoreLocal => D(opCode, "ST_LOCAL", OperandLayout.U16U16, OperandRole.Local, OperandRole.Register),
        OpCode.I32Add => Ternary(opCode, "I32_ADD"),
        OpCode.I32Test => D(opCode, "I32_TEST", OperandLayout.U16U16U32, OperandRole.Register, OperandRole.Register, OperandRole.UnsignedImmediate32),
        OpCode.I32And => Ternary(opCode, "I32_AND"),
        OpCode.I32Or => Ternary(opCode, "I32_OR"),
        OpCode.I32Xor => Ternary(opCode, "I32_XOR"),
        OpCode.I32ShiftLeft => Ternary(opCode, "I32_SHL"),
        OpCode.I32ShiftRight => Ternary(opCode, "I32_SHR"),
        OpCode.I32Equal => Ternary(opCode, "I32_EQ"),
        OpCode.I32NotEqual => Ternary(opCode, "I32_NE"),
        OpCode.StringEqual => Ternary(opCode, "STR_EQ"),
        OpCode.I32LessThan => Ternary(opCode, "I32_LT"),
        OpCode.BoolNot => Binary(opCode, "BOOL_NOT"),
        OpCode.IsAbsent => Binary(opCode, "IS_ABSENT"),
        OpCode.Guard => D(opCode, "GUARD", OperandLayout.U16U32, OperandRole.Register, OperandRole.UnsignedImmediate32),
        OpCode.TryElem => D(opCode, "TRY_ELEM", OperandLayout.U16U16U16U32, OperandRole.Register, OperandRole.Register, OperandRole.Register, OperandRole.BranchDisplacement),
        OpCode.ElemAt => D(opCode, "ELEM_AT", OperandLayout.U16U16U16U32, OperandRole.Register, OperandRole.Register, OperandRole.Register, OperandRole.UnsignedImmediate32),
        OpCode.TryUnit => D(opCode, "TRY_UNIT", OperandLayout.U16U16U16U32, OperandRole.Register, OperandRole.Register, OperandRole.Register, OperandRole.BranchDisplacement),
        OpCode.SetOrAppend => D(opCode, "SET_OR_APPEND", OperandLayout.U16U16U16U32, OperandRole.Register, OperandRole.Register, OperandRole.Register, OperandRole.UnsignedImmediate32),
        OpCode.BranchTable => D(opCode, "BR_TABLE", OperandLayout.U16U32, OperandRole.Register, OperandRole.UnsignedImmediate32),
        OpCode.UnitCode => D(opCode, "UNIT_CODE", OperandLayout.U16U16U16, OperandRole.Register, OperandRole.Register, OperandRole.Register),
        OpCode.BoolAnd => Ternary(opCode, "BOOL_AND"),
        OpCode.BoolOr => Ternary(opCode, "BOOL_OR"),
        OpCode.Move => Binary(opCode, "MOV"),
        OpCode.Call => D(opCode, "CALL", OperandLayout.U16, OperandRole.Function),
        OpCode.CallWindow => D(opCode, "CALL_WINDOW", OperandLayout.U16U16U16, OperandRole.Function, OperandRole.WindowBase, OperandRole.ResultRegister),
        OpCode.CallImportWindow => D(opCode, "CALL_IMPORT_WINDOW", OperandLayout.U16U16U16, OperandRole.Import, OperandRole.WindowBase, OperandRole.ResultRegister),
        OpCode.CallAdapted => D(opCode, "CALL_ADAPTED", OperandLayout.U16U16, OperandRole.WindowBase, OperandRole.ResultRegister),
        OpCode.CallClosureWindow => D(opCode, "CALL_CLOSURE_WINDOW", OperandLayout.U16U16, OperandRole.WindowBase, OperandRole.ResultRegister),
        OpCode.CallInterfaceWindow => D(opCode, "CALL_IFACE_WINDOW", OperandLayout.U16U16U16U32, OperandRole.WindowBase, OperandRole.ResultRegister, OperandRole.Flags16, OperandRole.InterfaceMethodSlot),
        OpCode.CallVirtualWindow => D(opCode, "CALL_VIRT_WINDOW", OperandLayout.U16U16U16U32, OperandRole.WindowBase, OperandRole.ResultRegister, OperandRole.Flags16, OperandRole.VirtualMethodSlot),
        OpCode.CallIntrinsic => D(opCode, "CALL_INTRINSIC", OperandLayout.U16U16, OperandRole.Intrinsic, OperandRole.ArgumentCount),
        OpCode.Providers => D(opCode, "PROVIDERS", OperandLayout.U16U32, OperandRole.Register, OperandRole.TokenIndex),
        OpCode.ProviderCreate => D(opCode, "PROVIDER_CREATE", OperandLayout.U16U16U16, OperandRole.Register, OperandRole.Register, OperandRole.Register),
        OpCode.FiberReact => D(opCode, "FIBER_REACT", OperandLayout.U16U16U16, OperandRole.Register, OperandRole.Register, OperandRole.Register),
        OpCode.FiberPending => D(opCode, "FIBER_PENDING", OperandLayout.U16U16, OperandRole.Register, OperandRole.Register),
        OpCode.FiberClaim => D(opCode, "FIBER_CLAIM", OperandLayout.U16U16U16, OperandRole.Register, OperandRole.Register, OperandRole.Register),
        OpCode.FiberFulfill => D(opCode, "FIBER_FULFILL", OperandLayout.U16U16, OperandRole.Register, OperandRole.Register),
        OpCode.FiberForwardFault => D(opCode, "FIBER_FORWARD_FAULT", OperandLayout.U16U16U16U32, OperandRole.Register, OperandRole.Register, OperandRole.Register, OperandRole.UnsignedImmediate32),
        OpCode.FiberReject => D(opCode, "FIBER_REJECT", OperandLayout.U16U16, OperandRole.Register, OperandRole.Register),
        OpCode.TypeTest => D(opCode, "TYPE_TEST", OperandLayout.U16U16U32, OperandRole.Register, OperandRole.Register, OperandRole.TypeId),
        OpCode.TaskStart => D(opCode, "TASK_START", OperandLayout.U16U16, OperandRole.Register, OperandRole.Register),
        OpCode.TaskView => D(opCode, "TASK_VIEW", OperandLayout.U16U16, OperandRole.Register, OperandRole.Register),
        OpCode.TaskId => D(opCode, "TASK_ID", OperandLayout.U16U16, OperandRole.Register, OperandRole.Register),
        OpCode.Await => D(opCode, "AWAIT", OperandLayout.U16U8, OperandRole.Register, OperandRole.UnsignedImmediate8),
        OpCode.ArrayView => D(opCode, "ARRAY_VIEW", OperandLayout.U16U16U32, OperandRole.Register, OperandRole.Register, OperandRole.TypeId),
        OpCode.Cast => D(opCode, "CAST", OperandLayout.U16U16U32, OperandRole.Register, OperandRole.Register, OperandRole.TypeId),
        OpCode.CastNonNull => D(opCode, "CAST_NONNULL", OperandLayout.U16U16U32U32, OperandRole.Register, OperandRole.Register, OperandRole.TypeId, OperandRole.UnsignedImmediate32),
        OpCode.ConstTid => D(opCode, "CONST_TID", OperandLayout.U16U32, OperandRole.Register, OperandRole.TypeId),
        OpCode.NewObject => D(opCode, "NEW_OBJ", OperandLayout.U16U32, OperandRole.Register, OperandRole.TypeId),
        OpCode.LoadField => D(opCode, "LD_FIELD", OperandLayout.U16U16U16, OperandRole.Register, OperandRole.Register, OperandRole.FieldIndex),
        OpCode.StoreField => D(opCode, "ST_FIELD", OperandLayout.U16U16U16, OperandRole.Register, OperandRole.FieldIndex, OperandRole.Register),
        OpCode.Branch => D(opCode, "BR", OperandLayout.I32, OperandRole.BranchDisplacement),
        OpCode.BranchTrue => D(opCode, "BR_TRUE", OperandLayout.U16I32, OperandRole.Register, OperandRole.BranchDisplacement),
        OpCode.BranchFalse => D(opCode, "BR_FALSE", OperandLayout.U16I32, OperandRole.Register, OperandRole.BranchDisplacement),
        OpCode.Return => D(opCode, "RET", OperandLayout.U16, OperandRole.Register),
        OpCode.Throw => D(opCode, "THROW", OperandLayout.U16, OperandRole.UnsignedImmediate16),
        OpCode.RethrowHandler => D(opCode, "RETHROW_HANDLER", OperandLayout.I32, OperandRole.BranchDisplacement),
        OpCode.EnterFinally => D(opCode, "ENTER_FINALLY", OperandLayout.I32, OperandRole.BranchDisplacement),
        OpCode.EndFinally => D(opCode, "END_FINALLY", OperandLayout.None),
        OpCode.MakeInterface => Ternary(opCode, "MAKE_IFACE"),
        OpCode.IsolateSpawn => D(opCode, "ISOLATE_SPAWN", OperandLayout.None),
        OpCode.U8Wrap => Binary(opCode, "U8_WRAP"),
        OpCode.F64Add => Ternary(opCode, "F64_ADD"),
        OpCode.F64Subtract => Ternary(opCode, "F64_SUB"),
        OpCode.F64Multiply => Ternary(opCode, "F64_MUL"),
        OpCode.F64Divide => Ternary(opCode, "F64_DIV"),
        OpCode.F64Negate => Binary(opCode, "F64_NEG"),
        OpCode.F64Equal => Ternary(opCode, "F64_EQ"),
        OpCode.F64NotEqual => Ternary(opCode, "F64_NE"),
        OpCode.F64LessThan => Ternary(opCode, "F64_LT"),
        OpCode.F64LessThanOrEqual => Ternary(opCode, "F64_LE"),
        OpCode.F64GreaterThan => Ternary(opCode, "F64_GT"),
        OpCode.F64GreaterThanOrEqual => Ternary(opCode, "F64_GE"),
        OpCode.I64ToF64 => Binary(opCode, "I64_TO_F64"),
        OpCode.I32ToF64 => Binary(opCode, "I32_TO_F64"),
        OpCode.F64ToI32 => Binary(opCode, "F64_TO_I32"),
        OpCode.LoadField64 => D(opCode, "LD_FIELD64", OperandLayout.U16U16U16, OperandRole.Register, OperandRole.Register, OperandRole.FieldIndex),
        OpCode.StoreField64 => D(opCode, "ST_FIELD64", OperandLayout.U16U16U16, OperandRole.Register, OperandRole.FieldIndex, OperandRole.Register),
        OpCode.LoadFieldWide => D(opCode, "LD_FIELD_WIDE", OperandLayout.U16U16U16, OperandRole.Register, OperandRole.Register, OperandRole.FieldIndex),
        OpCode.StoreFieldWide => D(opCode, "ST_FIELD_WIDE", OperandLayout.U16U16U16, OperandRole.Register, OperandRole.FieldIndex, OperandRole.Register),
        OpCode.CallNative => D(opCode, "CALL_NATIVE", OperandLayout.U16U16, OperandRole.Import, OperandRole.ArgumentCount),
        OpCode.F64Const => D(opCode, "F64_CONST", OperandLayout.U16I64, OperandRole.Register, OperandRole.SignedImmediate64),
        OpCode.F64Remainder => Ternary(opCode, "F64_REM"),
        OpCode.ArrGetI32 => Ternary(opCode, "ARR_GET_I32"),
        OpCode.ArrGetF64 => Ternary(opCode, "ARR_GET_F64"),
        OpCode.ArrSetI32 => Ternary(opCode, "ARR_SET_I32"),
        OpCode.ArrSetF64 => Ternary(opCode, "ARR_SET_F64"),
        OpCode.ArrLenF64 => Binary(opCode, "ARR_LEN_F64"),
        OpCode.F64ToI32Wrap => Binary(opCode, "F64_TO_I32_WRAP"),
        OpCode.I32ShiftRightUnsigned => Ternary(opCode, "I32_SHR_U"),
        OpCode.U32ToF64 => Binary(opCode, "U32_TO_F64"),
        _ => throw new ArgumentOutOfRangeException(nameof(opCode))
    };

    private static OpCodeDescriptor D(
        OpCode opCode,
        string mnemonic,
        OperandLayout layout,
        params OperandRole[] operands) =>
        new(opCode, mnemonic, layout, operands);

    private static OpCodeDescriptor Binary(OpCode opCode, string mnemonic) =>
        D(opCode, mnemonic, OperandLayout.U16U16, OperandRole.Register, OperandRole.Register);

    private static OpCodeDescriptor Ternary(OpCode opCode, string mnemonic) =>
        D(opCode, mnemonic, OperandLayout.U16U16U16, OperandRole.Register, OperandRole.Register, OperandRole.Register);
}

public enum RmodSectionKind : uint
{
    Strings = 1,
    Types = 2,
    Constants = 3, // Reserved: DO NOT USE.
    Code = 4,
    Functions = 5,
    Runtime = 6,
    Exports = 7,
    Debug = 8, // Reserved: DO NOT USE; debug spans are carried by bodies.
    Templates = 9,
    Instantiations = 10,
    Classes = 11,
    Interfaces = 12, // Reserved: DO NOT USE; use TYPES/EXPORTS/ITABLES.
    VTables = 13,
    ITables = 14,
    Imports = 15,
    Globals = 16, // Reserved: DO NOT USE.
    Tokens = 17,
    Closures = 18,
    Signatures = 19, // Reserved: DO NOT USE; signatures are embedded.
    ModuleReferences = 20,
    ModuleInterface = 21, // Reserved: DO NOT USE; use IMPORTS/EXPORTS/TYPES.
    // The type witnesses of the native boundary; only a module
    // that calls a host native writes it.
    NativeTypes = 22,
    DependencyDigests = 23,
    ExportConformance = 24,
    CustomSections = 25, // Reserved: DO NOT USE.
    Extensions = 26, // Reserved: DO NOT USE.
    SourceEntries = 27, // Reserved: DO NOT USE.
    // Module-defined error codes (CONTRACT-RMOD 6.10).
    ErrorCodes = 28,
    // Each class's generic slots; only a module with a virtual generic
    // method writes it.
    GenericDispatch = 29,
    // The module's initializer and per-isolate state;
    // only a module with module state writes it.
    ModuleInit = 30,
    // A library's declarations in its source language, for importers written in it;
    // only a TypeScript library project writes it.
    Declarations = 31,

    Provisions = 32,
    Sites = 33,
    Origins = 34
}
