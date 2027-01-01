using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Backend.Emission;

// The provider defines the error code and its payload class. Consumers import the
// same identity on the first throw or handler that needs it (VM-TRAP-015). The
// code is entered in ERROR_CODES once, when it is declared or first named (CMP-IR-026).
internal sealed partial class ModuleEmitterContext
{
    private CodeOperand? errorCode;

    // The class an error's payload must be an instance of, or null.
    public int? ErrorPayloadClass => program.ErrorCode.PayloadClass;

    // The program's own code, which Throw and a catch name.
    public CodeOperand ErrorCode => errorCode ??= AddErrorCode(program.ErrorCode);

    private CodeOperand AddErrorCode(IrErrorCode code)
    {
        if (code.PayloadClass is { } payload && (payload < 0 || payload >= program.Classes.Length || IsGenericClass(payload)))
            throw new NotSupportedException($"The error payload class {payload} is not a closed class of the program.");
        var identity = new SymbolIdentity(
            new SymbolOwnerIdentity.Namespace(code.Provider ?? program.Identity, new ModuleNamespace([.. code.Namespace])),
            code.Name,
            SymbolDeclarationKind.ErrorCode,
            0);
        TypeTable.Intern(Builder, identity);
        ClosedModuleTypeUse? payloadType = code.PayloadClass is { } @class
            ? new ClosedModuleTypeUse(classIdentities[@class], ModuleNullability.NonNullable)
            : null;
        return code.Provider is null
            ? Builder.AddErrorCode(new ErrorCodeEntry.Definition(identity, IsExported: true, payloadType))
            : Builder.AddErrorCode(new ErrorCodeEntry.Import(Builder.AddImport(new ModuleImport.ErrorCode(identity, payloadType))));
    }
}
