using System.Collections.Immutable;
using Caldril.Bytecode;

namespace Caldril.Modules;

// A closure call's site signature (// VM-VER-019). Closure evidence names the function type
// the CALL_CLOSURE calls through, as its dispatch type, and that function
// type's signature. The loader resolves both, holds the site's typed registers
// to them, and execution holds the closure the call receives to the function
// type (VM-EXEC-017), natively and in WASM.
public static partial class ModuleVerifier
{
    private static void VerifyClosureSiteSignature(
        IndirectCallEvidence evidence,
        string context,
        ImmutableArray<string>.Builder errors)
    {
        if (ClosureSiteFunctionSignature(evidence.DispatchType) is not { } expected)
        {
            errors.Add($"{context}: a closure call's site signature does not name a function type.");
            return;
        }
        if (!RuntimeSignaturesEqual(expected, evidence.Signature))
            errors.Add($"{context}: a closure call's site signature is not its function type's.");
    }

    /// <summary>
    /// The signature a function type spells, closed or open, or null for any other type: what a
    /// closure call's Closure evidence names beside the function type.
    /// </summary>
    public static FunctionSignature? ClosureSiteFunctionSignature(ModuleTypeReference dispatchType) => dispatchType switch
    {
        ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Function function } => new FunctionSignature(
            [.. function.Parameters.Select(static parameter => new ModuleParameterType(
                new ModuleTypeReference.Closed(parameter.Type), parameter.Passing, parameter.Mutability))],
            new ModuleTypeReference.Closed(function.ReturnType)),
        ModuleTypeReference.Function function => new FunctionSignature(function.Parameters, function.ReturnType),
        _ => null,
    };
}
