using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Rmod;

namespace Caldril.Modules;

/// <summary>
/// What writes a typed register keeps its type (/// VM-VER-015, VM-VER-016,
/// VM-VER-017). The managed verifier holds constants, the i32 and bool
/// families, string constants, construction, indirect and one-slot field access, and a closure
/// call's result to the native verifier's kind rule. It holds generic ABI cells, field access,
/// returns and call results to the loader's type rule as far as one module shows it: classes,
/// closures and layouts the module defines, and types that are closed. What needs the linked
/// program (an imported class's fields and chain, a stamped body's types) is left to the loader.
/// Transport registers stay untyped staging cells throughout (VM-CAP-002(4)).
/// </summary>
internal static partial class BytecodeVerifier
{
    // The 32-bit scalars: what the i32 and bool opcodes write and read (VM-VER-012(6)).
    private static bool IsScalar32(CompilerValueKind kind) =>
        kind is CompilerValueKind.I32 or CompilerValueKind.Bool or CompilerValueKind.U8 or CompilerValueKind.F32;

    private static bool IsWide(CompilerValueKind kind) => kind is CompilerValueKind.I64 or CompilerValueKind.F64;

    // Kinds whose misuse VM-VER-006 and VM-VER-011 already report in their own words.
    private static bool HasOwnRule(CompilerValueKind kind) =>
        kind is CompilerValueKind.TypeWitness or CompilerValueKind.Capability;

    private static string Mnemonic(OpCode opCode) => RmodV6Catalog.Describe(opCode).Mnemonic;

    // spec: VM-VER-015(1) — what writes or reads an Ordinary register
    // keeps its kind.
    private static void VerifyProducerKinds(
        CompiledFunction function,
        DecodedInstruction instruction,
        string prefix,
        ImmutableArray<string>.Builder errors)
    {
        var operands = instruction.Operands;
        var opCode = instruction.OpCode;
        CompilerValueKind? Ordinary(int operand) =>
            TryGetRegister(function, operands[operand], out var slot) && slot.Role == ValueSlotRole.Ordinary
                ? slot.Kind
                : null;
        string? Writes(int operand, Func<CompilerValueKind, bool> accepts, bool ownRuleKinds = true) =>
            Ordinary(operand) is { } kind && !accepts(kind) && !(ownRuleKinds && HasOwnRule(kind))
                ? $"{Mnemonic(opCode)} cannot write {kind} storage"
                : null;
        string? Reads(int operand, Func<CompilerValueKind, bool> accepts) =>
            Ordinary(operand) is { } kind && !accepts(kind) && !HasOwnRule(kind)
                ? $"{Mnemonic(opCode)} cannot read {kind} storage"
                : null;

        // A numeric operand has its kind whatever the register's role.
        string? Holds(int operand, string verb, Func<CompilerValueKind, bool> accepts) =>
            TryGetRegister(function, operands[operand], out var slot) && !accepts(slot.Kind)
                ? $"{Mnemonic(opCode)} cannot {verb} {slot.Kind} storage"
                : null;

        string? error = opCode switch
        {
            // spec: VM-VER-015(2)
            OpCode.I32Const when Ordinary(0) is CompilerValueKind.Reference or CompilerValueKind.Handle =>
                RmodV6Catalog.IsAbsentHandle(operands[1]) ? null : $"I32_CONST writes only 0 (undefined) or 4 (null) into {Ordinary(0)} storage",
            OpCode.I32Const or OpCode.BoolConst => Writes(0, IsScalar32),

            // spec: VM-VER-015(3)
            OpCode.I32Add or OpCode.I32And or OpCode.I32Or or OpCode.I32Xor or OpCode.I32ShiftLeft or OpCode.I32ShiftRight or
            OpCode.I32LessThan or OpCode.BoolAnd or OpCode.BoolOr =>
                Writes(0, IsScalar32) ?? Reads(1, IsScalar32) ?? Reads(2, IsScalar32),
            // Equality also compares references, by identity and against null; str_eq reads strings
            // through any reference register.
            OpCode.I32Equal or OpCode.I32NotEqual or OpCode.StringEqual =>
                Writes(0, IsScalar32) ?? Reads(1, IsScalarOrReference) ?? Reads(2, IsScalarOrReference),
            OpCode.BoolNot => Writes(0, IsScalar32) ?? Reads(1, IsScalar32),

            // spec: VM-VER-015(4)
            OpCode.StringConst or OpCode.NewObject => Writes(0, IsReferenceKind, ownRuleKinds: false),

            // spec: VM-VER-012(2), VM-VER-012(3)
            OpCode.U8Wrap => Holds(1, "read", static kind => kind is CompilerValueKind.I32 or CompilerValueKind.U8 or CompilerValueKind.I64),
            OpCode.I32ToF64 => Holds(1, "read", IsByteOrI32),
            OpCode.LoadField64 => Holds(0, "write", IsWide),
            OpCode.StoreField64 => Holds(2, "read", IsWide),

            // spec: VM-VER-015(6)
            OpCode.LoadField => Writes(0, static kind => !IsWide(kind), ownRuleKinds: false),
            OpCode.StoreField => Ordinary(2) is { } stored && IsWide(stored)
                ? $"{Mnemonic(opCode)} cannot read {stored} storage"
                : null,

            // spec: VM-VER-015(7) — a closure call's r0 may be typed: every site names its
            // signature (VM-LOAD-015(1)), which holds it (BytecodeVerifier.ClosureSites.cs).
            _ => null,
        };
        if (error is not null)
            errors.Add(At(prefix, instruction, error));
    }

    private static bool IsScalarOrReference(CompilerValueKind kind) => IsScalar32(kind) || IsReferenceKind(kind);

    private static bool IsByteOrI32(CompilerValueKind kind) => kind is CompilerValueKind.U8 or CompilerValueKind.I32;

    // The loader's rule, as far as one module shows it.
    private static void VerifyProducerTypes(
        ModuleImage image,
        CompiledFunction function,
        DecodedInstruction instruction,
        string prefix,
        ImmutableArray<string>.Builder errors)
    {
        var error = instruction.OpCode switch
        {
            OpCode.ArrGetI32 or OpCode.ArrGetF64 or OpCode.ArrSetI32 or OpCode.ArrSetF64 or OpCode.ArrLenF64 =>
                ArrayAccess(image, function, instruction),
            OpCode.I32Const or OpCode.BoolConst or OpCode.I32Add or OpCode.I32And or OpCode.I32Or or OpCode.I32Xor or
            OpCode.I32ShiftLeft or OpCode.I32ShiftRight or OpCode.I32Equal or OpCode.I32NotEqual or
            OpCode.StringEqual or OpCode.I32LessThan or OpCode.BoolAnd or OpCode.BoolOr or OpCode.BoolNot => ScalarIntoCell(image, function, instruction),
            OpCode.StringConst or OpCode.NewObject => ReferenceIntoCell(image, function, instruction),
            OpCode.LoadField or OpCode.StoreField => FieldAccess(image, function, instruction),
            OpCode.Return => Returned(image, function, instruction),
            OpCode.CallWindow or OpCode.CallImportWindow => CallWindow(image, function, instruction),
            OpCode.Call => CallResult(image, function, instruction),
            _ => null,
        };
        if (error is not null)
            errors.Add(At(prefix, instruction, error));
    }

    private static string? ArrayAccess(ModuleImage image, CompiledFunction function, DecodedInstruction instruction)
    {
        var op = instruction.OpCode;
        var operands = instruction.Operands;
        var set = op is OpCode.ArrSetI32 or OpCode.ArrSetF64;
        if (!TryGetRegister(function, operands[set ? 0 : 1], out var array) ||
            array.Role != ValueSlotRole.Ordinary || !IsReferenceKind(array.Kind))
            return "array opcode requires a typed array register";
        ModuleTypeReference? element = array.SemanticType switch
        {
            ModuleTypeReference.Array symbolic => symbolic.Element,
            ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Array closed } =>
                new ModuleTypeReference.Closed(closed.Element),
            _ => null,
        };
        if (element is null)
            return "array opcode requires an array descriptor";
        if (op == OpCode.ArrLenF64)
            return TryGetRegister(function, operands[0], out var result) &&
                result is { Kind: CompilerValueKind.F64, Role: ValueSlotRole.Ordinary }
                ? null : "array length requires an f64 destination";
        var indexKind = op is OpCode.ArrGetF64 or OpCode.ArrSetF64 ? CompilerValueKind.F64 : CompilerValueKind.I32;
        if (!TryGetRegister(function, operands[set ? 1 : 2], out var index) ||
            index.Role != ValueSlotRole.Ordinary || index.Kind != indexKind)
            return "array index register has the wrong kind";
        if (!TryGetRegister(function, operands[set ? 2 : 0], out var value) ||
            value.Role == ValueSlotRole.Transport || HasOwnRule(value.Kind))
            return "array element requires a typed value register";
        if (element is ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.UInt8 } } &&
            value is { Kind: CompilerValueKind.I32, Role: ValueSlotRole.Ordinary })
            return null;
        return MoveTypesAgree(image, Cell(element), value) ? null : "array element and register types disagree";
    }

    // spec: VM-VER-015(8) — a GenericAbi cell of a reference type takes no
    // scalar bits but the constants 0 and 4, and one of a scalar type no reference.
    private static string? ScalarIntoCell(ModuleImage image, CompiledFunction function, DecodedInstruction instruction)
    {
        if (!TryGetRegister(function, instruction.Operands[0], out var slot) || slot.Role != ValueSlotRole.GenericAbi ||
            Representation(image, slot) != MoveRepresentation.Reference)
        {
            return null;
        }
        if (instruction.OpCode == OpCode.I32Const)
        {
            return RmodV6Catalog.IsAbsentHandle(instruction.Operands[1])
                ? null
                : $"I32_CONST writes only 0 (undefined) or 4 (null) into {Describe(slot)} storage";
        }
        return $"{Mnemonic(instruction.OpCode)} cannot write {Describe(slot)} storage";
    }

    private static string? ReferenceIntoCell(ModuleImage image, CompiledFunction function, DecodedInstruction instruction) =>
        TryGetRegister(function, instruction.Operands[0], out var slot) && slot.Role == ValueSlotRole.GenericAbi &&
        Representation(image, slot) == MoveRepresentation.Scalar
            ? $"{Mnemonic(instruction.OpCode)} cannot write {Describe(slot)} storage"
            : null;

    private enum FieldStorage : byte
    {
        Unknown,
        Scalar,
        Reference,
        Capability,
    }

    private static FieldStorage StorageOf(ModuleImage image, ValueSlotDescriptor slot)
    {
        if (slot.Role == ValueSlotRole.Transport)
            return FieldStorage.Unknown;
        if (slot.Kind == CompilerValueKind.Capability)
            return FieldStorage.Capability;
        if (slot.Role == ValueSlotRole.GenericAbi)
        {
            return Representation(image, slot) switch
            {
                MoveRepresentation.Scalar => FieldStorage.Scalar,
                MoveRepresentation.Reference => FieldStorage.Reference,
                _ => FieldStorage.Unknown,
            };
        }
        return IsReferenceKind(slot.Kind) ? FieldStorage.Reference : FieldStorage.Scalar;
    }

    // spec: VM-VER-016(1) to (3), as far as the module's own classes show it.
    private static string? FieldAccess(ModuleImage image, CompiledFunction function, DecodedInstruction instruction)
    {
        var load = instruction.OpCode == OpCode.LoadField;
        var operands = instruction.Operands;
        if (!TryGetRegister(function, operands[load ? 1 : 0], out var baseSlot) ||
            !TryGetRegister(function, operands[load ? 0 : 2], out var value) ||
            baseSlot.Role == ValueSlotRole.Transport ||
            baseSlot.SemanticType is not ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Nominal nominal })
        {
            return null;
        }
        var classes = LocalClassCache.GetValue(image, static image => new LocalClasses(image));
        if (!classes.Ids.TryGetValue(nominal, out var classId) || !image.DispatchTables.ContainsKey(classId) ||
            !image.TypeLayouts.TryGetValue(classId, out var layout) || layout.Kind != ModuleLayoutKind.HeapObject)
        {
            return null;
        }
        var fieldIndex = (uint)operands[load ? 2 : 1];
        var offset = layout.HeaderSize + fieldIndex * sizeof(uint);
        var context = Mnemonic(instruction.OpCode);
        if (offset + sizeof(uint) > layout.Size)
            return $"{context} names field slot {fieldIndex}, which {nominal.Name} does not have";
        var valueStorage = StorageOf(image, value);
        if (valueStorage == FieldStorage.Unknown)
            return null;

        // The field whose bytes hold the slot; a slot no field holds is padding, a scalar.
        var field = layout.Fields.FirstOrDefault(candidate =>
            candidate.Offset <= offset && offset < candidate.Offset + candidate.Size);
        var fieldStorage = field.Size == 0
            ? FieldStorage.Scalar
            : field.IsReference ? FieldStorage.Reference
            : field.IsCapability ? FieldStorage.Capability
            : FieldStorage.Scalar;
        ClosedModuleTypeUse? fieldType = field.Size != 0 && field.Offset == offset && field.Type is { } typeId &&
            typeId.Value >= 1 && typeId.Value <= image.Types.Length
            ? new ClosedModuleTypeUse(image.Types[typeId], ModuleNullability.NonNullable)
            : null;
        // A type-parameter field keeps its exact type's representation in a reference-flagged
        // cell, as a GenericAbi cell does (VM-VER-012(5)).
        if (fieldStorage == FieldStorage.Reference && fieldType is { } exact &&
            CellRepresentation(image, exact) == MoveRepresentation.Scalar)
        {
            fieldStorage = FieldStorage.Scalar;
        }

        string Mismatch(string what)
        {
            var subject = $"{nominal.Name}'s field slot {fieldIndex} ({what})";
            return load
                ? $"{context} cannot move {subject} into {Describe(value)} storage"
                : $"{context} cannot move {Describe(value)} into {subject}";
        }
        if (valueStorage != fieldStorage)
            return Mismatch(fieldStorage.ToString().ToLowerInvariant());
        if (fieldType is not { } use || fieldStorage == FieldStorage.Capability)
            return null;
        var fieldReference = new ModuleTypeReference.Closed(use);
        var described = Display(use.Identity);
        if (fieldStorage == FieldStorage.Reference)
            return ReferencesOverlap(image, value.SemanticType, fieldReference) ? null : Mismatch(described);
        if (value.Role == ValueSlotRole.GenericAbi)
            return SameClosedType(value.SemanticType, fieldReference) ? null : Mismatch(described);
        if (ScalarKindOf(use.Identity) is { } fieldKind &&
            !(load ? KindsMove(value.Kind, fieldKind) : KindsMove(fieldKind, value.Kind)))
        {
            return Mismatch(described);
        }
        return null;
    }

    private static CompilerValueKind? ScalarKindOf(ModuleTypeIdentity identity) => identity switch
    {
        ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Int32 } => CompilerValueKind.I32,
        ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Boolean } => CompilerValueKind.Bool,
        ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.UInt8 } => CompilerValueKind.U8,
        ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Float32 } => CompilerValueKind.F32,
        ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Int64 } => CompilerValueKind.I64,
        ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Float64 } => CompilerValueKind.F64,
        _ => null,
    };

    private static bool IsVoid(ModuleTypeReference type) =>
        type is ModuleTypeReference.Closed
        {
            Type.Identity: ModuleTypeIdentity.BuiltIn { Kind: ModuleBuiltInType.Void or ModuleBuiltInType.Never }
        };

    private static string DescribeType(ModuleTypeReference type) => type is ModuleTypeReference.Closed closed
        ? Display(closed.Type.Identity) + (closed.Type.Nullability == ModuleNullability.Nullable ? "?" : "")
        : type.GetType().Name;

    // A GenericAbi cell of a declared type, as the move rule compares it.
    private static ValueSlotDescriptor Cell(ModuleTypeReference type) =>
        new(CompilerValueKind.Handle, type, ValueSlotRole.GenericAbi);

    // spec: VM-VER-017(1) — a function returns its declared type.
    private static string? Returned(ModuleImage image, CompiledFunction function, DecodedInstruction instruction)
    {
        var declared = function.Signature.ReturnType;
        if (declared is null || IsVoid(declared) ||
            !TryGetRegister(function, instruction.Operands[0], out var value) || value.Role == ValueSlotRole.Transport ||
            MoveTypesAgree(image, Cell(declared), value))
        {
            return null;
        }
        return $"RET cannot return {Describe(value)} from a function declared to return {DescribeType(declared)}";
    }

    // The explicit window contains physical arguments, including a method's receiver.
    // An imported frame's local storage is checked once its provider has been linked.
    private static string? CallWindow(ModuleImage image, CompiledFunction caller, DecodedInstruction instruction)
    {
        var target = (int)instruction.Operands[0];
        CompiledFunction? callee = null;
        SymbolIdentity identity;
        FunctionSignature signature;
        if (instruction.OpCode == OpCode.CallWindow && target < image.Functions.Length)
        {
            callee = image.Functions[target];
            identity = callee.Identity;
            signature = callee.Signature;
        }
        else if (instruction.OpCode == OpCode.CallImportWindow && target < image.Imports.Length &&
                 image.Imports[target] is ModuleImport.Callable import && import.ExpectedParameters.IsDefaultOrEmpty)
        {
            identity = import.Target;
            signature = import.ExpectedSignature;
        }
        else
            return "call window requires an ordinary callable target";
        if (signature.Parameters.IsDefault || signature.ReturnType is null)
            return "call window requires a complete target signature";

        var first = instruction.Operands[1];
        var dest = instruction.Operands[2];
        var receiver = identity.Kind is SymbolDeclarationKind.InstanceMethod or SymbolDeclarationKind.Constructor;
        var count = (long)signature.Parameters.Length + (receiver ? 1 : 0);
        if (first + count > caller.Body.Frame.RegisterCount)
            return "call window exceeds the caller's register frame";
        for (var index = 0; index < count; ++index)
        {
            if (!TryGetRegister(caller, first + index, out var slot) || slot.Role == ValueSlotRole.Transport)
                return $"call window argument {index} requires a typed register";
            if (callee is not null && (LocalSlot(callee, index) is not { } formal ||
                !CallArgumentFits(image, formal, slot)))
                return $"call window argument {index} ({Describe(slot)}) disagrees with {identity.Name}'s local storage";
            if (receiver && index == 0)
            {
                if (identity.Owner is not SymbolOwnerIdentity.Type owner ||
                    !CallTypeFits(image, slot, new ModuleTypeReference.Closed(new(owner.Definition, ModuleNullability.NonNullable))))
                    return "call window receiver disagrees with its method's declaring type";
                continue;
            }
            var parameter = signature.Parameters[index - (receiver ? 1 : 0)];
            if (parameter is null || parameter.Type is null ||
                parameter.Passing != ModulePassStyle.Value || !CallTypeFits(image, slot, parameter.Type))
                return $"call window argument {index} ({Describe(slot)}) disagrees with its parameter in {identity.Name}";
        }
        return WindowResult(image, caller, dest, signature.ReturnType);
    }

    private static string? WindowResult(ModuleImage image, CompiledFunction caller, long dest, ModuleTypeReference declared)
    {
        if (IsVoid(declared))
            return dest == ushort.MaxValue ? null : "void call window requires the no-result sentinel";
        if (!TryGetRegister(caller, dest, out var result) || result.Role == ValueSlotRole.Transport)
            return "call window result requires a typed destination";
        return CallTypeFits(image, result, declared)
            ? null : "call window destination disagrees with the result type";
    }

    private static bool CallArgumentFits(ModuleImage image, ValueSlotDescriptor formal, ValueSlotDescriptor argument)
    {
        if (formal.Role == ValueSlotRole.Transport)
            return false;
        if (formal.Role == ValueSlotRole.Ordinary && argument.Role == ValueSlotRole.Ordinary &&
            formal.Kind != argument.Kind && !(IsReferenceKind(formal.Kind) && IsReferenceKind(argument.Kind)))
            return false;
        return MoveTypesAgree(image, formal, argument);
    }

    private static bool CallTypeFits(ModuleImage image, ValueSlotDescriptor slot, ModuleTypeReference declared)
    {
        if (slot.Kind is CompilerValueKind.Capability or CompilerValueKind.TypeWitness)
            return SameClosedType(slot.SemanticType, declared);
        return MoveTypesAgree(image, slot, Cell(declared));
    }

    // spec: VM-VER-017(2) — a call's result written straight into a typed
    // r0 is its callee's declared type.
    private static string? CallResult(ModuleImage image, CompiledFunction function, DecodedInstruction instruction)
    {
        if (!TryGetRegister(function, 0, out var result) || result.Role == ValueSlotRole.Transport)
            return null;
        var target = instruction.Operands[0];
        var declared = (ulong)target < (uint)image.Functions.Length ? image.Functions[(int)target].Signature.ReturnType : null;
        if (declared is null || IsVoid(declared) || MoveTypesAgree(image, result, Cell(declared)))
            return null;
        return $"{Mnemonic(instruction.OpCode)} cannot write its callee's {DescribeType(declared)} into {Describe(result)} storage";
    }
}
