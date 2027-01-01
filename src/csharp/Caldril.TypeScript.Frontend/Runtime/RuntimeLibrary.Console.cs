using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Runtime;

// console.log and console.error (profile section 6): one request to the console service through the
// isolate's ambient console grant. An isolate without the grant traps GrantMissing, a host whose
// console has another contract traps ServiceContractMismatch, and a request that fails traps
// ServiceFailed.
public sealed partial class RuntimeLibrary
{
    // The console service's grant, contract and operations (caldril-contracts, ConsoleService).
    private const int ConsoleGrant = 1;
    private const int ConsoleContract = 1999118142;
    private const int ConsoleContractVersion = 3;
    private const int ConsoleWriteLine = 2;
    private const int ConsoleWriteErrorLine = 7;

    // The type of a capability that grants the service of this name (Library/authority.ts).
    public Func<string, string, IrType>? CapabilityType { get; init; }

    public IrExpression ConsoleLine(IrExpression text, bool error) =>
        Invoke(error ? "console.error" : "console.log", IrType.Void, [text], f =>
        {
            var granted = CapabilityType!(error ? "console.error" : "console.log", "ConsoleService");
            var bytes = IrType.ArrayOf(IrType.U8);
            var line = f.Parameter("text", IrType.String);
            var content = f.Local("content", bytes);
            var length = f.Local("length", IrType.I32);
            var request = f.Local("request", bytes);
            IrExpression LengthByte(int shift) => new IrExpression.Convert(
                new IrExpression.ScalarBinary(IrScalarOperator.ShiftRight, Get(length), IrScalars.I32(shift), IrType.I32), IrType.U8);
            var service = Intrinsic(IntrinsicId.ServiceBind, granted,
                Intrinsic(IntrinsicId.GrantLookup, granted, IrScalars.I32(ConsoleGrant)),
                IrScalars.I32(ConsoleContract), IrScalars.I32(ConsoleContractVersion));
            var response = Intrinsic(IntrinsicId.ServiceRequest, IrType.Object, service,
                IrScalars.I32(error ? ConsoleWriteErrorLine : ConsoleWriteLine), Get(request), IrScalars.I32(0));
            return
            [
                // The request is one string field: its byte length, little-endian, then its bytes
                // (CONTRACT-SERVICE-003).
                Set(content, Intrinsic(IntrinsicId.StringToUtf8, bytes, Get(line))),
                Set(length, Intrinsic(IntrinsicId.ArrayLength, IrType.I32, Get(content))),
                Set(request, ArrayOf(IrType.U8, LengthByte(0), LengthByte(8), LengthByte(16), LengthByte(24))),
                Do(new IrExpression.ArrayAppend(Get(request), Get(content))),
                If(Not(Intrinsic(IntrinsicId.ResultOk, IrType.Boolean, response)),
                    new IrStatement.ThrowCode(new IrExceptionCode.Catalog(TrapCode.ServiceFailed))),
            ];
        });
}
