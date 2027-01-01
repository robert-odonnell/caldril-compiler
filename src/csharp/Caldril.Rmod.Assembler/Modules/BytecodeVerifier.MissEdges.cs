using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Rmod;

namespace Caldril.Modules;

internal static partial class BytecodeVerifier
{
    // spec: VM-VER-010(6). Union all incoming kills and stop at a fresh definition.
    private static bool MissEdgesValid(FunctionBodyImage body, ImmutableArray<DecodedInstruction> instructions,
        InstructionIndex offsets)
    {
        HashSet<(uint, long)> seen = [];
        Stack<(uint, long)> work = [];
        var budget = 1_000_000;
        foreach (var row in instructions)
            if (row.OpCode is OpCode.TryElem or OpCode.TryUnit)
                Push(row.NextOffset + row.Operands[3], row.Operands[0]);

        while (work.TryPop(out var pair))
        {
            var (pc, register) = pair;
            if (budget < 0 || !offsets.TryGetValue(pc, out var row))
                return false;
            var op = row.OpCode;
            var roles = RmodV6Catalog.Describe(op).Operands;
            var fields = row.Operands;
            var writes = roles is [OperandRole.Register, ..] && WritesFirst(op);
            for (var i = writes ? 1 : 0; i < fields.Length; i++)
            {
                if (roles[i] == OperandRole.Register && fields[i] == register ||
                    roles[i] == OperandRole.WindowBase && fields[i] <= register)
                    return false;
            }
            if (op == OpCode.Call || op is OpCode.CallNative or OpCode.CallIntrinsic && register <= fields[1] ||
                op == OpCode.IsolateSpawn && register <= 3 || op == OpCode.EndFinally)
                return false;
            // spec: VM-VER-010(6). A handler sees the miss before the
            // successful result write. Cancellation does not enter a handler.
            if (op is OpCode.Throw or OpCode.RethrowHandler or OpCode.EnterFinally or OpCode.Await or
                OpCode.ProviderCreate or OpCode.CallNative or
                OpCode.CallIntrinsic or OpCode.CallAdapted or OpCode.CallClosureWindow or
                OpCode.CallInterfaceWindow or OpCode.CallVirtualWindow or OpCode.CallWindow or OpCode.CallImportWindow)
                foreach (var handler in body.Handlers)
                    Push(handler.Handler.Value, register);
            if (writes && fields[0] == register)
                continue;

            if (op is OpCode.Branch or OpCode.BranchTrue or OpCode.BranchFalse or OpCode.TryElem or OpCode.TryUnit or OpCode.EnterFinally)
                Push(row.NextOffset + fields[^1], register);
            if (op == OpCode.BranchTable)
            {
                if (fields[1] > 65535) return false;
                for (var i = 1; i <= fields[1]; i++)
                    Push(row.NextOffset + 5L * i, register);
            }
            if (op is not (OpCode.Branch or OpCode.Return or OpCode.Throw or OpCode.RethrowHandler))
                Push(row.NextOffset, register);
        }
        return budget >= 0;

        void Push(long offset, long register)
        {
            if (--budget >= 0 && seen.Add(((uint)offset, register)))
                work.Push(((uint)offset, register));
        }

        static bool WritesFirst(OpCode op) => op is not (
            OpCode.TaskStart or OpCode.TaskView or OpCode.Await or
            OpCode.ArrSetI32 or OpCode.ArrSetF64 or OpCode.SetOrAppend or OpCode.Guard or OpCode.BranchTable or
            OpCode.BranchTrue or OpCode.BranchFalse or OpCode.Return or OpCode.FiberReact or OpCode.FiberPending or
            OpCode.FiberClaim or OpCode.FiberFulfill or OpCode.FiberReject or OpCode.FiberForwardFault or
            OpCode.StoreField or OpCode.StoreField64 or OpCode.StoreFieldWide);
    }
}
