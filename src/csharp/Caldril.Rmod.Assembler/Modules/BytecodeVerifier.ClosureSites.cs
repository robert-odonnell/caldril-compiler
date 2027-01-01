using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Rmod;

namespace Caldril.Modules;

/// <summary>
/// The verifier's checks of closure-call sites, as far as one module shows them: every closure call names its
/// site signature in Closure evidence (VM-LOAD-015(1)); the closure, argument and result registers of its window
/// agree with that signature (VM-VER-019).
/// The loader checks them again over the linked program, natively and in WASM.
/// </summary>
internal static partial class BytecodeVerifier
{
    // spec: VM-LOAD-015(1) — a Closure record names its closure call, slot 0; its signature
    // states the call's arguments after the closure (VerifyIndirectWindow).
    private static void VerifyClosureCallEvidence(
        IndirectCallEvidence evidence,
        DecodedInstruction instruction,
        string context,
        ImmutableArray<string>.Builder errors)
    {
        if (evidence.Kind != IndirectCallDispatchKind.Closure)
        {
            errors.Add($"{context} dispatch kind {evidence.Kind} does not match {instruction.OpCode}.");
            return;
        }
        if (evidence.Slot != 0)
            errors.Add($"{context} slot {evidence.Slot} of a closure call is not 0.");
    }

    // spec: VM-VER-019
    private static void VerifyIndirectWindow(ModuleImage image, CompiledFunction caller, IndirectCallEvidence site,
        DecodedInstruction instruction, string prefix, ImmutableArray<string>.Builder errors)
    {
        if (site.Signature is not { Parameters.IsDefault: false, ReturnType: not null } signature ||
            site.DispatchType is null)
        {
            errors.Add(At(prefix, instruction, "indirect call window requires a complete site signature"));
            return;
        }
        var first = instruction.Operands[0];
        if (first + 1 + signature.Parameters.Length > caller.Body.Frame.RegisterCount)
        {
            errors.Add(At(prefix, instruction, "indirect call window exceeds the caller's register frame"));
            return;
        }
        if (!TryGetRegister(caller, first, out var receiver) || receiver.Role == ValueSlotRole.Transport ||
            !IsReferenceKind(receiver.Kind) || !CallTypeFits(image, receiver, site.DispatchType))
            errors.Add(At(prefix, instruction, "indirect call window receiver disagrees with its dispatch type"));
        for (var index = 0; index < signature.Parameters.Length; index++)
        {
            var parameter = signature.Parameters[index];
            if (parameter?.Type is null || !TryGetRegister(caller, first + 1 + index, out var argument) ||
                argument.Role == ValueSlotRole.Transport ||
                parameter.Passing != ModulePassStyle.Value || !CallTypeFits(image, argument, parameter.Type))
            {
                errors.Add(At(prefix, instruction, $"indirect call window argument {index} disagrees with its parameter"));
                return;
            }
        }
        if (WindowResult(image, caller, instruction.Operands[1], signature.ReturnType) is { } error)
            errors.Add(At(prefix, instruction, error));
    }
}
