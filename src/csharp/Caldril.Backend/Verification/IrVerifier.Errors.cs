using Caldril.Backend.Emission;
using Caldril.Backend.Ir;

namespace Caldril.Backend.Verification;

// The program's error code (CMP-IR-026) and the throw of a catalog code (CMP-IR-027).
internal sealed partial class ProgramVerifier
{
    // (1) A payload class is a closed class of the program; only a code the program defines is declared.
    private void CheckErrorCode()
    {
        var code = program.ErrorCode;
        var name = code.Namespace.IsDefaultOrEmpty ? code.Name : string.Join('.', code.Namespace) + "." + code.Name;
        if (code.PayloadClass is { } payload &&
            ((uint)payload >= (uint)program.Classes.Length || program.Classes[payload].TypeParameterCount != 0))
            errors.Add(IrRules.ErrorCodes, 1, null, $"The error code '{name}' carries class {payload}, which is not a closed class of the program.");
        if (code.Declare && code.Provider is not null)
            errors.Add(IrRules.ErrorCodes, 1, null, $"The error code '{name}' is declared, but another module defines it.");
    }
}

internal sealed partial class BodyVerifier
{
    // (1) A ThrowCode's code is a catalog code other than None and ProgramCode.
    private void ThrowCode(IrStatement.ThrowCode @throw)
    {
        if (@throw.Code is not IrExceptionCode.Catalog catalog)
            Error(IrRules.NodeKinds, 1, $"The exception code kind {@throw.Code.GetType().Name} is not one the backend knows.");
        else if (!FunctionEmitter.IsThrowableCatalogCode(catalog.Code))
            Error(IrRules.CodedHandlers, 1, $"A throw names the catalog code {catalog.Code}: it must be a catalog code other than None and ProgramCode.");
    }
}
