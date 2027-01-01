using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Backend.Emission;

// Every CALL_CLOSURE names its site signature, which the loader requires
// (VM-LOAD-015(1)): Closure evidence whose dispatch type is the callee's function type and whose
// signature is that type's.
// The loader holds the site to it, and execution holds the closure the call receives to it
// (VM-VER-019, VM-EXEC-017). The result and the
// closure use the site's typed result register and argument base.
internal sealed partial class FunctionEmitter
{
    private readonly List<(InstructionId Instruction, IrType Callee)> closureCalls = [];

    private IEnumerable<IndirectCallEvidence> ClosureEvidence(AssembledBytecode assembled)
    {
        foreach (var (instruction, callee) in closureCalls)
        {
            var dispatch = context.Reference(callee);
            if (ModuleVerifier.ClosureSiteFunctionSignature(dispatch) is not { } signature)
                throw new InvalidOperationException(
                    "A closure call's callee has no function type, so its call cannot name the site signature the loader requires (VM-LOAD-015(1)).");
            TypeTable.Intern(context.Builder, dispatch);
            TypeTable.Intern(context.Builder, signature);
            yield return new IndirectCallEvidence(
                assembled.OffsetOf(instruction),
                IndirectCallDispatchKind.Closure,
                dispatch,
                0,
                signature);
        }
    }
}
