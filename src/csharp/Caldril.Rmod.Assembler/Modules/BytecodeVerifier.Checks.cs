using System.Collections.Immutable;
using Caldril.Bytecode;

namespace Caldril.Modules;

internal static partial class BytecodeVerifier
{
    // spec: OPCODE-010(1), VM-VER-010(4), VM-VER-014(9)
    private static string? CheckedAccess(ModuleImage image, CompiledFunction function,
        DecodedInstruction instruction, InstructionIndex offsets)
    {
        var op = instruction.OpCode;
        var operands = instruction.Operands;
        bool Exact(int operand, CompilerValueKind kind, ModuleBuiltInType type) =>
            TryGetRegister(function, operands[operand], out var slot) &&
            slot.Role == ValueSlotRole.Ordinary && slot.Kind == kind &&
            slot.SemanticType is ModuleTypeReference.Closed
            {
                Type.Nullability: not ModuleNullability.Nullable,
                Type.Identity: ModuleTypeIdentity.BuiltIn builtIn
            } && builtIn.Kind == type;

        // spec: OPCODE-010(8)
        if (op == OpCode.I32Test)
            return Exact(0, CompilerValueKind.Bool, ModuleBuiltInType.Boolean) &&
                Exact(1, CompilerValueKind.I32, ModuleBuiltInType.Int32) ? null : "i32_test requires bool destination and i32 source";

        if (op == OpCode.BranchTable)
        {
            if (!Exact(0, CompilerValueKind.I32, ModuleBuiltInType.Int32) || operands[1] is 0 or > 65535)
                return "invalid branch table index or extent";
            var next = instruction.NextOffset;
            for (var i = 0; i <= operands[1]; i++)
            {
                if (!offsets.TryGetValue(next, out var branch) || branch.OpCode != OpCode.Branch)
                    return "branch table entry is not a branch";
                next = branch.NextOffset;
            }
            return null;
        }
        if (op is OpCode.Guard or OpCode.ElemAt or OpCode.SetOrAppend)
        {
            var site = operands[^1];
            if (image.Sites.IsDefault || site >= image.Sites.Length ||
                op != OpCode.Guard && image.Sites[(int)site] is not { Code: TrapCode.InvalidArray, Unpositioned: false })
                return "invalid check site";
        }
        if (op == OpCode.Guard)
            return Exact(0, CompilerValueKind.Bool, ModuleBuiltInType.Boolean) ? null : "guard requires bool";

        if (op is OpCode.TryUnit or OpCode.TryElem &&
            (operands[0] == operands[1] || operands[0] == operands[2] || !offsets.Contains(instruction.NextOffset)))
            return "invalid optional read destination or edge";
        var set = op == OpCode.SetOrAppend;
        var key = set ? 1 : 2;
        if (!Exact(key, CompilerValueKind.F64, ModuleBuiltInType.Float64) &&
            (op == OpCode.UnitCode || !Exact(key, CompilerValueKind.I32, ModuleBuiltInType.Int32)))
            return "invalid key type";
        if (op is OpCode.TryUnit or OpCode.UnitCode)
        {
            bool Text(int operand) => Exact(operand, CompilerValueKind.Reference, ModuleBuiltInType.String) ||
                Exact(operand, CompilerValueKind.Handle, ModuleBuiltInType.String);
            return Text(1) && (op == OpCode.TryUnit ? Text(0) :
                Exact(0, CompilerValueKind.F64, ModuleBuiltInType.Float64)) ? null : "invalid text or result type";
        }

        if (!TryGetRegister(function, operands[set ? 0 : 1], out var array) ||
            array.Role != ValueSlotRole.Ordinary || !IsReferenceKind(array.Kind) ||
            array.SemanticType is not ModuleTypeReference.Closed
            {
                Type.Nullability: not ModuleNullability.Nullable,
                Type.Identity: ModuleTypeIdentity.Array identity
            })
            return "indexed access requires an exact array";
        if (!TryGetRegister(function, operands[set ? 2 : 0], out var value) ||
            value.Role != ValueSlotRole.Ordinary || HasOwnRule(value.Kind) ||
            value.SemanticType is not ModuleTypeReference.Closed element ||
            element.Type.Nullability != identity.Element.Nullability ||
            !ModuleTypeIdentityComparer.Instance.Equals(element.Type.Identity, identity.Element.Identity))
            return "indexed access requires an exact element";
        return null;
    }
}
