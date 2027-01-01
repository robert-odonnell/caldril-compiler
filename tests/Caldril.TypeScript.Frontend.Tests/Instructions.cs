using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Rmod;

namespace Caldril.TypeScript.Frontend.Tests;

// A test's view of emitted bytecode: each instruction's offset, opcode and
// operands, decoded by the opcode table's operand layouts.
internal readonly record struct Instruction(uint Offset, OpCode OpCode, ImmutableArray<long> Operands);

internal static class Instructions
{
    public static List<Instruction> Of(ImmutableArray<byte> code)
    {
        var result = new List<Instruction>();
        var pc = 0;
        long U16(int at) => code[at] | (long)code[at + 1] << 8;
        long U32(int at) => U16(at) | U16(at + 2) << 16;
        long I32(int at) => (int)U32(at);
        while (pc < code.Length)
        {
            var offset = pc;
            var opCode = (OpCode)code[pc++];
            var at = pc;
            var (width, operands) = RmodV6Catalog.Describe(opCode).Layout switch
            {
                OperandLayout.None => (0, ImmutableArray<long>.Empty),
                OperandLayout.U16 => (2, ImmutableArray.Create(U16(at))),
                OperandLayout.U16U16 => (4, ImmutableArray.Create(U16(at), U16(at + 2))),
                OperandLayout.U16U16U16 => (6, ImmutableArray.Create(U16(at), U16(at + 2), U16(at + 4))),
                OperandLayout.U16I32 => (6, ImmutableArray.Create(U16(at), I32(at + 2))),
                OperandLayout.U16U8 => (3, ImmutableArray.Create(U16(at), (long)code[at + 2])),
                OperandLayout.U16U32 => (6, ImmutableArray.Create(U16(at), U32(at + 2))),
                OperandLayout.I32 => (4, ImmutableArray.Create(I32(at))),
                OperandLayout.U16U16U32U32 => (12, ImmutableArray.Create(U16(at), U16(at + 2), U32(at + 4), U32(at + 8))),
                OperandLayout.U16U16U32 => (8, ImmutableArray.Create(U16(at), U16(at + 2), U32(at + 4))),
                OperandLayout.U16U16U16U32 => (10, ImmutableArray.Create(U16(at), U16(at + 2), U16(at + 4), U32(at + 6))),
                OperandLayout.U16I64 => (10, ImmutableArray.Create(U16(at), U32(at + 2) | U32(at + 6) << 32)),
                _ => throw new InvalidOperationException($"Unknown layout of {opCode}."),
            };
            pc += width;
            result.Add(new Instruction((uint)offset, opCode, operands));
        }
        return result;
    }
}
